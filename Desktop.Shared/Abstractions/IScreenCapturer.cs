using Zepwire.Shared.Primitives;
using SkiaSharp;
using System.Drawing;

namespace Zepwire.Desktop.Shared.Abstractions;

public interface IScreenCapturer : IDisposable
{
    event EventHandler<Rectangle> ScreenChanged;

    bool CaptureFullscreen { get; set; }
    Rectangle CurrentScreenBounds { get; }
    bool IsGpuAccelerated { get; }
    bool SupportsHardwareVideo => false;
    string CaptureEngineName => IsGpuAccelerated ? "GPU" : "Software";
    string VideoCodecName => SupportsHardwareVideo ? "H.264" : "JPEG";
    bool SetCaptureEngine(string engine) => false;
    bool SetVideoCodec(string codec) => false;
    bool TryEncodeVideoFrame(SKBitmap frame, long ptsMs, bool forceKeyFrame, out byte[] h264Data, out bool isKeyFrame)
    {
        h264Data = Array.Empty<byte>();
        isKeyFrame = false;
        return false;
    }
    string SelectedScreen { get; }
    IEnumerable<string> GetDisplayNames();
    SKRect GetFrameDiffArea();

    Result<SKBitmap> GetImageDiff();

    Result<SKBitmap> GetNextFrame();

    int GetScreenCount();

    Rectangle GetVirtualScreenBounds();

    void Init();

    void SetSelectedScreen(string displayName);
}
