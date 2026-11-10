using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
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
[ValidateDeviceAccess("deviceId")]
[ApiController]
[Route("api/[controller]")]
public class SoftwareController : ControllerBase
{
    private readonly AppDb _dbContext;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;

    public SoftwareController(
        AppDb dbContext,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IAgentHubSessionCache sessionCache,
        IDistributedCache distributedCache)
    {
        _dbContext = dbContext;
        _agentHubContext = agentHubContext;
        _sessionCache = sessionCache;
        _distributedCache = distributedCache;
    }

    [HttpGet("{deviceId}")]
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
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> UninstallSoftware(string deviceId, [FromBody] SoftwareUninstallRequest request)
    {
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).UninstallSoftware(requestId, request.Name, request.UninstallString);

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
                        var dbRecord = await _dbContext.DeviceSoftware.FirstOrDefaultAsync(x => x.DeviceID == deviceId && x.Name.ToLower() == request.Name.ToLower());
                        if (dbRecord != null)
                        {
                            _dbContext.DeviceSoftware.Remove(dbRecord);
                            await _dbContext.SaveChangesAsync();
                        }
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
