using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Zepwire.Server.Services;

public class AlertMonitoringService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AlertMonitoringService> _logger;

    public AlertMonitoringService(
        IServiceScopeFactory scopeFactory,
        ILogger<AlertMonitoringService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Check every 1 minute
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
                await CheckDevicesOfflineStatus();
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Alert monitoring service stopping.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during alert monitoring check.");
            }
        }
    }

    private async Task CheckDevicesOfflineStatus()
    {
        using var scope = _scopeFactory.CreateScope();
        var appDbFactory = scope.ServiceProvider.GetRequiredService<IAppDbFactory>();
        using var dbContext = appDbFactory.GetContext();
        var dataService = scope.ServiceProvider.GetRequiredService<IDataService>();

        var offlineCutoff = DateTimeOffset.Now.AddMinutes(-10);

        // Fetch devices that are offline and have not checked in for > 10 minutes
        var offlineDevices = await dbContext.Devices
            .Where(d => !d.IsOnline && d.LastOnline < offlineCutoff)
            .ToListAsync();

        if (offlineDevices.Count == 0) return;

        var offlineDeviceIds = offlineDevices.Select(d => d.ID).ToList();

        var existingAlertDeviceIds = await dbContext.Alerts
            .Where(a => offlineDeviceIds.Contains(a.DeviceID) && a.Message != null && a.Message.StartsWith("Device is offline:"))
            .Select(a => a.DeviceID)
            .Distinct()
            .ToListAsync();

        var existingAlertsSet = existingAlertDeviceIds.ToHashSet();

        foreach (var device in offlineDevices)
        {
            if (!existingAlertsSet.Contains(device.ID))
            {
                var deviceName = device.DeviceName ?? "Unknown Device";
                _logger.LogInformation("Device {DeviceName} ({DeviceID}) has been offline for over 10 minutes. Generating alert.", deviceName, device.ID);
                await dataService.AddAlert(
                    device.ID,
                    device.OrganizationID,
                    $"Device is offline: {deviceName} (Last seen: {device.LastOnline})",
                    $"The device {deviceName} did not respond to heartbeats. Last online check-in: {device.LastOnline:yyyy-MM-dd HH:mm:ss zzz}."
                );
            }
        }
    }
}
