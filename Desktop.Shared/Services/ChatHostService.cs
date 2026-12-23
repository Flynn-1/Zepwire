using Zepwire.Desktop.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Models;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace Zepwire.Desktop.Shared.Services;

public interface IChatHostService
{
    Task StartChat(string requesterID, string organizationName);
}
public class ChatHostService : IChatHostService
{
    private readonly IChatUiService _chatUiService;
    private readonly ILogger<ChatHostService> _logger;

    private NamedPipeServerStream? _namedPipeStream;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    public ChatHostService(IChatUiService chatUiService, ILogger<ChatHostService> logger)
    {
        _chatUiService = chatUiService;
        _logger = logger;
    }

    public async Task StartChat(string pipeName, string organizationName)
    {
        var resolvedPipeName = OperatingSystem.IsWindows()
            ? pipeName
            : ResolveUnixSocketPath(pipeName);

        if (!OperatingSystem.IsWindows() && File.Exists(resolvedPipeName))
        {
            try { File.Delete(resolvedPipeName); } catch { }
        }

        if (OperatingSystem.IsWindows())
        {
            var pipeSecurity = new PipeSecurity();
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
            using var currentIdentity = WindowsIdentity.GetCurrent();
            if (currentIdentity.User != null)
            {
                pipeSecurity.AddAccessRule(new PipeAccessRule(
                    currentIdentity.User,
                    PipeAccessRights.FullControl,
                    AccessControlType.Allow));
            }
            _namedPipeStream = NamedPipeServerStreamAcl.Create(
                resolvedPipeName,
                PipeDirection.InOut,
                10,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                0,
                0,
                pipeSecurity);
        }
        else
        {
            _namedPipeStream = new NamedPipeServerStream(resolvedPipeName, PipeDirection.InOut, 10, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

            try
            {
                File.SetUnixFileMode(
                    resolvedPipeName,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not set strict 0600 Unix socket permissions for {Pipe}.", resolvedPipeName);
            }
        }

        _writer = new StreamWriter(_namedPipeStream);
        _reader = new StreamReader(_namedPipeStream);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            _logger.LogInformation("Waiting for chat client to connect via pipe {name}.", resolvedPipeName);
            await _namedPipeStream.WaitForConnectionAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("A chat session was attempted, but the client failed to connect in time.");
            Environment.Exit(0);
        }

        _logger.LogInformation("Chat client connected.");
        _chatUiService.ChatWindowClosed += OnChatWindowClosed;

        await _chatUiService.ShowChatWindowAsync(organizationName, _writer);

        _ = Task.Run(ReadFromStream);
    }

    private string ResolveUnixSocketPath(string pipeName)
    {
        var xdgRuntimeDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        string baseDir;
        if (!string.IsNullOrWhiteSpace(xdgRuntimeDir))
        {
            baseDir = Path.Combine(xdgRuntimeDir, "zepwire", "run");
        }
        else if (OperatingSystem.IsMacOS())
        {
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(userProfile))
            {
                userProfile = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
            baseDir = Path.Combine(userProfile, ".zepwire", "run");
        }
        else
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            baseDir = Path.Combine(localAppData, "zepwire", "run");
        }

        if (!OperatingSystem.IsWindows())
        {
            var dirInfo = Directory.CreateDirectory(
                baseDir,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            try
            {
                File.SetUnixFileMode(
                    dirInfo.FullName,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not enforce 0700 permissions on {Directory}.", dirInfo.FullName);
            }
        }

        return Path.Combine(baseDir, $"zepwire_chat_{pipeName}");
    }

    private void OnChatWindowClosed(object? sender, EventArgs e)
    {
        try
        {
            _namedPipeStream?.Dispose();
        }
        catch { }
    }

    private async Task ReadFromStream()
    {
        while (_namedPipeStream?.IsConnected == true)
        {
            try
            {
                var messageJson = await _reader!.ReadLineAsync();
                if (!string.IsNullOrWhiteSpace(messageJson))
                {
                    var chatMessage = JsonSerializer.Deserialize<ChatMessage>(messageJson);
                    if (chatMessage is null)
                    {
                        _logger.LogWarning("Deserialized message was null.  Value: {value}", messageJson);
                        continue;
                    }
                    await _chatUiService.ReceiveChat(chatMessage);

                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while reading from chat IPC stream.");
            }
        }
    }
}
