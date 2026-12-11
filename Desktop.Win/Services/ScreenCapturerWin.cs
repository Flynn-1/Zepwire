// The DirectX capture code is based off examples from the
// SharpDX Samples at https://github.com/sharpdx/SharpDX.

// Copyright (c) 2010-2013 SharpDX - Alexandre Mutel
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Shared.Models;
using Bitbound.SimpleMessenger;
using Zepwire.Desktop.Win.Helpers;
using Zepwire.Desktop.Win.Models;
using Vortice.Direct3D11;
using Vortice.DXGI;
using SharpGenResult = SharpGen.Runtime.Result;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Result = Zepwire.Shared.Primitives.Result;
using Zepwire.Desktop.Shared.Messages;
using Zepwire.Shared.Primitives;
using Zepwire.Desktop.Native.Windows;

namespace Zepwire.Desktop.Win.Services;

[SupportedOSPlatform("windows")]
public class ScreenCapturerWin : IScreenCapturer
{
    private readonly ConcurrentDictionary<string, DisplayInfo> _displays = new();
    private readonly Dictionary<string, DirectXOutput> _directxScreens = new();
    private readonly IImageHelper _imageHelper;
    private readonly ILogger<ScreenCapturerWin> _logger;
    private readonly object _screenBoundsLock = new();
    private SKBitmap? _currentFrame;
    private bool _needsInit;
    private SKBitmap? _previousFrame;

    public ScreenCapturerWin(
        IImageHelper imageHelper,
        IMessenger messenger,
        ILogger<ScreenCapturerWin> logger)
    {
        _imageHelper = imageHelper;
        _logger = logger;

        Init();

        // Registration is automatically removed when subscriber is disposed.
        _ = messenger.Register<DisplaySettingsChangedMessage>(this, HandleDisplaySettingsChanged);
    }

    public event EventHandler<Rectangle>? ScreenChanged;

    public bool CaptureFullscreen { get; set; } = true;

    public Rectangle CurrentScreenBounds { get; private set; }

    public bool IsGpuAccelerated { get; private set; }

    public string SelectedScreen { get; private set; } = string.Empty;

    private SKBitmap? CurrentFrame
    {
        get => _currentFrame;
        set
        {
            if (_currentFrame != null)
            {
                _previousFrame?.Dispose();
                _previousFrame = _currentFrame;
            }
            _currentFrame = value;
        }
    }

    public void Dispose()
    {
        try
        {
            ClearDirectXOutputs();
            GC.SuppressFinalize(this);
        }
        catch { }
    }

    public IEnumerable<string> GetDisplayNames()
    {
        return DisplaysEnumerationHelper
            .GetDisplays()
            .Select(x => x.DeviceName);
    }

    public SKRect GetFrameDiffArea()
    {
        if (CurrentFrame is null)
        {
            return SKRect.Empty;
        }
        return _imageHelper.GetDiffArea(CurrentFrame, _previousFrame, CaptureFullscreen);
    }

    public Result<SKBitmap> GetImageDiff()
    {

        if (CurrentFrame is null)
        {
            return Result.Fail<SKBitmap>("Current frame cannot be empty.");
        }
        return _imageHelper.GetImageDiff(CurrentFrame, _previousFrame);
    }

    public Result<SKBitmap> GetNextFrame()
    {
        lock (_screenBoundsLock)
        {
            try
            {
                if (!Win32Interop.SwitchToInputDesktop())
                {
                    // Something will occasionally prevent this from succeeding after active
                    // desktop has changed to/from WinLogon (err code 170).  I'm guessing a hook
                    // is getting put in the desktop, which causes SetThreadDesktop to fail.
                    // The caller can start a new thread, which seems to resolve it.
                    var errCode = Marshal.GetLastWin32Error();
                    _logger.LogError("Failed to switch to input desktop. Last Win32 error code: {errCode}", errCode);
                    return Result.Fail<SKBitmap>($"Failed to switch to input desktop. Last Win32 error code: {errCode}");
                }

                if (_needsInit)
                {
                    _logger.LogWarning("Init needed in GetNextFrame.");
                    Init();
                }

                var result = GetDirectXFrame();

                if (result.IsSuccess && !result.HadChanges)
                {
                    return Result.Fail<SKBitmap>("No screen changes occurred.");
                }

                if (result.HadChanges && !IsEmpty(result.Bitmap))
                {
                    CurrentFrame = result.Bitmap;
                }
                else
                {
                    var bitBltResult = GetBitBltFrame();
                    if (!bitBltResult.IsSuccess)
                    {
                        var ex = bitBltResult.Exception ?? new("Unknown error.");
                        _logger.LogError(ex, "Error while getting next frame.");
                        return Result.Fail<SKBitmap>(ex);
                    }
                    CurrentFrame = bitBltResult.Value;
                }

                return Result.Ok(CurrentFrame);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Error while getting next frame.");
                _needsInit = true;
                return Result.Fail<SKBitmap>(e);
            }
        }
    }

    public int GetScreenCount()
    {
        return DisplaysEnumerationHelper.GetDisplays().Count();
    }

    public Rectangle GetVirtualScreenBounds()
    {
        var displays = DisplaysEnumerationHelper.GetDisplays();
        var lowestX = 0;
        var highestX = 0;
        var lowestY = 0;
        var highestY = 0;

        foreach (var display in displays)
        {
            lowestX = Math.Min(display.MonitorArea.Left, lowestX);
            highestX = Math.Max(display.MonitorArea.Right, highestX);
            lowestY = Math.Min(display.MonitorArea.Top, lowestY);
            highestY = Math.Max(display.MonitorArea.Bottom, highestY);
        }

        return new Rectangle(lowestX, lowestY, highestX - lowestX, highestY - lowestY);
    }

    public void Init()
    {
        Win32Interop.SwitchToInputDesktop();

        CaptureFullscreen = true;
        InitDisplays();
        InitDirectX();

        ScreenChanged?.Invoke(this, CurrentScreenBounds);

        _needsInit = false;
    }

    public void SetSelectedScreen(string displayName)
    {
        lock (_screenBoundsLock)
        {
            if (displayName == SelectedScreen)
            {
                return;
            }

            if (!_displays.TryGetValue(displayName, out var display))
            {
                display = _displays.First().Value;
            }

            SelectedScreen = displayName;
            CurrentScreenBounds = display.MonitorArea;
            CaptureFullscreen = true;
            ScreenChanged?.Invoke(this, CurrentScreenBounds);
        }
    }

    internal Result<SKBitmap> GetBitBltFrame()
    {
        try
        {
            using var bitmap = new Bitmap(CurrentScreenBounds.Width, CurrentScreenBounds.Height, PixelFormat.Format32bppArgb);
            using (var graphic = Graphics.FromImage(bitmap))
            {
                graphic.CopyFromScreen(CurrentScreenBounds.Left, CurrentScreenBounds.Top, 0, 0, new Size(CurrentScreenBounds.Width, CurrentScreenBounds.Height));
            }
            return Result.Ok(ToSKBitmap(bitmap));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Capturer error in BitBltCapture.");
            _needsInit = true;
            return Result.Fail<SKBitmap>("Error while capturing BitBlt frame.");
        }
    }

    private void ClearDirectXOutputs()
    {
        foreach (var screen in _directxScreens.Values)
        {
            try
            {
                screen.Dispose();
            }
            catch { }
        }
        _directxScreens.Clear();
    }

    private DxCaptureResult GetDirectXFrame()
    {
        if (!_directxScreens.TryGetValue(SelectedScreen, out var dxOutput))
        {
            return DxCaptureResult.Fail("DirectX output not found.");
        }

        try
        {
            var outputDuplication = dxOutput.OutputDuplication;
            var device = dxOutput.Device;
            var texture2D = dxOutput.Texture2D;
            var bounds = dxOutput.Bounds;

            var result = outputDuplication.AcquireNextFrame(25, out var duplicateFrameInfo, out var screenResource);

            if (result.Failure)
            {
                return DxCaptureResult.TryAcquireFailed(result);
            }

            if (duplicateFrameInfo.AccumulatedFrames == 0)
            {
                try
                {
                    outputDuplication.ReleaseFrame();
                }
                catch { }
                return DxCaptureResult.NoAccumulatedFrames(result);
            }

            using ID3D11Texture2D screenTexture2D = screenResource.QueryInterface<ID3D11Texture2D>();
            device.ImmediateContext.CopyResource(texture2D, screenTexture2D);
            var dataBox = device.ImmediateContext.Map(texture2D, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            var bitmapData = bitmap.LockBits(bounds, ImageLockMode.WriteOnly, bitmap.PixelFormat);
            var dataBoxPointer = dataBox.DataPointer;
            var bitmapDataPointer = bitmapData.Scan0;
            for (var y = 0; y < bounds.Height; y++)
            {
                unsafe
                {
                    Buffer.MemoryCopy(dataBoxPointer.ToPointer(), bitmapDataPointer.ToPointer(), bounds.Width * 4, bounds.Width * 4);
                }
                dataBoxPointer = nint.Add(dataBoxPointer, (int)dataBox.RowPitch);
                bitmapDataPointer = nint.Add(bitmapDataPointer, bitmapData.Stride);
            }
            bitmap.UnlockBits(bitmapData);
            device.ImmediateContext.Unmap(texture2D, 0);
            screenResource?.Dispose();

            switch (dxOutput.Rotation)
            {
                case ModeRotation.Unspecified:
                case ModeRotation.Identity:
                    break;
                case ModeRotation.Rotate90:
                    bitmap.RotateFlip(RotateFlipType.Rotate270FlipNone);
                    break;
                case ModeRotation.Rotate180:
                    bitmap.RotateFlip(RotateFlipType.Rotate180FlipNone);
                    break;
                case ModeRotation.Rotate270:
                    bitmap.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    break;
                default:
                    break;
            }
            IsGpuAccelerated = true;
            return DxCaptureResult.Ok(ToSKBitmap(bitmap), result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while getting DirectX frame.");
            IsGpuAccelerated = false;
        }
        finally
        {
            try
            {
                dxOutput.OutputDuplication.ReleaseFrame();
            }
            catch { }
        }

        return DxCaptureResult.Fail("Failed to get DirectX frame.");
    }

    private Task HandleDisplaySettingsChanged(object subscriber, DisplaySettingsChangedMessage message)
    {
        _needsInit = true;
        return Task.CompletedTask;
    }

    private void InitDisplays()
    {
        _displays.Clear();

        var displays = DisplaysEnumerationHelper.GetDisplays().ToArray();
        foreach (var display in displays)
        {
            _displays.AddOrUpdate(display.DeviceName, display, (k, v) => display);
        }

        var primary = displays.FirstOrDefault(x => x.IsPrimary) ?? displays.First();
        SelectedScreen = primary.DeviceName;
        CurrentScreenBounds = primary.MonitorArea;
    }

    private void InitDirectX()
    {
        try
        {
            ClearDirectXOutputs();

            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            for (uint adapterIndex = 0; factory.EnumAdapters1(adapterIndex, out var adapter).Success; adapterIndex++)
            {
                for (uint outputIndex = 0; adapter.EnumOutputs(outputIndex, out var output).Success; outputIndex++)
                {
                    try
                    {
                        var createResult = D3D11.D3D11CreateDevice(adapter, Vortice.Direct3D.DriverType.Hardware, DeviceCreationFlags.None, Array.Empty<Vortice.Direct3D.FeatureLevel>(), out ID3D11Device? device);
                        createResult.CheckError();
                        if (device is null)
                        {
                            throw new InvalidOperationException("Failed to create D3D11 device.");
                        }
                        var output1 = output.QueryInterface<IDXGIOutput1>();

                        var bounds = output1.Description.DesktopCoordinates;
                        var width = (uint)(bounds.Right - bounds.Left);
                        var height = (uint)(bounds.Bottom - bounds.Top);

                        // Create Staging texture CPU-accessible
                        var textureDesc = new Texture2DDescription
                        {
                            CPUAccessFlags = CpuAccessFlags.Read,
                            BindFlags = BindFlags.None,
                            Format = Format.B8G8R8A8_UNorm,
                            Width = width,
                            Height = height,
                            MiscFlags = ResourceOptionFlags.None,
                            MipLevels = 1,
                            ArraySize = 1,
                            SampleDescription = new SampleDescription { Count = 1, Quality = 0 },
                            Usage = ResourceUsage.Staging
                        };

                        var texture2D = device.CreateTexture2D(textureDesc);

                        _directxScreens.Add(
                            output1.Description.DeviceName,
                            new DirectXOutput(adapter,
                                device,
                                output1.DuplicateOutput(device),
                                texture2D,
                                output1.Description.Rotation));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error while initializing DirectX.");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while initializing DirectX.");
        }
    }

    // SkiaSharp 3.x removed Bitmap.ToSKBitmap() (SkiaSharp.Views.Desktop.Common); copy BGRA pixels.
    private static SKBitmap ToSKBitmap(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var skBitmap = new SKBitmap(info);
            var dest = skBitmap.GetPixels();
            unsafe
            {
                var src = (byte*)data.Scan0;
                var dst = (byte*)dest.ToPointer();
                var rowBytes = bitmap.Width * 4;
                for (var y = 0; y < bitmap.Height; y++)
                {
                    System.Buffer.MemoryCopy(src + y * data.Stride, dst + y * rowBytes, rowBytes, rowBytes);
                }
            }
            return skBitmap;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private bool IsEmpty(SKBitmap bitmap)
    {
        if (bitmap is null)
        {
            return true;
        }

        var height = bitmap.Height;
        var width = bitmap.Width;
        var bytesPerPixel = bitmap.BytesPerPixel;

        try
        {
            unsafe
            {
                byte* scan = (byte*)bitmap.GetPixels();

                for (var row = 0; row < height; row++)
                {
                    for (var column = 0; column < width; column++)
                    {
                        var index = row * width * bytesPerPixel + column * bytesPerPixel;

                        byte* data = scan + index;

                        for (var i = 0; i < bytesPerPixel; i++)
                        {
                            if (data[i] != 0)
                            {
                                return false;
                            }
                        }
                    }
                }

                return true;
            }
        }
        catch
        {
            return true;
        }
    }

    private class DxCaptureResult
    {
        public SKBitmap? Bitmap { get; init; }
        public SharpGenResult? DxResult { get; init; }
        public string FailureReason { get; init; } = string.Empty;

        [MemberNotNull(nameof(Bitmap))]
        public bool HadChanges { get; init; }

        public bool IsSuccess { get; init; }

        internal static DxCaptureResult Fail(string failureReason)
        {
            return new DxCaptureResult()
            {
                FailureReason = failureReason
            };
        }

        internal static DxCaptureResult Fail(string failureReason, SharpGenResult dxResult)
        {
            return new DxCaptureResult()
            {
                FailureReason = failureReason,
                DxResult = dxResult
            };
        }

        internal static DxCaptureResult NoAccumulatedFrames(SharpGenResult dxResult)
        {
            return new DxCaptureResult()
            {
                FailureReason = "No frames were accumulated.",
                DxResult = dxResult,
                IsSuccess = true
            };
        }

        internal static DxCaptureResult Ok(SKBitmap sKBitmap, SharpGenResult result)
        {
            return new DxCaptureResult()
            {
                Bitmap = sKBitmap,
                DxResult = result,
                HadChanges = true,
                IsSuccess = true,
            };
        }

        internal static DxCaptureResult TryAcquireFailed(SharpGenResult dxResult)
        {
            if (dxResult.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code)
            {
                return new DxCaptureResult()
                {
                    FailureReason = "Timed out while waiting for the next frame.",
                    DxResult = dxResult,
                    IsSuccess = true
                };
            }
            return new DxCaptureResult()
            {
                FailureReason = "TryAcquireFrame returned failure.",
                DxResult = dxResult
            };
        }
    }
}
