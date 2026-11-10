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
public class ServicesController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;
    private readonly IDataService _dataService;

    public ServicesController(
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
    public async Task<IActionResult> GetServices(string deviceId)
    {
        if (await IsMacOSDevice(deviceId))
        {
            return BadRequest(new { message = "Services management is not supported on macOS endpoints." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetServices(requestId);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/control")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> ControlService(string deviceId, [FromBody] ServiceControlRequest request)
    {
        if (await IsMacOSDevice(deviceId))
        {
            return BadRequest(new { message = "Services management is not supported on macOS endpoints." });
        }
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).ControlService(requestId, request.ServiceName, request.Action, request.StartupType);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}

public class ServiceControlRequest
{
    public string ServiceName { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty; // start, stop, restart, setStartupType
    public string? StartupType { get; set; } // Automatic, Manual, Disabled, AutomaticDelayedStart
}
