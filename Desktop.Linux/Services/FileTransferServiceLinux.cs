using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Desktop.Shared.ViewModels;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using Zepwire.Desktop.UI.Controls.Dialogs;
using Zepwire.Desktop.UI.Views;
using Zepwire.Desktop.UI.Services;
using System.Threading;
using System.IO;
using System.Runtime.InteropServices;

namespace Zepwire.Desktop.Linux.Services;

public class FileTransferServiceLinux : IFileTransferService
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
    private readonly ILogger<FileTransferServiceLinux> _logger;

    public FileTransferServiceLinux(
        IViewModelFactory viewModelFactory,
        IUiDispatcher dispatcher,
        IDialogProvider dialogProvider,
        ILogger<FileTransferServiceLinux> logger)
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
            fallbackDir = "/var/lib/zepwire/Shared";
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

        if (OperatingSystem.IsLinux())
        {
            var dirInfo = Directory.CreateDirectory(
                fallbackDir,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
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
            return dirInfo.FullName;
        }

        return Directory.CreateDirectory(fallbackDir).FullName;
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
                    _fileTransferWindows.Remove(viewer.ViewerConnectionId, out _);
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

                await transfer.Stream.WriteAsync(buffer);
                transfer.BytesWritten += buffer.Length;
                transfer.LastActivityUtc = DateTimeOffset.UtcNow;
            }

            if (endOfFile)
            {
                await transfer.Stream.DisposeAsync();
                _partialTransfers.Remove(messageId, out _);
                transferCompleted = true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while receiving file.");
        }
        finally
        {
            _writeLock.Release();
            if (transferCompleted)
            {
                await Task.Run(ShowTransferComplete);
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
            _logger.LogError(ex, "Error while uploading file.");
        }
    }

    private async Task ShowTransferComplete()
    {
        // Prevent multiple dialogs from popping up.
        if (!_messageBoxPending)
        {
            _messageBoxPending = true;

            await _dialogProvider.Show($"File tranfer complete.  Files saved to directory:\n\n{GetBaseDirectory()}",
                "Tranfer Complete",
                MessageBoxType.OK);

            _messageBoxPending = false;
        }
    }
}
