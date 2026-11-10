using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zepwire.Server.Data;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System;

namespace Zepwire.Server.Services;

public class AlertService : IAlertService
{
    private readonly IAppDbFactory _appDbFactory;
    private readonly IWebhookDispatcherService _webhookDispatcherService;
    private readonly IRemediationDispatcherService _remediationDispatcherService;
    private readonly ILogger<AlertService> _logger;

    public AlertService(
        IAppDbFactory appDbFactory,
        IWebhookDispatcherService webhookDispatcherService,
        IRemediationDispatcherService remediationDispatcherService,
        ILogger<AlertService> logger)
    {
        _appDbFactory = appDbFactory;
        _webhookDispatcherService = webhookDispatcherService;
        _remediationDispatcherService = remediationDispatcherService;
        _logger = logger;
    }

    public async Task AddAlert(string deviceId, string organizationId, string alertMessage, string? details = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var users = dbContext.Users
           .Where(x => x.OrganizationID == organizationId);

        string? validDeviceId = null;
        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            // Filter users by device permission directly via DB
            var device = await dbContext.Devices
                .Include(d => d.DeviceGroup).ThenInclude(g => g!.Users)
                .FirstOrDefaultAsync(d => d.ID == deviceId);

            if (device != null)
            {
                validDeviceId = device.ID;
                if (device.DeviceGroup?.Users is { Count: > 0 } groupUsers)
                {
                    var allowedUserIds = groupUsers.Select(u => u.Id).ToHashSet();
                    // Admins always included; non-admins only if in device group
                    users = users.Where(x => x.IsAdministrator || allowedUserIds.Contains(x.Id));
                }
            }
        }

        var alert = new Alert()
        {
            CreatedOn = DateTimeOffset.Now,
            DeviceID = validDeviceId ?? deviceId ?? string.Empty,
            Message = alertMessage,
            OrganizationID = organizationId,
            Details = details
        };
        dbContext.Alerts.Add(alert);

        await users.ForEachAsync(x =>
        {
            var recipient = new AlertRecipient
            {
                Alert = alert,
                UserID = x.Id,
                IsRead = false
            };
            dbContext.AlertRecipients.Add(recipient);
        });

        await dbContext.SaveChangesAsync();

        _webhookDispatcherService.EnqueueEvent(organizationId, "alert.created", new
        {
            DeviceId = deviceId,
            Message = alertMessage,
            Details = details,
            Timestamp = DateTimeOffset.Now
        });

        string? alertType = null;
        if (alertMessage.StartsWith("CPU")) alertType = "CPU";
        else if (alertMessage.StartsWith("Memory")) alertType = "Memory";
        else if (alertMessage.StartsWith("Storage")) alertType = "Storage";
        else if (alertMessage.StartsWith("Device is offline")) alertType = "Offline";

        if (alertType != null && !string.IsNullOrWhiteSpace(deviceId))
        {
            string? deviceOs = null;
            var device = dbContext.Devices.FirstOrDefault(d => d.ID == deviceId);
            if (device != null)
            {
                var os = (device.Platform ?? "").ToLower();
                if (os.Contains("win")) deviceOs = "Windows";
                else if (os.Contains("mac") || os.Contains("osx")) deviceOs = "macOS";
                else if (os.Contains("linux") || os.Contains("ubuntu")) deviceOs = "Linux";
            }
            _remediationDispatcherService.EnqueueRemediationCheck(deviceId, organizationId, alertType, deviceOs);
        }
    }

    public async Task DeleteAlert(Alert alert)
    {
        using var dbContext = _appDbFactory.GetContext();
        dbContext.Alerts.Remove(alert);
        await dbContext.SaveChangesAsync();
    }

    public async Task DeleteAllAlerts(string orgId, string? userName = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var alerts = dbContext.Alerts.Where(x => x.OrganizationID == orgId);

        if (!string.IsNullOrWhiteSpace(userName))
        {
            var targetUser = dbContext.Users.FirstOrDefault(x => x.UserName == userName);
            if (targetUser != null)
            {
                var userId = targetUser.Id;
                alerts = alerts.Where(x => x.Recipients.Any(r => r.UserID == userId));
            }
        }

        dbContext.Alerts.RemoveRange(alerts);
        await dbContext.SaveChangesAsync();
    }

    public async Task<Result<Alert>> GetAlert(string alertId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var alert = await dbContext.Alerts
            .AsNoTracking()
            .Include(x => x.Device)
            .Include(x => x.Recipients).ThenInclude(r => r.User)
            .FirstOrDefaultAsync(x => x.ID == alertId);

        if (alert is null)
        {
            return Result.Fail<Alert>("Alert not found.");
        }

        return Result.Ok(alert);
    }

    public Alert[] GetAlerts(string userId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.Alerts
            .AsNoTracking()
            .Include(x => x.Device)
            .Include(x => x.Recipients).ThenInclude(r => r.User)
            .Where(x => x.Recipients.Any(r => r.UserID == userId))
            .OrderByDescending(x => x.CreatedOn)
            .ToArray();
    }
}
