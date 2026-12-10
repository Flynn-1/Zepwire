using Zepwire.Desktop.Shared.Abstractions;
using Zepwire.Desktop.Shared.Services;
using Zepwire.Desktop.Shared.ViewModels;
using Zepwire.Desktop.UI.Controls.Dialogs;
using Zepwire.Desktop.UI.Services;
using Zepwire.Desktop.UI.Views;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Zepwire.Shared.Extensions;
using System.IO;

namespace Zepwire.Desktop.Win.Services;

public class FileTransferServiceWin : IFileTransferService
{
    private static readonly ConcurrentDictionary<string, FileTransferWindow> _fileTransferWindows =
        new();

    private static readonly ConcurrentDictionary<string, PartialTransfer> _partialTransfers =
        new();

    private static readonly SemaphoreSlim _writeLock = new(1, 1);
    private const long MaxFileTransferBytes = 1L * 1024 * 1024 * 1024;
    private static readonly TimeSpan PartialTransferTimeout = TimeSpan.FromMinutes(15);
    private static MessageBoxResult? _result;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger<FileTransferServiceWin> _logger;
    private readonly IViewModelFactory _viewModelFactory;
    private readonly IDialogProvider _dialogProvider;

    public FileTransferServiceWin(
        IUiDispatcher dispatcher,
        IViewModelFactory viewModelFactory,
        IDialogProvider dialogProvider,
        ILogger<FileTransferServiceWin> logger)
    {
        _dispatcher = dispatcher;
        _viewModelFactory = viewModelFactory;
        _dialogProvider = dialogProvider;
        _logger = logger;
    }

    public string GetBaseDirectory()
    {
        var programDataPath = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return Directory.CreateDirectory(Path.Combine(programDataPath, "RemoteControl", "Shared")).FullName;
    }

    public void OpenFileTransferWindow(IViewer viewer)
    {
        _dispatcher.Invoke(() =>
        {
            if (_fileTransferWindows.TryGetValue(viewer.ViewerConnectionId, out var window))
            {
                window.Activate();
            }
            else
            {
                var viewModel = _viewModelFactory.CreateFileTransferWindowViewModel(viewer);
                window = new FileTransferWindow()
                {
                    DataContext = viewModel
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

    [SupportedOSPlatform("windows")]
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

            SetFileOrFolderPermissions(rawBaseDir);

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
                if (!initialPath.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Rejected file transfer path traversal attempt: {FileName}", fileName);
                    return;
                }

                FileStream? fs = null;
                string? createdFilePath = null;
                var ext = Path.GetExtension(safeFileName);
                var fileWithoutExt = Path.GetFileNameWithoutExtension(safeFileName);
                const int maxAttempts = 10000;
                for (var count = 0; count < maxAttempts; count++)
                {
                    var candidateName = count == 0 ? safeFileName : $"{fileWithoutExt}-{count - 1}{ext}";
                    var candidatePath = Path.GetFullPath(Path.Combine(baseDir, candidateName));
                    if (!candidatePath.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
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
                        createdFilePath = candidatePath;
                        break;
                    }
                    catch (IOException) when (File.Exists(candidatePath) || Directory.Exists(candidatePath))
                    {
                        // Collision; try next unique suffix.
                    }
                }

                if (fs is null || createdFilePath is null)
                {
                    _logger.LogWarning("Could not allocate unique file name for transfer: {FileName}", safeFileName);
                    return;
                }

                SetFileOrFolderPermissions(createdFilePath);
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
        }

        if (transferCompleted)
        {
            // We're currently in the context of an RPC call from the
            // SignalR hub.  We don't want to block it, which will prevent
            // subsequent messages from being received.
            ShowTransferComplete().Forget();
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

    [SupportedOSPlatform("windows")]
    private static void SetFileOrFolderPermissions(string path)
    {
        var sharedRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "RemoteControl",
            "Shared");
        var normalizedRoot = Path.GetFullPath(sharedRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedTarget = Path.GetFullPath(path)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (!normalizedTarget.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase) &&
            !normalizedTarget.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        bool isFile;
        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null)
            {
                return;
            }
            isFile = true;
        }
        else if (Directory.Exists(path))
        {
            var info = new DirectoryInfo(path);
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null)
            {
                return;
            }
            isFile = false;
        }
        else
        {
            return;
        }

        var aclSections = AccessControlSections.Access | AccessControlSections.Group | AccessControlSections.Owner;
        FileSystemSecurity ds = isFile
            ? new FileSecurity(path, aclSections)
            : new DirectorySecurity(path, aclSections);

        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        var inheritanceFlags = isFile
            ? InheritanceFlags.None
            : InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

        var modified = false;

        foreach (FileSystemAccessRule rule in ds.GetAccessRules(true, false, typeof(SecurityIdentifier)))
        {
            if (rule.IdentityReference == usersSid &&
                rule.AccessControlType == AccessControlType.Allow &&
                (rule.FileSystemRights & (FileSystemRights.Modify | FileSystemRights.Write | FileSystemRights.FullControl)) != 0)
            {
                ds.RemoveAccessRuleSpecific(rule);
                modified = true;
            }
        }

        static bool HasRule(FileSystemSecurity security, SecurityIdentifier sid, FileSystemRights rights)
        {
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.IdentityReference == sid &&
                    rule.AccessControlType == AccessControlType.Allow &&
                    rule.FileSystemRights.HasFlag(rights))
                {
                    return true;
                }
            }
            return false;
        }

        if (!HasRule(ds, systemSid, FileSystemRights.FullControl))
        {
            ds.AddAccessRule(new FileSystemAccessRule(systemSid, FileSystemRights.FullControl, inheritanceFlags, PropagationFlags.None, AccessControlType.Allow));
            modified = true;
        }

        if (!HasRule(ds, adminsSid, FileSystemRights.FullControl))
        {
            ds.AddAccessRule(new FileSystemAccessRule(adminsSid, FileSystemRights.FullControl, inheritanceFlags, PropagationFlags.None, AccessControlType.Allow));
            modified = true;
        }

        if (!HasRule(ds, usersSid, FileSystemRights.ReadAndExecute))
        {
            ds.AddAccessRule(new FileSystemAccessRule(usersSid, FileSystemRights.ReadAndExecute, inheritanceFlags, PropagationFlags.None, AccessControlType.Allow));
            modified = true;
        }

        if (modified)
        {
            if (isFile)
            {
                new FileInfo(path).SetAccessControl((FileSecurity)ds);
            }
            else
            {
                new DirectoryInfo(path).SetAccessControl((DirectorySecurity)ds);
            }
        }
    }

    private async Task ShowTransferComplete()
    {
        // Prevent multiple dialogs from popping up.
        if (_result is null)
        {
            _result = await _dialogProvider.Show("File transfer complete.  Show folder?",
                "Transfer Complete",
                MessageBoxType.YesNo);

            if (_result == MessageBoxResult.Yes)
            {
                if (OperatingSystem.IsWindows() && WindowsIdentity.GetCurrent().IsSystem)
                {
                    _logger.LogInformation("Skipping Explorer launch from SYSTEM context.");
                }
                else
                {
                    Process.Start("explorer.exe", GetBaseDirectory());
                }
            }

            _result = null;
        }
    }
}
