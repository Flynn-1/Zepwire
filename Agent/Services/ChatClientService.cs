using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Zepwire.Agent.Interfaces;
using Zepwire.Agent.Models;
using Zepwire.Shared.Models;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Caching;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services;

public interface IChatClientService
{
    Task SendMessage(string senderName, string message, string orgName, string orgId, bool disconnected, string senderConnectionID, HubConnection hubConnection);
}

public class ChatClientService : IChatClientService
{
    private readonly IAppLauncher _appLauncher;
    private readonly ILogger<ChatClientService> _logger;
    private readonly MemoryCache _chatClients = new("ChatClients");
    private readonly SemaphoreSlim _messageLock = new(1, 1);

    private readonly CacheItemPolicy _cacheItemPolicy = new()
    {
        SlidingExpiration = TimeSpan.FromMinutes(10),
        RemovedCallback = new CacheEntryRemovedCallback(args =>
        {
            try
            {
                if (args.CacheItem.Value is not ChatSession chatSession)
                {
                    return;
                }
                chatSession.PipeStream?.Dispose();
                var chatProcess = Process.GetProcessById(chatSession.ProcessID);
                if (chatProcess?.HasExited == false)
                {
                    chatProcess.Kill();
                }
            }
            catch { }
        })
    };

    public ChatClientService(
        IAppLauncher appLauncher,
        ILogger<ChatClientService> logger)
    {
        _appLauncher = appLauncher;
        _logger = logger;
    }

    public async Task SendMessage(
        string senderName,
        string message,
        string orgName,
        string orgId,
        bool disconnected,
        string senderConnectionID,
        HubConnection hubConnection)
    {
        if (!await _messageLock.WaitAsync(30000))
        {
            _logger.LogWarning("Timed out waiting for chat message lock.");
            return;
        }

        try
        {
            ChatSession chatSession;
            if (!_chatClients.Contains(senderConnectionID))
            {
                if (disconnected)
                {
                    // Don't start a new session just to show a disconnected message.
                    return;
                }

                var pipeName = Guid.NewGuid().ToString();

                var procID = await _appLauncher.LaunchChatService(pipeName, senderConnectionID, senderName, orgName, orgId, hubConnection);

                if (procID > 0)
                {
                    _logger.LogInformation("Chat app started.  Process ID: {procID}", procID);
                }
                else
                {
                    _logger.LogError($"Chat app did not start successfully.");
                    return;
                }

                var resolvedPipeName = OperatingSystem.IsWindows()
                    ? pipeName
                    : await ResolveUnixChatSocketPathAsync(pipeName, TimeSpan.FromSeconds(15));

                var clientPipe = new NamedPipeClientStream(".", resolvedPipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                clientPipe.Connect(15000);
                if (!clientPipe.IsConnected)
                {
                    _logger.LogError("Failed to connect to chat host.");
                    return;
                }
                chatSession = new ChatSession() { PipeStream = clientPipe, ProcessID = procID };
                _ = Task.Run(async () => { await ReadFromStream(chatSession.PipeStream, senderConnectionID, hubConnection); });
                _chatClients.Add(senderConnectionID, chatSession, _cacheItemPolicy);
            }

            chatSession = (ChatSession)_chatClients.Get(senderConnectionID);

            if (chatSession.PipeStream?.IsConnected != true)
            {
                _chatClients.Remove(senderConnectionID);
                await hubConnection.SendAsync("DisplayMessage", "Chat disconnected.  Please try again.", "Chat disconnected.", "bg-warning", senderConnectionID);
                return;
            }

            using var sw = new StreamWriter(chatSession.PipeStream, leaveOpen: true);
            var chatMessage = new ChatMessage(senderName, message, disconnected);
            await sw.WriteLineAsync(JsonSerializer.Serialize(chatMessage));
            await sw.FlushAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while sending chat message.");
        }
        finally
        {
            _messageLock.Release();
        }
    }

    private async Task ReadFromStream(NamedPipeClientStream clientPipe, string senderConnectionID, HubConnection hubConnection)
    {
        try
        {
            using var sr = new StreamReader(clientPipe, leaveOpen: true);
            while (clientPipe.IsConnected)
            {
                var messageJson = await sr.ReadLineAsync();
                if (messageJson is null)
                {
                    break;
                }
                if (!string.IsNullOrWhiteSpace(messageJson))
                {
                    var chatMessage = JsonSerializer.Deserialize<ChatMessage>(messageJson);
                    if (chatMessage?.Disconnected == true)
                    {
                        break;
                    }
                    await hubConnection.SendAsync("Chat", $"{chatMessage?.Message}", false, senderConnectionID);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
        }
        finally
        {
            _chatClients.Remove(senderConnectionID);
            try
            {
                await hubConnection.SendAsync("Chat", string.Empty, true, senderConnectionID);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to notify server of chat disconnect for {SenderConnectionId}.", senderConnectionID);
            }
        }
    }

    private static async Task<string> ResolveUnixChatSocketPathAsync(string pipeName, TimeSpan timeout)
    {
        var socketFileName = $"zepwire_chat_{pipeName}";
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            var xdgRuntimeDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            if (!string.IsNullOrWhiteSpace(xdgRuntimeDir))
            {
                var candidate = Path.Combine(xdgRuntimeDir, "zepwire", "run", socketFileName);
                if (File.Exists(candidate)) return candidate;
            }

            if (Directory.Exists("/run/user"))
            {
                try
                {
                    foreach (var uidDir in Directory.EnumerateDirectories("/run/user"))
                    {
                        var candidate = Path.Combine(uidDir, "zepwire", "run", socketFileName);
                        if (File.Exists(candidate)) return candidate;
                    }
                }
                catch { }
            }

            var userHomeRoot = OperatingSystem.IsMacOS() ? "/Users" : "/home";
            if (Directory.Exists(userHomeRoot))
            {
                try
                {
                    foreach (var homeDir in Directory.EnumerateDirectories(userHomeRoot))
                    {
                        if (OperatingSystem.IsMacOS())
                        {
                            var macShortCandidate = Path.Combine(homeDir, ".zepwire", "run", socketFileName);
                            if (File.Exists(macShortCandidate)) return macShortCandidate;

                            var macAppSupportCandidate = Path.Combine(homeDir, "Library", "Application Support", "zepwire", "run", socketFileName);
                            if (File.Exists(macAppSupportCandidate)) return macAppSupportCandidate;
                        }

                        var localAppCandidate = Path.Combine(homeDir, ".local", "share", "zepwire", "run", socketFileName);
                        if (File.Exists(localAppCandidate)) return localAppCandidate;

                        var profileCandidate = Path.Combine(homeDir, "zepwire", "run", socketFileName);
                        if (File.Exists(profileCandidate)) return profileCandidate;
                    }
                }
                catch { }
            }

            var ownLocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(ownLocalAppData))
            {
                var candidate = Path.Combine(ownLocalAppData, "zepwire", "run", socketFileName);
                if (File.Exists(candidate)) return candidate;
            }

            var tmpFallback = Path.Combine("/tmp", socketFileName);
            if (File.Exists(tmpFallback)) return tmpFallback;

            await Task.Delay(150);
        }

        return Path.Combine("/tmp", socketFileName);
    }
}
