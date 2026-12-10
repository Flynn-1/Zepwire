#if MACOS
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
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
    private static readonly ConcurrentDictionary<string, PartialTransfer> _partialTransfers = new();
    private static readonly SemaphoreSlim _writeLock = new(1, 1);
    private const long MaxFileTransferBytes = 1L * 1024 * 1024 * 1024;
    private static readonly TimeSpan PartialTransferTimeout = TimeSpan.FromMinutes(15);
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

    [DllImport("libc", SetLastError = true)]
    private static extern uint geteuid();

    public string GetBaseDirectory()
    {
        var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (Directory.Exists(desktopDir))
        {
            return desktopDir;
        }

        string fallbackDir;
        if (geteuid() == 0)
        {
            fallbackDir = "/Library/Application Support/Zepwire/Shared";
        }
        else
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            fallbackDir = Path.Combine(localAppData, "Zepwire", "Shared");
        }

        var dirInfo = !OperatingSystem.IsWindows()
            ? Directory.CreateDirectory(
                fallbackDir,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)
            : Directory.CreateDirectory(fallbackDir);
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(
                    dirInfo.FullName,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not enforce 0700 permissions on {Directory}.", dirInfo.FullName);
            }
        }
        return dirInfo.FullName;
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
        var transferCompleted = false;
        try
        {
            await _writeLock.WaitAsync();
            CleanupStalePartialTransfers();

            var rawBaseDir = Path.GetFullPath(GetBaseDirectory())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var baseDirInfo = new DirectoryInfo(rawBaseDir);
            if (!baseDirInfo.Exists ||
                baseDirInfo.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                baseDirInfo.LinkTarget is not null)
            {
                _logger.LogWarning("Rejected unsafe base directory for file transfer: {BaseDir}", rawBaseDir);
                return;
            }
            var baseDir = rawBaseDir + Path.DirectorySeparatorChar;

            if (startOfFile)
            {
                if (_partialTransfers.TryRemove(messageId, out var existing))
                {
                    await existing.Stream.DisposeAsync();
                }

                var safeFileName = Path.GetFileName(fileName);
                if (string.IsNullOrWhiteSpace(safeFileName) || safeFileName is "." or "..")
                {
                    _logger.LogWarning("Rejected invalid file transfer name: {FileName}", fileName);
                    return;
                }

                var initialPath = Path.GetFullPath(Path.Combine(baseDir, safeFileName));
                if (!initialPath.StartsWith(baseDir, StringComparison.Ordinal))
                {
                    _logger.LogWarning("Rejected file transfer path traversal attempt: {FileName}", fileName);
                    return;
                }

                FileStream? fs = null;
                var ext = Path.GetExtension(safeFileName);
                var fileWithoutExt = Path.GetFileNameWithoutExtension(safeFileName);
                const int maxAttempts = 10000;
                for (var count = 0; count < maxAttempts; count++)
                {
                    var candidateName = count == 0 ? safeFileName : $"{fileWithoutExt}-{count - 1}{ext}";
                    var candidatePath = Path.GetFullPath(Path.Combine(baseDir, candidateName));
                    if (!candidatePath.StartsWith(baseDir, StringComparison.Ordinal))
                    {
                        return;
                    }

                    var candidateInfo = new FileInfo(candidatePath);
                    if (candidateInfo.Attributes != (FileAttributes)(-1) &&
                        (candidateInfo.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                         candidateInfo.LinkTarget is not null))
                    {
                        continue;
                    }

                    try
                    {
                        fs = new FileStream(candidatePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        break;
                    }
                    catch (IOException) when (File.Exists(candidatePath) || Directory.Exists(candidatePath))
                    {
                        // Collision; try next unique suffix.
                    }
                }

                if (fs is null)
                {
                    _logger.LogWarning("Could not allocate unique file name for transfer: {FileName}", safeFileName);
                    return;
                }

                _partialTransfers.AddOrUpdate(messageId, new PartialTransfer(fs), (k, v) => new PartialTransfer(fs));
            }

            if (!_partialTransfers.TryGetValue(messageId, out var transfer))
            {
                _logger.LogWarning("Received file chunk for unknown or expired transfer {MessageId}.", messageId);
                return;
            }

            if (buffer?.Length > 0)
            {
                if (transfer.BytesWritten + buffer.Length > MaxFileTransferBytes)
                {
                    _logger.LogWarning("Rejected file transfer {MessageId}: exceeded max size of {MaxBytes} bytes.", messageId, MaxFileTransferBytes);
                    _partialTransfers.TryRemove(messageId, out _);
                    var partialPath = transfer.Stream.Name;
                    await transfer.Stream.DisposeAsync();
                    try { File.Delete(partialPath); } catch { }
                    return;
                }

                await transfer.Stream.WriteAsync(buffer, 0, buffer.Length);
                transfer.BytesWritten += buffer.Length;
                transfer.LastActivityUtc = DateTimeOffset.UtcNow;
            }

            if (endOfFile)
            {
                await transfer.Stream.DisposeAsync();
                _partialTransfers.TryRemove(messageId, out _);
                transferCompleted = true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while receiving file on macOS.");
        }
        finally
        {
            _writeLock.Release();
            if (transferCompleted)
            {
                // We're currently in the context of an RPC call from the
                // SignalR hub. We must NOT block it, which would prevent
                // subsequent messages (like mouse/keyboard inputs) from being received.
                ShowTransferComplete().Forget();
            }
        }
    }

    private void CleanupStalePartialTransfers()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var kvp in _partialTransfers)
        {
            if (now - kvp.Value.LastActivityUtc > PartialTransferTimeout &&
                _partialTransfers.TryRemove(kvp.Key, out var stale))
            {
                _logger.LogWarning("Cleaning up stale partial transfer {MessageId}.", kvp.Key);
                try { stale.Stream.Dispose(); } catch { }
            }
        }
    }

    private sealed class PartialTransfer(FileStream stream)
    {
        public FileStream Stream { get; } = stream;
        public DateTimeOffset LastActivityUtc { get; set; } = DateTimeOffset.UtcNow;
        public long BytesWritten { get; set; }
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
