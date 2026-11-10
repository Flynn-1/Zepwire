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
public class RegistryController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;
    private readonly IDataService _dataService;

    public RegistryController(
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

    private async Task<bool> IsWindowsDevice(string deviceId)
    {
        var deviceResult = await _dataService.GetDevice(deviceId);
        if (!deviceResult.IsSuccess || deviceResult.Value == null)
        {
            return false;
        }

        var dev = deviceResult.Value;
        var platform = dev.Platform ?? string.Empty;
        var os = dev.OSDescription ?? string.Empty;

        return platform.Equals("Windows", StringComparison.OrdinalIgnoreCase) ||
               os.Contains("Windows", StringComparison.OrdinalIgnoreCase);
    }

    [HttpGet("{deviceId}")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetRegistryKey(string deviceId, [FromQuery] string? keyPath = "")
    {
        if (!await IsWindowsDevice(deviceId))
        {
            return BadRequest(new { message = "Registry Editor is only supported on Windows devices." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetRegistryKey(requestId, keyPath ?? string.Empty);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for agent registry response") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/create-key")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> CreateKey(string deviceId, [FromBody] CreateRegistryKeyRequest request)
    {
        if (!await IsWindowsDevice(deviceId))
        {
            return BadRequest(new { message = "Registry Editor is only supported on Windows devices." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).CreateRegistryKey(requestId, request.ParentPath, request.KeyName);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for registry operation") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/delete-key")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DeleteKey(string deviceId, [FromBody] DeleteRegistryKeyRequest request)
    {
        if (!await IsWindowsDevice(deviceId))
        {
            return BadRequest(new { message = "Registry Editor is only supported on Windows devices." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).DeleteRegistryKey(requestId, request.KeyPath);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for registry operation") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/set-value")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> SetValue(string deviceId, [FromBody] SetRegistryValueRequest request)
    {
        if (!await IsWindowsDevice(deviceId))
        {
            return BadRequest(new { message = "Registry Editor is only supported on Windows devices." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).SetRegistryValue(requestId, request.KeyPath, request.ValueName ?? string.Empty, request.ValueType, request.ValueData ?? string.Empty);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for registry operation") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/delete-value")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DeleteValue(string deviceId, [FromBody] DeleteRegistryValueRequest request)
    {
        if (!await IsWindowsDevice(deviceId))
        {
            return BadRequest(new { message = "Registry Editor is only supported on Windows devices." });
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).DeleteRegistryValue(requestId, request.KeyPath, request.ValueName ?? string.Empty);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for registry operation") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}

public class CreateRegistryKeyRequest
{
    public string ParentPath { get; set; } = string.Empty;
    public string KeyName { get; set; } = string.Empty;
}

public class DeleteRegistryKeyRequest
{
    public string KeyPath { get; set; } = string.Empty;
}

public class SetRegistryValueRequest
{
    public string KeyPath { get; set; } = string.Empty;
    public string? ValueName { get; set; }
    public string ValueType { get; set; } = "REG_SZ";
    public string? ValueData { get; set; }
}

public class DeleteRegistryValueRequest
{
    public string KeyPath { get; set; } = string.Empty;
    public string? ValueName { get; set; }
}
