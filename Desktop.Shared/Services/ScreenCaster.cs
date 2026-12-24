using SkiaSharp;
using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Enums;
using Zepwire.Shared.Models;
using Microsoft.Extensions.Logging;
using Zepwire.Shared.Helpers;
using Zepwire.Shared.Models.Dtos;
using Zepwire.Shared.Services;
using Microsoft.IO;
using Bitbound.SimpleMessenger;
using Zepwire.Desktop.Shared.Messages;

namespace Zepwire.Desktop.Shared.Services;

public interface IScreenCaster : IDisposable
{
    Task BeginScreenCasting(ScreenCastRequest screenCastRequest);
}

internal class ScreenCaster : IScreenCaster
{
    private readonly IAppState _appState;
    private readonly ICursorIconWatcher _cursorIconWatcher;
    private readonly IImageHelper _imageHelper;
    private readonly ILogger<ScreenCaster> _logger;
    private readonly CancellationTokenSource _metricsCts = new();
    private readonly RecyclableMemoryStreamManager _recycleStreams = new();
    private readonly ISessionIndicator _sessionIndicator;
    private readonly IShutdownService _shutdownService;
    private readonly ISystemTime _systemTime;
    private readonly IViewerFactory _viewerFactory;
    private readonly IDisposable[] _messengerRegistrations;
    private bool _isWindowsSessionEnding;

    public ScreenCaster(
        IAppState appState,
        IViewerFactory viewerFactory,
        ICursorIconWatcher cursorIconWatcher,
        ISessionIndicator sessionIndicator,
        IShutdownService shutdownService,
        IImageHelper imageHelper,
        ISystemTime systemTime,
        IMessenger messenger,
        ILogger<ScreenCaster> logger)
    {
        _appState = appState;
        _cursorIconWatcher = cursorIconWatcher;
        _sessionIndicator = sessionIndicator;
        _shutdownService = shutdownService;
        _imageHelper = imageHelper;
        _systemTime = systemTime;
        _viewerFactory = viewerFactory;
        _logger = logger;

        _messengerRegistrations =
        [
            messenger.Register<WindowsSessionSwitchedMessage>(this, HandleWindowsSessionSwitchedMessage),
            messenger.Register<WindowsSessionEndingMessage>(this, HandleWindowsSessionEndingMessage)
        ];
    }

    public async Task BeginScreenCasting(ScreenCastRequest screenCastRequest)
    {
        await BeginScreenCastingImpl(screenCastRequest).ConfigureAwait(false);
    }

    public void Dispose()
    {
        foreach (var registration in _messengerRegistrations)
        {
            try
            {
                registration.Dispose();
            }
            catch { }
        }
        _metricsCts.Cancel();
        _metricsCts.Dispose();

        GC.SuppressFinalize(this);
    }

    private async Task BeginScreenCastingImpl(ScreenCastRequest screenCastRequest)
    {
        using var viewer = _viewerFactory.CreateViewer(screenCastRequest.RequesterName, screenCastRequest.ViewerId);

        try
        {
            viewer.Name = screenCastRequest.RequesterName;
            viewer.ViewerConnectionId = screenCastRequest.ViewerId;
            viewer.SetRelayAssignment(screenCastRequest.RelayUrl, screenCastRequest.RelayToken);

            var screenBounds = viewer.Capturer.CurrentScreenBounds;

            _logger.LogInformation(
                "Starting screen cast.  Requester: {viewerName}. " +
                "Viewer ID: {viewerViewerConnectionID}.  App Mode: {mode}",
                viewer.Name,
                viewer.ViewerConnectionId,
                _appState.Mode);

            _appState.Viewers.AddOrUpdate(viewer.ViewerConnectionId, viewer, (id, v) => viewer);

            if (_appState.Mode == AppMode.Attended)
            {
                _appState.InvokeViewerAdded(viewer);
            }

            if (_appState.Mode == AppMode.Unattended && screenCastRequest.NotifyUser)
            {
                _sessionIndicator.Show();
            }

            await viewer.SendScreenData(
                viewer.Capturer.SelectedScreen,
                viewer.Capturer.GetDisplayNames(),
                screenBounds.Width,
                screenBounds.Height);

            await viewer.SendCursorChange(_cursorIconWatcher.GetCurrentCursor());

            await viewer.SendWindowsSessions();

            viewer.Capturer.ScreenChanged += async (sender, bounds) =>
            {
                await viewer.SendScreenSize(bounds.Width, bounds.Height);
            };

            _ = Task.Run(() => LogMetrics(viewer, _metricsCts.Token));
            using var sessionEndSignal = new SemaphoreSlim(0, 1);
            await viewer.SendDesktopStream(GetDesktopStream(viewer, sessionEndSignal), screenCastRequest.StreamId);
            if (!await sessionEndSignal.WaitAsync(TimeSpan.FromHours(8)))
            {
                _logger.LogWarning("Timed out while waiting for session to end.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while starting screen casting.");
        }
        finally
        {
            _logger.LogInformation(
                "Ended desktop stream.  " +
                "Requester: {viewerName}. " +
                "Viewer ID: {viewerConnectionID}. " +
                "Viewer Responsive: {isResponsive}.  " +
                "Viewer Disconnected Requested: {viewerDisconnectRequested}. " +
                "Windows Session Ending: {windowsSessionEnding}",
                viewer.Name,
                viewer.ViewerConnectionId,
                viewer.IsResponsive,
                viewer.DisconnectRequested,
                _isWindowsSessionEnding);

            _appState.Viewers.TryRemove(viewer.ViewerConnectionId, out _);
            Disposer.TryDisposeAll(viewer);

            // Close if no one is viewing.
            if (_appState.Viewers.IsEmpty && _appState.Mode == AppMode.Unattended)
            {
                _logger.LogInformation("No more viewers.  Calling shutdown service.");
                await _shutdownService.Shutdown();
            }
        }
    }

    private async IAsyncEnumerable<byte[]> GetDesktopStream(IViewer viewer, SemaphoreSlim sessionEndedSignal)
    {
        await Task.Yield();

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var lastChangeTicks = stopwatch.ElapsedMilliseconds;
        var needKeyFrame = true;
        long videoFrameCount = 0;
        const int activeIntervalMs = 33;
        const int idleIntervalMs = 200;
        const int idleThresholdMs = 1000;

        try
        {
            while (!viewer.DisconnectRequested && viewer.IsResponsive && !_isWindowsSessionEnding)
            {
                var frameStartMs = stopwatch.ElapsedMilliseconds;
                viewer.IncrementFpsCount();

                await viewer.ApplyAutoQuality();

                if (!await viewer.WaitForViewer())
                {
                    _logger.LogWarning(
                        "Viewer is behind on frames and did not catch up in time.");
                }

                var result = viewer.Capturer.GetNextFrame();

                if (!result.IsSuccess)
                {
                    var isIdle = (stopwatch.ElapsedMilliseconds - lastChangeTicks) > idleThresholdMs;
                    await Task.Delay(isIdle ? idleIntervalMs : activeIntervalMs);
                    continue;
                }

                var diffArea = viewer.Capturer.GetFrameDiffArea();

                if (diffArea.IsEmpty && !needKeyFrame)
                {
                    var isIdle = (stopwatch.ElapsedMilliseconds - lastChangeTicks) > idleThresholdMs;
                    await Task.Delay(isIdle ? idleIntervalMs : activeIntervalMs);
                    continue;
                }

                lastChangeTicks = stopwatch.ElapsedMilliseconds;
                viewer.Capturer.CaptureFullscreen = false;

                using var frameStream = _recycleStreams.GetStream();
                using var writer = new BinaryWriter(frameStream);

                var sentVideo = false;
                if (viewer.Capturer.SupportsHardwareVideo)
                {
                    var forceKey = needKeyFrame || (videoFrameCount % 60 == 0);
                    if (viewer.Capturer.TryEncodeVideoFrame(
                        result.Value,
                        stopwatch.ElapsedMilliseconds,
                        forceKey,
                        out var h264Data,
                        out var isKeyFrame))
                    {
                        writer.Write(-1);
                        writer.Write(h264Data.Length);
                        writer.Write(result.Value.Width & ~1);
                        writer.Write(result.Value.Height & ~1);
                        writer.Write(isKeyFrame ? 1 : 0);
                        writer.Write(DateTimeOffset.Now.ToUnixTimeMilliseconds());
                        writer.Write(h264Data);
                        viewer.AppendSentFrame(new SentFrame(h264Data.Length, _systemTime.Now));
                        needKeyFrame = false;
                        videoFrameCount++;
                        sentVideo = true;
                    }
                }

                if (!sentVideo)
                {
                    using var croppedFrame = _imageHelper.CropBitmap(result.Value, diffArea);
                    var encodedImageBytes = _imageHelper.EncodeBitmap(croppedFrame, SKEncodedImageFormat.Jpeg, viewer.ImageQuality);
                    if (encodedImageBytes.Length == 0)
                    {
                        await Task.Delay(activeIntervalMs);
                        continue;
                    }
                    viewer.AppendSentFrame(new SentFrame(encodedImageBytes.Length, _systemTime.Now));
                    writer.Write(encodedImageBytes.Length);
                    writer.Write(diffArea.Left);
                    writer.Write(diffArea.Top);
                    writer.Write(diffArea.Width);
                    writer.Write(diffArea.Height);
                    writer.Write(DateTimeOffset.Now.ToUnixTimeMilliseconds());
                    writer.Write(encodedImageBytes);
                }

                frameStream.Position = 0;
                var remaining = (int)frameStream.Length;
                const int chunkSize = 50_000;
                while (remaining > 0)
                {
                    var count = Math.Min(chunkSize, remaining);
                    var chunk = new byte[count];
                    var read = frameStream.Read(chunk, 0, count);
                    if (read <= 0)
                    {
                        break;
                    }
                    remaining -= read;
                    if (read == count)
                    {
                        yield return chunk;
                    }
                    else
                    {
                        var trimmed = new byte[read];
                        Buffer.BlockCopy(chunk, 0, trimmed, 0, read);
                        yield return trimmed;
                    }
                }

                var elapsedMs = stopwatch.ElapsedMilliseconds - frameStartMs;
                var remainingMs = activeIntervalMs - (int)elapsedMs;
                if (remainingMs > 0)
                {
                    await Task.Delay(remainingMs);
                }
            }
        }
        finally
        {
            sessionEndedSignal.Release();
        }

    }

    private Task HandleWindowsSessionEndingMessage(object subscriber, WindowsSessionEndingMessage arg)
    {
        _logger.LogInformation("Windows session ending.  Stopping screen cast.");
        _isWindowsSessionEnding = true;
        return Task.CompletedTask;
    }

    private Task HandleWindowsSessionSwitchedMessage(object subscriber, WindowsSessionSwitchedMessage arg)
    {
        _logger.LogInformation("Windows session switched.  Stopping screen cast.");
        _isWindowsSessionEnding = true;
        return Task.CompletedTask;
    }

    private async Task LogMetrics(IViewer viewer, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            await viewer.CalculateMetrics();

            var metrics = new SessionMetricsDto(
                Math.Round(viewer.CurrentMbps, 2),
                viewer.CurrentFps,
                viewer.RoundTripLatency.TotalMilliseconds,
                viewer.Capturer.IsGpuAccelerated,
                viewer.Capturer.CaptureEngineName,
                viewer.Capturer.VideoCodecName);

            _logger.LogDebug(
                "Current Mbps: {currentMbps}.  " +
                "Current FPS: {currentFps}.  " +
                "Roundtrip Latency: {roundTripLatency}ms.  " +
                "Image Quality: {imageQuality}",
                metrics.Mbps,
                metrics.Fps,
                metrics.RoundTripLatency,
                viewer.ImageQuality);


            await viewer.SendSessionMetrics(metrics);
        }
    }
}
