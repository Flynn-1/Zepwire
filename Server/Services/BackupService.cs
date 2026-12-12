using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Data;
using Zepwire.Server.Models;
using Zepwire.Server.Services.Storage;
using Zepwire.Shared.Services;
using System.Diagnostics;
using System.IO;

namespace Zepwire.Server.Services;

/// <summary>
/// Scheduled database backup service.
///
/// SQLite:     copies the live .db file to the Backups directory (same
///             mechanism as the pre-migration backup in Program.cs).
/// PostgreSQL: shells out to pg_dump when it is on PATH.
/// SQL Server: logs a warning — use native SQL backup jobs for production.
///
/// Backups are pruned after <see cref="SettingsModel.BackupRetentionDays"/>.
/// </summary>
public class BackupService : BackgroundService
{
    private readonly ILogger<BackupService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ISystemTime _systemTime;
    private readonly IObjectStorage _storage;

    public BackupService(
        ILogger<BackupService> logger,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ISystemTime systemTime,
        IObjectStorage storage)
    {
        _logger = logger;
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _systemTime = systemTime;
        _storage = storage;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        // Run once shortly after startup, then on the configured interval.
        await RunBackupIfEnabledAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var dataService = scope.ServiceProvider.GetRequiredService<IDataService>();
                var settings = await dataService.GetSettings();
                var interval = settings.BackupIntervalHours > 0
                    ? TimeSpan.FromHours(settings.BackupIntervalHours)
                    : TimeSpan.FromHours(24);

                using var timer = new PeriodicTimer(interval);
                _ = await timer.WaitForNextTickAsync(stoppingToken);
                await RunBackupIfEnabledAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Application is shutting down. Stopping backup service.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during scheduled backup cycle.");
            }
        }
    }

    private async Task RunBackupIfEnabledAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var dataService = scope.ServiceProvider.GetRequiredService<IDataService>();
            var settings = await dataService.GetSettings();

            if (!settings.BackupEnabled)
            {
                return;
            }

            var provider = _configuration["ApplicationOptions:DbProvider"]?.ToLower() ?? "sqlite";
            var backupPath = provider switch
            {
                "sqlite" => await BackupSqliteAsync(stoppingToken),
                "postgresql" => await BackupPostgresAsync(stoppingToken),
                _ => BackupUnsupported(provider)
            };

            if (backupPath is not null)
            {
                _logger.LogInformation("Database backup created: {backupPath}", backupPath);

                // When object storage is configured for S3, upload the backup
                // and remove the local copy so backups survive instance loss.
                // Local-disk mode keeps today's behaviour (file stays in place).
                if (string.Equals(settings.StorageProvider, "s3", StringComparison.OrdinalIgnoreCase))
                {
                    await UploadBackupAsync(backupPath, stoppingToken);
                }

                PruneOldBackups(settings.BackupRetentionDays);
                await PruneOldStoredBackupsAsync(settings.BackupRetentionDays, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while creating database backup.");
        }
    }

    private static string? BackupUnsupported(string provider)
    {
        _ = provider;
        return null;
    }

    private async Task<string?> BackupSqliteAsync(CancellationToken stoppingToken)
    {
        var connStr = _configuration.GetConnectionString("SQLite") ?? "DataSource=Zepwire.db";
        var dbPath = connStr
            .Split(';')
            .Select(p => p.Trim())
            .FirstOrDefault(p => p.StartsWith("DataSource=", StringComparison.OrdinalIgnoreCase))
            ?.Substring("DataSource=".Length)
            ?? "Zepwire.db";

        if (!Path.IsPathRooted(dbPath))
        {
            var serverDb = Path.Combine(Directory.GetCurrentDirectory(), "Server", dbPath);
            var rootDb = Path.Combine(Directory.GetCurrentDirectory(), dbPath);
            var baseDirDb = Path.Combine(AppContext.BaseDirectory, dbPath);
            long serverLen = File.Exists(serverDb) ? new FileInfo(serverDb).Length : -1;
            long rootLen = File.Exists(rootDb) ? new FileInfo(rootDb).Length : -1;
            long baseLen = File.Exists(baseDirDb) ? new FileInfo(baseDirDb).Length : -1;

            if (serverLen > 0 && serverLen >= rootLen && serverLen >= baseLen) dbPath = serverDb;
            else if (baseLen > 0 && baseLen >= rootLen) dbPath = baseDirDb;
            else if (rootLen > 0) dbPath = rootDb;
            else dbPath = serverDb;
        }

        if (!File.Exists(dbPath))
        {
            _logger.LogWarning("SQLite database file not found at {dbPath}; skipping backup.", dbPath);
            return null;
        }

        var backupDir = Path.Combine(Path.GetDirectoryName(dbPath)!, "Backups");
        Directory.CreateDirectory(backupDir);

        var timestamp = _systemTime.Now.UtcDateTime.ToString("yyyy-MM-dd_HH-mm-ss");
        var backupPath = Path.Combine(backupDir, $"Zepwire_{timestamp}.db");

        await using (var source = new FileStream(dbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        await using (var dest = new FileStream(backupPath, FileMode.CreateNew, FileAccess.Write))
        {
            await source.CopyToAsync(dest, stoppingToken);
        }

        return backupPath;
    }

    private async Task<string?> BackupPostgresAsync(CancellationToken stoppingToken)
    {
        var connStr = _configuration.GetConnectionString("PostgreSQL");
        if (string.IsNullOrWhiteSpace(connStr))
        {
            _logger.LogWarning("PostgreSQL connection string not configured; skipping backup.");
            return null;
        }

        // Extract host/db/user for pg_dump.  Never pass the password on the
        // command line (process listing leak) — rely on PGPASSWORD env var.
        var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in connStr.Split(';'))
        {
            var idx = kvp.IndexOf('=');
            if (idx > 0)
            {
                parts[kvp[..idx].Trim()] = kvp[(idx + 1)..].Trim();
            }
        }

        var host = parts.GetValueOrDefault("Host") ?? parts.GetValueOrDefault("Server") ?? "localhost";
        var database = parts.GetValueOrDefault("Database") ?? "Zepwire";
        var user = parts.GetValueOrDefault("Username") ?? parts.GetValueOrDefault("User ID") ?? "postgres";
        var password = parts.GetValueOrDefault("Password") ?? string.Empty;
        var port = parts.GetValueOrDefault("Port") ?? "5432";

        var backupDir = Path.Combine(AppContext.BaseDirectory, "Backups");
        Directory.CreateDirectory(backupDir);
        var backupPath = Path.Combine(backupDir, $"Zepwire_{_systemTime.Now.UtcDateTime:yyyy-MM-dd_HH-mm-ss}.sql");

        try
        {
            var psi = new ProcessStartInfo("pg_dump")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { "-h", host, "-p", port, "-U", user, "-d", database, "-F", "c", "-f", backupPath }
            };
            if (!string.IsNullOrEmpty(password))
            {
                psi.Environment["PGPASSWORD"] = password;
            }

            using var process = Process.Start(psi);
            if (process is null)
            {
                _logger.LogWarning("pg_dump could not be started; PostgreSQL client tools not found.");
                return null;
            }

            var stderr = await process.StandardError.ReadToEndAsync(stoppingToken);
            await process.WaitForExitAsync(stoppingToken);

            if (process.ExitCode != 0)
            {
                _logger.LogWarning("pg_dump exited with code {exitCode}: {stderr}", process.ExitCode, stderr);
                try { File.Delete(backupPath); } catch { }
                return null;
            }

            return backupPath;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            _logger.LogWarning("pg_dump binary not found on PATH. Install postgresql-client or configure external database backup jobs.");
            try { File.Delete(backupPath); } catch { }
            return null;
        }
        catch (FileNotFoundException)
        {
            _logger.LogWarning("pg_dump binary not found. Install postgresql-client or configure external database backup jobs.");
            try { File.Delete(backupPath); } catch { }
            return null;
        }
    }

    private async Task UploadBackupAsync(string backupPath, CancellationToken stoppingToken)
    {
        try
        {
            var key = $"backups/{Path.GetFileName(backupPath)}";
            await using var stream = new FileStream(backupPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
            await _storage.PutAsync(key, stream, "application/octet-stream", stoppingToken);
            _logger.LogInformation("Database backup uploaded to object storage: {key}", key);

            try { File.Delete(backupPath); } catch { /* local copy cleanup is best effort */ }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload database backup {backupPath} to object storage; local copy retained.", backupPath);
        }
    }

    private async Task PruneOldStoredBackupsAsync(int retentionDays, CancellationToken stoppingToken)
    {
        if (retentionDays <= 0)
        {
            return;
        }

        try
        {
            var cutoff = _systemTime.Now.UtcDateTime - TimeSpan.FromDays(retentionDays);
            var objects = await _storage.ListAsync("backups/", stoppingToken);
            foreach (var obj in objects)
            {
                if (obj.LastModified.UtcDateTime < cutoff)
                {
                    await _storage.DeleteAsync(obj.Key, stoppingToken);
                    _logger.LogInformation("Pruned expired stored backup: {key}", obj.Key);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error pruning stored backups.");
        }
    }

    private void PruneOldBackups(int retentionDays)
    {
        if (retentionDays <= 0)
        {
            return;
        }

        var backupDirs = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Backups"),
            Path.Combine(Directory.GetCurrentDirectory(), "Server", "Backups"),
            Path.Combine(Directory.GetCurrentDirectory(), "Backups")
        }.Where(Directory.Exists).Distinct();

        var cutoff = _systemTime.Now.UtcDateTime - TimeSpan.FromDays(retentionDays);

        foreach (var dir in backupDirs)
        {
            foreach (var file in Directory.GetFiles(dir, "Zepwire_*"))
            {
                try
                {
                    var info = new FileInfo(file);
                    if (info.CreationTimeUtc < cutoff)
                    {
                        info.Delete();
                        _logger.LogInformation("Pruned expired backup: {file}", file);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error pruning backup {file}", file);
                }
            }
        }
    }
}
