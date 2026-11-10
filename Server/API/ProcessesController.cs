using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Auth;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Interfaces;
using System;
using System.Threading.Tasks;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ValidateDeviceAccess("deviceId")]
[ApiController]
[Route("api/[controller]")]
public class ProcessesController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;

    public ProcessesController(
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IAgentHubSessionCache sessionCache,
        IDistributedCache distributedCache)
    {
        _agentHubContext = agentHubContext;
        _sessionCache = sessionCache;
        _distributedCache = distributedCache;
    }

    [HttpGet("{deviceId}")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetProcesses(string deviceId)
    {
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetProcesses(requestId);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for agent process list") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/kill")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> KillProcess(string deviceId, [FromBody] ProcessKillRequest request)
    {
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).KillProcess(requestId, request.ProcessId, request.ProcessName);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for process termination") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}

public class ProcessKillRequest
{
    public int ProcessId { get; set; }
    public string? ProcessName { get; set; }
}
