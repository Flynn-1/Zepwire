#if MACOS
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Desktop.Shared.ViewModels;
using Zepwire.Desktop.UI.Controls.Dialogs;
using Zepwire.Desktop.UI.Views;
using Zepwire.Desktop.UI.Services;
using Zepwire.Shared.Extensions;

namespace Zepwire.Desktop.Mac.Services;

public class FileTransferServiceMac : IFileTransferService
{
    private static readonly ConcurrentDictionary<string, FileTransferWindow> _fileTransferWindows = new();
    private static readonly ConcurrentDictionary<string, FileStream> _partialTransfers = new();
    private static readonly SemaphoreSlim _writeLock = new(1, 1);
    private static volatile bool _messageBoxPending;
    private readonly IViewModelFactory _viewModelFactory;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDialogProvider _dialogProvider;
    private readonly ILogger<FileTransferServiceMac> _logger;

    public FileTransferServiceMac(
        IViewModelFactory viewModelFactory,
        IUiDispatcher dispatcher,
        IDialogProvider dialogProvider,
        ILogger<FileTransferServiceMac> logger)
    {
        _viewModelFactory = viewModelFactory;
        _dispatcher = dispatcher;
        _dialogProvider = dialogProvider;
        _logger = logger;
    }

    public string GetBaseDirectory()
    {
        var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (Directory.Exists(desktopDir))
        {
            return desktopDir;
        }
        return Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "RemoteControl")).FullName;
    }

    public void OpenFileTransferWindow(IViewer viewer)
    {
        _dispatcher.Post(() =>
        {
            if (_fileTransferWindows.TryGetValue(viewer.ViewerConnectionId, out var window))
            {
                window.Activate();
            }
            else
            {
                window = new FileTransferWindow
                {
                    DataContext = _viewModelFactory.CreateFileTransferWindowViewModel(viewer)
                };
                window.Closed += (sender, arg) =>
                {
                    _fileTransferWindows.TryRemove(viewer.ViewerConnectionId, out _);
                };
                _fileTransferWindows.AddOrUpdate(viewer.ViewerConnectionId, window, (k, v) => window);
                window.Show();
            }
        });
    }

    public async Task ReceiveFile(byte[] buffer, string fileName, string messageId, bool endOfFile, bool startOfFile)
    {
        try
        {
            await _writeLock.WaitAsync();
            var baseDir = Path.GetFullPath(GetBaseDirectory())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

            if (startOfFile)
            {
                var safeFileName = Path.GetFileName(fileName);
                if (string.IsNullOrWhiteSpace(safeFileName) || safeFileName is "." or "..")
                {
                    _logger.LogWarning("Rejected invalid file transfer name: {FileName}", fileName);
                    return;
                }

                var filePath = Path.GetFullPath(Path.Combine(baseDir, safeFileName));
                if (!filePath.StartsWith(baseDir, StringComparison.Ordinal))
                {
                    _logger.LogWarning("Rejected file transfer path traversal attempt: {FileName}", fileName);
                    return;
                }

                if (File.Exists(filePath))
                {
                    var count = 0;
                    var ext = Path.GetExtension(safeFileName);
                    var fileWithoutExt = Path.GetFileNameWithoutExtension(safeFileName);
                    while (File.Exists(filePath))
                    {
                        filePath = Path.GetFullPath(Path.Combine(baseDir, $"{fileWithoutExt}-{count}{ext}"));
                        if (!filePath.StartsWith(baseDir, StringComparison.Ordinal))
                        {
                            return;
                        }
                        count++;
                    }
                }

                using (File.Create(filePath)) { }
                var fs = new FileStream(filePath, FileMode.OpenOrCreate);
                _partialTransfers.AddOrUpdate(messageId, fs, (k, v) => fs);
            }

            if (_partialTransfers.TryGetValue(messageId, out var stream))
            {
                if (buffer?.Length > 0)
                {
                    await stream.WriteAsync(buffer, 0, buffer.Length);
                }
                if (endOfFile)
                {
                    stream.Close();
                    _partialTransfers.TryRemove(messageId, out _);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while receiving file on macOS.");
        }
        finally
        {
            _writeLock.Release();
            if (endOfFile)
            {
                // We're currently in the context of an RPC call from the
                // SignalR hub. We must NOT block it, which would prevent
                // subsequent messages (like mouse/keyboard inputs) from being received.
                ShowTransferComplete().Forget();
            }
        }
    }

    public async Task UploadFile(
        FileUpload fileUpload,
        IViewer viewer,
        Action<double> progressUpdateCallback,
        CancellationToken cancelToken)
    {
        try
        {
            await viewer.SendFile(fileUpload, progressUpdateCallback, cancelToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while uploading file on macOS.");
        }
    }

    private async Task ShowTransferComplete()
    {
        if (!_messageBoxPending)
        {
            _messageBoxPending = true;
            try
            {
                // Non-blocking dialog with 20s auto-dismiss timeout so unattended sessions aren't obstructed
                await _dialogProvider.Show($"File transfer complete. Files saved to directory:\n\n{GetBaseDirectory()}",
                    "Transfer Complete",
                    MessageBoxType.OK,
                    TimeSpan.FromSeconds(20));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error displaying transfer complete dialog.");
            }
            finally
            {
                _messageBoxPending = false;
            }
        }
    }
}
#endif
