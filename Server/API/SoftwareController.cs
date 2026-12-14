using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class SoftwareController : ControllerBase
{
    private readonly AppDb _dbContext;
    private readonly IDataService _dataService;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;

    public SoftwareController(
        AppDb dbContext,
        IDataService dataService,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IAgentHubSessionCache sessionCache,
        IDistributedCache distributedCache)
    {
        _dbContext = dbContext;
        _dataService = dataService;
        _agentHubContext = agentHubContext;
        _sessionCache = sessionCache;
        _distributedCache = distributedCache;
    }

    [HttpGet("fleet")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetFleetSoftware([FromQuery] bool refresh = false)
    {
        IEnumerable<Device> accessibleDevices = Array.Empty<Device>();

        if (Request.Headers.TryGetOrganizationId(out var orgId) && !string.IsNullOrWhiteSpace(orgId))
        {
            accessibleDevices = _dataService.GetAllDevices(orgId);
        }
        else if (User.Identity?.IsAuthenticated == true)
        {
            accessibleDevices = _dataService.GetDevicesForUser($"{User.Identity.Name}");
        }
        else if (HttpContext.Items.TryGetValue("ValidatedApiToken", out var tokenObj) && tokenObj is ApiToken apiToken)
        {
            accessibleDevices = _dataService.GetAllDevices(apiToken.OrganizationID);
        }

        var deviceList = accessibleDevices.ToList();
        var deviceIds = deviceList.Select(d => d.ID).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        if (deviceIds.Count == 0)
        {
            return Ok(Array.Empty<object>());
        }

        var syncedDeviceIds = await _dbContext.DeviceSoftware
            .AsNoTracking()
            .Where(x => deviceIds.Contains(x.DeviceID))
            .Select(x => x.DeviceID)
            .Distinct()
            .ToListAsync();
        var syncedSet = new HashSet<string>(syncedDeviceIds, StringComparer.OrdinalIgnoreCase);

        var devicesToQuery = new List<(string DeviceId, string ConnectionId)>();
        foreach (var devId in deviceIds)
        {
            if ((refresh || !syncedSet.Contains(devId)) &&
                _sessionCache.TryGetConnectionId(devId, out var connId) &&
                !string.IsNullOrWhiteSpace(connId))
            {
                devicesToQuery.Add((devId, connId));
            }
        }

        if (devicesToQuery.Count > 0)
        {
            var tasks = devicesToQuery.Select(async target =>
            {
                var reqId = Guid.NewGuid().ToString();
                AgentHub.ServiceRequestCompletions.TryAdd(
                    reqId,
                    new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));
                try
                {
                    await _agentHubContext.Clients.Client(target.ConnectionId).GetSoftwareList(reqId);
                    var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, reqId, TimeSpan.FromSeconds(10));
                    return (target.DeviceId, Json: json);
                }
                catch
                {
                    return (target.DeviceId, Json: (string?)null);
                }
                finally
                {
                    AgentHub.ServiceRequestCompletions.TryRemove(reqId, out _);
                }
            }).ToList();

            var responses = await Task.WhenAll(tasks);
            var now = DateTimeOffset.Now;
            var anyUpdated = false;

            foreach (var (devId, json) in responses)
            {
                if (string.IsNullOrWhiteSpace(json)) continue;
                try
                {
                    var liveList = JsonSerializer.Deserialize<List<SoftwareItem>>(
                        json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (liveList == null) continue;

                    var existing = await _dbContext.DeviceSoftware.Where(x => x.DeviceID == devId).ToListAsync();
                    if (existing.Count > 0)
                    {
                        _dbContext.DeviceSoftware.RemoveRange(existing);
                    }

                    foreach (var item in liveList)
                    {
                        if (string.IsNullOrWhiteSpace(item.Name)) continue;
                        _dbContext.DeviceSoftware.Add(new DeviceSoftware
                        {
                            DeviceID = devId,
                            Name = item.Name.Trim(),
                            Version = item.Version?.Trim() ?? "",
                            Publisher = item.Publisher?.Trim() ?? "",
                            InstallDate = item.InstallDate?.Trim() ?? "",
                            UninstallString = item.UninstallString?.Trim() ?? "",
                            Architecture = item.Architecture?.Trim() ?? "",
                            LastSynced = now
                        });
                    }
                    anyUpdated = true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"Error updating fleet software snapshot for {devId}: {ex.Message}");
                }
            }

            if (anyUpdated)
            {
                try
                {
                    await _dbContext.SaveChangesAsync();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"Error saving fleet software snapshot: {ex.Message}");
                }
            }
        }

        var fleetSoftware = await _dbContext.DeviceSoftware
            .AsNoTracking()
            .Where(x => deviceIds.Contains(x.DeviceID))
            .OrderBy(x => x.Name)
            .Select(x => new
            {
                DeviceId = x.DeviceID,
                x.Name,
                x.Version,
                x.Publisher,
                x.InstallDate,
                x.UninstallString,
                x.Architecture,
                x.LastSynced
            })
            .ToListAsync();

        return Ok(fleetSoftware);
    }

    [HttpGet("{deviceId}")]
    [ValidateDeviceAccess("deviceId")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetSoftware(string deviceId, [FromQuery] bool refresh = false)
    {
        var dbItems = await _dbContext.DeviceSoftware
            .Where(x => x.DeviceID == deviceId)
            .OrderBy(x => x.Name)
            .ToListAsync();

        if (!refresh && dbItems.Any())
        {
            var cachedList = dbItems.Select(x => new SoftwareItem
            {
                Name = x.Name,
                Version = x.Version,
                Publisher = x.Publisher,
                InstallDate = x.InstallDate,
                UninstallString = x.UninstallString,
                Architecture = x.Architecture
            }).ToList();

            return Ok(cachedList);
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            if (dbItems.Any())
            {
                var cachedList = dbItems.Select(x => new SoftwareItem
                {
                    Name = x.Name,
                    Version = x.Version,
                    Publisher = x.Publisher,
                    InstallDate = x.InstallDate,
                    UninstallString = x.UninstallString,
                    Architecture = x.Architecture
                }).ToList();
                return Ok(cachedList);
            }
            return Ok(new List<SoftwareItem>());
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetSoftwareList(requestId);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            if (json is null)
            {
                if (dbItems.Any())
                {
                    var cachedList = dbItems.Select(x => new SoftwareItem
                    {
                        Name = x.Name,
                        Version = x.Version,
                        Publisher = x.Publisher,
                        InstallDate = x.InstallDate,
                        UninstallString = x.UninstallString,
                        Architecture = x.Architecture
                    }).ToList();
                    return Ok(cachedList);
                }
                return StatusCode(504, "Request timed out waiting for agent response");
            }

            try
            {
                var liveList = JsonSerializer.Deserialize<List<SoftwareItem>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (liveList != null)
                {
                    var existing = await _dbContext.DeviceSoftware.Where(x => x.DeviceID == deviceId).ToListAsync();
                    var hasBaseline = existing.Count > 0;
                    var device = await _dbContext.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.ID == deviceId);
                    var orgId = device?.OrganizationID ?? string.Empty;
                    var deviceLabel = !string.IsNullOrWhiteSpace(device?.DeviceName) ? device.DeviceName : deviceId;

                    var incomingMap = liveList
                        .Where(s => !string.IsNullOrWhiteSpace(s.Name))
                        .GroupBy(s => s.Name.Trim().ToLowerInvariant())
                        .ToDictionary(g => g.Key, g => g.First());

                    var existingMap = existing
                        .GroupBy(e => e.Name.Trim().ToLowerInvariant())
                        .ToDictionary(g => g.Key, g => g.First());

                    if (hasBaseline && !string.IsNullOrWhiteSpace(orgId))
                    {
                        var removedItems = existing
                            .Where(e => !incomingMap.ContainsKey(e.Name.Trim().ToLowerInvariant()))
                            .Take(25)
                            .ToList();
                        foreach (var removed in removedItems)
                        {
                            var verSuffix = string.IsNullOrWhiteSpace(removed.Version) ? "" : $" (v{removed.Version})";
                            _dbContext.Activities.Add(new Activity
                            {
                                OrganizationID = orgId,
                                EntityName = deviceLabel,
                                Type = Zepwire.Shared.ActivityTypes.AppRemoved,
                                Text = $"Uninstalled application '{removed.Name}'{verSuffix} on {deviceLabel}",
                                StatusLabel = "Removed",
                                ActorName = "Zepwire Agent",
                                CreatedAt = DateTime.UtcNow
                            });
                        }

                        var addedLogs = 0;
                        foreach (var kvp in incomingMap)
                        {
                            if (addedLogs >= 25) break;
                            var item = kvp.Value;
                            var newVer = item.Version?.Trim() ?? "";
                            if (existingMap.TryGetValue(kvp.Key, out var prev))
                            {
                                var oldVer = prev.Version?.Trim() ?? "";
                                if (!string.IsNullOrWhiteSpace(newVer) &&
                                    !string.Equals(oldVer, newVer, StringComparison.OrdinalIgnoreCase))
                                {
                                    addedLogs++;
                                    var fromVer = string.IsNullOrWhiteSpace(oldVer) ? "unknown" : oldVer;
                                    _dbContext.Activities.Add(new Activity
                                    {
                                        OrganizationID = orgId,
                                        EntityName = deviceLabel,
                                        Type = Zepwire.Shared.ActivityTypes.AppUpdate,
                                        Text = $"Upgraded application '{item.Name.Trim()}' from v{fromVer} to v{newVer} on {deviceLabel}",
                                        StatusLabel = "Upgraded",
                                        ActorName = "Zepwire Agent",
                                        CreatedAt = DateTime.UtcNow
                                    });
                                }
                            }
                            else
                            {
                                addedLogs++;
                                var verSuffix = string.IsNullOrWhiteSpace(newVer) ? "" : $" (v{newVer})";
                                _dbContext.Activities.Add(new Activity
                                {
                                    OrganizationID = orgId,
                                    EntityName = deviceLabel,
                                    Type = Zepwire.Shared.ActivityTypes.AppAdded,
                                    Text = $"Installed application '{item.Name.Trim()}'{verSuffix} on {deviceLabel}",
                                    StatusLabel = "Installed",
                                    ActorName = "Zepwire Agent",
                                    CreatedAt = DateTime.UtcNow
                                });
                            }
                        }
                    }

                    if (existing.Any())
                    {
                        _dbContext.DeviceSoftware.RemoveRange(existing);
                    }

                    var now = DateTimeOffset.Now;
                    foreach (var item in liveList)
                    {
                        if (string.IsNullOrWhiteSpace(item.Name)) continue;
                        _dbContext.DeviceSoftware.Add(new DeviceSoftware
                        {
                            DeviceID = deviceId,
                            Name = item.Name.Trim(),
                            Version = item.Version?.Trim() ?? "",
                            Publisher = item.Publisher?.Trim() ?? "",
                            InstallDate = item.InstallDate?.Trim() ?? "",
                            UninstallString = item.UninstallString?.Trim() ?? "",
                            Architecture = item.Architecture?.Trim() ?? "",
                            LastSynced = now
                        });
                    }

                    await _dbContext.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"Error updating database software snapshot: {ex.Message}");
            }

            return Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/uninstall")]
    [ValidateDeviceAccess("deviceId")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> UninstallSoftware(string deviceId, [FromBody] SoftwareUninstallRequest request)
    {
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        if (string.IsNullOrWhiteSpace(request?.Name))
        {
            return BadRequest("Software name is required.");
        }

        var dbSoftware = await _dbContext.DeviceSoftware
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeviceID == deviceId && x.Name.ToLower() == request.Name.Trim().ToLower());

        if (dbSoftware == null || string.IsNullOrWhiteSpace(dbSoftware.UninstallString))
        {
            return BadRequest("No recorded uninstall command was found for this software on the device.");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).UninstallSoftware(requestId, dbSoftware.Name, dbSoftware.UninstallString);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(35));
            if (json != null)
            {
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("success", out var successProp) && successProp.GetBoolean())
                    {
                        var device = await _dbContext.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.ID == deviceId);
                        var orgId = device?.OrganizationID ?? string.Empty;
                        var deviceLabel = !string.IsNullOrWhiteSpace(device?.DeviceName) ? device.DeviceName : deviceId;
                        var dbRecord = await _dbContext.DeviceSoftware.FirstOrDefaultAsync(x => x.DeviceID == deviceId && x.Name.ToLower() == request.Name.ToLower());
                        var removedVersion = dbRecord?.Version;
                        if (dbRecord != null)
                        {
                            _dbContext.DeviceSoftware.Remove(dbRecord);
                        }
                        if (!string.IsNullOrWhiteSpace(orgId))
                        {
                            var verSuffix = string.IsNullOrWhiteSpace(removedVersion) ? "" : $" (v{removedVersion})";
                            _dbContext.Activities.Add(new Activity
                            {
                                OrganizationID = orgId,
                                EntityName = deviceLabel,
                                Type = Zepwire.Shared.ActivityTypes.AppRemoved,
                                Text = $"Uninstalled application '{request.Name}'{verSuffix} on {deviceLabel}",
                                StatusLabel = "Removed",
                                ActorName = User.Identity?.Name ?? "IT Admin",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                        await _dbContext.SaveChangesAsync();
                    }
                }
                catch { }

                return Content(json, "application/json");
            }
            return StatusCode(504, "Request timed out waiting for uninstallation completion");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}

public class SoftwareUninstallRequest
{
    public string Name { get; set; } = string.Empty;
    public string? UninstallString { get; set; }
}
