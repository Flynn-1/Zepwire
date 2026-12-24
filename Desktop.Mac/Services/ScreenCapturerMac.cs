#if MACOS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using SkiaSharp;
using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Shared.Primitives;
using Microsoft.Extensions.Logging;
using Zepwire.Desktop.Native.MacOS;

namespace Zepwire.Desktop.Mac.Services;

public sealed class ScreenCapturerMac : IScreenCapturer
{
    private const string CoreGraphicsLib =
        "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private const string CoreFoundationLib =
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    private const int MaxFrameDimension = 16384;
    private const int MaxOutputWidth = 1920;
    private const int RecoveryIntervalMs = 60000;
    private const int WarmupCgIntervalMs = 500;
    private const int StartupTimeoutMs = 8000;
    private const int PermissionRetrySeconds = 30;

    [DllImport(CoreGraphicsLib)]
    private static extern bool CGRequestScreenCaptureAccess();

    [DllImport(CoreGraphicsLib)]
    private static extern uint CGMainDisplayID();

    [DllImport(CoreGraphicsLib)]
    private static extern int CGGetActiveDisplayList(
        uint maxDisplays,
        [Out] uint[] activeDisplays,
        out uint displayCount);

    [DllImport(CoreGraphicsLib)]
    private static extern CGRect CGDisplayBounds(uint display);

    [DllImport(CoreGraphicsLib)]
    private static extern IntPtr CGDisplayCreateImage(uint displayId);

    [DllImport(CoreGraphicsLib)]
    private static extern nint CGImageGetWidth(IntPtr image);

    [DllImport(CoreGraphicsLib)]
    private static extern nint CGImageGetHeight(IntPtr image);

    [DllImport(CoreGraphicsLib)]
    private static extern nint CGImageGetBytesPerRow(IntPtr image);

    [DllImport(CoreGraphicsLib)]
    private static extern IntPtr CGImageGetDataProvider(IntPtr image);

    [DllImport(CoreGraphicsLib)]
    private static extern IntPtr CGDataProviderCopyData(IntPtr provider);

    [DllImport(CoreFoundationLib)]
    private static extern IntPtr CFDataGetBytePtr(IntPtr data);

    [DllImport(CoreFoundationLib)]
    private static extern nint CFDataGetLength(IntPtr data);

    [DllImport(CoreFoundationLib)]
    private static extern void CFRelease(IntPtr cf);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void FrameCallback(
        int width,
        int height,
        int bytesPerRow,
        IntPtr data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ErrorCallback(
        int code,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string message);

    [DllImport("libZepwireMacNative.dylib",
        CallingConvention = CallingConvention.Cdecl)]
    private static extern void StartScreenCapture(
        FrameCallback callback,
        ErrorCallback errorCallback,
        int displayIndex);

    [DllImport("libZepwireMacNative.dylib",
        CallingConvention = CallingConvention.Cdecl)]
    private static extern void StopScreenCapture();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void H264PacketCallback(
        IntPtr data,
        int length,
        int isKeyFrame,
        long ptsMs);

    [DllImport("libZepwireMacNative.dylib",
        CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool InitH264Encoder(
        int width,
        int height,
        int fps,
        int bitrateBps,
        H264PacketCallback callback);

    [DllImport("libZepwireMacNative.dylib",
        CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool EncodeH264Frame(
        IntPtr bgra,
        int width,
        int height,
        int bytesPerRow,
        long ptsMs,
        int forceKeyFrame);

    [DllImport("libZepwireMacNative.dylib",
        CallingConvention = CallingConvention.Cdecl)]
    private static extern void DestroyH264Encoder();

    [DllImport("libZepwireMacNative.dylib",
        CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool HasScreenCapturePermission();

    private sealed record DisplayInfo(
        int Index,
        uint Id,
        string Name,
        Rectangle Bounds,
        bool IsMain);

    private readonly IImageHelper _imageHelper;
    private readonly ILogger<ScreenCapturerMac> _logger;

    private readonly object _lifecycleLock = new();
    private readonly object _frameLock = new();
    private readonly object _displayLock = new();

    private readonly List<DisplayInfo> _displays = new();

    private SKBitmap? _currentFrame;
    private SKBitmap? _previousFrame;
    private SKBitmap? _latestScKitFrame;

    private SKImageInfo _cgRawInfo;
    private int _cgRawWidth, _cgRawHeight;
    private SKImageInfo _cgScaledInfo;
    private int _cgLastSrcWidth, _cgLastSrcHeight;

    private FrameCallback? _frameCallbackDelegate;
    private ErrorCallback? _errorCallbackDelegate;

    private volatile bool _disposed;
    private volatile bool _captureStarted;
    private volatile bool _useCoreGraphicsFallback;
    private volatile string _preferredEngine = "auto";

    private bool _acceptNativeFrames;
    private static volatile ScreenCapturerMac? _activeNativeCapturer;
    private static readonly FrameCallback SharedFrameCallback = static (width, height, stride, data) =>
    {
        var instance = _activeNativeCapturer;
        if (instance is not null)
        {
            instance.OnFrameCaptured(Volatile.Read(ref instance._generation), width, height, stride, data);
        }
    };
    private static readonly ErrorCallback SharedErrorCallback = static (code, message) =>
    {
        var instance = _activeNativeCapturer;
        if (instance is not null)
        {
            instance.OnNativeCaptureError(Volatile.Read(ref instance._generation), code, message);
        }
    };

    private long _generation;
    private long _scKitFrameSeq;
    private long _lastConsumedFrameSeq;
    private DateTime _lastWarmupCgCaptureUtc = DateTime.MinValue;
    private DateTime _scKitStartedUtc = DateTime.MinValue;
    private DateTime _lastFrameUtc = DateTime.MinValue;
    private DateTime _lastRecoveryAttemptUtc = DateTime.MinValue;
    private DateTime _lastPermissionRequestUtc = DateTime.MinValue;
    private DateTime _lastLoginWindowCheckUtc = DateTime.MinValue;

    private bool _cachedIsLoginWindow;
    private string? _lastErrorMessage;

    private int _selectedDisplayIndex;
    private uint _selectedDisplayId;

    public ScreenCapturerMac(
        IImageHelper imageHelper,
        ILogger<ScreenCapturerMac> logger)
    {
        _imageHelper = imageHelper;
        _logger = logger;

        Init();
    }

    public event EventHandler<Rectangle>? ScreenChanged;

    public bool CaptureFullscreen { get; set; } = true;

    // Logical display bounds, not captured pixel dimensions.
    public Rectangle CurrentScreenBounds { get; private set; }

    private static readonly object _h264Lock = new();
    private static readonly object _h264PacketLock = new();
    private static byte[]? _lastH264Packet;
    private static bool _lastH264IsKeyFrame;
    private static readonly H264PacketCallback SharedH264Callback = static (data, length, isKeyFrame, _) =>
    {
        if (data == IntPtr.Zero || length <= 0) return;
        var copy = new byte[length];
        Marshal.Copy(data, copy, 0, length);
        lock (_h264PacketLock)
        {
            _lastH264Packet = copy;
            _lastH264IsKeyFrame = isKeyFrame != 0;
        }
    };
    private int _h264Width;
    private int _h264Height;
    private bool _h264Initialized;
    private bool _h264Unavailable;
    private volatile string _preferredCodec = "auto";
    private long _h264PacketsSent;

    public bool IsGpuAccelerated => (_preferredCodec != "jpeg" && _h264Initialized) || (!_useCoreGraphicsFallback && _captureStarted);

    public bool SupportsHardwareVideo => _preferredCodec != "jpeg" && !_h264Unavailable && !_disposed;

    public string CaptureEngineName => _useCoreGraphicsFallback ? "CoreGraphics" : "ScreenCaptureKit";

    public string VideoCodecName => SupportsHardwareVideo && _h264Initialized ? "H.264 · VideoToolbox" : "JPEG · SignalR";

    public bool SetVideoCodec(string codec)
    {
        var normalized = (codec ?? "auto").Trim().ToLowerInvariant();
        if (normalized is not ("auto" or "h264" or "jpeg"))
        {
            return false;
        }

        _preferredCodec = normalized;
        if (normalized is "auto" or "h264")
        {
            _h264Unavailable = false;
        }
        _logger.LogInformation("Switched macOS video codec preference to {Codec}.", normalized);
        return true;
    }

    public bool TryEncodeVideoFrame(SKBitmap frame, long ptsMs, bool forceKeyFrame, out byte[] h264Data, out bool isKeyFrame)
    {
        h264Data = Array.Empty<byte>();
        isKeyFrame = false;
        if (_disposed || _h264Unavailable || frame is null || frame.Width < 16 || frame.Height < 16)
        {
            return false;
        }

        var evenW = frame.Width & ~1;
        var evenH = frame.Height & ~1;

        lock (_h264Lock)
        {
            if (!_h264Initialized || _h264Width != evenW || _h264Height != evenH)
            {
                try
                {
                    _h264Initialized = InitH264Encoder(evenW, evenH, 30, 2_500_000, SharedH264Callback);
                    if (!_h264Initialized)
                    {
                        _h264Unavailable = true;
                        _logger.LogWarning("VideoToolbox H.264 encoder unavailable; falling back to JPEG.");
                        return false;
                    }
                    _h264Width = evenW;
                    _h264Height = evenH;
                    forceKeyFrame = true;
                    _logger.LogInformation("Initialized VideoToolbox H.264 encoder ({Width}x{Height}).", evenW, evenH);
                }
                catch (Exception ex)
                {
                    _h264Unavailable = true;
                    _logger.LogWarning(ex, "VideoToolbox H.264 encoder failed to initialize; falling back to JPEG.");
                    return false;
                }
            }

            lock (_h264PacketLock)
            {
                _lastH264Packet = null;
                _lastH264IsKeyFrame = false;
            }
            var pixels = frame.GetPixels();
            if (pixels == IntPtr.Zero) return false;

            if (!EncodeH264Frame(pixels, evenW, evenH, frame.RowBytes, ptsMs, forceKeyFrame ? 1 : 0))
            {
                return false;
            }

            lock (_h264PacketLock)
            {
                if (_lastH264Packet is { Length: > 0 } packet)
                {
                    h264Data = packet;
                    isKeyFrame = _lastH264IsKeyFrame;
                    _lastH264Packet = null;
                    if (++_h264PacketsSent == 1)
                    {
                        _logger.LogInformation("First VideoToolbox H.264 packet sent ({Bytes} bytes, keyFrame={IsKey}).", h264Data.Length, isKeyFrame);
                    }
                    return true;
                }
            }
        }

        return false;
    }

    public bool SetCaptureEngine(string engine)
    {
        var normalized = (engine ?? "auto").Trim().ToLowerInvariant();
        if (normalized is not ("auto" or "screencapturekit" or "coregraphics"))
        {
            return false;
        }

        lock (_lifecycleLock)
        {
            if (_disposed)
            {
                return false;
            }

            _preferredEngine = normalized;
            if (normalized == "coregraphics")
            {
                StopNativeCaptureCore();
                ClearNativeFrame();
                _useCoreGraphicsFallback = true;
                _logger.LogInformation("Switched macOS capture engine to CoreGraphics.");
                return true;
            }

            StopNativeCaptureCore();
            ClearNativeFrame();
            _useCoreGraphicsFallback = false;
            _lastRecoveryAttemptUtc = DateTime.UtcNow;
            StartNativeCaptureCore();
            _logger.LogInformation("Switched macOS capture engine to {Engine}.", CaptureEngineName);
            return true;
        }
    }

    public string SelectedScreen { get; private set; } =
        "Built-in Retina Display";

    public void Init()
    {
        ThrowIfDisposed();

        RefreshDisplays();

        Rectangle bounds;

        lock (_displayLock)
        {
            var display = _displays.FirstOrDefault(d => d.IsMain)
                          ?? _displays.FirstOrDefault();

            if (display is null)
            {
                bounds = new Rectangle(0, 0, 1920, 1080);
            }
            else
            {
                _selectedDisplayIndex = display.Index;
                _selectedDisplayId = display.Id;
                SelectedScreen = display.Name;
                bounds = display.Bounds;
            }
        }

        CurrentScreenBounds = bounds;
        ScreenChanged?.Invoke(this, bounds);
    }

    public IEnumerable<string> GetDisplayNames()
    {
        RefreshDisplays();

        lock (_displayLock)
        {
            return _displays.Select(d => d.Name).ToList();
        }
    }

    public int GetScreenCount()
    {
        RefreshDisplays();

        lock (_displayLock)
        {
            return _displays.Count;
        }
    }

    public Rectangle GetVirtualScreenBounds()
    {
        RefreshDisplays();

        lock (_displayLock)
        {
            if (_displays.Count == 0)
                return CurrentScreenBounds;

            int left = _displays.Min(d => d.Bounds.Left);
            int top = _displays.Min(d => d.Bounds.Top);
            int right = _displays.Max(d => d.Bounds.Right);
            int bottom = _displays.Max(d => d.Bounds.Bottom);

            return Rectangle.FromLTRB(left, top, right, bottom);
        }
    }

    public void SetSelectedScreen(string displayName)
    {
        ThrowIfDisposed();
        RefreshDisplays();

        DisplayInfo? target;

        lock (_displayLock)
        {
            target = _displays.FirstOrDefault(d =>
                string.Equals(
                    d.Name,
                    displayName,
                    StringComparison.OrdinalIgnoreCase));

            if (target is null)
            {
                _logger.LogWarning(
                    "Display '{DisplayName}' was not found.",
                    displayName);
                return;
            }

            if (target.Id == _selectedDisplayId)
                return;
        }

        lock (_lifecycleLock)
        {
            ThrowIfDisposed();

            StopNativeCaptureCore();

            lock (_displayLock)
            {
                // Recheck the target in case display enumeration changed.
                target = _displays.FirstOrDefault(d =>
                    string.Equals(
                        d.Name,
                        displayName,
                        StringComparison.OrdinalIgnoreCase));

                if (target is null)
                {
                    _logger.LogWarning(
                        "Display '{DisplayName}' disappeared during switching.",
                        displayName);
                    return;
                }

                _selectedDisplayIndex = target.Index;
                _selectedDisplayId = target.Id;
                SelectedScreen = target.Name;
                CurrentScreenBounds = target.Bounds;
            }

            ClearNativeFrame();
            _useCoreGraphicsFallback = false;
            _lastErrorMessage = null;

            if (CheckScreenCapturePermission()
                && !IsLoginWindowOrNoUser())
            {
                StartNativeCaptureCore();
            }
            else
            {
                _useCoreGraphicsFallback = true;
            }
        }

        ScreenChanged?.Invoke(this, CurrentScreenBounds);
    }

    public SKRect GetFrameDiffArea()
    {
        lock (_frameLock)
        {
            if (_currentFrame is null)
                return SKRect.Empty;

            return _imageHelper.GetDiffArea(
                _currentFrame,
                _previousFrame,
                CaptureFullscreen);
        }
    }

    public Result<SKBitmap> GetImageDiff()
    {
        lock (_frameLock)
        {
            if (_currentFrame is null)
            {
                return Result.Fail<SKBitmap>(
                    "Current frame is null.");
            }

            return _imageHelper.GetImageDiff(
                _currentFrame,
                _previousFrame);
        }
    }

    public Result<SKBitmap> GetNextFrame()
    {
        if (_disposed)
        {
            return Result.Fail<SKBitmap>(
                "Screen capturer has been disposed.");
        }

        try
        {
            if (!_useCoreGraphicsFallback && _captureStarted && !CaptureFullscreen)
            {
                lock (_frameLock)
                {
                    if (_latestScKitFrame is not null && _scKitFrameSeq == _lastConsumedFrameSeq)
                    {
                        return Result.Fail<SKBitmap>("No new ScreenCaptureKit frame.");
                    }
                    if (_latestScKitFrame is null &&
                        _currentFrame is not null &&
                        (DateTime.UtcNow - _lastWarmupCgCaptureUtc).TotalMilliseconds < WarmupCgIntervalMs)
                    {
                        return Result.Fail<SKBitmap>("ScreenCaptureKit warming up.");
                    }
                }
            }

            SKBitmap next = CaptureMacScreen();

            lock (_frameLock)
            {
                if (_disposed)
                {
                    next.Dispose();

                    return Result.Fail<SKBitmap>(
                        "Screen capturer has been disposed.");
                }

                _previousFrame?.Dispose();
                _previousFrame = _currentFrame;
                _currentFrame = next;

                // Return the capturer-managed instance directly to avoid orphaned copies with ScreenCaster
                return Result.Ok(_currentFrame);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error capturing the next macOS frame.");

            return Result.Fail<SKBitmap>(ex);
        }
    }

    public void Dispose()
    {
        lock (_lifecycleLock)
        {
            if (_disposed)
                return;

            _disposed = true;
            StopNativeCaptureCore();

            lock (_frameLock)
            {
                _currentFrame?.Dispose();
                _currentFrame = null;

                _previousFrame?.Dispose();
                _previousFrame = null;

                _latestScKitFrame?.Dispose();
                _latestScKitFrame = null;
            }

            _frameCallbackDelegate = null;
            _errorCallbackDelegate = null;
        }

        GC.SuppressFinalize(this);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private void RefreshDisplays()
    {
        var found = new List<DisplayInfo>();

        try
        {
            uint count = 0;

            if (CGGetActiveDisplayList(
                    0,
                    Array.Empty<uint>(),
                    out count) == 0
                && count > 0)
            {
                var ids = new uint[count];

                if (CGGetActiveDisplayList(count, ids, out count) == 0)
                {
                    uint mainId = CGMainDisplayID();

                    for (int i = 0; i < count; i++)
                    {
                        uint id = ids[i];
                        CGRect bounds = CGDisplayBounds(id);

                        int x = (int)bounds.Origin.X;
                        int y = (int)bounds.Origin.Y;
                        int width = (int)bounds.Size.Width;
                        int height = (int)bounds.Size.Height;

                        if (width <= 0 || height <= 0)
                            continue;

                        bool isMain = id == mainId;

                        string name = count == 1
                            ? (isMain
                                ? "Built-in Retina Display"
                                : $"Display {i + 1}")
                            : (isMain
                                ? $"Display {i + 1} ({width}x{height}, Main)"
                                : $"Display {i + 1} ({width}x{height})");

                        found.Add(new DisplayInfo(
                            i,
                            id,
                            name,
                            new Rectangle(x, y, width, height),
                            isMain));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to enumerate macOS displays.");
        }

        lock (_displayLock)
        {
            _displays.Clear();
            _displays.AddRange(found);

            var selected = _displays.FirstOrDefault(
                d => d.Id == _selectedDisplayId);

            if (selected is not null)
            {
                _selectedDisplayIndex = selected.Index;
                SelectedScreen = selected.Name;
            }
            else if (_displays.Count > 0)
            {
                var main = _displays.FirstOrDefault(d => d.IsMain)
                           ?? _displays[0];

                _selectedDisplayIndex = main.Index;
                _selectedDisplayId = main.Id;
                SelectedScreen = main.Name;
                CurrentScreenBounds = main.Bounds;
            }
        }
    }

    private void ClearNativeFrame()
    {
        lock (_frameLock)
        {
            _latestScKitFrame?.Dispose();
            _latestScKitFrame = null;
            _lastFrameUtc = DateTime.MinValue;
        }
    }

    private void StartNativeCaptureCore()
    {
        if (_disposed || _captureStarted)
            return;

        int displayIndex;

        lock (_displayLock)
        {
            displayIndex = _selectedDisplayIndex;
        }

        lock (_frameLock)
        {
            ++_generation;
            _acceptNativeFrames = true;
            _lastFrameUtc = DateTime.MinValue;
        }

        _activeNativeCapturer = this;
        _frameCallbackDelegate = SharedFrameCallback;
        _errorCallbackDelegate = SharedErrorCallback;

        try
        {
            StartScreenCapture(
                SharedFrameCallback,
                SharedErrorCallback,
                displayIndex);

            _captureStarted = true;
            _scKitStartedUtc = DateTime.UtcNow;
            _lastErrorMessage = null;
            _useCoreGraphicsFallback = false;

            _logger.LogInformation(
                "ScreenCaptureKit started for display index {Index}.",
                displayIndex);
        }
        catch (Exception ex)
        {
            lock (_frameLock)
            {
                _acceptNativeFrames = false;
                ++_generation;
            }

            _captureStarted = false;
            _useCoreGraphicsFallback = true;
            _lastErrorMessage = ex.Message;

            _logger.LogError(
                ex,
                "Failed to start ScreenCaptureKit.");
        }
    }

    private void StopNativeCaptureCore()
    {
        lock (_frameLock)
        {
            _acceptNativeFrames = false;
            ++_generation;
        }

        if (_captureStarted)
        {
            try
            {
                StopScreenCapture();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Error stopping native screen capture.");
            }
            finally
            {
                _captureStarted = false;
            }
        }
    }

    private void OnFrameCaptured(
        long generation,
        int width,
        int height,
        int bytesPerRow,
        IntPtr data)
    {
        if (data == IntPtr.Zero
            || width <= 0
            || height <= 0
            || width > MaxFrameDimension
            || height > MaxFrameDimension
            || bytesPerRow < (long)width * 4)
        {
            _logger.LogWarning(
                "Rejected invalid native frame {Width}x{Height}, stride {Stride}.",
                width,
                height,
                bytesPerRow);
            return;
        }

        lock (_frameLock)
        {
            if (_disposed
                || !_acceptNativeFrames
                || generation != _generation)
            {
                return;
            }

            SKBitmap? replacement = null;

            try
            {
                var info = new SKImageInfo(
                    width,
                    height,
                    SKColorType.Bgra8888,
                    SKAlphaType.Premul);

                replacement = new SKBitmap(info);

                int destinationStride = replacement.RowBytes;
                int rowBytes = checked(width * 4);

                if (destinationStride < rowBytes)
                    return;

                unsafe
                {
                    byte* src = (byte*)data;
                    byte* dst = (byte*)replacement.GetPixels();

                    for (int y = 0; y < height; y++)
                    {
                        Buffer.MemoryCopy(
                            src,
                            dst,
                            destinationStride,
                            rowBytes);

                        src += bytesPerRow;
                        dst += destinationStride;
                    }
                }

                SKBitmap? old = _latestScKitFrame;
                _latestScKitFrame = replacement;
                replacement = null;

                _scKitFrameSeq++;
                _lastFrameUtc = DateTime.UtcNow;

                old?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to copy a native capture frame.");
            }
            finally
            {
                replacement?.Dispose();
            }
        }
    }

    private void OnNativeCaptureError(
        long generation,
        int code,
        string message)
    {
        lock (_frameLock)
        {
            if (_disposed || generation != _generation)
                return;

            _lastErrorMessage = message;
            _useCoreGraphicsFallback = true;
        }

        _logger.LogWarning(
            "ScreenCaptureKit error {Code}: {Message}.",
            code,
            message);
    }

    private SKBitmap CaptureMacScreen()
    {
        ThrowIfDisposed();

        if (IsLoginWindowOrNoUser())
        {
            var switched = false;
            lock (_lifecycleLock)
            {
                switched = !_useCoreGraphicsFallback;
                StopNativeCaptureCore();
                _useCoreGraphicsFallback = true;
            }
            if (switched)
            {
                _logger.LogWarning("Console is at login window or has no active user; using CoreGraphics.");
            }

            return CaptureViaCoreGraphics();
        }

        if (_preferredEngine != "screencapturekit" && !CheckScreenCapturePermission())
        {
            var switched = false;
            lock (_lifecycleLock)
            {
                switched = !_useCoreGraphicsFallback;
                StopNativeCaptureCore();
                _useCoreGraphicsFallback = true;
            }
            if (switched)
            {
                _logger.LogWarning("CGPreflightScreenCaptureAccess returned false; falling back to CoreGraphics.");
            }

            var attempt = TryCoreGraphicsCapture();

            if (attempt is not null)
                return attempt;

            RequestScreenCapturePermissionIfNeeded();

            return CreateFallbackFrame(
                "Screen Recording Permission Required",
                "Enable Screen Recording for Zepwire Agent.",
                "System Settings → Privacy & Security → Screen Recording");
        }

        if (_useCoreGraphicsFallback)
        {
            if (_preferredEngine != "coregraphics" &&
                (DateTime.UtcNow - _lastRecoveryAttemptUtc).TotalMilliseconds >= RecoveryIntervalMs)
            {
                _lastRecoveryAttemptUtc = DateTime.UtcNow;

                lock (_lifecycleLock)
                {
                    if (!_disposed)
                    {
                        StopNativeCaptureCore();
                        ClearNativeFrame();
                        StartNativeCaptureCore();
                    }
                }
            }

            if (_useCoreGraphicsFallback)
                return CaptureViaCoreGraphics();
        }

        if (!_captureStarted)
        {
            lock (_lifecycleLock)
            {
                ThrowIfDisposed();
                StartNativeCaptureCore();
            }

            if (_useCoreGraphicsFallback)
                return CaptureViaCoreGraphics();
        }

        // Return copy of the latest native frame if available (handles SCFrameStatusIdle gracefully)
        lock (_frameLock)
        {
            if (_latestScKitFrame is not null)
            {
                _lastConsumedFrameSeq = _scKitFrameSeq;
                return _latestScKitFrame.Copy();
            }
        }

        // Watchdog: only fallback if ScreenCaptureKit failed to produce its first frame within StartupTimeoutMs
        bool startupTimedOut =
            (DateTime.UtcNow - _scKitStartedUtc).TotalMilliseconds > StartupTimeoutMs;

        if (_useCoreGraphicsFallback || startupTimedOut)
        {
            if (startupTimedOut && !_useCoreGraphicsFallback)
            {
                _logger.LogWarning(
                    "ScreenCaptureKit produced no frame within {TimeoutMs}ms; falling back to CoreGraphics.",
                    StartupTimeoutMs);
            }

            lock (_lifecycleLock)
            {
                StopNativeCaptureCore();
                _useCoreGraphicsFallback = true;
            }

            _lastRecoveryAttemptUtc = DateTime.UtcNow;
            return CaptureViaCoreGraphics();
        }

        _lastWarmupCgCaptureUtc = DateTime.UtcNow;
        return TryCoreGraphicsCapture()
            ?? CreateFallbackFrame(
                "Screen Capture Initializing",
                "Connecting ScreenCaptureKit stream...",
                _lastErrorMessage ?? "Waiting for display server.");
    }

    private SKBitmap CaptureViaCoreGraphics()
    {
        return TryCoreGraphicsCapture()
            ?? CreateFallbackFrame(
                "Screen Capture Waiting for Display",
                "Waiting for an active display...",
                _lastErrorMessage ?? "Capture will retry automatically.");
    }

    private bool CheckScreenCapturePermission()
    {
        try
        {
            return HasScreenCapturePermission();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(
                ex,
                "Could not check screen capture permission.");

            return false;
        }
    }

    private void RequestScreenCapturePermissionIfNeeded()
    {
        if ((DateTime.UtcNow - _lastPermissionRequestUtc).TotalSeconds
            < PermissionRetrySeconds)
        {
            return;
        }

        _lastPermissionRequestUtc = DateTime.UtcNow;

        try
        {
            CGRequestScreenCaptureAccess();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(
                ex,
                "Failed to request screen capture permission.");
        }
    }

    private SKBitmap? TryCoreGraphicsCapture()
    {
        IntPtr image = IntPtr.Zero;
        IntPtr data = IntPtr.Zero;
        SKBitmap? raw = null;

        try
        {
            uint displayId;

            lock (_displayLock)
            {
                displayId = _selectedDisplayId;
            }

            if (displayId == 0)
                displayId = CGMainDisplayID();

            image = CGDisplayCreateImage(displayId);

            if (image == IntPtr.Zero)
                return null;

            int width = checked((int)CGImageGetWidth(image));
            int height = checked((int)CGImageGetHeight(image));
            int sourceStride = checked((int)CGImageGetBytesPerRow(image));

            if (width <= 0
                || height <= 0
                || width > MaxFrameDimension
                || height > MaxFrameDimension
                || sourceStride < (long)width * 4)
            {
                return null;
            }

            IntPtr provider = CGImageGetDataProvider(image);

            if (provider == IntPtr.Zero)
                return null;

            data = CGDataProviderCopyData(provider);

            if (data == IntPtr.Zero)
                return null;

            long length = (long)CFDataGetLength(data);
            long required = (long)sourceStride * height;

            if (length < required)
                return null;

            IntPtr source = CFDataGetBytePtr(data);

            if (source == IntPtr.Zero)
                return null;

            if (width != _cgRawWidth || height != _cgRawHeight)
            {
                _cgRawInfo = new SKImageInfo(
                    width,
                    height,
                    SKColorType.Bgra8888,
                    SKAlphaType.Premul);
                _cgRawWidth = width;
                _cgRawHeight = height;
            }

            raw = new SKBitmap(_cgRawInfo);

            int destinationStride = raw.RowBytes;
            int rowBytes = checked(width * 4);

            if (destinationStride < rowBytes)
                return null;

            unsafe
            {
                byte* src = (byte*)source;
                byte* dst = (byte*)raw.GetPixels();

                for (int y = 0; y < height; y++)
                {
                    Buffer.MemoryCopy(
                        src,
                        dst,
                        destinationStride,
                        rowBytes);

                    src += sourceStride;
                    dst += destinationStride;
                }
            }

            SKBitmap result = raw;
            raw = null;

            if (width > MaxOutputWidth)
            {
                if (width != _cgLastSrcWidth || height != _cgLastSrcHeight)
                {
                    int outputHeight = Math.Max(
                        1,
                        (int)Math.Round((double)height * MaxOutputWidth / width));

                    _cgScaledInfo = new SKImageInfo(
                        MaxOutputWidth,
                        outputHeight,
                        SKColorType.Bgra8888,
                        SKAlphaType.Premul);
                    _cgLastSrcWidth = width;
                    _cgLastSrcHeight = height;
                }

                var scaled = result.Resize(_cgScaledInfo, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

                if (scaled is not null)
                {
                    result.Dispose();
                    result = scaled;
                }
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(
                ex,
                "CoreGraphics screen capture failed.");

            return null;
        }
        finally
        {
            raw?.Dispose();

            if (data != IntPtr.Zero)
                CFRelease(data);

            if (image != IntPtr.Zero)
                CFRelease(image);
        }
    }

    private bool IsLoginWindowOrNoUser()
    {
        if ((DateTime.UtcNow - _lastLoginWindowCheckUtc).TotalSeconds < 2)
            return _cachedIsLoginWindow;

        _lastLoginWindowCheckUtc = DateTime.UtcNow;

        try
        {
            _cachedIsLoginWindow =
                LibSystem.IsConsoleAtLoginWindow();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(
                ex,
                "Could not determine login-window state.");

            _cachedIsLoginWindow = false;
        }

        return _cachedIsLoginWindow;
    }

    private SKBitmap CreateFallbackFrame(
        string title,
        string line1,
        string line2)
    {
        int width = Math.Clamp(
            CurrentScreenBounds.Width,
            1280,
            MaxFrameDimension);

        int height = Math.Clamp(
            CurrentScreenBounds.Height,
            720,
            MaxFrameDimension);

        var bitmap = new SKBitmap(width, height);

        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(15, 23, 42));

        using var titleFont = new SKFont { Size = 28, Embolden = true };
        using var titlePaint = new SKPaint
        {
            Color = new SKColor(241, 245, 249),
            IsAntialias = true
        };

        using var bodyFont = new SKFont { Size = 20 };
        using var bodyPaint = new SKPaint
        {
            Color = new SKColor(148, 163, 184),
            IsAntialias = true
        };

        using var accentFont = new SKFont { Size = 20 };
        using var accentPaint = new SKPaint
        {
            Color = new SKColor(56, 189, 248),
            IsAntialias = true
        };

        using var hintFont = new SKFont { Size = 16 };
        using var hintPaint = new SKPaint
        {
            Color = new SKColor(100, 116, 139),
            IsAntialias = true
        };

        canvas.DrawText(title, 60, 100, SKTextAlign.Left, titleFont, titlePaint);
        canvas.DrawText(line1, 60, 150, SKTextAlign.Left, bodyFont, bodyPaint);
        canvas.DrawText(line2, 60, 185, SKTextAlign.Left, accentFont, accentPaint);

        canvas.DrawText(
            "Screen streaming will resume when capture is available.",
            60,
            240,
            SKTextAlign.Left,
            hintFont,
            hintPaint);

        return bitmap;
    }
}
#endif
