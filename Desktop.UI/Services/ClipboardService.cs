using Avalonia.Input.Platform;
using Zepwire.Desktop.Shared.Abstractions;
using Microsoft.Extensions.Logging;

namespace Zepwire.Desktop.UI.Services;

public class ClipboardService : IClipboardService
{
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger<ClipboardService> _logger;
    private Task? _watcherTask;

    public event EventHandler<string>? ClipboardTextChanged;

    public ClipboardService(
        IUiDispatcher dispatcher,
        ILogger<ClipboardService> logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;
    }

    private string ClipboardText { get; set; } = string.Empty;

    public void BeginWatching()
    {
        if (_watcherTask?.Status == TaskStatus.Running)
        {
            return;
        }

        _watcherTask = Task.Run(
            async () => await WatchClipboard(_dispatcher.ApplicationExitingToken),
            _dispatcher.ApplicationExitingToken);
    }

    public async Task SetText(string clipboardText)
    {
        try
        {
            if (_dispatcher?.Clipboard is null)
            {
                _logger.LogWarning("Clipboard is null.");
                return;
            }

            if (string.IsNullOrWhiteSpace(clipboardText))
            {
                await _dispatcher.Clipboard.ClearAsync();
            }
            else
            {
                await _dispatcher.Clipboard.SetTextAsync(clipboardText);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while setting text.");
        }
    }

    private nint _lastMacChangeCount = -1;

    private async Task WatchClipboard(CancellationToken cancelToken)
    {
        while (
            !cancelToken.IsCancellationRequested &&
            !Environment.HasShutdownStarted)
        {
            try
            {
                if (_dispatcher?.Clipboard is not null)
                {
                    // Optimization for macOS: check pasteboard changeCount before requesting full text.
                    // Requesting text every 500ms triggers Mach IPC and floods Console.app with:
                    // "NSPasteboard ... data requested for type public.utf8-plain-text".
                    bool shouldFetchText = true;
                    if (OperatingSystem.IsMacOS())
                    {
                        var changeCount = Zepwire.Desktop.Native.MacOS.AppKit.GetPasteboardChangeCount();
                        if (changeCount != -1)
                        {
                            if (changeCount == _lastMacChangeCount)
                            {
                                shouldFetchText = false;
                            }
                            else
                            {
                                _lastMacChangeCount = changeCount;
                            }
                        }
                    }

                    if (shouldFetchText)
                    {
                        var currentText = await ClipboardExtensions.TryGetTextAsync(_dispatcher.Clipboard);
                        if (!string.IsNullOrEmpty(currentText) && currentText != ClipboardText)
                        {
                            ClipboardText = currentText;
                            ClipboardTextChanged?.Invoke(this, ClipboardText);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error reading clipboard in WatchClipboard.");
            }

            try
            {
                await Task.Delay(500, cancelToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
