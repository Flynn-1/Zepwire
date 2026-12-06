using Zepwire.Desktop.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Models;
using System.IO.Pipes;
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
            : Path.Combine("/tmp", $"zepwire_chat_{pipeName}");

        if (!OperatingSystem.IsWindows() && File.Exists(resolvedPipeName))
        {
            try { File.Delete(resolvedPipeName); } catch { }
        }

        _namedPipeStream = new NamedPipeServerStream(resolvedPipeName, PipeDirection.InOut, 10, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(
                    resolvedPipeName,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite |
                    UnixFileMode.GroupRead | UnixFileMode.GroupWrite |
                    UnixFileMode.OtherRead | UnixFileMode.OtherWrite);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not relax Unix socket permissions for {Pipe}.", resolvedPipeName);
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
