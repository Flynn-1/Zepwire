using Zepwire.Shared.Models;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Data;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Models;
using Zepwire.Shared;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Utilities;
using Zepwire.Shared.ViewModels;
using Zepwire.Shared.Services;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Zepwire.Shared.Enums;
using Zepwire.Server.Services.Domain;

namespace Zepwire.Server.Services;

// Phase 1 domain extraction (ME-1): domain interfaces extracted into Server/Services/Domain/
// (IDeviceDataService, IUserDataService, IAlertDataService, IScriptDataService, IOrganizationDataService)
// IDataService inherits all 5 domain interfaces to ensure 100% backward compatibility for existing consumers.
public interface IDataService :
    IDeviceDataService,
    IUserDataService,
    IAlertDataService,
    IScriptDataService,
    IOrganizationDataService
{
    Task<string> AddSharedFile(IBrowserFile file, string organizationId, Action<double, string> progressCallback);
    Task<string> AddSharedFile(IFormFile file, string organizationId);
    Task<byte[]?> GetSharedFileContents(string fileId);
    Task<Result<SharedFile>> GetSharedFiled(string fileId);
    Task CleanupOldRecords();
    Task<SettingsModel> GetSettings();
    Task SaveSettings(SettingsModel settings);
    Task<List<AuthenticationPolicy>> GetOrgAuthPolicies(string orgId);
    Task SaveOrgAuthPolicies(string orgId, List<AuthenticationPolicy> policies);
    Task<UserAuthPreferences> GetUserAuthPreferences(string userId);
    Task SaveUserAuthPreferences(string userId, UserAuthPreferences prefs);
    Task<AuthenticationPolicy> GetEffectiveAuthPolicy(string orgId, string? userId);
    Task<List<EnrollmentTokenSummaryDto>> GetEnrollmentTokens(string orgId);
    Task<(EnrollmentTokenSummaryDto Summary, string PlaintextToken)> CreateEnrollmentToken(string orgId, string label, string? defaultDeviceGroupId, DateTimeOffset? expiresAt, int? maxUses, string createdBy);
    Task<bool> RevokeEnrollmentToken(string orgId, string tokenId);
    Task<bool> DeleteEnrollmentToken(string orgId, string tokenId);
    Task<EnrollmentToken?> GetEnrollmentTokenById(string orgId, string tokenId);
    Task SetEnrollmentTokenEncrypted(string orgId, string tokenId, string encryptedToken);
    Task<Result<EnrollmentToken>> ValidateEnrollmentTokenAsync(string plaintextToken);
    Task IncrementEnrollmentTokenUsageAsync(string tokenId);
    Task<string> GetOrgAssetMetadataJson(string orgId);
    Task SaveOrgAssetMetadataJson(string orgId, string json);
}

public class DataService : IDataService
{
    private readonly IAppDbFactory _appDbFactory;
    private readonly IHostEnvironment _hostEnvironment;
    private readonly ILogger<DataService> _logger;
    private static readonly SemaphoreSlim _settingsLock = new(1, 1);
    private static readonly IMemoryCache _settingsCache = new MemoryCache(new MemoryCacheOptions());
    private readonly IAlertService _alertService;

    private readonly IWebhookDispatcherService _webhookDispatcherService;
    private readonly IRemediationDispatcherService _remediationDispatcherService;
    private readonly IObjectStorageService _objectStorageService;
    private readonly IServiceProvider _serviceProvider;

    public DataService(
        IHostEnvironment hostEnvironment,
        IAppDbFactory appDbFactory,
        IWebhookDispatcherService webhookDispatcherService,
        IRemediationDispatcherService remediationDispatcherService,
        ILogger<DataService> logger,
        IServiceProvider serviceProvider,
        IAlertService alertService,
        IObjectStorageService objectStorageService)
    {
        _hostEnvironment = hostEnvironment;
        _appDbFactory = appDbFactory;
        _webhookDispatcherService = webhookDispatcherService;
        _remediationDispatcherService = remediationDispatcherService;
        _logger = logger;
        _serviceProvider = serviceProvider;
        _alertService = alertService;
        _objectStorageService = objectStorageService;
    }

    public Task AddAlert(string deviceId, string organizationId, string alertMessage, string? details = null)
    {
        return _alertService.AddAlert(deviceId, organizationId, alertMessage, details);
    }

    public async Task<Result<DeviceGroup>> AddDeviceGroup(string orgId, DeviceGroup deviceGroup)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = dbContext.Organizations
            .Include(x => x.DeviceGroups)
            .FirstOrDefault(x => x.ID == orgId);

        if (organization is null)
        {
            return Result.Fail<DeviceGroup>("Organization not found.");
        }

        if (dbContext.DeviceGroups.Any(x =>
            x.OrganizationID == orgId &&
            x.Name.ToLower() == deviceGroup.Name.ToLower()))
        {
            return Result.Fail<DeviceGroup>("Device group already exists.");
        }

        dbContext.DeviceGroups.Add(deviceGroup);
        deviceGroup.Organization = organization;
        deviceGroup.OrganizationID = orgId;

        organization.DeviceGroups ??= new List<DeviceGroup>();
        organization.DeviceGroups.Add(deviceGroup);
        await dbContext.SaveChangesAsync();
        return Result.Ok(deviceGroup);
    }

    public async Task<Result> AddDeviceToGroup(string deviceId, string groupId)
    {
        using var context = _appDbFactory.GetContext();
        var device = await context.Devices.FirstOrDefaultAsync(x => x.ID == deviceId);

        if (device is null)
        {
            return Result.Fail("Device not found.");
        }

        var group = await context.DeviceGroups.FirstOrDefaultAsync(x => 
            x.OrganizationID == device.OrganizationID &&
            x.ID == groupId);

        if (group is null)
        {
            return Result.Fail("Group not found.");
        }

        group.Devices ??= new();
        group.Devices.Add(device);
        device.DeviceGroup = group;
        device.DeviceGroupID = group.ID;
        await context.SaveChangesAsync();

        return Result.Ok();
    }

    public async Task<Result<InviteLink>> AddInvite(string orgId, InviteViewModel invite)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = dbContext.Organizations
            .Include(x => x.InviteLinks)
            .FirstOrDefault(x => x.ID == orgId);

        if (organization is null)
        {
            return Result.Fail<InviteLink>("Organization not found.");
        }

        var inviteLink = new InviteLink()
        {
            InvitedUser = invite.InvitedUser?.ToLower(),
            DateSent = DateTimeOffset.Now,
            IsAdmin = invite.IsAdmin,
            Organization = organization,
            OrganizationID = organization.ID,
        };

        organization.InviteLinks ??= new List<InviteLink>();
        organization.InviteLinks.Add(inviteLink);
        await dbContext.SaveChangesAsync();
        return Result.Ok(inviteLink);
    }

    // Applies a heartbeat DTO onto a tracked Device entity: spec-change
    // detection (for activity feed entries), field copy, and platform
    // normalization. Shared by the single-device and batched update paths,
    // and by AgentHub to build the local session-cache copy of a heartbeat.
    internal static (bool IsNewDevice, List<(string Type, string Text, string Status)> PendingChanges, string DeviceLabel)
        ApplyDeviceDto(Device device, DeviceClientDto deviceDto)
    {
        var isNewDevice = string.IsNullOrWhiteSpace(device.DeviceName) &&
                          string.IsNullOrWhiteSpace(device.OSDescription);

        var pendingSpecChanges = new List<(string Type, string Text, string Status)>();
        var deviceLabel = !string.IsNullOrWhiteSpace(deviceDto.DeviceName)
            ? deviceDto.DeviceName
            : (!string.IsNullOrWhiteSpace(device.DeviceName) ? device.DeviceName : device.ID);

        if (!isNewDevice)
        {
            if (!string.IsNullOrWhiteSpace(device.OSDescription) &&
                !string.IsNullOrWhiteSpace(deviceDto.OSDescription) &&
                !string.Equals(device.OSDescription.Trim(), deviceDto.OSDescription.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                pendingSpecChanges.Add((Zepwire.Shared.ActivityTypes.OsUpdate, $"OS version changed from '{device.OSDescription}' to '{deviceDto.OSDescription}' on {deviceLabel}", "Upgraded"));
            }
            if (!string.IsNullOrWhiteSpace(device.ProcessorName) &&
                !string.IsNullOrWhiteSpace(deviceDto.ProcessorName) &&
                !string.Equals(device.ProcessorName.Trim(), deviceDto.ProcessorName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                pendingSpecChanges.Add(("hardware", $"Processor updated from '{device.ProcessorName}' to '{deviceDto.ProcessorName}' on {deviceLabel}", "Changed"));
            }
            if (device.TotalMemory > 0 && deviceDto.TotalMemory > 0 &&
                Math.Abs(device.TotalMemory - deviceDto.TotalMemory) >= 0.5)
            {
                pendingSpecChanges.Add(("hardware", $"System memory changed from {device.TotalMemory:0.#} GB to {deviceDto.TotalMemory:0.#} GB on {deviceLabel}", "Changed"));
            }
            if (!string.IsNullOrWhiteSpace(device.BiosVersion) &&
                !string.IsNullOrWhiteSpace(deviceDto.BiosVersion) &&
                !string.Equals(device.BiosVersion.Trim(), deviceDto.BiosVersion.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                pendingSpecChanges.Add(("hardware", $"BIOS firmware updated from '{device.BiosVersion}' to '{deviceDto.BiosVersion}' on {deviceLabel}", "Upgraded"));
            }
            if (!string.IsNullOrWhiteSpace(device.FirewallStatus) &&
                !string.IsNullOrWhiteSpace(deviceDto.FirewallStatus) &&
                !string.Equals(device.FirewallStatus.Trim(), deviceDto.FirewallStatus.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                pendingSpecChanges.Add(("maintenance", $"Firewall status changed from '{device.FirewallStatus}' to '{deviceDto.FirewallStatus}' on {deviceLabel}", "Changed"));
            }
            if (!string.IsNullOrWhiteSpace(device.AntivirusProduct) &&
                !string.IsNullOrWhiteSpace(deviceDto.AntivirusProduct) &&
                !string.Equals(device.AntivirusProduct.Trim(), deviceDto.AntivirusProduct.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                pendingSpecChanges.Add(("maintenance", $"Endpoint protection changed from '{device.AntivirusProduct}' to '{deviceDto.AntivirusProduct}' on {deviceLabel}", "Changed"));
            }
            if (!string.IsNullOrWhiteSpace(device.AgentVersion) &&
                !string.IsNullOrWhiteSpace(deviceDto.AgentVersion) &&
                !string.Equals(device.AgentVersion.Trim(), deviceDto.AgentVersion.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                pendingSpecChanges.Add((Zepwire.Shared.ActivityTypes.AppUpdate, $"Zepwire Agent upgraded from v{device.AgentVersion} to v{deviceDto.AgentVersion} on {deviceLabel}", "Upgraded"));
            }
        }

        device.CurrentUser = deviceDto.CurrentUser;
        device.DeviceName = deviceDto.DeviceName;
        device.Drives = deviceDto.Drives;
        device.CpuUtilization = deviceDto.CpuUtilization;
        device.UsedMemory = deviceDto.UsedMemory;
        device.UsedStorage = deviceDto.UsedStorage;
        device.Is64Bit = deviceDto.Is64Bit;
        device.IsOnline = true;
        device.OSArchitecture = deviceDto.OSArchitecture;
        device.OSDescription = deviceDto.OSDescription;
        device.Manufacturer = deviceDto.Manufacturer;
        device.DeviceModel = deviceDto.DeviceModel;
        device.SerialNumber = deviceDto.SerialNumber;
        device.Platform = deviceDto.Platform;
        device.ProcessorCount = deviceDto.ProcessorCount;
        device.PublicIP = deviceDto.PublicIP;
        device.TotalMemory = deviceDto.TotalMemory;
        device.TotalStorage = deviceDto.TotalStorage;
        device.AgentVersion = deviceDto.AgentVersion;
        device.MacAddresses = deviceDto.MacAddresses ?? Array.Empty<string>();
        device.LastOnline = DateTimeOffset.Now;

        // Copy new system specs properties
        device.Motherboard = deviceDto.Motherboard;
        device.ProcessorName = deviceDto.ProcessorName;
        device.BiosVersion = deviceDto.BiosVersion;
        device.BiosReleaseDate = deviceDto.BiosReleaseDate;
        device.DisplayAdapters = deviceDto.DisplayAdapters;
        device.FirewallStatus = deviceDto.FirewallStatus;
        device.NetVersion = deviceDto.NetVersion;
        device.ActiveServices = deviceDto.ActiveServices;
        device.AntivirusProduct = deviceDto.AntivirusProduct;
        device.WindowsDisplayVersion = deviceDto.WindowsDisplayVersion;
        device.WindowsInstallationType = deviceDto.WindowsInstallationType;
        device.DomainName = deviceDto.DomainName;
        device.WindowsVersion = deviceDto.WindowsVersion;

        // Normalize OS-specific telemetry specs
        var isMacEndpoint = (device.Platform?.Equals("MacOS", StringComparison.OrdinalIgnoreCase) == true) ||
                            (device.OSDescription?.Contains("Mac", StringComparison.OrdinalIgnoreCase) == true) ||
                            (device.OSDescription?.Contains("Darwin", StringComparison.OrdinalIgnoreCase) == true) ||
                            (device.OSDescription?.Contains("OSX", StringComparison.OrdinalIgnoreCase) == true);
        var isLinuxEndpoint = (device.Platform?.Equals("Linux", StringComparison.OrdinalIgnoreCase) == true) ||
                              (device.OSDescription?.Contains("Linux", StringComparison.OrdinalIgnoreCase) == true) ||
                              (device.OSDescription?.Contains("Ubuntu", StringComparison.OrdinalIgnoreCase) == true) ||
                              (device.OSDescription?.Contains("Debian", StringComparison.OrdinalIgnoreCase) == true);

        if (isMacEndpoint)
        {
            device.Platform = "macOS";
            device.NetVersion = null;
            device.ActiveServices = 0;
        }
        else if (isLinuxEndpoint)
        {
            device.Platform = "Linux";
            device.NetVersion = null;
        }
        else if (string.IsNullOrWhiteSpace(device.Platform))
        {
            device.Platform = "Windows";
        }

        return (isNewDevice, pendingSpecChanges, deviceLabel);
    }

    public async Task<Result<Device>> AddOrUpdateDevice(DeviceClientDto deviceDto)
    {
        using var dbContext = _appDbFactory.GetContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var device = await dbContext.Devices.FindAsync(deviceDto.ID);

        // F-01: device creation is severed from the update path. Unknown device
        // IDs are refused here; a record may only come into existence through
        // IssueDeviceEnrollmentSecret (admin-issued one-time secret) or the
        // legacy-token migration in AgentHub.DeviceCameOnline. Hardware
        // descriptors (serial/name) are attacker-suppliable and are never used
        // to adopt or create device records.
        if (device is null)
        {
            _logger.LogWarning(
                "Refusing AddOrUpdateDevice for unknown device ID {DeviceId} ({DeviceName}); no pre-provisioned record exists.",
                deviceDto.ID, deviceDto.DeviceName);
            await transaction.RollbackAsync();
            return Result.Fail<Device>("Unknown device. Enrolment secret required.");
        }

        var (isNewDevice, pendingSpecChanges, deviceLabel) = ApplyDeviceDto(device, deviceDto);

        // F-01: the stored organization is authoritative. It is never derived
        // from the request DTO, and no organization is auto-created here.
        // Callers (AgentHub) validate the presented org against the stored one
        // before reaching this update path.
        if (string.IsNullOrEmpty(device.OrganizationID) ||
            !await dbContext.Organizations.AnyAsync(x => x.ID == device.OrganizationID))
        {
            _logger.LogWarning(
                "Refusing device update for device {DeviceId}: stored OrganizationID '{OrgId}' does not exist.",
                device.ID, device.OrganizationID);
            await transaction.RollbackAsync();
            return Result.Fail<Device>("Device organization does not exist.");
        }

        if (!string.IsNullOrWhiteSpace(device.OrganizationID))
        {
            if (isNewDevice)
            {
                dbContext.Activities.Add(new Activity
                {
                    OrganizationID = device.OrganizationID,
                    EntityName = deviceLabel,
                    Type = Zepwire.Shared.ActivityTypes.Provisioned,
                    Text = $"Device enrolled in inventory: {deviceLabel} ({device.OSDescription ?? device.Platform ?? "Workstation"})",
                    StatusLabel = "Provisioned",
                    ActorName = "Zepwire Agent",
                    CreatedAt = DateTime.UtcNow
                });
            }
            else
            {
                foreach (var change in pendingSpecChanges)
                {
                    dbContext.Activities.Add(new Activity
                    {
                        OrganizationID = device.OrganizationID,
                        EntityName = deviceLabel,
                        Type = change.Type,
                        Text = change.Text,
                        StatusLabel = change.Status,
                        ActorName = "Zepwire Agent",
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }
        }

        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        var offlineAlerts = dbContext.Alerts
            .Where(a => a.DeviceID == device.ID && a.Message != null && a.Message.StartsWith("Device is offline:"));
        dbContext.Alerts.RemoveRange(offlineAlerts);

        var settings = await GetSettings();

        // 1. CPU Threshold Check
        var cpuAlertMsg = $"CPU utilization exceeded threshold on {device.DeviceName}";
        if (deviceDto.CpuUtilization > settings.CpuThreshold)
        {
            if (!await dbContext.Alerts.AnyAsync(a => a.DeviceID == device.ID && a.Message == cpuAlertMsg))
            {
                await AddAlert(device.ID, device.OrganizationID, cpuAlertMsg, $"CPU usage is at {deviceDto.CpuUtilization}%, exceeding the configured threshold of {settings.CpuThreshold}%.");
            }
        }
        else
        {
            var existingCpuAlerts = dbContext.Alerts.Where(a => a.DeviceID == device.ID && a.Message == cpuAlertMsg);
            dbContext.Alerts.RemoveRange(existingCpuAlerts);
        }

        // 2. Memory Threshold Check
        var memoryAlertMsg = $"Memory usage exceeded threshold on {device.DeviceName}";
        if (deviceDto.TotalMemory > 0)
        {
            var memPercent = (deviceDto.UsedMemory / deviceDto.TotalMemory) * 100;
            if (memPercent > settings.MemoryThreshold)
            {
                if (!await dbContext.Alerts.AnyAsync(a => a.DeviceID == device.ID && a.Message == memoryAlertMsg))
                {
                    await AddAlert(device.ID, device.OrganizationID, memoryAlertMsg, $"Memory usage is at {memPercent:F1}% ({deviceDto.UsedMemory:F1} GB / {deviceDto.TotalMemory:F1} GB used), exceeding the configured threshold of {settings.MemoryThreshold}%.");
                }
            }
            else
            {
                var existingMemAlerts = dbContext.Alerts.Where(a => a.DeviceID == device.ID && a.Message == memoryAlertMsg);
                dbContext.Alerts.RemoveRange(existingMemAlerts);
            }
        }

        // 3. Disk Storage Threshold Check
        var diskAlertMsg = $"Storage space low on {device.DeviceName}";
        if (deviceDto.TotalStorage > 0)
        {
            var diskPercent = (deviceDto.UsedStorage / deviceDto.TotalStorage) * 100;
            if (diskPercent > settings.DiskThreshold)
            {
                if (!await dbContext.Alerts.AnyAsync(a => a.DeviceID == device.ID && a.Message == diskAlertMsg))
                {
                    await AddAlert(device.ID, device.OrganizationID, diskAlertMsg, $"Storage usage is at {diskPercent:F1}% ({deviceDto.UsedStorage:F1} GB / {deviceDto.TotalStorage:F1} GB used), exceeding the configured threshold of {settings.DiskThreshold}%.");
                }
            }
            else
            {
                var existingDiskAlerts = dbContext.Alerts.Where(a => a.DeviceID == device.ID && a.Message == diskAlertMsg);
                dbContext.Alerts.RemoveRange(existingDiskAlerts);
            }
        }

        await dbContext.SaveChangesAsync();
        return Result.Ok(device);
    }

    public async Task<int> AddOrUpdateDevicesBatchAsync(IReadOnlyList<DeviceClientDto> devices)
    {
        if (devices is null || devices.Count == 0)
        {
            return 0;
        }

        using var dbContext = _appDbFactory.GetContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var deviceIds = devices.Select(d => d.ID).Distinct().ToList();
        var trackedDevices = await dbContext.Devices
            .Where(d => deviceIds.Contains(d.ID))
            .ToListAsync();
        var devicesById = trackedDevices.ToDictionary(d => d.ID);

        var orgIds = trackedDevices
            .Select(d => d.OrganizationID)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();
        var existingOrgIds = orgIds.Count > 0
            ? (await dbContext.Organizations.Where(o => orgIds.Contains(o.ID)).Select(o => o.ID).ToListAsync()).ToHashSet()
            : new HashSet<string>();

        var updated = new List<(Device Device, DeviceClientDto Dto)>();

        foreach (var deviceDto in devices)
        {
            if (!devicesById.TryGetValue(deviceDto.ID, out var device))
            {
                // F-01: never create records on the heartbeat path.
                _logger.LogWarning(
                    "Skipping batched heartbeat for unknown device ID {DeviceId} ({DeviceName}).",
                    deviceDto.ID, deviceDto.DeviceName);
                continue;
            }

            if (string.IsNullOrEmpty(device.OrganizationID) || !existingOrgIds.Contains(device.OrganizationID))
            {
                _logger.LogWarning(
                    "Skipping batched heartbeat for device {DeviceId}: stored OrganizationID '{OrgId}' does not exist.",
                    device.ID, device.OrganizationID);
                continue;
            }

            var (isNewDevice, pendingSpecChanges, deviceLabel) = ApplyDeviceDto(device, deviceDto);

            if (isNewDevice)
            {
                dbContext.Activities.Add(new Activity
                {
                    OrganizationID = device.OrganizationID,
                    EntityName = deviceLabel,
                    Type = Zepwire.Shared.ActivityTypes.Provisioned,
                    Text = $"Device enrolled in inventory: {deviceLabel} ({device.OSDescription ?? device.Platform ?? "Workstation"})",
                    StatusLabel = "Provisioned",
                    ActorName = "Zepwire Agent",
                    CreatedAt = DateTime.UtcNow
                });
            }
            else
            {
                foreach (var change in pendingSpecChanges)
                {
                    dbContext.Activities.Add(new Activity
                    {
                        OrganizationID = device.OrganizationID,
                        EntityName = deviceLabel,
                        Type = change.Type,
                        Text = change.Text,
                        StatusLabel = change.Status,
                        ActorName = "Zepwire Agent",
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            updated.Add((device, deviceDto));
        }

        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        if (updated.Count > 0)
        {
            await MaintainDeviceAlertsBatchAsync(dbContext, updated);
        }

        return updated.Count;
    }

    // Batched equivalent of the per-heartbeat alert maintenance in
    // AddOrUpdateDevice: clears offline alerts for reporting devices and
    // creates/removes CPU/memory/disk threshold alerts. One query loads the
    // relevant existing alerts for the whole batch; creations go through
    // AddAlert (recipients, webhook, remediation) exactly like the single
    // path. Runs after the batch transaction commits, mirroring the single
    // path's ordering.
    private async Task MaintainDeviceAlertsBatchAsync(
        AppDb dbContext,
        List<(Device Device, DeviceClientDto Dto)> updated)
    {
        var settings = await GetSettings();
        var deviceIds = updated.Select(u => u.Device.ID).ToList();

        var existingAlerts = await dbContext.Alerts
            .Where(a => deviceIds.Contains(a.DeviceID) && a.Message != null)
            .ToListAsync();

        bool AlertExists(string deviceId, string message)
            => existingAlerts.Any(a => a.DeviceID == deviceId && a.Message == message);

        void RemoveAlerts(string deviceId, string message)
        {
            foreach (var alert in existingAlerts.Where(a => a.DeviceID == deviceId && a.Message == message).ToList())
            {
                dbContext.Alerts.Remove(alert);
                existingAlerts.Remove(alert);
            }
        }

        var alertsToCreate = new List<(string DeviceId, string OrgId, string Message, string Details)>();

        foreach (var (device, deviceDto) in updated)
        {
            // Device is reporting again — clear its offline alerts.
            foreach (var alert in existingAlerts
                         .Where(a => a.DeviceID == device.ID && a.Message != null && a.Message.StartsWith("Device is offline:"))
                         .ToList())
            {
                dbContext.Alerts.Remove(alert);
                existingAlerts.Remove(alert);
            }

            var cpuAlertMsg = $"CPU utilization exceeded threshold on {device.DeviceName}";
            if (deviceDto.CpuUtilization > settings.CpuThreshold)
            {
                if (!AlertExists(device.ID, cpuAlertMsg))
                {
                    alertsToCreate.Add((device.ID, device.OrganizationID, cpuAlertMsg,
                        $"CPU usage is at {deviceDto.CpuUtilization}%, exceeding the configured threshold of {settings.CpuThreshold}%."));
                }
            }
            else
            {
                RemoveAlerts(device.ID, cpuAlertMsg);
            }

            var memoryAlertMsg = $"Memory usage exceeded threshold on {device.DeviceName}";
            if (deviceDto.TotalMemory > 0)
            {
                var memPercent = (deviceDto.UsedMemory / deviceDto.TotalMemory) * 100;
                if (memPercent > settings.MemoryThreshold)
                {
                    if (!AlertExists(device.ID, memoryAlertMsg))
                    {
                        alertsToCreate.Add((device.ID, device.OrganizationID, memoryAlertMsg,
                            $"Memory usage is at {memPercent:F1}% ({deviceDto.UsedMemory:F1} GB / {deviceDto.TotalMemory:F1} GB used), exceeding the configured threshold of {settings.MemoryThreshold}%."));
                    }
                }
                else
                {
                    RemoveAlerts(device.ID, memoryAlertMsg);
                }
            }

            var diskAlertMsg = $"Storage space low on {device.DeviceName}";
            if (deviceDto.TotalStorage > 0)
            {
                var diskPercent = (deviceDto.UsedStorage / deviceDto.TotalStorage) * 100;
                if (diskPercent > settings.DiskThreshold)
                {
                    if (!AlertExists(device.ID, diskAlertMsg))
                    {
                        alertsToCreate.Add((device.ID, device.OrganizationID, diskAlertMsg,
                            $"Storage usage is at {diskPercent:F1}% ({deviceDto.UsedStorage:F1} GB / {deviceDto.TotalStorage:F1} GB used), exceeding the configured threshold of {settings.DiskThreshold}%."));
                    }
                }
                else
                {
                    RemoveAlerts(device.ID, diskAlertMsg);
                }
            }
        }

        await dbContext.SaveChangesAsync();

        foreach (var (deviceId, orgId, message, details) in alertsToCreate)
        {
            await AddAlert(deviceId, orgId, message, details);
        }
    }

    public async Task<Result> AddOrUpdateSavedScript(SavedScript script, string userId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users.FindAsync(userId);
        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        SavedScript? existing = null;
        if (script.Id != Guid.Empty)
        {
            existing = await dbContext.SavedScripts.FirstOrDefaultAsync(s => s.Id == script.Id);
        }

        if (existing is not null)
        {
            if (!user.IsServerAdmin &&
                !string.Equals(existing.OrganizationID, user.OrganizationID, StringComparison.Ordinal))
            {
                return Result.Fail("Cannot modify a saved script belonging to another organization.");
            }

            existing.Content = script.Content;
            existing.FolderPath = script.FolderPath;
            existing.GenerateAlertOnError = script.GenerateAlertOnError;
            existing.IsPublic = script.IsPublic;
            existing.IsQuickScript = script.IsQuickScript;
            existing.Name = script.Name;
            existing.SendEmailOnError = script.SendEmailOnError;
            existing.SendErrorEmailTo = script.SendErrorEmailTo;
            existing.Shell = script.Shell;
        }
        else
        {
            script.CreatorId = user.Id;
            script.Creator = null;
            script.OrganizationID = user.OrganizationID;
            script.Organization = null;
            await dbContext.SavedScripts.AddAsync(script);
        }

        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task AddOrUpdateScriptSchedule(ScriptSchedule schedule)
    {
        using var dbContext = _appDbFactory.GetContext();

        var existingSchedule = await dbContext.ScriptSchedules
            .Include(x => x.Creator)
            .Include(x => x.Devices)
            .Include(x => x.DeviceGroups)
            .FirstOrDefaultAsync(x => x.Id == schedule.Id);

        if (existingSchedule is null)
        {
            dbContext.Update(schedule);
        }
        else
        {
            var entry = dbContext.Entry(existingSchedule);
            entry.CurrentValues.SetValues(schedule);

            existingSchedule.Devices.Clear();
            if (schedule.Devices?.Any() == true)
            {
                var deviceIds = schedule.Devices.Select(x => x.ID);
                var newDevices = await dbContext.Devices
                    .Where(x => deviceIds.Contains(x.ID))
                    .ToListAsync();
                existingSchedule.Devices.AddRange(newDevices);
            }

            existingSchedule.DeviceGroups.Clear();
            if (schedule.DeviceGroups?.Any() == true)
            {
                var deviceGroupIds = schedule.DeviceGroups.Select(x => x.ID);
                var newDeviceGroups = await dbContext.DeviceGroups
                    .Where(x => deviceGroupIds.Contains(x.ID))
                    .ToListAsync();
                existingSchedule.DeviceGroups.AddRange(newDeviceGroups);
            }
        }

        await dbContext.SaveChangesAsync();
    }

    public async Task<Result<ScriptResult>> AddScriptResult(ScriptResultDto dto)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = dbContext.Devices.Find(dto.DeviceID);

        if (device is null)
        {
            return Result.Fail<ScriptResult>("Device not found.");
        }

        var scriptResult = new ScriptResult
        {
            ID = Guid.NewGuid().ToString(),
            DeviceID = dto.DeviceID,
            OrganizationID = device.OrganizationID,
            ErrorOutput = dto.ErrorOutput,
            HadErrors = dto.HadErrors,
            InputType = dto.InputType,
            RunTime = dto.RunTime,
            ScriptInput = dto.ScriptInput ?? string.Empty,
            ScheduleId = dto.ScheduleId,
            SavedScriptId = dto.SavedScriptId,
            ScriptRunId = dto.ScriptRunId,
            SenderConnectionID = dto.SenderConnectionID,
            SenderUserName = dto.SenderUserName,
            Shell = dto.Shell,
            StandardOutput = dto.StandardOutput,
            TimeStamp = dto.TimeStamp
        };

        await dbContext.ScriptResults.AddAsync(scriptResult);

        if (!string.IsNullOrWhiteSpace(device.OrganizationID) &&
            !string.Equals(dto.SenderUserName, "internal", StringComparison.OrdinalIgnoreCase))
        {
            var deviceLabel = !string.IsNullOrWhiteSpace(device.DeviceName) ? device.DeviceName : device.ID;
            var cmdPreview = (dto.ScriptInput ?? string.Empty).Trim();
            if (cmdPreview.Length > 80)
            {
                cmdPreview = cmdPreview.Substring(0, 77) + "...";
            }
            var cutoff = DateTime.UtcNow.AddSeconds(-15);
            var alreadyLogged = !string.IsNullOrWhiteSpace(cmdPreview) &&
                await dbContext.Activities.AnyAsync(a =>
                    a.OrganizationID == device.OrganizationID &&
                    a.CreatedAt >= cutoff &&
                    a.Text != null &&
                    a.Text.Contains(cmdPreview));

            if (!alreadyLogged)
            {
                var activityText = !string.IsNullOrWhiteSpace(cmdPreview)
                    ? $"Executed command '{cmdPreview}' ({dto.Shell}) on {deviceLabel}"
                    : $"Terminal execution completed ({dto.Shell}) on {deviceLabel}";
                dbContext.Activities.Add(new Activity
                {
                    OrganizationID = device.OrganizationID,
                    EntityName = deviceLabel,
                    Type = Zepwire.Shared.ActivityTypes.CommandExecution,
                    Text = activityText,
                    StatusLabel = dto.HadErrors ? "Error" : "Completed",
                    ActorEmail = dto.SenderUserName,
                    ActorName = !string.IsNullOrWhiteSpace(dto.SenderUserName) ? dto.SenderUserName : "IT Admin",
                    TimeAgo = "Just now",
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        await dbContext.SaveChangesAsync();
        return Result.Ok(scriptResult);
    }

    public async Task<Result> AddScriptResultToScriptRun(string scriptResultId, int scriptRunId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var run = await dbContext.ScriptRuns
            .Include(x => x.Results)
            .FirstOrDefaultAsync(x => x.Id == scriptRunId);

        if (run is null)
        {
            return Result.Fail("Run not found.");
        }

        var result = await dbContext.ScriptResults.FindAsync(scriptResultId);

        if (result is null)
        {
            return Result.Fail("Results not found.");
        }

        run.Results ??= new List<ScriptResult>();
        run.Results.Add(result);

        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task AddScriptRun(ScriptRun scriptRun)
    {
        using var dbContext = _appDbFactory.GetContext();

        dbContext.Attach(scriptRun);
        dbContext.ScriptRuns.Add(scriptRun);
        await dbContext.SaveChangesAsync();
    }

    public async Task<string> AddSharedFile(IBrowserFile file, string organizationId, Action<double, string> progressCallback)
    {
        var fileSize = file.Size;
        var fileName = file.Name;

        var fileContents = new byte[fileSize];
        var stream = file.OpenReadStream(AppConstants.MaxUploadFileSize);

        var bytesRead = 0;
        while (bytesRead < fileSize)
        {
            var segmentEnd = Math.Min(50_000, fileSize - bytesRead);
            var read = await stream.ReadAsync(fileContents.AsMemory(bytesRead, (int)segmentEnd));
            if (read == 0)
            {
                break;
            }
            bytesRead += read;
            progressCallback.Invoke((double)bytesRead / fileSize, fileName);
        }

        progressCallback.Invoke(1, fileName);

        return await AddSharedFileImpl(file.Name, fileContents, file.ContentType, organizationId);
    }

    public async Task<string> AddSharedFile(IFormFile file, string organizationId)
    {
        var fileContents = new byte[file.Length];
        using var stream = file.OpenReadStream();
        await stream.ReadExactlyAsync(fileContents.AsMemory(0, (int)file.Length));

        return await AddSharedFileImpl(file.FileName, fileContents, file.ContentType, organizationId);
    }

    public bool AddUserToDeviceGroup(string orgId, string groupId, string userName, out string resultMessage)
    {
        using var dbContext = _appDbFactory.GetContext();

        resultMessage = string.Empty;

        var deviceGroup = dbContext.DeviceGroups
            .Include(x => x.Users)
            .FirstOrDefault(x =>
                x.ID == groupId &&
                x.OrganizationID == orgId);

        if (deviceGroup == null)
        {
            resultMessage = "Device group not found.";
            return false;
        }

        userName = userName.Trim().ToLowerInvariant();

        var user = dbContext.Users
            .Include(x => x.DeviceGroups)
            .FirstOrDefault(x =>
                x.UserName!.ToLower() == userName &&
                x.OrganizationID == orgId);

        if (user == null)
        {
            resultMessage = "User not found.";
            return false;
        }

        deviceGroup.Devices ??= new List<Device>();
        user.DeviceGroups ??= new List<DeviceGroup>();

        if (deviceGroup.Users.Any(x => x.Id == user.Id))
        {
            resultMessage = "User already in group.";
            return false;
        }

        deviceGroup.Users.Add(user);
        user.DeviceGroups.Add(deviceGroup);
        dbContext.SaveChanges();
        resultMessage = user.Id;
        return true;
    }

    public async Task ChangeUserIsAdmin(string organizationId, string targetUserId, bool isAdmin, string callerUserId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var caller = await dbContext.Users.FindAsync(callerUserId);
        if (caller?.IsServerAdmin != true)
        {
            return;
        }

        if (caller.Id == targetUserId)
        {
            return;
        }

        var targetUser = await dbContext.Users.FirstOrDefaultAsync(x =>
                            x.OrganizationID == organizationId &&
                            x.Id == targetUserId);

        if (targetUser != null)
        {
            targetUser.IsAdministrator = isAdmin;
            dbContext.SaveChanges();
        }
    }

    public async Task CleanupOldRecords()
    {
        var settings = await GetSettings();
        using var dbContext = _appDbFactory.GetContext();

        if (settings.DataRetentionInDays < 0)
        {
            return;
        }

        var expirationDate = DateTimeOffset.Now - TimeSpan.FromDays(settings.DataRetentionInDays);

        // Delete in capped batches so a single cleanup pass never holds a
        // write lock (or a long transaction) on large tables with 5k+ agents.
        const int batchSize = 5000;

        while (await dbContext.ScriptResults
            .Where(x => x.TimeStamp < expirationDate)
            .OrderBy(x => x.TimeStamp)
            .Take(batchSize)
            .ExecuteDeleteAsync() > 0)
        {
            await Task.Delay(50);
        }

        while (await dbContext.SharedFiles
            .Where(x => x.Timestamp < expirationDate)
            .OrderBy(x => x.Timestamp)
            .Take(batchSize)
            .ExecuteDeleteAsync() > 0)
        {
            await Task.Delay(50);
        }

        while (await dbContext.Activities
            .Where(x => x.CreatedAt < expirationDate.UtcDateTime)
            .OrderBy(x => x.CreatedAt)
            .Take(batchSize)
            .ExecuteDeleteAsync() > 0)
        {
            await Task.Delay(50);
        }

        while (await dbContext.ScriptRuns
            .Where(x => x.RunAt < expirationDate)
            .OrderBy(x => x.RunAt)
            .Take(batchSize)
            .ExecuteDeleteAsync() > 0)
        {
            await Task.Delay(50);
        }
    }

    public async Task<Result<ApiToken>> CreateApiToken(
        string userName,
        string tokenName,
        string secretHash,
        string? organizationId = null,
        ApiTokenScope scope = ApiTokenScope.None,
        DateTimeOffset? expiresAt = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users.FirstOrDefault(x => x.UserName == userName || x.Id == userName);

        if (user is null)
        {
            return Result.Fail<ApiToken>("User not found.");
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId) ? organizationId : user.OrganizationID;

        var newToken = new ApiToken()
        {
            Name = tokenName,
            OrganizationID = targetOrgId,
            Secret = secretHash,
            Scope = scope,
            ExpiresAt = expiresAt
        };
        dbContext.ApiTokens.Add(newToken);
        await dbContext.SaveChangesAsync();
        return Result.Ok(newToken);
    }

    public async Task<Result<Device>> CreateDevice(DeviceSetupOptions options)
    {
        using var dbContext = _appDbFactory.GetContext();

        try
        {
            if (options is null ||
                string.IsNullOrWhiteSpace(options.DeviceID) ||
                string.IsNullOrWhiteSpace(options.OrganizationID) ||
                dbContext.Devices.Any(x => x.ID == options.DeviceID))
            {
                return Result.Fail<Device>("Required parameters are missing or incorrect.");
            }

            var device = new Device()
            {
                ID = options.DeviceID,
                OrganizationID = options.OrganizationID
            };

            if (!string.IsNullOrWhiteSpace(options.DeviceAlias))
            {
                device.Alias = options.DeviceAlias;
            }

            if (!string.IsNullOrWhiteSpace(options.DeviceGroupName))
            {
                var group = dbContext.DeviceGroups.FirstOrDefault(x =>
                    x.Name.ToLower() == options.DeviceGroupName.ToLower() &&
                    x.OrganizationID == device.OrganizationID);
                device.DeviceGroup = group;
            }

            dbContext.Devices.Add(device);

            await dbContext.SaveChangesAsync();

            return Result.Ok(device);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while creating device for organization {id}.", options.OrganizationID);
            return Result.Fail<Device>("An error occurred while creating the device.");
        }
    }

    public async Task<Result> CreateUser(string userEmail, bool isAdmin, string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        try
        {
            var user = new ZepwireUser()
            {
                UserName = userEmail.Trim().ToLower(),
                Email = userEmail.Trim().ToLower(),
                IsAdministrator = isAdmin,
                OrganizationID = organizationId,
                UserOptions = new ZepwireUserOptions
                {
                    Role = isAdmin ? "MSP Administrator" : "Support Technician"
                },
                LockoutEnabled = true
            };
            var org = dbContext.Organizations
                .Include(x => x.ZepwireUsers)
                .FirstOrDefault(x => x.ID == organizationId);

            if (org is null)
            {
                return Result.Fail("Organization not found.");
            }

            dbContext.Users.Add(user);
            org.ZepwireUsers.Add(user);
            await dbContext.SaveChangesAsync();
            return Result.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while creating user for organization {id}.", organizationId);
            return Result.Fail("An error occurred while creating user.");
        }
    }

    public Task DeleteAlert(Alert alert)
    {
        return _alertService.DeleteAlert(alert);
    }

    public Task DeleteAllAlerts(string orgId, string? userName = null)
    {
        return _alertService.DeleteAllAlerts(orgId, userName);
    }

    public async Task<Result> DeleteApiToken(string userName, string tokenId, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users.FirstOrDefault(x => x.UserName == userName || x.Id == userName);

        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId) ? organizationId : user.OrganizationID;

        var token = dbContext.ApiTokens.FirstOrDefault(x =>
            x.OrganizationID == targetOrgId &&
            x.ID == tokenId);

        if (token is null)
        {
            return Result.Fail("Token not found.");
        }

        dbContext.ApiTokens.Remove(token);
        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> DeleteDeviceGroup(string orgId, string deviceGroupID)
    {
        using var dbContext = _appDbFactory.GetContext();

        var deviceGroup = dbContext.DeviceGroups
            .Include(x => x.Devices)
            .Include(x => x.Users)
            .ThenInclude(x => x.DeviceGroups)
            .FirstOrDefault(x =>
                x.ID == deviceGroupID &&
                x.OrganizationID == orgId);

        if (deviceGroup is null)
        {
            return Result.Fail("Device group not found.");
        }

        deviceGroup.Devices.ForEach(x =>
        {
            x.DeviceGroup = null;
            x.DeviceGroupID = null;
        });

        deviceGroup.Users.ForEach(x =>
        {
            x.DeviceGroups.Remove(deviceGroup);
        });

        deviceGroup.Devices.Clear();
        deviceGroup.Users.Clear();

        dbContext.DeviceGroups.Remove(deviceGroup);

        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> DeleteInvite(string orgId, string inviteID)
    {
        using var dbContext = _appDbFactory.GetContext();

        var invite = dbContext.InviteLinks.FirstOrDefault(x =>
            x.OrganizationID == orgId &&
            x.ID == inviteID);

        if (invite is null)
        {
            return Result.Fail("Invite not found.");
        }

        var user = dbContext.Users.FirstOrDefault(x => x.UserName == invite.InvitedUser);

        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        if (string.IsNullOrWhiteSpace(user.PasswordHash))
        {
            dbContext.Remove(user);
        }

        dbContext.Remove(invite);
        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task DeleteSavedScript(Guid scriptId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var schedules = await dbContext.ScriptSchedules
            .Where(x => x.SavedScriptId == scriptId)
            .ToListAsync();

        if (schedules.Count > 0)
        {
            dbContext.ScriptSchedules.RemoveRange(schedules);
        }

        var script = await dbContext.SavedScripts
            .Include(x => x.ScriptResults)
            .Include(x => x.ScriptRuns)
            .FirstOrDefaultAsync(x => x.Id == scriptId);

        if (script is not null)
        {
            dbContext.SavedScripts.Remove(script);
        }

        await dbContext.SaveChangesAsync();
    }

    public async Task DeleteScriptSchedule(int scriptScheduleId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var schedule = await dbContext.ScriptSchedules
            .Include(x => x.ScriptRuns)
            .ThenInclude(x => x.Results)
            .Include(x => x.Devices)
            .Include(x => x.DeviceGroups)
            .FirstOrDefaultAsync(x => x.Id == scriptScheduleId);

        if (schedule is not null)
        {
            dbContext.ScriptSchedules.Remove(schedule);
            await dbContext.SaveChangesAsync();
        }
    }

    public async Task<Result> DeleteUser(string orgId, string targetUserId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var org = dbContext
            .Organizations
            .Include(x => x.ZepwireUsers)
            .FirstOrDefault(x => x.ID == orgId);

        if (org is null)
        {
            return Result.Fail("Organization not found.");
        }

        // All the joins are necessary for client-side cascade delete.
        // This method will be called rarely, so I'm not concerned
        // about the performance.
        var target = dbContext.Users
            .Include(x => x.DeviceGroups)
            .ThenInclude(x => x.Devices)
            .Include(x => x.Organization)
            .Include(x => x.AlertRecipients)
            .Include(x => x.SavedScripts)
            .ThenInclude(x => x.ScriptRuns)
            .Include(x => x.SavedScripts)
            .ThenInclude(x => x.ScriptResults)
            .Include(x => x.ScriptSchedules)
            .ThenInclude(x => x.ScriptRuns)
            .ThenInclude(x => x.Results)
            .FirstOrDefault(x =>
                x.Id == targetUserId &&
                x.OrganizationID == orgId);

        if (target is null)
        {
            return Result.Fail("User not found.");
        }

        // CO-2 · GDPR Article 17 PII Purge Cascade ─────────────────────────────
        // Anonymise script execution results that reference the user's identity.
        // We keep the records for operational audit integrity but strip PII.
        var userEmail = target.Email ?? target.UserName ?? string.Empty;

        await dbContext.ScriptResults
            .Where(r => r.SenderUserName == userEmail || r.SenderUserName == target.UserName)
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.SenderUserName, "[deleted-user]"));

        // Anonymise connection IDs (also PII-adjacent) on the same results.
        await dbContext.ScriptResults
            .Where(r => r.OrganizationID == orgId && r.SenderConnectionID != null
                        && dbContext.Users
                            .Where(u => u.Id == targetUserId)
                            .Select(u => u.UserName)
                            .Any(un => r.SenderUserName == un))
            .ExecuteUpdateAsync(r => r.SetProperty(x => x.SenderConnectionID, (string?)null));
        // ────────────────────────────────────────────────────────────────────────

        dbContext.Users.Remove(target);

        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }


    public void DeviceDisconnected(string deviceId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = dbContext.Devices.Find(deviceId);
        if (device != null)
        {
            device.LastOnline = DateTimeOffset.Now;
            device.IsOnline = false;
            dbContext.SaveChanges();
        }
    }

    public bool DoesUserExist(string userName)
    {
        using var dbContext = _appDbFactory.GetContext();

        if (string.IsNullOrWhiteSpace(userName))
        {
            return false;
        }

        return dbContext.Users
            .Where(x => x.UserName != null)
            .Any(x => x.UserName!.Trim().ToLower() == userName.Trim().ToLower());
    }

    /// <summary>
    /// Cached role-permission lookup so <see cref="DoesUserHaveAccessToDevice"/>
    /// and <see cref="GetDevicesForUser"/> don't hit the DB on every call.
    /// Mirrors the frontend resolvePermissions() so RBAC is consistent.
    /// </summary>
    private readonly MemoryCache _rolePermissionCache = new(new MemoryCacheOptions
    {
        SizeLimit = 1
    });

    private HashSet<string> GetUserPermissionSet(ZepwireUser user)
    {
        var role = user.UserOptions?.Role ?? "Support Technician";
        var isServerAdmin = user.IsServerAdmin;

        if (_rolePermissionCache.TryGetValue(role, out HashSet<string>? cached) && cached is not null)
        {
            return cached;
        }

        var config = GetRolePermissions().GetAwaiter().GetResult();
        var set = PermissionResolver.ResolvePermissions(role, isServerAdmin, config);

        _rolePermissionCache.Set(role, set, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
            Size = 1
        });

        return set;
    }

    private bool UserHasPermission(ZepwireUser user, string permission)
    {
        return GetUserPermissionSet(user).Contains(permission);
    }

    public bool DoesUserHaveAccessToDevice(string deviceId, ZepwireUser zepwireUser)
    {
        if (zepwireUser is null)
        {
            return false;
        }

        using var dbContext = _appDbFactory.GetContext();

        var hasInventoryView = UserHasPermission(zepwireUser, "inventory:view");
        var userHasAssignedGroups = dbContext.DeviceGroups
            .Any(g => g.OrganizationID == zepwireUser.OrganizationID && g.Users.Any(u => u.Id == zepwireUser.Id));

        return dbContext.Devices.Any(device =>
            device.ID == deviceId &&
            (zepwireUser.IsServerAdmin ||
             device.OrganizationID == zepwireUser.OrganizationID ||
             (zepwireUser.IsAdministrator && dbContext.Organizations.Any(o => o.ID == device.OrganizationID && o.ParentOrganizationId == zepwireUser.OrganizationID))) &&
            (zepwireUser.IsAdministrator ||
             zepwireUser.IsServerAdmin ||
             (device.DeviceGroup != null &&
              device.DeviceGroup.Users.Any(user => user.Id == zepwireUser.Id)) ||
             (hasInventoryView && !userHasAssignedGroups && device.DeviceGroupID == null)));
    }

    public bool DoesUserHaveAccessToDevice(string deviceId, string zepwireUserId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var zepwireUser = dbContext.Users.Find(zepwireUserId);

        if (zepwireUser is null)
        {
            return false;
        }

        return DoesUserHaveAccessToDevice(deviceId, zepwireUser);
    }

    public string[] FilterDeviceIdsByUserPermission(string[] deviceIds, ZepwireUser zepwireUser)
    {
        using var dbContext = _appDbFactory.GetContext();

        var hasInventoryView = UserHasPermission(zepwireUser, "inventory:view");
        var userHasAssignedGroups = dbContext.DeviceGroups
            .Any(g => g.OrganizationID == zepwireUser.OrganizationID && g.Users.Any(u => u.Id == zepwireUser.Id));

        return dbContext.Devices
            .Include(x => x.DeviceGroup)
            .ThenInclude(x => x!.Users)
            .Where(device =>
                deviceIds.Contains(device.ID) &&
                (zepwireUser.IsServerAdmin ||
                 device.OrganizationID == zepwireUser.OrganizationID ||
                 (zepwireUser.IsAdministrator && dbContext.Organizations.Any(o => o.ID == device.OrganizationID && o.ParentOrganizationId == zepwireUser.OrganizationID))) &&
                (
                    zepwireUser.IsAdministrator ||
                    zepwireUser.IsServerAdmin ||
                    (device.DeviceGroup != null &&
                     device.DeviceGroup.Users.Any(user => user.Id == zepwireUser.Id)) ||
                    (hasInventoryView && !userHasAssignedGroups && device.DeviceGroupID == null)))
            .Select(x => x.ID)
            .ToArray();
    }

    public string[] FilterUsersByDevicePermission(IEnumerable<string> userIds, string deviceId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return FilterUsersByDevicePermissionInternal(dbContext, userIds, deviceId);
    }

    public Task<Result<Alert>> GetAlert(string alertId)
    {
        return _alertService.GetAlert(alertId);
    }

    public Alert[] GetAlerts(string userId)
    {
        return _alertService.GetAlerts(userId);
    }

    public ApiToken[] GetAllApiTokens(string userId, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users.FirstOrDefault(x => x.Id == userId || x.UserName == userId);

        if (user is null)
        {
            return Array.Empty<ApiToken>();
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId) ? organizationId : user.OrganizationID;

        return dbContext.ApiTokens
            .AsNoTracking()
            .Where(x => x.OrganizationID == targetOrgId)
            .OrderByDescending(x => x.LastUsed)
            .ToArray();
    }

    public ScriptResult[] GetAllCommandResults(string orgId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.ScriptResults
            .AsNoTracking()
            .Where(x => x.OrganizationID == orgId)
            .OrderByDescending(x => x.TimeStamp)
            .ToArray();
    }

    public ScriptResult[] GetAllCommandResultsForUser(string orgId, string userName, string deviceId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.ScriptResults
            .AsNoTracking()
            .Where(x => x.OrganizationID == orgId &&
                x.SenderUserName == userName &&
                x.DeviceID == deviceId)
            .OrderByDescending(x => x.TimeStamp)
            .ToArray();
    }

    public Device[] GetAllDevices(string orgId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.Devices
            .Include(x => x.DeviceGroup)
            .AsNoTracking()
            .Where(x => x.OrganizationID == orgId)
            .ToArray();
    }

    public InviteLink[] GetAllInviteLinks(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.InviteLinks
            .AsNoTracking()
            .Where(x => x.OrganizationID == organizationId)
            .ToArray();
    }

    public ScriptResult[] GetAllScriptResults(string orgId, string deviceId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.ScriptResults
            .AsNoTracking()
            .Where(x => x.OrganizationID == orgId && x.DeviceID == deviceId)
            .OrderByDescending(x => x.TimeStamp)
            .ToArray();
    }

    public ScriptResult[] GetAllScriptResultsForUser(string orgId, string userName)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.ScriptResults
            .AsNoTracking()
            .Where(x => x.OrganizationID == orgId && x.SenderUserName == userName)
            .OrderByDescending(x => x.TimeStamp)
            .ToArray();
    }

    public ZepwireUser[] GetAllUsersForServer()
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.Users
            .AsNoTracking()
            .ToArray();
    }

    public async Task<ZepwireUser[]> GetAllUsersInOrganization(string orgId)
    {
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return Array.Empty<ZepwireUser>();
        }

        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations
            .AsNoTracking()
            .Include(x => x.ZepwireUsers)
            .FirstOrDefaultAsync(x => x.ID == orgId);

        if (organization is null)
        {
            return Array.Empty<ZepwireUser>();
        }

        return organization.ZepwireUsers.ToArray();
    }

    public async Task<Result> DeleteOrganization(string orgId)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return Result.Fail("Invalid Organization ID");
        try
        {
            using var dbContext = _appDbFactory.GetContext();

            var users = dbContext.Users.Where(u => u.OrganizationID == orgId).ToList();
            if (users.Count > 0)
            {
                dbContext.Users.RemoveRange(users);
            }

            var devices = dbContext.Devices.Where(d => d.OrganizationID == orgId).ToList();
            if (devices.Count > 0)
            {
                dbContext.Devices.RemoveRange(devices);
            }

            var branding = dbContext.BrandingInfos.Where(b => b.OrganizationId == orgId).ToList();
            if (branding.Count > 0)
            {
                dbContext.BrandingInfos.RemoveRange(branding);
            }

            var groups = dbContext.DeviceGroups.Where(g => g.OrganizationID == orgId).ToList();
            if (groups.Count > 0)
            {
                dbContext.DeviceGroups.RemoveRange(groups);
            }

            var tokens = dbContext.ApiTokens.Where(t => t.OrganizationID == orgId).ToList();
            if (tokens.Count > 0)
            {
                dbContext.ApiTokens.RemoveRange(tokens);
            }

            var org = await dbContext.Organizations.FirstOrDefaultAsync(x => x.ID == orgId);
            if (org != null)
            {
                dbContext.Organizations.Remove(org);
            }

            await dbContext.SaveChangesAsync();
            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail($"Failed to delete organization: {ex.Message}");
        }
    }

    public async Task<Result<ApiToken>> GetApiKey(string keyId)
    {
        if (string.IsNullOrWhiteSpace(keyId))
        {
            return Result.Fail<ApiToken>("Key ID cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();

        var token = await dbContext.ApiTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ID == keyId);

        if (token is null)
        {
            return Result.Fail<ApiToken>("API key not found.");
        }

        return Result.Ok(token);
    }

    public async Task<Result<BrandingInfo>> GetBrandingInfo(string organizationId)
    {
        if (string.IsNullOrWhiteSpace(organizationId))
        {
            return Result.Fail<BrandingInfo>("Organization ID cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();

        var brandingInfo = await dbContext.BrandingInfos
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.OrganizationId == organizationId);

        if (brandingInfo != null)
        {
            return Result.Ok(brandingInfo);
        }

        var orgExists = await dbContext.Organizations
            .AsNoTracking()
            .AnyAsync(o => o.ID == organizationId);
        if (!orgExists)
        {
            return Result.Fail<BrandingInfo>("Organization not found.");
        }

        try
        {
            var newBranding = new BrandingInfo
            {
                OrganizationId = organizationId
            };
            dbContext.BrandingInfos.Add(newBranding);
            await dbContext.SaveChangesAsync();
            return Result.Ok(newBranding);
        }
        catch
        {
            var existing = await dbContext.BrandingInfos
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.OrganizationId == organizationId);
            if (existing != null)
            {
                return Result.Ok(existing);
            }
            return Result.Ok(new BrandingInfo { OrganizationId = organizationId });
        }
    }

    public async Task<Result<Organization>> GetDefaultOrganization()
    {
        using var dbContext = _appDbFactory.GetContext();

        var org = await dbContext.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.IsDefaultOrganization);

        if (org is null)
        {
            org = await dbContext.Organizations
                .AsNoTracking()
                .OrderBy(x => x.ID)
                .FirstOrDefaultAsync();
        }
        
        if (org is null)
        {
            return Result.Fail<Organization>("Organization not found.");
        }

        return Result.Ok(org);
    }

    public async Task<Result<Device>> GetDevice(string orgId, string deviceId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = await dbContext.Devices
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.OrganizationID == orgId &&
                x.ID == deviceId);

        if (device is null)
        {
            return Result.Fail<Device>("Device not found.");
        }
        return Result.Ok(device);
    }

    public async Task<Result<Device>> GetDevice(
        string deviceId,
        Action<IQueryable<Device>>? queryBuilder = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = await dbContext.Devices
            .AsNoTracking()
            .Apply(queryBuilder)
            .FirstOrDefaultAsync(x => x.ID == deviceId);

        if (device is null)
        {
            return Result.Fail<Device>("Device not found.");
        }
        return Result.Ok(device);
    }

    public int GetDeviceCount()
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.Devices.Count();
    }

    public int GetDeviceCount(ZepwireUser user)
    {
        using var dbContext = _appDbFactory.GetContext();

        if (user.IsAdministrator || user.IsServerAdmin)
        {
            return GetDeviceCount();
        }

        return dbContext.Users
            .AsNoTracking()
            .Include(x => x.DeviceGroups)
            .ThenInclude(x => x.Devices)
            .Where(x => x.Id == user.Id)
            .SelectMany(x => x.DeviceGroups)
            .SelectMany(x => x.Devices)
            .Count();
    }

    public async Task<Result<DeviceGroup>> GetDeviceGroup(
        string deviceGroupId,
        bool includeDevices = false,
        bool includeUsers = false)
    {
        using var dbContext = _appDbFactory.GetContext();

        var query = dbContext.DeviceGroups
            .AsNoTracking()
            .AsQueryable();

        if (includeDevices)
        {
            query = query.Include(x => x.Devices);
        }
        if (includeUsers)
        {
            query = query.Include(x => x.Users);
        }

        var group = await query.FirstOrDefaultAsync(x => x.ID == deviceGroupId);

        if (group is null)
        {
            return Result.Fail<DeviceGroup>("Device group not found.");
        }
        return Result.Ok(group);
    }

    public DeviceGroup[] GetDeviceGroups(string username)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users
            .AsNoTracking()
            .FirstOrDefault(x => x.UserName == username);

        if (user is null)
        {
            return Array.Empty<DeviceGroup>();
        }
        var userId = user.Id;

        var groupIds = dbContext.DeviceGroups
            .AsNoTracking()
            .Include(x => x.Users)
            .ThenInclude(x => x.DeviceGroups)
            .Where(x =>
                x.OrganizationID == user.OrganizationID &&
                (
                    user.IsAdministrator ||
                    x.Users.Any(x => x.Id == userId)
                )
            )
            .Select(x => x.ID)
            .ToHashSet();

        if (groupIds.Any())
        {
            return dbContext.DeviceGroups
                .AsNoTracking()
                .Where(x => groupIds.Contains(x.ID))
                .OrderBy(x => x.Name)
                .ToArray();
        }

        return Array.Empty<DeviceGroup>();
    }

    public DeviceGroup[] GetDeviceGroupsForOrganization(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.DeviceGroups
            .AsNoTracking()
            .Include(x => x.Users)
            .Where(x => x.OrganizationID == organizationId)
            .OrderBy(x => x.Name)
            .ToArray();
    }

    public List<Device> GetDevices(IEnumerable<string> deviceIds)
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.Devices
            .AsNoTracking()
            .Where(x => deviceIds.Contains(x.ID))
            .ToList();
    }

    public Device[] GetDevicesForOrganization(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        if (string.IsNullOrWhiteSpace(organizationId))
        {
            return Array.Empty<Device>();
        }

        return dbContext.Devices
            .Include(x => x.DeviceGroup)
            .AsNoTracking()
            .Where(x => x.OrganizationID == organizationId)
            .ToArray();
    }

    public Device[] GetDevicesForUser(string userName)
    {
        using var dbContext = _appDbFactory.GetContext();

        if (string.IsNullOrWhiteSpace(userName))
        {
            return Array.Empty<Device>();
        }

        var user = dbContext.Users
            .AsNoTracking()
            .FirstOrDefault(x => x.UserName == userName);

        if (user is null)
        {
            return Array.Empty<Device>();
        }

        var hasInventoryView = UserHasPermission(user, "inventory:view");
        var userHasAssignedGroups = dbContext.DeviceGroups
            .Any(g => g.OrganizationID == user.OrganizationID && g.Users.Any(u => u.Id == user.Id));

        return dbContext.Devices
            .Include(x => x.DeviceGroup)
            .AsNoTracking()
            .Where(x =>
                x.OrganizationID == user.OrganizationID &&
                (user.IsAdministrator ||
                 user.IsServerAdmin ||
                 (x.DeviceGroup != null &&
                  x.DeviceGroup.Users.Any(groupUser => groupUser.Id == user.Id)) ||
                 (hasInventoryView && !userHasAssignedGroups && x.DeviceGroupID == null)))
            .ToArray();
    }

    public async Task<Result<Organization>> GetOrganizationById(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var org = await dbContext.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (org is null)
        {
            return Result.Fail<Organization>("Organization not found.");
        }
        return Result.Ok(org);
    }


    public async Task<Result<Organization>> GetOrganizationByUserName(string userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return Result.Fail<Organization>("User name is required.");
        }

        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users
            .AsNoTracking()
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.UserName!.ToLower() == userName.ToLowerInvariant());

        if (user?.Organization is null)
        {
            return Result.Fail<Organization>("User not found.");
        }

        return Result.Ok(user.Organization);
    }

    public int GetOrganizationCount()
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.Organizations.Count();
    }

    public async Task<int> GetOrganizationCountAsync()
    {
        using var dbContext = _appDbFactory.GetContext();

        return await dbContext.Organizations.CountAsync();
    }

    public async Task<Result<string>> GetOrganizationNameById(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var org = await dbContext.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (org is null)
        {
            return Result.Fail<string>("Organization not found.");
        }

        return Result.Ok(org.OrganizationName);
    }

    public async Task<Result<string>> GetOrganizationNameByUserName(string userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return Result.Fail<string>("Username cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users
            .AsNoTracking()
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.UserName == userName);

        if (user is null)
        {
            return Result.Fail<string>("User not found.");
        }

        var orgName = $"{user.Organization?.OrganizationName}";
        return Result.Ok(orgName);
    }

    public async Task<IEnumerable<ScriptRun>> GetPendingScriptRuns(string deviceId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = await dbContext.Devices
            .AsNoTracking()
            .Include(x => x.ScriptRuns)
            .ThenInclude(x => x.Results)
            .Include(x => x.ScriptResults)
            .FirstOrDefaultAsync(x => x.ID == deviceId);

        if (device is null)
        {
            return Enumerable.Empty<ScriptRun>();
        }

        device.ScriptResults ??= new();
        var scriptResultsLookup = device.ScriptResults
            .Select(x => x.ScriptRunId)
            .Distinct()
            .ToHashSet();

        return device.ScriptRuns
            .OrderByDescending(x => x.RunAt)
            .DistinctBy(x => x.SavedScriptId)
            .Where(x => !scriptResultsLookup.Contains(x.Id))
            .ToArray();
    }

    public async Task<List<SavedScript>> GetQuickScripts(string userId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return await dbContext.SavedScripts
            .Where(x => x.CreatorId == userId && x.IsQuickScript)
            .ToListAsync();
    }

    public async Task<Result<SavedScript>> GetSavedScript(string userId, Guid scriptId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var script = await dbContext.SavedScripts
            .AsNoTracking()
            .Include(x => x.Creator)
            .FirstOrDefaultAsync(x =>
                x.Id == scriptId &&
                (x.IsPublic || x.CreatorId == userId));

        if (script is null)
        {
            return Result.Fail<SavedScript>("Script not found.");
        }
        return Result.Ok(script);
    }

    public async Task<Result<SavedScript>> GetSavedScript(Guid scriptId)
    {
        using var dbContext = _appDbFactory.GetContext();
        var script = await dbContext.SavedScripts
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == scriptId);

        if (script is null)
        {
            return Result.Fail<SavedScript>("Script not found.");
        }
        return Result.Ok(script);
    }

    public async Task<List<SavedScript>> GetSavedScriptsWithoutContent(string userId, string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        return await dbContext.SavedScripts
            .AsNoTracking()
            .Include(x => x.Creator)
            .Where(x => 
                x.Creator!.OrganizationID == organizationId &&
                (x.IsPublic || x.CreatorId == userId))
            .Select(x => new SavedScript()
            {
                Creator = x.Creator,
                CreatorId = x.CreatorId,
                FolderPath = x.FolderPath,
                Id = x.Id,
                IsPublic = x.IsPublic,
                IsQuickScript = x.IsQuickScript,
                Name = x.Name,
                OrganizationID = x.OrganizationID,
                Shell = x.Shell
            })
            .ToListAsync();
    }

    public async Task<Result<ScriptResult>> GetScriptResult(string resultId, string orgId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var result = await dbContext.ScriptResults
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.OrganizationID == orgId &&
                x.ID == resultId);

        if (result is null)
        {
            return Result.Fail<ScriptResult>("Script result not found.");
        }
        return Result.Ok(result);
    }

    public async Task<Result<ScriptResult>> GetScriptResult(string resultId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var result = await dbContext.ScriptResults.FindAsync(resultId);

        if (result is null)
        {
            return Result.Fail<ScriptResult>("Script result not found.");
        }
        return Result.Ok(result);
    }

    public async Task<List<ScriptSchedule>> GetScriptSchedules(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();
        return await dbContext.ScriptSchedules
            .AsNoTracking()
            .Include(x => x.Creator)
            .Include(x => x.Devices)
            .Include(x => x.DeviceGroups)
            .Where(x => x.OrganizationID == organizationId)
            .ToListAsync();
    }

    public async Task<List<ScriptSchedule>> GetScriptSchedulesDue()
    {
        using var dbContext = _appDbFactory.GetContext();

        var now = Time.Now;

        return await dbContext.ScriptSchedules
            .AsNoTracking()
            .Include(x => x.Devices)
            .Include(x => x.DeviceGroups)
            .ThenInclude(x => x.Devices)
            .Where(x => x.NextRun < now)
            .ToListAsync();
    }

    public List<string> GetServerAdmins()
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.Users
            .AsNoTracking()
            .Where(x => x.IsServerAdmin && x.UserName != null)
            .Select(x => x.UserName!)
            .ToList();
    }

    public async Task<SettingsModel> GetSettings()
    {
        if (_settingsCache.TryGetValue(SettingsModel.DbKey, out SettingsModel? cachedSettings) && cachedSettings != null)
        {
            return cachedSettings;
        }

        await _settingsLock.WaitAsync();
        try
        {
            if (_settingsCache.TryGetValue(SettingsModel.DbKey, out cachedSettings) && cachedSettings != null)
            {
                return cachedSettings;
            }

            using var dbContext = _appDbFactory.GetContext();
            var settings = await dbContext.GetAppSettings();
            var secretProtection = _serviceProvider?.GetService<ISecretProtectionService>() ?? SecretProtectionService.Fallback;
            if (!string.IsNullOrEmpty(settings.SmtpPassword))
            {
                settings.SmtpPassword = secretProtection.Unprotect(settings.SmtpPassword) ?? string.Empty;
            }
            if (!string.IsNullOrEmpty(settings.StorageSecretKey))
            {
                settings.StorageSecretKey = secretProtection.Unprotect(settings.StorageSecretKey) ?? string.Empty;
            }
            _settingsCache.Set(SettingsModel.DbKey, settings, TimeSpan.FromMinutes(5));
            return settings;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while getting settings from database.");
            return new();
        }
        finally
        {
            _settingsLock.Release();
        }
    }

    public async Task<Result<SharedFile>> GetSharedFiled(string fileId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var file = await dbContext.SharedFiles.FindAsync(fileId);

        if (file is null)
        {
            return Result.Fail<SharedFile>("File not found.");
        }
        return Result.Ok(file);
    }

    public int GetTotalDevices()
    {
        using var dbContext = _appDbFactory.GetContext();

        return dbContext.Devices.Count();
    }

    public async Task<Result<ZepwireUser>> GetUserById(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Result.Fail<ZepwireUser>("User ID cannot be empty.");
        }
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == userId);

        if (user is null)
        {
            return Result.Fail<ZepwireUser>("User not found.");
        }
        return Result.Ok(user);
    }

    public async Task<Result<ZepwireUser>> GetUserByName(
        string userName,
        Action<IQueryable<ZepwireUser>>? queryBuilder = null)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return Result.Fail<ZepwireUser>("Username cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();
        // P2-20: NFKC-normalize before invariant lowercasing so visually
        // equivalent Unicode spellings (e.g. full-width characters) cannot
        // bypass or collide with username/email comparisons. Column-side
        // ToLower() is translated to SQL lower() by all providers (SQLite
        // cannot translate ToLowerInvariant()); the input side stays
        // invariant-normalized in C#.
        var normalized = userName.Trim().Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var user = await dbContext.Users
            .AsNoTracking()
            .Apply(queryBuilder)
            .FirstOrDefaultAsync(x =>
                (x.UserName != null && x.UserName.ToLower() == normalized) ||
                (x.NormalizedUserName != null && x.NormalizedUserName.ToLower() == normalized) ||
                (x.Email != null && x.Email.ToLower() == normalized) ||
                (x.NormalizedEmail != null && x.NormalizedEmail.ToLower() == normalized) ||
                x.Id == userName);

        if (user is null)
        {
            return Result.Fail<ZepwireUser>("User not found.");
        }
        return Result.Ok(user);
    }

    public async Task<Result<ZepwireUserOptions>> GetUserOptions(string userName)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserName == userName);

        if (user is null)
        {
            return Result.Fail<ZepwireUserOptions>("User not found.");
        }
        return Result.Ok(user.UserOptions ?? new());
    }

    public async Task<Result> JoinViaInvitation(string userName, string inviteId)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return Result.Fail("Username cannot be empty.");
        }
        if (string.IsNullOrWhiteSpace(inviteId))
        {
            return Result.Fail("Invite ID cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();

        var invite = await dbContext.InviteLinks
            .FirstOrDefaultAsync(x =>
                x.InvitedUser!.ToLower() == userName.ToLowerInvariant() &&
                x.ID == inviteId);

        if (invite is null)
        {
            return Result.Fail("Invite not found.");
        }

        var user = await dbContext.Users
            .FirstOrDefaultAsync(x => x.UserName == userName);

        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        var organization = await dbContext.Organizations
            .Include(x => x.ZepwireUsers)
            .FirstOrDefaultAsync(x => x.ID == invite.OrganizationID);

        if (organization is null)
        {
            return Result.Fail("Organization not found.");
        }

        user.Organization = organization;
        user.OrganizationID = organization.ID;
        user.IsAdministrator = invite.IsAdmin;
        organization.ZepwireUsers.Add(user);

        await dbContext.SaveChangesAsync();

        dbContext.InviteLinks.Remove(invite);
        dbContext.SaveChanges();
        return Result.Ok();
    }

    public void RemoveDevices(string[] deviceIDs)
    {
        using var dbContext = _appDbFactory.GetContext();

        var software = dbContext.DeviceSoftware.Where(x => deviceIDs.Contains(x.DeviceID));
        dbContext.DeviceSoftware.RemoveRange(software);

        var patches = dbContext.DevicePatches.Where(x => deviceIDs.Contains(x.DeviceID));
        dbContext.DevicePatches.RemoveRange(patches);

        var alerts = dbContext.Alerts.Where(x => deviceIDs.Contains(x.DeviceID));
        dbContext.Alerts.RemoveRange(alerts);

        var scriptResults = dbContext.ScriptResults.Where(x => deviceIDs.Contains(x.DeviceID));
        dbContext.ScriptResults.RemoveRange(scriptResults);

        var devices = dbContext.Devices
            .Include(x => x.ScriptResults)
            .Include(x => x.ScriptRuns)
            .Include(x => x.ScriptSchedules)
            .Include(x => x.DeviceGroup)
            .Include(x => x.Alerts)
            .Include(x => x.DevicePatches)
            .Where(x => deviceIDs.Contains(x.ID));

        dbContext.Devices.RemoveRange(devices);
        dbContext.SaveChanges();
    }

    public async Task<bool> RemoveUserFromDeviceGroup(string orgID, string groupID, string userID)
    {
        using var dbContext = _appDbFactory.GetContext();

        var deviceGroup = await dbContext.DeviceGroups
            .Include(x => x.Users)
            .ThenInclude(x => x.DeviceGroups)
            .FirstOrDefaultAsync(x =>
                x.ID == groupID &&
                x.OrganizationID == orgID);

        if (deviceGroup?.Users?.Any(x => x.Id == userID) != true)
        {
            return false;
        }

        var user = deviceGroup.Users.FirstOrDefault(x => x.Id == userID);

        if (user is null)
        {
            return false;
        }

        user.DeviceGroups.Remove(deviceGroup);
        deviceGroup.Users.Remove(user);

        await dbContext.SaveChangesAsync();
        return true;
    }

    public async Task<Result> RenameApiToken(string userName, string tokenId, string tokenName, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName || x.Id == userName);
        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId) ? organizationId : user.OrganizationID;

        var token = await dbContext.ApiTokens.FirstOrDefaultAsync(x =>
            x.OrganizationID == targetOrgId &&
            x.ID == tokenId);

        if (token is null)
        {
            return Result.Fail("API token not found.");
        }

        token.Name = tokenName;
        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task ResetBranding(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations
           .Include(x => x.BrandingInfo)
           .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (organization?.BrandingInfo is null)
        {
            return;
        }

        organization.BrandingInfo.Product = "Zepwire";
        organization.BrandingInfo.Icon = Array.Empty<byte>();
        organization.BrandingInfo.PrimaryColor = "#2a80b9";
        organization.BrandingInfo.SecondaryColor = "#34495e";
        await dbContext.SaveChangesAsync();
    }

    public async Task SaveSettings(SettingsModel settings)
    {
        await _settingsLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var record = await dbContext.KeyValueRecords.FindAsync(SettingsModel.DbKey);
            if (record is null)
            {
                record = new()
                {
                    Key = SettingsModel.DbKey,
                };
                await dbContext.KeyValueRecords.AddAsync(record);
                await dbContext.SaveChangesAsync();
            }
            var secretProtection = _serviceProvider?.GetService<ISecretProtectionService>() ?? SecretProtectionService.Fallback;
            var serializedJson = JsonSerializer.Serialize(settings);
            var settingsToPersist = JsonSerializer.Deserialize<SettingsModel>(serializedJson) ?? new SettingsModel();
            if (!string.IsNullOrEmpty(settingsToPersist.SmtpPassword))
            {
                settingsToPersist.SmtpPassword = secretProtection.Protect(settingsToPersist.SmtpPassword) ?? string.Empty;
            }
            if (!string.IsNullOrEmpty(settingsToPersist.StorageSecretKey))
            {
                settingsToPersist.StorageSecretKey = secretProtection.Protect(settingsToPersist.StorageSecretKey) ?? string.Empty;
            }
            record.Value = JsonSerializer.Serialize(settingsToPersist);
            await dbContext.SaveChangesAsync();
            _settingsCache.Remove(SettingsModel.DbKey);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while saving settings to database.");
        }
        finally
        {
            _settingsLock.Release();
        }
    }

    public async Task SetAllDevicesNotOnline()
    {
        using var dbContext = _appDbFactory.GetContext();

        await dbContext.Devices.ExecuteUpdateAsync(s => s.SetProperty(d => d.IsOnline, false));
    }

    public async Task SetDisplayName(ZepwireUser user, string displayName)
    {
        using var dbContext = _appDbFactory.GetContext();

        dbContext.Attach(user);
        user.UserOptions ??= new();
        user.UserOptions.DisplayName = displayName;
        await dbContext.SaveChangesAsync();
    }

    public async Task SetIsDefaultOrganization(string orgID, bool isDefault)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations.FindAsync(orgID);
        if (organization is null)
        {
            return;
        }

        if (isDefault)
        {
            await dbContext.Organizations.ForEachAsync(x => x.IsDefaultOrganization = false);
        }

        organization.IsDefaultOrganization = isDefault;
        await dbContext.SaveChangesAsync();
    }

    public async Task SetIsServerAdmin(string targetUserId, bool isServerAdmin, string callerUserId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var caller = await dbContext.Users.FindAsync(callerUserId);
        if (caller?.IsServerAdmin != true)
        {
            return;
        }

        var targetUser = await dbContext.Users.FindAsync(targetUserId);

        if (targetUser is null)
        {
            return;
        }

        if (caller.Id == targetUser.Id)
        {
            // A server admin can't change themselves.
            return;
        }

        targetUser.IsServerAdmin = isServerAdmin;
        await dbContext.SaveChangesAsync();
    }

    public async Task SetIsL1Technician(string targetUserId, bool isL1Tech, string callerUserId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var caller = await dbContext.Users.FindAsync(callerUserId);
        if (caller?.IsServerAdmin != true && caller?.IsAdministrator != true)
        {
            return;
        }

        var targetUser = await dbContext.Users.FindAsync(targetUserId);

        if (targetUser is null)
        {
            return;
        }

        targetUser.IsL1Technician = isL1Tech;
        await dbContext.SaveChangesAsync();
    }

    public void SetServerVerificationToken(string deviceID, string verificationToken)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = dbContext.Devices.Find(deviceID);
        if (device != null)
        {
            // Never overwrite an established token: agents must not be able to
            // rotate the shared secret (F-01). Mirrors AgentHub.SetServerVerificationToken.
            if (!string.IsNullOrEmpty(device.ServerVerificationToken))
            {
                _logger.LogWarning("Refusing to overwrite established verification token for device {DeviceId}.", deviceID);
                return;
            }

            device.ServerVerificationToken = verificationToken;
            dbContext.SaveChanges();
        }
    }

    private static string HashEnrollmentSecret(string secret)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    public async Task<Result<(Device Device, string EnrollmentSecret)>> IssueDeviceEnrollmentSecret(string deviceId, string organizationId, DateTimeOffset? graceUntil = null)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(organizationId))
        {
            return Result.Fail<(Device, string)>("Device ID and organization are required.");
        }

        var secret = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var secretHash = HashEnrollmentSecret(secret);

        using var dbContext = _appDbFactory.GetContext();
        var device = await dbContext.Devices.FindAsync(deviceId);
        if (device is null)
        {
            device = new Device
            {
                ID = deviceId,
                OrganizationID = organizationId,
                EnrollmentSecretHash = secretHash,
                EnrollmentGraceUntil = graceUntil
            };
            dbContext.Devices.Add(device);
        }
        else
        {
            if (!string.Equals(device.OrganizationID, organizationId, StringComparison.OrdinalIgnoreCase))
            {
                return Result.Fail<(Device, string)>("Device is registered to a different organization.");
            }

            if (!string.IsNullOrWhiteSpace(device.ServerVerificationToken))
            {
                return Result.Fail<(Device, string)>("Device already has an established verification token; enrolment is complete.");
            }

            device.EnrollmentSecretHash = secretHash;
            if (graceUntil.HasValue)
            {
                device.EnrollmentGraceUntil = graceUntil;
            }
        }

        await dbContext.SaveChangesAsync();
        return Result.Ok((device, secret));
    }

    public async Task RecordPendingDeviceRequest(DeviceClientDto device, string? sourceIp, string reason)
    {
        try
        {
            using var dbContext = _appDbFactory.GetContext();

            // Rate-limit: at most one row per (claimed device, source) per 10 minutes;
            // repeated attempts just bump counters on the existing row (F-01).
            var windowStart = DateTimeOffset.UtcNow.AddMinutes(-10);
            var existing = await dbContext.PendingDeviceRequests.FirstOrDefaultAsync(p =>
                p.Status == "Pending" &&
                p.ClaimedDeviceID == device.ID &&
                p.SourceIP == sourceIp &&
                p.LastSeenAt >= windowStart);

            if (existing is not null)
            {
                existing.LastSeenAt = DateTimeOffset.UtcNow;
                existing.AttemptCount++;
                await dbContext.SaveChangesAsync();
                return;
            }

            dbContext.PendingDeviceRequests.Add(new PendingDeviceRequest
            {
                ClaimedDeviceID = device.ID,
                ClaimedOrganizationID = device.OrganizationID,
                DeviceName = device.DeviceName,
                Manufacturer = device.Manufacturer,
                SerialNumber = device.SerialNumber,
                Platform = device.Platform,
                SourceIP = sourceIp,
                Reason = reason is { Length: > 500 } ? reason[..500] : reason,
                FirstSeenAt = DateTimeOffset.UtcNow,
                LastSeenAt = DateTimeOffset.UtcNow,
                AttemptCount = 1,
                Status = "Pending"
            });
            await dbContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Telemetry only — never let pending-request bookkeeping fail enrolment.
            _logger.LogDebug(ex, "Failed to record pending device request for claimed device {DeviceId}.", device.ID);
        }
    }

    public async Task<PendingDeviceRequest[]> GetPendingDeviceRequests(string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();
        return await dbContext.PendingDeviceRequests
            .Where(p => p.Status == "Pending" && p.ClaimedOrganizationID == organizationId)
            .OrderByDescending(p => p.LastSeenAt)
            .ToArrayAsync();
    }

    public async Task<Result<(Device Device, string EnrollmentSecret)>> ApprovePendingDeviceRequest(string pendingRequestId, string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();
        var pending = await dbContext.PendingDeviceRequests.FindAsync(pendingRequestId);
        if (pending is null || pending.Status != "Pending" ||
            string.IsNullOrWhiteSpace(pending.ClaimedDeviceID) ||
            string.IsNullOrWhiteSpace(pending.ClaimedOrganizationID) ||
            !string.Equals(pending.ClaimedOrganizationID, organizationId, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Fail<(Device, string)>("Pending request not found.");
        }

        var issued = await IssueDeviceEnrollmentSecret(
            pending.ClaimedDeviceID,
            pending.ClaimedOrganizationID,
            DateTimeOffset.UtcNow.AddHours(24));
        if (!issued.IsSuccess)
        {
            return issued;
        }

        var approvedDevice = await dbContext.Devices.FindAsync(pending.ClaimedDeviceID);
        if (approvedDevice is not null)
        {
            if (string.IsNullOrWhiteSpace(approvedDevice.DeviceName) && !string.IsNullOrWhiteSpace(pending.DeviceName))
            {
                approvedDevice.DeviceName = pending.DeviceName;
            }
            if (string.IsNullOrWhiteSpace(approvedDevice.Manufacturer) && !string.IsNullOrWhiteSpace(pending.Manufacturer))
            {
                approvedDevice.Manufacturer = pending.Manufacturer;
            }
            if (string.IsNullOrWhiteSpace(approvedDevice.SerialNumber) && !string.IsNullOrWhiteSpace(pending.SerialNumber))
            {
                approvedDevice.SerialNumber = pending.SerialNumber;
            }
            if (approvedDevice.Platform == default && pending.Platform != default)
            {
                approvedDevice.Platform = pending.Platform;
            }
        }

        pending.Status = "Approved";
        await dbContext.SaveChangesAsync();
        return issued;
    }

    public async Task<Result> DismissPendingDeviceRequest(string pendingRequestId, string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();
        var pending = await dbContext.PendingDeviceRequests.FindAsync(pendingRequestId);
        if (pending is null ||
            !string.Equals(pending.ClaimedOrganizationID, organizationId, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Fail("Pending request not found.");
        }

        pending.Status = "Dismissed";
        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<bool> TempPasswordSignIn(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return false;
        }

        using var dbContext = _appDbFactory.GetContext();
        var user = await dbContext.Users
            .FirstOrDefaultAsync(x => x.UserName == email || x.Email == email);

        if (user is null || string.IsNullOrEmpty(user.TempPassword))
        {
            return false;
        }

        if (user.LockoutEnabled && user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow)
        {
            return false;
        }

        if (user.TempPasswordExpiresAt.HasValue && user.TempPasswordExpiresAt.Value < DateTimeOffset.UtcNow)
        {
            return false;
        }

        bool isMatch;
        if (user.TempPassword.StartsWith("AQAAAA", StringComparison.Ordinal))
        {
            var hasher = new PasswordHasher<ZepwireUser>();
            isMatch = hasher.VerifyHashedPassword(user, user.TempPassword, password) != PasswordVerificationResult.Failed;
        }
        else
        {
            var a = System.Text.Encoding.UTF8.GetBytes(user.TempPassword);
            var b = System.Text.Encoding.UTF8.GetBytes(password);
            isMatch = a.Length == b.Length && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(a, b);
        }

        if (!isMatch)
        {
            user.AccessFailedCount++;
            if (user.AccessFailedCount >= 5)
            {
                user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            }
            await dbContext.SaveChangesAsync();
            return false;
        }

        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.TempPassword = string.Empty;
        user.TempPasswordExpiresAt = null;
        await dbContext.SaveChangesAsync();
        return true;
    }

    public Task UpdateBrandingInfo(
        string organizationId,
        string? productName,
        byte[]? iconBytes)
    {
        return UpdateBrandingInfo(organizationId, productName, iconBytes, null, null);
    }

    public async Task UpdateBrandingInfo(
        string organizationId,
        string? productName,
        byte[]? iconBytes,
        string? primaryColor = null,
        string? secondaryColor = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations
            .Include(x => x.BrandingInfo)
            .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (organization is null)
        {
            return;
        }

        organization.BrandingInfo ??= new BrandingInfo { OrganizationId = organizationId };

        if (!string.IsNullOrWhiteSpace(productName))
        {
            var trimmedProduct = productName.Trim();
            organization.BrandingInfo.Product = trimmedProduct.Length > 25
                ? trimmedProduct[..25]
                : trimmedProduct;
        }

        if (iconBytes is not null && iconBytes.Length > 0)
        {
            organization.BrandingInfo.Icon = iconBytes;
        }

        if (!string.IsNullOrWhiteSpace(primaryColor))
        {
            var trimmedPrimary = primaryColor.Trim();
            organization.BrandingInfo.PrimaryColor = trimmedPrimary.Length > 7
                ? trimmedPrimary[..7]
                : trimmedPrimary;
        }

        if (!string.IsNullOrWhiteSpace(secondaryColor))
        {
            var trimmedSecondary = secondaryColor.Trim();
            organization.BrandingInfo.SecondaryColor = trimmedSecondary.Length > 7
                ? trimmedSecondary[..7]
                : trimmedSecondary;
        }

        await dbContext.SaveChangesAsync();
    }

    public async Task UpdateDevice(string deviceId, string? tag, string? alias, string? deviceGroupId, string? notes)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = await dbContext.Devices
            .Include(x => x.DeviceGroup)
            .FirstOrDefaultAsync(x => x.ID == deviceId);

        if (device is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(deviceGroupId))
        {
            device.DeviceGroup?.Devices?.RemoveAll(x => x.ID == deviceId);
            device.DeviceGroup = null;
            device.DeviceGroupID = null;
        }
        else
        {
            device.DeviceGroupID = deviceGroupId;
        }

        device.Tags = tag;
        device.Alias = alias;
        device.Notes = notes;
        await dbContext.SaveChangesAsync();
    }

    public async Task<Result<Device>> UpdateDevice(DeviceSetupOptions deviceOptions, string organizationId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = await dbContext.Devices
            .Include(x => x.DeviceGroup)
            .FirstOrDefaultAsync(x => x.ID == deviceOptions.DeviceID);
        if (device == null || device.OrganizationID != organizationId)
        {
            return Result.Fail<Device>("Device not found.");
        }

        var oldGroupName = device.DeviceGroup?.Name ?? string.Empty;
        var oldAlias = device.Alias ?? string.Empty;
        var deviceLabel = !string.IsNullOrWhiteSpace(device.DeviceName) ? device.DeviceName : device.ID;

        var group = !string.IsNullOrWhiteSpace(deviceOptions.DeviceGroupName)
            ? await dbContext.DeviceGroups.FirstOrDefaultAsync(x =>
                x.Name.ToLower() == $"{deviceOptions.DeviceGroupName}".ToLower() &&
                x.OrganizationID == device.OrganizationID)
            : null;
        device.DeviceGroup = group;
        device.DeviceGroupID = group?.ID;

        if (deviceOptions.DeviceAlias != null)
        {
            device.Alias = deviceOptions.DeviceAlias;
        }

        var newGroupName = group?.Name ?? string.Empty;
        if (!string.Equals(oldGroupName, newGroupName, StringComparison.OrdinalIgnoreCase))
        {
            var groupText = string.IsNullOrWhiteSpace(newGroupName)
                ? $"Removed device {deviceLabel} from group '{oldGroupName}'"
                : $"Assigned device {deviceLabel} to group '{newGroupName}'";
            dbContext.Activities.Add(new Activity
            {
                OrganizationID = device.OrganizationID,
                EntityName = deviceLabel,
                Type = Zepwire.Shared.ActivityTypes.Assignment,
                Text = groupText,
                StatusLabel = string.IsNullOrWhiteSpace(newGroupName) ? "Unassigned" : "Assigned",
                ActorName = "IT Admin",
                CreatedAt = DateTime.UtcNow
            });
        }

        if (deviceOptions.DeviceAlias != null &&
            !string.Equals(oldAlias, deviceOptions.DeviceAlias, StringComparison.OrdinalIgnoreCase))
        {
            dbContext.Activities.Add(new Activity
            {
                OrganizationID = device.OrganizationID,
                EntityName = deviceLabel,
                Type = "maintenance",
                Text = $"Updated device model/alias to '{deviceOptions.DeviceAlias}' on {deviceLabel}",
                StatusLabel = "Updated",
                ActorName = "IT Admin",
                CreatedAt = DateTime.UtcNow
            });
        }

        await dbContext.SaveChangesAsync();
        return Result.Ok(device);
    }

    public async Task<Result> UpdateOrganizationName(string orgId, string newName)
    {
        using var dbContext = _appDbFactory.GetContext();

        var org = await dbContext.Organizations.FirstOrDefaultAsync(x => x.ID == orgId);

        if (org is null)
        {
            return Result.Fail("Organization not found.");
        }
        
        org.OrganizationName = newName;
        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task UpdateTags(string deviceID, string tags)
    {
        using var dbContext = _appDbFactory.GetContext();

        var device = await dbContext.Devices.FindAsync(deviceID);
        if (device == null)
        {
            return;
        }

        device.Tags = tags;
        await dbContext.SaveChangesAsync();
    }

    public async Task<Result> UpdateUserOptions(string userName, ZepwireUserOptions options)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName);

        if (user is null)
        {
            return Result.Fail("User not found.");
        }
        user.UserOptions = options;
        await dbContext.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<bool> ValidateApiKey(string keyId, string apiSecret, string requestPath, string remoteIP)
    {
        using var dbContext = _appDbFactory.GetContext();

        var hasher = new PasswordHasher<string>();
        var token = await dbContext.ApiTokens.FirstOrDefaultAsync(x => x.ID == keyId);

        var isNotExpired = token is not null && (!token.ExpiresAt.HasValue || token.ExpiresAt.Value > DateTimeOffset.UtcNow);
        var isValid =
            isNotExpired &&
            !string.IsNullOrWhiteSpace(token?.Secret) &&
            hasher.VerifyHashedPassword(string.Empty, token.Secret, apiSecret) != PasswordVerificationResult.Failed;

        if (isValid && token is not null)
        {
            token.LastUsed = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync();
        }

        _logger.LogInformation(
            "API token used.  Token: {keyId}.  Path: {requestPath}.  Validated: {isValid}.  Remote IP: {remoteIP}",
            keyId,
            requestPath,
            isValid,
            remoteIP);

        return isValid;
    }

    private async Task<string> AddSharedFileImpl(
        string fileName,
        byte[] fileContents,
        string contentType,
        string organizationId)
    {
        // Shared files must always be organization-stamped; a null organization
        // would bypass tenant isolation on download (F-04). Fail closed.
        if (string.IsNullOrWhiteSpace(organizationId))
        {
            throw new ArgumentException("Organization ID is required for shared files.", nameof(organizationId));
        }

        var settings = await GetSettings();
        using var dbContext = _appDbFactory.GetContext();

        var expirationDate = DateTimeOffset.Now.AddDays(-settings.DataRetentionInDays);
        var expiredFiles = dbContext.SharedFiles.Where(x => x.Timestamp < expirationDate).ToList();
        foreach (var expiredFile in expiredFiles)
        {
            await _objectStorageService.DeleteAsync(BuildStorageKey(expiredFile));
        }
        dbContext.RemoveRange(expiredFiles);

        var sharedFile = new SharedFile()
        {
            ID = Guid.NewGuid().ToString(),
            FileName = fileName,
            ContentType = contentType,
            OrganizationID = string.IsNullOrEmpty(organizationId) ? null : organizationId
        };

        await _objectStorageService.UploadAsync(
            BuildStorageKey(sharedFile),
            fileContents);

        dbContext.SharedFiles.Add(sharedFile);

        await dbContext.SaveChangesAsync();
        return sharedFile.ID;
    }

    public async Task<byte[]?> GetSharedFileContents(string fileId)
    {
        using var dbContext = _appDbFactory.GetContext();

        var file = await dbContext.SharedFiles.FindAsync(fileId);
        if (file is null)
        {
            return null;
        }

        var contents = await _objectStorageService.DownloadAsync(BuildStorageKey(file));
        return contents ?? file.FileContents;
    }

    private string BuildStorageKey(SharedFile file)
    {
        var orgSegment = string.IsNullOrWhiteSpace(file.OrganizationID)
            ? "shared"
            : file.OrganizationID;
        return $"{orgSegment}/{file.ID}";
    }

    private string[] FilterUsersByDevicePermissionInternal(AppDb dbContext, IEnumerable<string> userIDs, string deviceID)
    {
        var device = dbContext.Devices
             .Include(x => x.DeviceGroup)
             .ThenInclude(x => x!.Users)
             .FirstOrDefault(x => x.ID == deviceID);

        if (device is null)
        {
            return Array.Empty<string>();
        }

        var orgUsers = dbContext.Users
            .Where(user =>
                user.OrganizationID == device.OrganizationID &&
                userIDs.Contains(user.Id));

        if (string.IsNullOrWhiteSpace(device.DeviceGroupID))
        {
            return orgUsers
                .Select(x => x.Id)
                .ToArray();
        }

        var allowedUsers = device?.DeviceGroup?.Users?.Select(x => x.Id) ?? Array.Empty<string>();

        return orgUsers
            .Where(user =>
                user.IsAdministrator ||
                allowedUsers.Contains(user.Id)
            )
            .Select(x => x.Id)
            .ToArray();
    }

    private readonly SemaphoreSlim _rolesLock = new(1, 1);

    public async Task<RolePermissionConfig> GetRolePermissions()
    {
        await _rolesLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var record = await dbContext.KeyValueRecords.FindAsync(RolePermissionConfig.DbKey);
            if (record is null)
            {
                var defaults = new RolePermissionConfig();
                record = new()
                {
                    Key = RolePermissionConfig.DbKey,
                    Value = System.Text.Json.JsonSerializer.Serialize(defaults)
                };
                await dbContext.KeyValueRecords.AddAsync(record);
                await dbContext.SaveChangesAsync();
                return defaults;
            }
            var config = System.Text.Json.JsonSerializer.Deserialize<RolePermissionConfig>(record.Value ?? "{}") ?? new();
            bool modified = false;

            // Sanitize existing DB config to remove global server permissions
            foreach (var kvp in config.Permissions)
            {
                if (kvp.Value.Contains("server-logs")) { kvp.Value.Remove("server-logs"); modified = true; }
                if (kvp.Value.Contains("server-config")) { kvp.Value.Remove("server-config"); modified = true; }
            }

            if (modified)
            {
                record.Value = System.Text.Json.JsonSerializer.Serialize(config);
                await dbContext.SaveChangesAsync();
            }

            return config;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting role permissions.");
            return new();
        }
        finally
        {
            _rolesLock.Release();
        }
    }

    public async Task SaveRolePermissions(RolePermissionConfig config)
    {
        await _rolesLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var record = await dbContext.KeyValueRecords.FindAsync(RolePermissionConfig.DbKey);
            if (record is null)
            {
                record = new() { Key = RolePermissionConfig.DbKey };
                await dbContext.KeyValueRecords.AddAsync(record);
            }
            record.Value = System.Text.Json.JsonSerializer.Serialize(config);
            await dbContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving role permissions.");
        }
        finally
        {
            _rolesLock.Release();
        }
    }

    private static Guid DeriveOrgConfigKey(string orgId)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"org_cfg_{orgId}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    private static Guid DeriveLegacyMd5OrgConfigKey(string orgId)
    {
        using var md5 = System.Security.Cryptography.MD5.Create();
        var hash = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes($"org_cfg_{orgId}"));
        return new Guid(hash);
    }

    public async Task<OrganizationConfig> GetOrganizationConfig(string orgId)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return new OrganizationConfig();
        try
        {
            var key = DeriveOrgConfigKey(orgId);

            using var dbContext = _appDbFactory.GetContext();
            var record = await dbContext.KeyValueRecords.FindAsync(key);
            if (record == null || string.IsNullOrWhiteSpace(record.Value))
            {
                // Read fallback for existing DB rows keyed with legacy MD5 derivation.
                var legacyKey = DeriveLegacyMd5OrgConfigKey(orgId);
                record = await dbContext.KeyValueRecords.FindAsync(legacyKey);
                if (record == null || string.IsNullOrWhiteSpace(record.Value))
                {
                    return new OrganizationConfig();
                }
            }
            var orgConfig = JsonSerializer.Deserialize<OrganizationConfig>(record.Value) ?? new OrganizationConfig();
            if (!string.IsNullOrEmpty(orgConfig.P2PHmacKey))
            {
                var secretProtection = _serviceProvider?.GetService<ISecretProtectionService>() ?? SecretProtectionService.Fallback;
                orgConfig.P2PHmacKey = secretProtection.Unprotect(orgConfig.P2PHmacKey);
            }
            return orgConfig;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving organization config.");
            return new OrganizationConfig();
        }
    }

    public async Task SaveOrganizationConfig(string orgId, OrganizationConfig config)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return;
        try
        {
            var key = DeriveOrgConfigKey(orgId);

            using var dbContext = _appDbFactory.GetContext();
            var secretProtection = _serviceProvider?.GetService<ISecretProtectionService>() ?? SecretProtectionService.Fallback;
            var serializedJson = JsonSerializer.Serialize(config);
            var configToPersist = JsonSerializer.Deserialize<OrganizationConfig>(serializedJson) ?? new OrganizationConfig();
            if (!string.IsNullOrEmpty(configToPersist.P2PHmacKey))
            {
                configToPersist.P2PHmacKey = secretProtection.Protect(configToPersist.P2PHmacKey);
            }
            var persistedJson = JsonSerializer.Serialize(configToPersist);
            var record = await dbContext.KeyValueRecords.FindAsync(key);
            if (record == null)
            {
                record = new KeyValueRecord { Key = key, Value = persistedJson };
                await dbContext.KeyValueRecords.AddAsync(record);
            }
            else
            {
                record.Value = persistedJson;
            }
            await dbContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving organization config for {orgId}", orgId);
        }
    }

    private static Guid DeriveScopedKey(string scope, string id)
    {
        var inputBytes = Encoding.UTF8.GetBytes($"Zepwire:{scope}:{id}");
        var hash = System.Security.Cryptography.SHA256.HashData(inputBytes).Take(16).ToArray();
        return new Guid(hash);
    }

    public async Task<List<AuthenticationPolicy>> GetOrgAuthPolicies(string orgId)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return [];
        try
        {
            var key = DeriveScopedKey("AuthPolicies", orgId);
            using var dbContext = _appDbFactory.GetContext();
            var record = await dbContext.KeyValueRecords.FindAsync(key);
            if (record != null && !string.IsNullOrWhiteSpace(record.Value))
            {
                var list = JsonSerializer.Deserialize<List<AuthenticationPolicy>>(record.Value);
                if (list != null && list.Count > 0)
                {
                    return list;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving auth policies.");
        }

        var orgConfig = await GetOrganizationConfig(orgId);
        return
        [
            new AuthenticationPolicy
            {
                Id = "default",
                OrganizationID = orgId,
                Name = "Default Organization Policy",
                Description = "Baseline authentication policy for organization members.",
                IsDefault = true,
                Require2FA = orgConfig.Require2FA,
                AllowAuthenticatorApp = true,
                AllowEmailOtp = true,
                AllowPasskey = true,
                AllowSelfService2FAReset = false,
                RememberDeviceDays = 30
            }
        ];
    }

    public async Task SaveOrgAuthPolicies(string orgId, List<AuthenticationPolicy> policies)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return;
        try
        {
            var key = DeriveScopedKey("AuthPolicies", orgId);
            using var dbContext = _appDbFactory.GetContext();
            var json = JsonSerializer.Serialize(policies);
            var record = await dbContext.KeyValueRecords.FindAsync(key);
            if (record == null)
            {
                record = new KeyValueRecord { Key = key, Value = json };
                await dbContext.KeyValueRecords.AddAsync(record);
            }
            else
            {
                record.Value = json;
            }
            await dbContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving auth policies for {orgId}", orgId);
        }
    }

    public async Task<UserAuthPreferences> GetUserAuthPreferences(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return new UserAuthPreferences();
        try
        {
            var key = DeriveScopedKey("UserAuthPrefs", userId);
            using var dbContext = _appDbFactory.GetContext();
            var record = await dbContext.KeyValueRecords.FindAsync(key);
            if (record != null && !string.IsNullOrWhiteSpace(record.Value))
            {
                return JsonSerializer.Deserialize<UserAuthPreferences>(record.Value) ?? new UserAuthPreferences();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving user auth prefs for {userId}", userId);
        }
        return new UserAuthPreferences();
    }

    public async Task SaveUserAuthPreferences(string userId, UserAuthPreferences prefs)
    {
        if (string.IsNullOrWhiteSpace(userId)) return;
        try
        {
            var key = DeriveScopedKey("UserAuthPrefs", userId);
            using var dbContext = _appDbFactory.GetContext();
            var json = JsonSerializer.Serialize(prefs);
            var record = await dbContext.KeyValueRecords.FindAsync(key);
            if (record == null)
            {
                record = new KeyValueRecord { Key = key, Value = json };
                await dbContext.KeyValueRecords.AddAsync(record);
            }
            else
            {
                record.Value = json;
            }
            await dbContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving user auth prefs for {userId}", userId);
        }
    }

    public async Task<AuthenticationPolicy> GetEffectiveAuthPolicy(string orgId, string? userId)
    {
        var policies = await GetOrgAuthPolicies(orgId);
        if (!string.IsNullOrWhiteSpace(userId))
        {
            var prefs = await GetUserAuthPreferences(userId);
            if (!string.IsNullOrWhiteSpace(prefs.AuthPolicyId))
            {
                var assigned = policies.FirstOrDefault(p => p.Id == prefs.AuthPolicyId);
                if (assigned != null) return assigned;
            }
        }
        return policies.FirstOrDefault(p => p.IsDefault) ?? policies.First();
    }

    private static readonly Guid EnrollmentTokenRegistryKey = DeriveScopedKey("EnrollmentTokenRegistry", "v1");
    private static readonly SemaphoreSlim _enrollmentTokenLock = new(1, 1);

    private static string HashEnrollmentToken(string plaintext)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private async Task<List<EnrollmentToken>> LoadAllEnrollmentTokensAsync(AppDb dbContext)
    {
        var record = await dbContext.KeyValueRecords.FindAsync(EnrollmentTokenRegistryKey);
        if (record == null || string.IsNullOrWhiteSpace(record.Value))
        {
            return [];
        }
        try
        {
            return JsonSerializer.Deserialize<List<EnrollmentToken>>(record.Value) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private async Task SaveAllEnrollmentTokensAsync(AppDb dbContext, List<EnrollmentToken> tokens)
    {
        var json = JsonSerializer.Serialize(tokens);
        var record = await dbContext.KeyValueRecords.FindAsync(EnrollmentTokenRegistryKey);
        if (record == null)
        {
            await dbContext.KeyValueRecords.AddAsync(new KeyValueRecord { Key = EnrollmentTokenRegistryKey, Value = json });
        }
        else
        {
            record.Value = json;
        }
        await dbContext.SaveChangesAsync();
    }

    private static EnrollmentTokenSummaryDto ToSummary(EnrollmentToken t) => new()
    {
        Id = t.Id,
        OrganizationID = t.OrganizationID,
        Label = t.Label,
        DefaultDeviceGroupId = t.DefaultDeviceGroupId,
        TokenPrefix = t.TokenPrefix,
        ExpiresAt = t.ExpiresAt,
        MaxUses = t.MaxUses,
        UsedCount = t.UsedCount,
        IsRevoked = t.IsRevoked,
        CanReveal = !t.IsRevoked && !string.IsNullOrEmpty(t.EncryptedToken) && (!t.ExpiresAt.HasValue || t.ExpiresAt.Value > DateTimeOffset.UtcNow),
        CreatedAt = t.CreatedAt,
        CreatedBy = t.CreatedBy
    };

    public async Task<List<EnrollmentTokenSummaryDto>> GetEnrollmentTokens(string orgId)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return [];
        using var dbContext = _appDbFactory.GetContext();
        var all = await LoadAllEnrollmentTokensAsync(dbContext);
        return all
            .Where(t => string.Equals(t.OrganizationID, orgId, StringComparison.Ordinal))
            .OrderByDescending(t => t.CreatedAt)
            .Select(ToSummary)
            .ToList();
    }

    public async Task<(EnrollmentTokenSummaryDto Summary, string PlaintextToken)> CreateEnrollmentToken(
        string orgId,
        string label,
        string? defaultDeviceGroupId,
        DateTimeOffset? expiresAt,
        int? maxUses,
        string createdBy)
    {
        var raw = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var plaintext = $"zep_enr_{raw}";
        var token = new EnrollmentToken
        {
            Id = Guid.NewGuid().ToString(),
            OrganizationID = orgId,
            Label = string.IsNullOrWhiteSpace(label) ? "Reusable Installer Token" : label.Trim(),
            DefaultDeviceGroupId = string.IsNullOrWhiteSpace(defaultDeviceGroupId) ? null : defaultDeviceGroupId.Trim(),
            TokenHash = HashEnrollmentToken(plaintext),
            TokenPrefix = plaintext[..Math.Min(16, plaintext.Length)],
            ExpiresAt = expiresAt,
            MaxUses = maxUses is > 0 ? maxUses : null,
            UsedCount = 0,
            IsRevoked = false,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = createdBy
        };

        await _enrollmentTokenLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var all = await LoadAllEnrollmentTokensAsync(dbContext);
            all.Add(token);
            await SaveAllEnrollmentTokensAsync(dbContext, all);
        }
        finally
        {
            _enrollmentTokenLock.Release();
        }

        return (ToSummary(token), plaintext);
    }

    public async Task<bool> RevokeEnrollmentToken(string orgId, string tokenId)
    {
        await _enrollmentTokenLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var all = await LoadAllEnrollmentTokensAsync(dbContext);
            var target = all.FirstOrDefault(t =>
                string.Equals(t.Id, tokenId, StringComparison.Ordinal) &&
                string.Equals(t.OrganizationID, orgId, StringComparison.Ordinal));
            if (target == null) return false;
            target.IsRevoked = true;
            target.EncryptedToken = null;
            await SaveAllEnrollmentTokensAsync(dbContext, all);
            return true;
        }
        finally
        {
            _enrollmentTokenLock.Release();
        }
    }

    public async Task<bool> DeleteEnrollmentToken(string orgId, string tokenId)
    {
        await _enrollmentTokenLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var all = await LoadAllEnrollmentTokensAsync(dbContext);
            var target = all.FirstOrDefault(t =>
                string.Equals(t.Id, tokenId, StringComparison.Ordinal) &&
                string.Equals(t.OrganizationID, orgId, StringComparison.Ordinal) &&
                t.IsRevoked);
            if (target == null) return false;
            all.Remove(target);
            await SaveAllEnrollmentTokensAsync(dbContext, all);
            return true;
        }
        finally
        {
            _enrollmentTokenLock.Release();
        }
    }

    public async Task<EnrollmentToken?> GetEnrollmentTokenById(string orgId, string tokenId)
    {
        if (string.IsNullOrWhiteSpace(orgId) || string.IsNullOrWhiteSpace(tokenId)) return null;
        using var dbContext = _appDbFactory.GetContext();
        var all = await LoadAllEnrollmentTokensAsync(dbContext);
        return all.FirstOrDefault(t =>
            string.Equals(t.Id, tokenId, StringComparison.Ordinal) &&
            string.Equals(t.OrganizationID, orgId, StringComparison.Ordinal));
    }

    public async Task SetEnrollmentTokenEncrypted(string orgId, string tokenId, string encryptedToken)
    {
        await _enrollmentTokenLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var all = await LoadAllEnrollmentTokensAsync(dbContext);
            var target = all.FirstOrDefault(t =>
                string.Equals(t.Id, tokenId, StringComparison.Ordinal) &&
                string.Equals(t.OrganizationID, orgId, StringComparison.Ordinal));
            if (target == null) return;
            target.EncryptedToken = encryptedToken;
            await SaveAllEnrollmentTokensAsync(dbContext, all);
        }
        finally
        {
            _enrollmentTokenLock.Release();
        }
    }

    public async Task<Result<EnrollmentToken>> ValidateEnrollmentTokenAsync(string plaintextToken)
    {
        if (string.IsNullOrWhiteSpace(plaintextToken))
        {
            return Result.Fail<EnrollmentToken>("Enrollment token is required.");
        }

        var candidateHashBytes = Encoding.UTF8.GetBytes(HashEnrollmentToken(plaintextToken.Trim()));
        await _enrollmentTokenLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var all = await LoadAllEnrollmentTokensAsync(dbContext);
            EnrollmentToken? matched = null;
            foreach (var t in all)
            {
                var storedBytes = Encoding.UTF8.GetBytes(t.TokenHash ?? string.Empty);
                if (storedBytes.Length == candidateHashBytes.Length &&
                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(storedBytes, candidateHashBytes))
                {
                    matched = t;
                    break;
                }
            }

            if (matched == null)
            {
                return Result.Fail<EnrollmentToken>("Invalid enrollment token.");
            }
            if (matched.IsRevoked)
            {
                return Result.Fail<EnrollmentToken>("Enrollment token has been revoked.");
            }
            if (matched.ExpiresAt.HasValue && matched.ExpiresAt.Value <= DateTimeOffset.UtcNow)
            {
                return Result.Fail<EnrollmentToken>("Enrollment token has expired.");
            }
            if (matched.MaxUses.HasValue && matched.UsedCount >= matched.MaxUses.Value)
            {
                return Result.Fail<EnrollmentToken>("Enrollment token has reached its maximum device limit.");
            }

            return Result.Ok(matched);
        }
        finally
        {
            _enrollmentTokenLock.Release();
        }
    }

    public async Task IncrementEnrollmentTokenUsageAsync(string tokenId)
    {
        if (string.IsNullOrWhiteSpace(tokenId))
        {
            return;
        }

        await _enrollmentTokenLock.WaitAsync();
        try
        {
            using var dbContext = _appDbFactory.GetContext();
            var all = await LoadAllEnrollmentTokensAsync(dbContext);
            var matched = all.FirstOrDefault(t => string.Equals(t.Id, tokenId, StringComparison.OrdinalIgnoreCase));
            if (matched != null)
            {
                matched.UsedCount += 1;
                await SaveAllEnrollmentTokensAsync(dbContext, all);
            }
        }
        finally
        {
            _enrollmentTokenLock.Release();
        }
    }

    public async Task<string> GetOrgAssetMetadataJson(string orgId)
    {
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return "{\"overrides\":{},\"manualAssets\":[],\"groups\":[]}";
        }
        var key = DeriveScopedKey("OrgAssetMetadata", orgId);
        using var dbContext = _appDbFactory.GetContext();
        var record = await dbContext.KeyValueRecords.FindAsync(key);
        if (record == null || string.IsNullOrWhiteSpace(record.Value))
        {
            return "{\"overrides\":{},\"manualAssets\":[],\"groups\":[]}";
        }
        return record.Value;
    }

    public async Task SaveOrgAssetMetadataJson(string orgId, string json)
    {
        if (string.IsNullOrWhiteSpace(orgId)) return;
        var key = DeriveScopedKey("OrgAssetMetadata", orgId);
        using var dbContext = _appDbFactory.GetContext();
        var record = await dbContext.KeyValueRecords.FindAsync(key);
        if (record == null)
        {
            await dbContext.KeyValueRecords.AddAsync(new KeyValueRecord { Key = key, Value = json });
        }
        else
        {
            record.Value = json;
        }
        await dbContext.SaveChangesAsync();
    }

    public async Task<MultiOrgOverviewDto> GetMultiOrgOverview(string? callerOrgId = null, bool isServerAdmin = false)
    {
        using var dbContext = _appDbFactory.GetContext();
        var settings = await GetSettings();

        // Strict Tenant Privacy Rule:
        // Multi-Org Workspace Switcher and Client Workspaces Management Hub are ONLY enabled for genuine MSP Partner Accounts.
        // Server Admins operate within their own root workspace and inspect all registered tenants via the dedicated "Tenants Directory" tab.
        var callerOrg = !string.IsNullOrWhiteSpace(callerOrgId)
            ? await dbContext.Organizations.FirstOrDefaultAsync(o => o.ID == callerOrgId)
            : null;

        var isCallerMsp = callerOrg != null && callerOrg.IsMspAccount && string.IsNullOrEmpty(callerOrg.ParentOrganizationId);

        if (!isCallerMsp)
        {
            // Non-MSP account (including Server Admin default org): Disable multi-org switcher & hub
            return new MultiOrgOverviewDto
            {
                Organizations = new List<OrganizationSummaryDto>(),
                MaxOrgCount = 1,
                CurrentOrgCount = 1,
                IsMultiOrgEnabled = false
            };
        }

        // Return ONLY caller's own root MSP organization + child client workspaces created under this MSP
        var orgs = await dbContext.Organizations
            .AsNoTracking()
            .Include(x => x.Devices)
            .Include(x => x.ZepwireUsers)
            .Where(x => x.ID == callerOrgId || x.ParentOrganizationId == callerOrgId)
            .ToListAsync();

        var list = orgs.Select(o => new OrganizationSummaryDto
        {
            Id = o.ID,
            Name = string.IsNullOrWhiteSpace(o.OrganizationName) ? "Default Workspace" : o.OrganizationName,
            IsDefault = o.IsDefaultOrganization,
            DeviceCount = o.Devices.Count,
            UserCount = o.ZepwireUsers.Count
        }).ToList();

        return new MultiOrgOverviewDto
        {
            Organizations = list,
            MaxOrgCount = settings.MaxOrganizationCount,
            CurrentOrgCount = list.Count,
            IsMultiOrgEnabled = settings.MaxOrganizationCount > 1
        };
    }

    public async Task<Result<Organization>> CreateOrganization(string name, string? parentOrgId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Fail<Organization>("Organization name cannot be empty.");
        }

        using var dbContext = _appDbFactory.GetContext();
        var settings = await GetSettings();
        var currentCount = await dbContext.Organizations.CountAsync();

        if (currentCount >= settings.MaxOrganizationCount)
        {
            return Result.Fail<Organization>($"Maximum organization limit ({settings.MaxOrganizationCount}) reached for this server.");
        }

        var newOrg = new Organization
        {
            OrganizationName = name.Trim(),
            IsDefaultOrganization = currentCount == 0,
            ParentOrganizationId = parentOrgId
        };

        await dbContext.Organizations.AddAsync(newOrg);

        // Add default device group for this tenant
        var defaultGroup = new DeviceGroup
        {
            Name = "Default Group",
            Organization = newOrg
        };
        await dbContext.DeviceGroups.AddAsync(defaultGroup);

        await dbContext.SaveChangesAsync();
        return Result.Ok(newOrg);
    }

    public async Task<ServerTenantsDirectoryDto> GetServerTenantsDirectory()
    {
        using var dbContext = _appDbFactory.GetContext();

        var allOrgs = await dbContext.Organizations
            .AsNoTracking()
            .Include(x => x.Devices)
            .Include(x => x.ZepwireUsers)
            .ToListAsync();

        var rootOrgs = allOrgs.Where(x => string.IsNullOrEmpty(x.ParentOrganizationId)).ToList();
        var childOrgs = allOrgs.Where(x => !string.IsNullOrEmpty(x.ParentOrganizationId)).ToList();

        var totalDevices = allOrgs.Sum(x => x.Devices.Count);
        var totalUsers = allOrgs.Sum(x => x.ZepwireUsers.Count);

        var tenantsList = new List<RootTenantDetailDto>();

        foreach (var root in rootOrgs)
        {
            var children = childOrgs
                .Where(c => c.ParentOrganizationId == root.ID)
                .Select(c => new ChildTenantDetailDto
                {
                    Id = c.ID,
                    Name = string.IsNullOrWhiteSpace(c.OrganizationName) ? "Child Workspace" : c.OrganizationName,
                    DeviceCount = c.Devices.Count,
                    UserCount = c.ZepwireUsers.Count
                })
                .ToList();

            var adminUser = root.ZepwireUsers.FirstOrDefault(u => u.IsAdministrator) ?? root.ZepwireUsers.FirstOrDefault();
            var primaryEmail = adminUser?.Email ?? adminUser?.UserName ?? "N/A";

            var license = root.IsMspAccount 
                ? "MSP Multi-Tenant Provider" 
                : "Single-Tenant Business";

            tenantsList.Add(new RootTenantDetailDto
            {
                Id = root.ID,
                Name = string.IsNullOrWhiteSpace(root.OrganizationName) ? "Default Organization" : root.OrganizationName,
                IsDefault = root.IsDefaultOrganization,
                IsMspAccount = root.IsMspAccount,
                SubscriptionLicense = license,
                DeviceCount = root.Devices.Count,
                UserCount = root.ZepwireUsers.Count,
                PrimaryAdminEmail = primaryEmail,
                ChildWorkspaces = children
            });
        }

        return new ServerTenantsDirectoryDto
        {
            TotalOrganizations = allOrgs.Count,
            TotalRootOrganizations = rootOrgs.Count,
            TotalMspProviders = rootOrgs.Count(x => x.IsMspAccount),
            TotalSingleTenants = rootOrgs.Count(x => !x.IsMspAccount),
            TotalChildOrganizations = childOrgs.Count,
            TotalDevices = totalDevices,
            TotalUsers = totalUsers,
            Tenants = tenantsList
        };
    }

    public async Task<QueuedCommand> QueueCommand(string deviceId, string orgId, ScriptingShell shell, string command, string senderUsername, string senderConnectionId, bool runAsSystem)
    {
        using var db = _appDbFactory.GetContext();

        var queued = new QueuedCommand
        {
            DeviceId = deviceId,
            OrganizationId = orgId,
            Shell = shell,
            Command = command,
            RunAsSystem = runAsSystem,
            SenderUsername = senderUsername,
            SenderConnectionId = senderConnectionId,
            CreatedAt = DateTimeOffset.UtcNow,
            IsExecuted = false
        };

        db.QueuedCommands.Add(queued);
        await db.SaveChangesAsync();
        return queued;
    }

    public async Task<List<QueuedCommand>> GetPendingQueuedCommands(string deviceId)
    {
        using var db = _appDbFactory.GetContext();

        return await db.QueuedCommands
            .Where(x => x.DeviceId == deviceId && !x.IsExecuted)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task MarkQueuedCommandExecuted(string id)
    {
        using var db = _appDbFactory.GetContext();

        var cmd = await db.QueuedCommands.FindAsync(id);
        if (cmd != null)
        {
            cmd.IsExecuted = true;
            cmd.ExecutedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
    }
}
