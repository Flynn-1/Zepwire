#if MACOS
using System;
using System.Drawing;
using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Shared.Models;

namespace Zepwire.Desktop.Mac.Services;

public class CursorIconWatcherMac : ICursorIconWatcher
{
#pragma warning disable CS0067
    public event EventHandler<CursorInfo>? OnChange;
#pragma warning restore

    public CursorInfo GetCurrentCursor() => new(Array.Empty<byte>(), Point.Empty, "default");
}
#endif
