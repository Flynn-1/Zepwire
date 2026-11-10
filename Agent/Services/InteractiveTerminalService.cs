using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Porta.Pty;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services;

public interface IInteractiveTerminalService
{
    Task StartSession(string sessionId, string shellMode, string viewerConnectionId, HubConnection hubConnection);
    void WriteInput(string sessionId, string base64Data);
    void ResizeTerminal(string sessionId, int cols, int rows);
    void StopSession(string sessionId);
}

public class InteractiveTerminalService : IInteractiveTerminalService, IDisposable
{
    private readonly ILogger<InteractiveTerminalService> _logger;
    private readonly ConcurrentDictionary<string, TerminalSession> _sessions = new();
    private readonly Timer _cleanupTimer;

    public InteractiveTerminalService(ILogger<InteractiveTerminalService> logger)
    {
        _logger = logger;
        // Check for idle sessions every minute
        _cleanupTimer = new Timer(CleanupIdleSessions, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public async Task StartSession(string sessionId, string shellMode, string viewerConnectionId, HubConnection hubConnection)
    {
        if (_sessions.ContainsKey(sessionId))
        {
            _logger.LogWarning("Terminal session {sessionId} already exists.", sessionId);
            return;
        }

        try
        {
            string app;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                if (shellMode.Equals("PSCore", StringComparison.OrdinalIgnoreCase))
                {
                    app = "pwsh.exe";
                }
                else if (shellMode.Equals("CMD", StringComparison.OrdinalIgnoreCase))
                {
                    app = "cmd.exe";
                }
                else
                {
                    app = "powershell.exe";
                }
            }
            else
            {
                app = "/bin/bash"; // Unix fallback
            }

            var isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            var ptyOptions = new PtyOptions
            {
                App = app,
                CommandLine = isWindows ? new[] { app } : Array.Empty<string>(),
                Cols = 80,
                Rows = 24,
                Cwd = Directory.GetCurrentDirectory()
            };

            var cancellationTokenSource = new CancellationTokenSource();
            var ptyProvider = await PtyProvider.SpawnAsync(ptyOptions, cancellationTokenSource.Token);

            var session = new TerminalSession
            {
                SessionId = sessionId,
                PtyConnection = ptyProvider,
                ViewerConnectionId = viewerConnectionId,
                HubConnection = hubConnection,
                Cts = cancellationTokenSource,
                LastActivity = DateTime.UtcNow
            };

            _sessions.TryAdd(sessionId, session);

            // Start reading from the PTY asynchronously
            _ = Task.Run(() => ReadPtyOutputAsync(session));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start interactive terminal session {sessionId}.", sessionId);
            await hubConnection.SendAsync("TerminalSessionEnded", sessionId, viewerConnectionId);
        }
    }

    private async Task ReadPtyOutputAsync(TerminalSession session)
    {
        var buffer = new byte[4096];
        try
        {
            while (!session.Cts.Token.IsCancellationRequested)
            {
                int read = await session.PtyConnection.ReaderStream.ReadAsync(buffer, 0, buffer.Length, session.Cts.Token);
                if (read > 0)
                {
                    session.LastActivity = DateTime.UtcNow;
                    var base64Data = Convert.ToBase64String(buffer, 0, read);
                    await session.HubConnection.SendAsync("TerminalDataReceived", session.SessionId, session.ViewerConnectionId, base64Data);
                }
                else
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected during shutdown
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reading from PTY for session {sessionId}", session.SessionId);
        }
        finally
        {
            StopSession(session.SessionId);
        }
    }

    public void WriteInput(string sessionId, string base64Data)
    {
        if (string.IsNullOrEmpty(base64Data) || base64Data.Length > 8192)
        {
            _logger.LogWarning("PTY input rejected: invalid length or exceeds limit for session {sessionId}", sessionId);
            return;
        }

        if (_sessions.TryGetValue(sessionId, out var session))
        {
            try
            {
                session.LastActivity = DateTime.UtcNow;
                var data = Convert.FromBase64String(base64Data);
                if (data.Length > 4096)
                {
                    _logger.LogWarning("PTY input buffer truncated to 4096 bytes for session {sessionId}", sessionId);
                    data = data[..4096];
                }
                session.PtyConnection.WriterStream.Write(data, 0, data.Length);
                session.PtyConnection.WriterStream.Flush();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error writing to PTY for session {sessionId}", sessionId);
            }
        }
    }

    public void ResizeTerminal(string sessionId, int cols, int rows)
    {
        if (cols < 1 || cols > 500 || rows < 1 || rows > 300)
        {
            _logger.LogWarning("PTY resize dimensions out of bounds ({cols}x{rows}) for session {sessionId}", cols, rows, sessionId);
            return;
        }

        if (_sessions.TryGetValue(sessionId, out var session))
        {
            try
            {
                session.PtyConnection.Resize(cols, rows);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resizing PTY for session {sessionId}", sessionId);
            }
        }
    }

    public void StopSession(string sessionId)
    {
        if (_sessions.TryRemove(sessionId, out var session))
        {
            try
            {
                session.Cts.Cancel();
                
                try
                {
                    var pid = session.PtyConnection.Pid;
                    if (pid > 0)
                    {
                        using var process = Process.GetProcessById(pid);
                        process.Kill(true); // Kill process and all its children recursively
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not kill process tree for session {sessionId}", sessionId);
                }

                session.PtyConnection.Dispose();
                session.HubConnection.SendAsync("TerminalSessionEnded", sessionId, session.ViewerConnectionId).Wait(2000);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cleaning up PTY session {sessionId}", sessionId);
            }
        }
    }

    private void CleanupIdleSessions(object? state)
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-5);
        foreach (var kvp in _sessions)
        {
            if (kvp.Value.LastActivity < cutoff)
            {
                _logger.LogInformation("Cleaning up idle terminal session {sessionId}", kvp.Key);
                StopSession(kvp.Key);
            }
        }
    }

    public void Dispose()
    {
        _cleanupTimer?.Dispose();
        foreach (var sessionId in _sessions.Keys)
        {
            StopSession(sessionId);
        }
    }

    private class TerminalSession
    {
        public required string SessionId { get; set; }
        public required IPtyConnection PtyConnection { get; set; }
        public required string ViewerConnectionId { get; set; }
        public required HubConnection HubConnection { get; set; }
        public required CancellationTokenSource Cts { get; set; }
        public DateTime LastActivity { get; set; }
    }
}
