using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zepwire.Server.Data;

namespace Zepwire.Server.Services;

public class PatchCleanupService : BackgroundService
{
    private readonly ILogger<PatchCleanupService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;

    public PatchCleanupService(IServiceScopeFactory scopeFactory, ILogger<PatchCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        await PerformPatchCleanup();

        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
                await PerformPatchCleanup();
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Patch cleanup service is shutting down.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in PatchCleanupService execution loop.");
            }
        }
    }

    public async Task PerformPatchCleanup()
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var cutoffDate = DateTimeOffset.Now.AddDays(-30);

            var expiredPatches = await db.DevicePatches
                .Where(p => (p.IsInstalled || p.Status == "Completed" || p.Status == "Failed") && 
                            (p.UpdatedOn != null ? p.UpdatedOn < cutoffDate : p.CreatedOn < cutoffDate))
                .ToListAsync();

            if (expiredPatches.Count > 0)
            {
                _logger.LogInformation("Purging {Count} patch history records older than 30 days.", expiredPatches.Count);
                db.DevicePatches.RemoveRange(expiredPatches);
                await db.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to perform 30-day patch cleanup.");
        }
    }
}
