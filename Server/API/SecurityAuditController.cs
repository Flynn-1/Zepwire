using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Interfaces;
using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ValidateDeviceAccess("deviceId")]
[ApiController]
[Route("api/[controller]")]
public class SecurityAuditController : ControllerBase
{
    private readonly AppDb _dbContext;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDistributedCache _distributedCache;
    private readonly ISecretProtectionService _secretProtection;

    public SecurityAuditController(
        AppDb dbContext,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IAgentHubSessionCache sessionCache,
        IDistributedCache distributedCache,
        ISecretProtectionService? secretProtection = null)
    {
        _dbContext = dbContext;
        _agentHubContext = agentHubContext;
        _sessionCache = sessionCache;
        _distributedCache = distributedCache;
        _secretProtection = secretProtection ?? SecretProtectionService.Fallback;
    }

    private static string StripRecoveryKeysFromPosture(string postureJson)
    {
        try
        {
            var node = JsonNode.Parse(postureJson) as JsonObject;
            if (node != null && node.Remove("recoveryKeys"))
            {
                return node.ToJsonString();
            }
        }
        catch { }
        return postureJson;
    }

    [HttpGet("{deviceId}")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetSecurityPosture(string deviceId, [FromQuery] bool refresh = false)
    {
        var postureRecord = await _dbContext.DeviceSecurityPostures.FirstOrDefaultAsync(x => x.DeviceID == deviceId);

        if (!refresh && postureRecord != null && !string.IsNullOrWhiteSpace(postureRecord.PostureJson))
        {
            return Content(StripRecoveryKeysFromPosture(postureRecord.PostureJson), "application/json");
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            if (postureRecord != null && !string.IsNullOrWhiteSpace(postureRecord.PostureJson))
            {
                return Content(StripRecoveryKeysFromPosture(postureRecord.PostureJson), "application/json");
            }
            return NotFound("Device is offline and no security posture snapshot exists.");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetSecurityPosture(requestId);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            if (json == null)
            {
                if (postureRecord != null && !string.IsNullOrWhiteSpace(postureRecord.PostureJson))
                {
                    return Content(StripRecoveryKeysFromPosture(postureRecord.PostureJson), "application/json");
                }
                return StatusCode(504, "Request timed out waiting for security posture response");
            }

            return Content(StripRecoveryKeysFromPosture(json), "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpGet("{deviceId}/recovery-key")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> GetBitLockerRecoveryKey(string deviceId, [FromQuery] string drive = "C:")
    {
        var cleanDrive = drive.Trim().TrimEnd('\\');
        if (!cleanDrive.EndsWith(":")) cleanDrive += ":";

        var postureRecord = await _dbContext.DeviceSecurityPostures.FirstOrDefaultAsync(x => x.DeviceID == deviceId);

        if (postureRecord != null && !string.IsNullOrWhiteSpace(postureRecord.BitLockerKeysJson) && postureRecord.BitLockerKeysJson != "{}")
        {
            try
            {
                var unprotected = _secretProtection.Unprotect(postureRecord.BitLockerKeysJson);
                if (!string.IsNullOrWhiteSpace(unprotected) && unprotected != "{}")
                {
                    using var doc = JsonDocument.Parse(unprotected);
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        if (prop.Name.Equals(cleanDrive, StringComparison.OrdinalIgnoreCase) ||
                            prop.Name.TrimEnd(':').Equals(cleanDrive.TrimEnd(':'), StringComparison.OrdinalIgnoreCase))
                        {
                            return Content(prop.Value.GetRawText(), "application/json");
                        }
                    }
                }
            }
            catch { }
        }

        if (postureRecord != null && !string.IsNullOrWhiteSpace(postureRecord.PostureJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(postureRecord.PostureJson);
                if (doc.RootElement.TryGetProperty("recoveryKeys", out var rkObj))
                {
                    foreach (var prop in rkObj.EnumerateObject())
                    {
                        if (prop.Name.Equals(cleanDrive, StringComparison.OrdinalIgnoreCase) ||
                            prop.Name.TrimEnd(':').Equals(cleanDrive.TrimEnd(':'), StringComparison.OrdinalIgnoreCase))
                        {
                            return Content(prop.Value.GetRawText(), "application/json");
                        }
                    }
                }
            }
            catch { }
        }

        if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device is offline and BitLocker recovery key for this drive was not found in saved records.");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetBitLockerRecoveryKey(requestId, cleanDrive);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(20));
            return json is null ? StatusCode(504, "Request timed out waiting for recovery key") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}
