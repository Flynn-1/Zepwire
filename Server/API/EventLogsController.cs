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
public class EventLogsController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;
    private readonly IDataService _dataService;

    public EventLogsController(
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IAgentHubSessionCache sessionCache,
        IDistributedCache distributedCache,
        IDataService dataService)
    {
        _agentHubContext = agentHubContext;
        _sessionCache = sessionCache;
        _distributedCache = distributedCache;
        _dataService = dataService;
    }

    private async Task<bool> IsMacOSDevice(string deviceId)
    {
        var deviceResult = await _dataService.GetDevice(deviceId);
        if (!deviceResult.IsSuccess || deviceResult.Value == null)
        {
            return false;
        }

        var dev = deviceResult.Value;
        var platform = dev.Platform ?? string.Empty;
        var os = dev.OSDescription ?? string.Empty;

        return platform.Equals("MacOS", StringComparison.OrdinalIgnoreCase) ||
               os.Contains("Mac", StringComparison.OrdinalIgnoreCase) ||
               os.Contains("Darwin", StringComparison.OrdinalIgnoreCase) ||
               os.Contains("OSX", StringComparison.OrdinalIgnoreCase);
    }

    [HttpGet("{deviceId}")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetEventLogs(
        string deviceId,
        [FromQuery] string? channel = "System",
        [FromQuery] string? level = null,
        [FromQuery] int max = 100,
        [FromQuery] string? query = null)
    {
        if (await IsMacOSDevice(deviceId))
        {
            return BadRequest(new { message = "Event Log Viewer is not supported on macOS endpoints." });
        }
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetEventLogs(
            requestId,
            channel ?? "System",
            level,
            max > 0 && max <= 500 ? max : 100,
            query
        );

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "Request timed out waiting for event logs response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/clear")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> ClearLog(string deviceId, [FromBody] ClearEventLogRequest request)
    {
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).ClearEventLog(requestId, request.Channel ?? "System");

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for clear event log response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}

public class ClearEventLogRequest
{
    public string Channel { get; set; } = "System";
}
