using Zepwire.Shared.Services;

namespace Zepwire.Server.Services;

public class DataCleanupService : BackgroundService, IDisposable
{
    private readonly ILogger<DataCleanupService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISystemTime _systemTime;

    public DataCleanupService(
        IServiceScopeFactory scopeFactory,
        ISystemTime systemTime,
        ILogger<DataCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _systemTime = systemTime;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        await PerformCleanup();

        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _ = await timer.WaitForNextTickAsync(stoppingToken);
                await PerformCleanup();
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Application is shutting down.  Stopping data cleanup service.");
            }

        }
    }

    private async Task PerformCleanup()
    {
        try
        {
            await RemoveExpiredDbRecords();
            await RemoveExpiredRecordings();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during data cleanup.");
        }
    }

    private async Task RemoveExpiredDbRecords()
    {
        using var scope = _scopeFactory.CreateScope();
        var dataService = scope.ServiceProvider.GetRequiredService<IDataService>();
        await dataService.CleanupOldRecords();
    }

    private async Task RemoveExpiredRecordings()
    {
        using var scope = _scopeFactory.CreateScope();
        var dataService = scope.ServiceProvider.GetRequiredService<IDataService>();

        if (!Directory.Exists(SessionRecordingSink.RecordingsDirectory))
        {
            return;
        }

        // Each subfolder directly under RecordingsDirectory is an orgId (or "default")
        var orgDirs = Directory.GetDirectories(SessionRecordingSink.RecordingsDirectory);

        foreach (var orgDir in orgDirs)
        {
            try
            {
                var orgId = Path.GetFileName(orgDir);
                var orgConfig = await dataService.GetOrganizationConfig(orgId);
                var retentionDays = orgConfig?.RecordingRetentionDays > 0 ? orgConfig.RecordingRetentionDays : 60;
                var expirationDate = _systemTime.Now.UtcDateTime - TimeSpan.FromDays(retentionDays);

                var files = Directory
                    .GetFiles(orgDir, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".webm.enc", StringComparison.OrdinalIgnoreCase))
                    .Select(x => new FileInfo(x))
                    .Where(x => x.CreationTimeUtc < expirationDate)
                    .ToList();

                foreach (var file in files)
                {
                    try
                    {
                        file.Delete();
                        _logger.LogInformation("Expired recording deleted: {file}", file.FullName);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error while deleting expired recording: {file}", file.FullName);
                    }
                }

                // Clean up empty date directories within this org
                var dateDirs = Directory.GetDirectories(orgDir);
                foreach (var dateDir in dateDirs)
                {
                    if (!Directory.EnumerateFileSystemEntries(dateDir).Any())
                    {
                        try
                        {
                            Directory.Delete(dateDir);
                        }
                        catch
                        {
                            // Ignored if directory cannot be deleted
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cleaning recordings for directory: {dir}", orgDir);
            }
        }

        // Storage Safety Headroom Guard:
        // Ensure disk has at least 10% free space or 5GB.
        // If below threshold, prune oldest recordings FIFO across all orgs until headroom restored.
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(SessionRecordingSink.RecordingsDirectory));
            if (!string.IsNullOrEmpty(root))
            {
                var driveInfo = new DriveInfo(root);
                if (driveInfo.IsReady)
                {
                    var freeBytes = driveInfo.AvailableFreeSpace;
                    var totalBytes = driveInfo.TotalSize;
                    var freePercent = (double)freeBytes / (totalBytes > 0 ? totalBytes : 1);

                    if (freePercent < 0.10 || freeBytes < 5L * 1024 * 1024 * 1024)
                    {
                        _logger.LogWarning("Disk space low ({freePercent:P1} free, {freeBytes} bytes). Initiating FIFO emergency recording prune.", freePercent, freeBytes);

                        var allRecordings = Directory
                            .GetFiles(SessionRecordingSink.RecordingsDirectory, "*.*", SearchOption.AllDirectories)
                            .Where(f => f.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".webm.enc", StringComparison.OrdinalIgnoreCase))
                            .Select(x => new FileInfo(x))
                            .OrderBy(x => x.CreationTimeUtc)
                            .ToList();

                        foreach (var file in allRecordings)
                        {
                            try
                            {
                                file.Delete();
                                _logger.LogWarning("Emergency pruned oldest recording to prevent disk exhaustion: {file}", file.FullName);

                                driveInfo = new DriveInfo(root);
                                if ((double)driveInfo.AvailableFreeSpace / driveInfo.TotalSize >= 0.15 && driveInfo.AvailableFreeSpace >= 6L * 1024 * 1024 * 1024)
                                {
                                    break;
                                }
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error during emergency prune of file: {file}", file.FullName);
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not evaluate drive space for recordings directory.");
        }
    }
}
