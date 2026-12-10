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
public class ScheduledTasksController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;
    private readonly IDataService _dataService;

    public ScheduledTasksController(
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
    public async Task<IActionResult> GetScheduledTasks(string deviceId, [FromQuery] string? folder = @"\")
    {
        if (await IsMacOSDevice(deviceId))
        {
            return BadRequest(new { message = "Task Scheduler is not supported on macOS endpoints." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetScheduledTasks(requestId, folder ?? @"\");

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "Request timed out waiting for scheduled tasks response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/run")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> RunTask(string deviceId, [FromBody] TaskActionRequest request)
    {
        if (await IsMacOSDevice(deviceId))
        {
            return BadRequest(new { message = "Task Scheduler is not supported on macOS endpoints." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).RunScheduledTask(requestId, request.TaskPath ?? string.Empty);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for scheduled task run response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/state")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> SetTaskState(string deviceId, [FromBody] SetTaskStateRequest request)
    {
        if (await IsMacOSDevice(deviceId))
        {
            return BadRequest(new { message = "Task Scheduler is not supported on macOS endpoints." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).SetScheduledTaskState(requestId, request.TaskPath ?? string.Empty, request.Enable);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for scheduled task state response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/delete")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DeleteTask(string deviceId, [FromBody] TaskActionRequest request)
    {
        if (await IsMacOSDevice(deviceId))
        {
            return BadRequest(new { message = "Task Scheduler is not supported on macOS endpoints." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).DeleteScheduledTask(requestId, request.TaskPath ?? string.Empty);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for scheduled task delete response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/create")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> CreateTask(string deviceId, [FromBody] CreateScheduledTaskRequest request)
    {
        if (await IsMacOSDevice(deviceId))
        {
            return BadRequest(new { message = "Task Scheduler is not supported on macOS endpoints." });
        }
        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        if (string.IsNullOrWhiteSpace(request.TaskName) || string.IsNullOrWhiteSpace(request.ActionPath))
        {
            return BadRequest("TaskName and ActionPath are required.");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).CreateScheduledTask(
            requestId,
            request.TaskName.Trim(),
            request.ActionPath.Trim(),
            request.Arguments,
            request.TriggerType ?? "DAILY",
            request.StartTime ?? "00:00",
            request.RunAsSystem
        );

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for scheduled task creation response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}

public class TaskActionRequest
{
    public string TaskPath { get; set; } = string.Empty;
}

public class SetTaskStateRequest
{
    public string TaskPath { get; set; } = string.Empty;
    public bool Enable { get; set; }
}

public class CreateScheduledTaskRequest
{
    public string TaskName { get; set; } = string.Empty;
    public string ActionPath { get; set; } = string.Empty;
    public string? Arguments { get; set; }
    public string? TriggerType { get; set; } = "DAILY"; // MINUTE, HOURLY, DAILY, WEEKLY, MONTHLY, ONSTART, ONLOGON, ONCE
    public string? StartTime { get; set; } = "00:00";
    public bool RunAsSystem { get; set; } = false;
}
