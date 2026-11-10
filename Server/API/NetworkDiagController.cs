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
using System;
using System.Threading.Tasks;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ValidateDeviceAccess("deviceId")]
[ApiController]
[Route("api/[controller]")]
public class NetworkDiagController : ControllerBase
{
    private readonly AppDb _dbContext;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;

    public NetworkDiagController(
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
    public async Task<IActionResult> GetNetworkDiagnostics(string deviceId, [FromQuery] bool refresh = false)
    {
        var diagRecord = await _dbContext.DeviceNetworkDiagnostics.FirstOrDefaultAsync(x => x.DeviceID == deviceId);

        if (!refresh && diagRecord != null && !string.IsNullOrWhiteSpace(diagRecord.DiagnosticsJson))
        {
            return Content(diagRecord.DiagnosticsJson, "application/json");
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            if (diagRecord != null && !string.IsNullOrWhiteSpace(diagRecord.DiagnosticsJson))
            {
                return Content(diagRecord.DiagnosticsJson, "application/json");
            }
            return NotFound("Device is offline and no network diagnostics snapshot exists.");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetNetworkDiagnostics(requestId);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            if (json == null)
            {
                if (diagRecord != null && !string.IsNullOrWhiteSpace(diagRecord.DiagnosticsJson))
                {
                    return Content(diagRecord.DiagnosticsJson, "application/json");
                }
                return StatusCode(504, "Request timed out waiting for network diagnostics response");
            }

            return Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/flush-dns")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> FlushDns(string deviceId)
    {
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).FlushDnsCache(requestId);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(15));
            return json is null ? StatusCode(504, "Request timed out waiting for DNS flush response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/ping")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> RunPing(string deviceId, [FromBody] PingRequest request)
    {
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        var count = request.Count > 0 && request.Count <= 10 ? request.Count : 4;
        await _agentHubContext.Clients.Client(connectionId).RunPing(requestId, request.TargetHost ?? "8.8.8.8", count);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for ping response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/traceroute")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> RunTraceroute(string deviceId, [FromBody] TracerouteRequest request)
    {
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).RunTraceroute(requestId, request.TargetHost ?? "8.8.8.8");

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(30));
            return json is null ? StatusCode(504, "Request timed out waiting for traceroute response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}

public class PingRequest
{
    public string TargetHost { get; set; } = "8.8.8.8";
    public int Count { get; set; } = 4;
}

public class TracerouteRequest
{
    public string TargetHost { get; set; } = "8.8.8.8";
}
