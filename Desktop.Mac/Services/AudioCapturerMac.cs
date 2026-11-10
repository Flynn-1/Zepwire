#if MACOS
using System;
using Zepwire.Desktop.Shared.Abstractions;

namespace Zepwire.Desktop.Mac.Services;

public class AudioCapturerMac : IAudioCapturer
{
#pragma warning disable CS0067
    public event EventHandler<byte[]>? AudioSampleReady;
#pragma warning restore

    public void ToggleAudio(bool toggleOn)
    {
        // Audio capture not implemented on macOS
    }
}
#endif
