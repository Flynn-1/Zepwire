using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class PatchController : ControllerBase
{
    private readonly AppDb _dbContext;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;

    public PatchController(AppDb dbContext, IHubContext<AgentHub, IAgentHubClient> agentHubContext, IAgentHubSessionCache sessionCache)
    {
        _dbContext = dbContext;
        _agentHubContext = agentHubContext;
        _sessionCache = sessionCache;
    }

    private bool IsAuthorizedForOrganization(string orgId)
    {
        return Request.Headers.TryGetOrganizationId(out var authorizedOrgId) &&
               !string.IsNullOrWhiteSpace(authorizedOrgId) &&
               string.Equals(orgId, authorizedOrgId, StringComparison.Ordinal);
    }

    [HttpGet("{orgId}")]
    [RequiresPermission("patching:view")]
    public async Task<IActionResult> GetPatches(string orgId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();
        var rawPatches = await _dbContext.DevicePatches
            .Include(x => x.Device)
            .Where(x => x.Device != null && x.Device.OrganizationID == orgId)
            .OrderByDescending(x => x.UpdatedOn ?? x.CreatedOn)
            .ThenByDescending(x => x.CreatedOn)
            .ToListAsync();

        var patches = rawPatches.Select(x => {
            var devId = x.DeviceID;
            var isUpgrading = false;
            string? progStatus = null;
            int progPercent = 0;

            if (AgentHub.AppProgressCache.TryGetValue($"{devId}_patch_progress_status", out var sObj) &&
                AgentHub.AppProgressCache.TryGetValue($"{devId}_patch_progress_percent", out var pObj))
            {
                var sStr = sObj?.ToString() ?? "";
                if (!string.IsNullOrEmpty(sStr) && 
                    !sStr.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) && 
                    !sStr.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) && 
                    !sStr.Equals("Idle", StringComparison.OrdinalIgnoreCase))
                {
                    isUpgrading = true;
                    progStatus = sStr;
                    progPercent = pObj is int pVal ? pVal : 0;
                }
            }

            var status = x.Status ?? (x.IsInstalled ? "Completed" : "Available");
            if ((isUpgrading || status == "In Progress") && !x.IsInstalled && status != "Completed")
            {
                status = "In Progress";
                isUpgrading = true;
            }

            return new {
                x.ID,
                DeviceId = x.DeviceID,
                DeviceSerialNumber = string.IsNullOrWhiteSpace(x.Device?.SerialNumber) ? x.DeviceID : x.Device.SerialNumber,
                PatchId = x.PatchId,
                PatchName = x.Title,
                Description = x.PatchId,
                InstalledOn = x.CreatedOn,
                x.IsInstalled,
                x.Severity,
                CurrentVersion = x.CurrentVersion ?? "",
                AvailableVersion = x.AvailableVersion ?? "Latest",
                Status = status,
                PatchType = x.PatchType ?? "OS",
                UpdatedOn = x.UpdatedOn ?? x.CreatedOn,
                IsUpgrading = isUpgrading,
                ProgressStatus = progStatus,
                ProgressPercent = progPercent
            };
        }).ToList();
            
        return Ok(patches);
    }

    [HttpGet("{orgId}/device/{deviceId}")]
    [RequiresPermission("patching:view")]
    public async Task<IActionResult> GetDevicePatches(string orgId, string deviceId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();
        var rawPatches = await _dbContext.DevicePatches
            .Include(x => x.Device)
            .Where(x => x.DeviceID == deviceId && x.Device != null && x.Device.OrganizationID == orgId)
            .OrderByDescending(x => x.UpdatedOn ?? x.CreatedOn)
            .ThenByDescending(x => x.CreatedOn)
            .ToListAsync();

        var isUpgrading = false;
        string? progStatus = null;
        int progPercent = 0;

        if (AgentHub.AppProgressCache.TryGetValue($"{deviceId}_patch_progress_status", out var sObj) &&
            AgentHub.AppProgressCache.TryGetValue($"{deviceId}_patch_progress_percent", out var pObj))
        {
            var sStr = sObj?.ToString() ?? "";
            if (!string.IsNullOrEmpty(sStr) && 
                !sStr.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) && 
                !sStr.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) && 
                !sStr.Equals("Idle", StringComparison.OrdinalIgnoreCase))
            {
                isUpgrading = true;
                progStatus = sStr;
                progPercent = pObj is int pVal ? pVal : 0;
            }
        }

        var patches = rawPatches.Select(x => {
            var status = x.Status ?? (x.IsInstalled ? "Completed" : "Available");
            if ((isUpgrading || status == "In Progress") && !x.IsInstalled && status != "Completed")
            {
                status = "In Progress";
            }

            return new {
                x.ID,
                DeviceId = x.DeviceID,
                DeviceSerialNumber = string.IsNullOrWhiteSpace(x.Device?.SerialNumber) ? x.DeviceID : x.Device.SerialNumber,
                PatchId = x.PatchId,
                PatchName = x.Title,
                Description = x.PatchId,
                InstalledOn = x.CreatedOn,
                x.IsInstalled,
                x.Severity,
                CurrentVersion = x.CurrentVersion ?? "",
                AvailableVersion = x.AvailableVersion ?? "Latest",
                Status = status,
                PatchType = x.PatchType ?? "OS",
                UpdatedOn = x.UpdatedOn ?? x.CreatedOn,
                IsUpgrading = isUpgrading,
                ProgressStatus = progStatus,
                ProgressPercent = progPercent
            };
        }).ToList();

        return Ok(patches);
    }

    [HttpGet("{orgId}/active-upgrades")]
    [RequiresPermission("patching:view")]
    public async Task<IActionResult> GetActiveUpgrades(string orgId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();
        var devices = await _dbContext.Devices
            .Where(d => d.OrganizationID == orgId)
            .Select(d => d.ID)
            .ToListAsync();

        var activeList = new List<object>();

        foreach (var devId in devices)
        {
            var inProgressPatches = await _dbContext.DevicePatches
                .Where(p => p.DeviceID == devId && p.Status == "In Progress")
                .Select(p => new { p.PatchId, p.Title, p.PatchType, p.UpdatedOn })
                .ToListAsync();

            object? sObj = null;
            object? pObj = null;
            var hasCache = AgentHub.AppProgressCache.TryGetValue($"{devId}_patch_progress_status", out sObj) &&
                           AgentHub.AppProgressCache.TryGetValue($"{devId}_patch_progress_percent", out pObj);

            var status = sObj?.ToString() ?? "Deploying";
            var percent = pObj is int p ? p : 0;
            var isActive = hasCache && 
                           !status.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) && 
                           !status.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) && 
                           !status.Equals("Idle", StringComparison.OrdinalIgnoreCase);

            if (inProgressPatches.Count > 0 || isActive)
            {
                activeList.Add(new
                {
                    DeviceId = devId,
                    Status = isActive ? status : "In Progress",
                    Percent = isActive ? percent : 10,
                    Patches = inProgressPatches
                });
            }
        }

        return Ok(activeList);
    }

    [HttpPost("{orgId}/upgrade/{deviceId}")]
    [RequiresPermission("patching:approve")]
    public async Task<IActionResult> UpgradeDevice(string orgId, string deviceId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();
        var device = await _dbContext.Devices.FirstOrDefaultAsync(x => x.ID == deviceId && x.OrganizationID == orgId);
        if (device == null)
        {
            return NotFound("Device not found in the organization.");
        }

        // Concurrency Guard: Check if an upgrade is already running
        var alreadyUpgrading = await _dbContext.DevicePatches
            .AnyAsync(p => p.DeviceID == deviceId && p.Status == "In Progress");

        if (!alreadyUpgrading && AgentHub.AppProgressCache.TryGetValue($"{deviceId}_patch_progress_status", out var curStatusObj))
        {
            var curStatus = curStatusObj?.ToString() ?? "";
            if (!string.IsNullOrEmpty(curStatus) && 
                !curStatus.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) && 
                !curStatus.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) && 
                !curStatus.Equals("Idle", StringComparison.OrdinalIgnoreCase))
            {
                alreadyUpgrading = true;
            }
        }

        if (alreadyUpgrading)
        {
            return Conflict(new { Message = "A patch deployment is already in progress on this device. Please wait for it to complete.", AlreadyInProgress = true });
        }

        if (_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            var pendingPatches = await _dbContext.DevicePatches
                .Where(p => p.DeviceID == deviceId && (p.Status == "Available" || !p.IsInstalled))
                .ToListAsync();

            var now = DateTimeOffset.Now;
            foreach (var p in pendingPatches)
            {
                p.Status = "In Progress";
                p.UpdatedOn = now;
            }
            AgentHub.AppProgressCache.Set($"{deviceId}_patch_progress_status", "Initiating updates...", TimeSpan.FromMinutes(30));
            AgentHub.AppProgressCache.Set($"{deviceId}_patch_progress_percent", 5, TimeSpan.FromMinutes(30));
            await _dbContext.SaveChangesAsync();

            await _agentHubContext.Clients.Client(connectionId).RunWingetUpgrade("PatchController");
            return Ok(new { Message = "Upgrade command dispatched successfully." });
        }
        else
        {
            return BadRequest(new { Message = "Device is offline. Cannot run upgrade." });
        }
    }

    [HttpPost("{orgId}/upgrade-app/{deviceId}")]
    [RequiresPermission("patching:approve")]
    public async Task<IActionResult> UpgradeSinglePatch(string orgId, string deviceId, [FromBody] SinglePatchUpgradeRequest request)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();
        var device = await _dbContext.Devices.FirstOrDefaultAsync(x => x.ID == deviceId && x.OrganizationID == orgId);
        if (device == null)
        {
            return NotFound("Device not found in the organization.");
        }

        // Concurrency Guard: Check if this specific patch or device is already upgrading
        var patchRecord = await _dbContext.DevicePatches
            .FirstOrDefaultAsync(p => p.DeviceID == deviceId && p.PatchId == request.PatchId);

        if (patchRecord != null && patchRecord.Status == "In Progress")
        {
            return Conflict(new { Message = $"Upgrade for {patchRecord.Title ?? request.PatchId} is already in progress on this device.", AlreadyInProgress = true });
        }

        if (AgentHub.AppProgressCache.TryGetValue($"{deviceId}_patch_progress_status", out var curStatusObj))
        {
            var curStatus = curStatusObj?.ToString() ?? "";
            if (!string.IsNullOrEmpty(curStatus) && 
                !curStatus.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) && 
                !curStatus.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) && 
                !curStatus.Equals("Idle", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(new { Message = $"Another deployment is already in progress on this device ({curStatus}). Please wait for it to complete.", AlreadyInProgress = true });
            }
        }

        if (_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            if (patchRecord != null)
            {
                patchRecord.Status = "In Progress";
                patchRecord.UpdatedOn = DateTimeOffset.Now;
                await _dbContext.SaveChangesAsync();
            }

            var targetName = patchRecord?.Title ?? request.PatchId;
            AgentHub.AppProgressCache.Set($"{deviceId}_patch_progress_status", $"Initiating {targetName}...", TimeSpan.FromMinutes(30));
            AgentHub.AppProgressCache.Set($"{deviceId}_patch_progress_percent", 5, TimeSpan.FromMinutes(30));

            await _agentHubContext.Clients.Client(connectionId).RunSinglePatchUpgrade("PatchController", request.PatchId, request.PatchType ?? "Application");
            return Ok(new { Message = $"Single patch upgrade for {targetName} dispatched successfully." });
        }
        else
        {
            return BadRequest(new { Message = "Device is offline. Cannot run patch upgrade." });
        }
    }

    [HttpGet("{orgId}/progress/{deviceId}")]
    [RequiresPermission("patching:view")]
    public async Task<IActionResult> GetUpgradeProgress(string orgId, string deviceId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();
        var deviceExists = await _dbContext.Devices.AsNoTracking().AnyAsync(x => x.ID == deviceId && x.OrganizationID == orgId);
        if (!deviceExists) return NotFound();
        if (AgentHub.AppProgressCache.TryGetValue($"{deviceId}_patch_progress_status", out var statusObj) &&
            AgentHub.AppProgressCache.TryGetValue($"{deviceId}_patch_progress_percent", out var percentObj))
        {
            var s = statusObj?.ToString() ?? string.Empty;
            var p = percentObj is int percentVal ? percentVal : 0;
            var isActive = !string.IsNullOrEmpty(s) && 
                           !s.StartsWith("Completed", StringComparison.OrdinalIgnoreCase) && 
                           !s.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) && 
                           !s.Equals("Idle", StringComparison.OrdinalIgnoreCase) &&
                           p < 100;
            return Ok(new { Status = s, Percent = p, Active = isActive });
        }
        return Ok(new { Status = "Idle", Percent = 0, Active = false });
    }
}

public class SinglePatchUpgradeRequest
{
    public string PatchId { get; set; } = string.Empty;
    public string? PatchType { get; set; }
}
