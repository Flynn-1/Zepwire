using System.Collections.Concurrent;
using System.Net.WebSockets;

namespace Zepwire.Relay;

/// <summary>
/// Pairs one desktop-side and one viewer-side WebSocket per session token
/// and copies binary frames between them. The relay is deliberately dumb:
/// it performs no session logic and (with end-to-end encryption enabled by
/// the endpoints) only ever sees ciphertext.
/// </summary>
public sealed class RelaySessionManager
{
    private readonly ConcurrentDictionary<string, RelayPair> _pairs = new();
    private readonly ILogger<RelaySessionManager> _logger;
    private long _totalBytesForwarded;
    private long _totalSessions;
    private long _bytesWindowStartTicks = DateTime.UtcNow.Ticks;
    private long _bytesWindowStartValue;

    public RelaySessionManager(ILogger<RelaySessionManager> logger)
    {
        _logger = logger;
    }

    public int ActiveSessions => _pairs.Count;
    public long TotalSessions => Interlocked.Read(ref _totalSessions);
    public long TotalBytesForwarded => Interlocked.Read(ref _totalBytesForwarded);

    /// <summary>Bytes forwarded in the trailing window, as bytes/second.</summary>
    public double CurrentThroughputBytesPerSecond
    {
        get
        {
            var now = DateTime.UtcNow.Ticks;
            var startTicks = Interlocked.Read(ref _bytesWindowStartTicks);
            var elapsedSeconds = (now - startTicks) / (double)TimeSpan.TicksPerSecond;
            if (elapsedSeconds < 1)
            {
                return 0;
            }

            var delta = Interlocked.Read(ref _totalBytesForwarded) - Interlocked.Read(ref _bytesWindowStartValue);
            return delta / elapsedSeconds;
        }
    }

    public void RollThroughputWindow()
    {
        Interlocked.Exchange(ref _bytesWindowStartValue, Interlocked.Read(ref _totalBytesForwarded));
        Interlocked.Exchange(ref _bytesWindowStartTicks, DateTime.UtcNow.Ticks);
    }

    /// <summary>
    /// Registers a socket under the session token for the given role.
    /// Returns false when the role slot is already taken (single desktop +
    /// single viewer per session).
    /// </summary>
    public bool TryAttach(string token, string role, WebSocket socket)
    {
        var pair = _pairs.GetOrAdd(token, _ => new RelayPair());
        return pair.TrySetSocket(role, socket);
    }

    /// <summary>
    /// Waits for the counterpart socket, then forwards frames both ways
    /// until either side closes. Cleans up the pair afterwards.
    /// </summary>
    public async Task RunPairAsync(string token, string role, CancellationToken cancellationToken)
    {
        if (!_pairs.TryGetValue(token, out var pair))
        {
            return;
        }

        try
        {
            var counterpartRole = role == "desktop" ? "viewer" : "desktop";
            var counterpart = await pair.WaitForSocketAsync(counterpartRole, TimeSpan.FromSeconds(60), cancellationToken);
            if (counterpart is null)
            {
                _logger.LogWarning("Relay session {Token} timed out waiting for {Role}.", token, counterpartRole);
                return;
            }

            Interlocked.Increment(ref _totalSessions);
            _logger.LogInformation("Relay session {Token} paired (desktop+viewer). Active={Active}.", token, _pairs.Count);

            var mine = pair.GetSocket(role)!;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var forwardToViewer = CopyFramesAsync(mine, counterpart, token, linked.Token);
            var forwardToDesktop = CopyFramesAsync(counterpart, mine, token, linked.Token);
            await Task.WhenAny(forwardToViewer, forwardToDesktop);
            linked.Cancel();
            await Task.WhenAll(forwardToViewer, forwardToDesktop).ContinueWith(_ => { });
        }
        finally
        {
            _pairs.TryRemove(token, out _);
            pair.Dispose();
        }
    }

    private async Task CopyFramesAsync(WebSocket source, WebSocket destination, string token, CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (source.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                var result = await source.ReceiveAsync(buffer.AsMemory(), cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                if (destination.State != WebSocketState.Open)
                {
                    break;
                }

                await destination.SendAsync(buffer.AsMemory(0, result.Count), result.MessageType, result.EndOfMessage, cancellationToken);
                Interlocked.Add(ref _totalBytesForwarded, result.Count);
            }
        }
        catch (OperationCanceledException)
        {
            // Peer closed or relay shutting down.
        }
        catch (WebSocketException ex)
        {
            _logger.LogDebug("Relay session {Token} socket closed: {Message}", token, ex.Message);
        }
    }

    private sealed class RelayPair : IDisposable
    {
        private WebSocket? _desktop;
        private WebSocket? _viewer;
        private readonly TaskCompletionSource _desktopReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _viewerReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool TrySetSocket(string role, WebSocket socket)
        {
            if (role == "desktop")
            {
                if (Interlocked.CompareExchange(ref _desktop, socket, null) is not null) return false;
                _desktopReady.TrySetResult();
                return true;
            }

            if (role == "viewer")
            {
                if (Interlocked.CompareExchange(ref _viewer, socket, null) is not null) return false;
                _viewerReady.TrySetResult();
                return true;
            }

            return false;
        }

        public WebSocket? GetSocket(string role) => role == "desktop" ? _desktop : _viewer;

        public async Task<WebSocket?> WaitForSocketAsync(string role, TimeSpan timeout, CancellationToken cancellationToken)
        {
            var ready = role == "desktop" ? _desktopReady.Task : _viewerReady.Task;
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);
            try
            {
                await ready.WaitAsync(timeoutCts.Token);
                return GetSocket(role);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        public void Dispose()
        {
            try { _desktop?.Dispose(); } catch { }
            try { _viewer?.Dispose(); } catch { }
        }
    }
}
