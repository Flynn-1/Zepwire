using Microsoft.Extensions.Caching.Distributed;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Utilities;
using RatePolicyNames = Zepwire.Server.RateLimiting.PolicyNames;
using Zepwire.Shared.Enums;
using Zepwire.Server.Auth;
using Zepwire.Shared.Helpers;
using Zepwire.Shared;
using Zepwire.Server.Extensions;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;

namespace Zepwire.Server.API;

[ApiController]
[Route("api/[controller]")]
public class ScriptingController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;

    private readonly IDataService _dataService;
    private readonly IAgentHubSessionCache _serviceSessionCache;
    private readonly IExpiringTokenService _expiringTokenService;

    private readonly UserManager<ZepwireUser> _userManager;
    private readonly IDistributedCache _distributedCache;
    private readonly StackExchange.Redis.IConnectionMultiplexer? _redis;

    public ScriptingController(UserManager<ZepwireUser> userManager,
        IDataService dataService,
        IAgentHubSessionCache serviceSessionCache,
        IExpiringTokenService expiringTokenService,
        IHubContext<AgentHub, IAgentHubClient> agentHub,
        IDistributedCache distributedCache,
        StackExchange.Redis.IConnectionMultiplexer? redis = null)
    {
        _dataService = dataService;
        _serviceSessionCache = serviceSessionCache;
        _expiringTokenService = expiringTokenService;
        _userManager = userManager;
        _agentHubContext = agentHub;
        _distributedCache = distributedCache;
        _redis = redis;
    }

    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:run")]
    [EnableRateLimiting(RatePolicyNames.Scripting)]
    [HttpPost("[action]/{mode}/{deviceID}")]
    public async Task<ActionResult<ScriptResult>> ExecuteCommand(string mode, string deviceID)
    {
        string? orgId = null;

        if (Request.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            var username = Request.HttpContext.User.Identity.Name;
            var userResult = await _dataService.GetUserByName($"{username}");

            if (!userResult.IsSuccess)
            {
                return Unauthorized();
            }

            if (!_dataService.DoesUserHaveAccessToDevice(deviceID, userResult.Value))
            {
                return Unauthorized();
            }

            orgId = Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId)
                ? headerOrgId
                : userResult.Value.OrganizationID;
        }
        else if (!Request.Headers.TryGetOrganizationId(out orgId))
        {
            return Unauthorized();
        }

        if (!Enum.TryParse<ScriptingShell>(mode, true, out var shell))
        {
            return BadRequest("Unable to parse shell type.  Use either PSCore, WinPS, Bash, or CMD.");
        }

        var command = string.Empty;
        using (var sr = new StreamReader(Request.Body))
        {
            command = await sr.ReadToEndAsync();
        }

        if (!_serviceSessionCache.TryGetByDeviceId(deviceID, out var device))
        {
            return NotFound();
        }

        if (!_serviceSessionCache.TryGetConnectionId(deviceID, out var connectionId))
        {
            return NotFound();
        }

        if (device.OrganizationID != orgId)
        {
            return Unauthorized();
        }

        var requestID = Guid.NewGuid().ToString();
        var authToken = _expiringTokenService.GetToken(Time.Now.AddMinutes(AppConstants.ScriptRunExpirationMinutes), orgId, deviceID);

        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        AgentHub.ApiScriptCompletions.TryAdd(requestID, tcs);

        // LO-2 · Cross-node completion subscription via Redis Pub/Sub
        StackExchange.Redis.ISubscriber? redisSub = _redis?.IsConnected == true ? _redis.GetSubscriber() : null;
        StackExchange.Redis.RedisChannel? channel = redisSub != null 
            ? (StackExchange.Redis.RedisChannel?)StackExchange.Redis.RedisChannel.Literal($"zepwire:script:complete:{requestID}") 
            : null;

        if (redisSub != null && channel.HasValue)
        {
            try
            {
                await redisSub.SubscribeAsync(channel.Value, (ch, val) =>
                {
                    if (!val.IsNullOrEmpty)
                    {
                        tcs.TrySetResult(val.ToString());
                    }
                });
            }
            catch
            {
                // Fallback gracefully to polling distributed cache
            }
        }

        // TODO: Replace with new invoke capability in .NET 7.
        await _agentHubContext.Clients.Client(connectionId).ExecuteCommandFromApi(
            shell, 
            authToken, 
            requestID, 
            command,
            User?.Identity?.Name ?? "API Key");

        try
        {
            string? commandId = null;
            var timeout = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < timeout)
            {
                if (tcs.Task.IsCompleted)
                {
                    commandId = tcs.Task.Result;
                    break;
                }

                commandId = await _distributedCache.GetStringAsync($"api_script_completion_{requestID}");
                if (!string.IsNullOrEmpty(commandId))
                {
                    break;
                }

                await Task.Delay(150);
            }

            if (string.IsNullOrEmpty(commandId))
            {
                return NotFound();
            }

            var scriptResult = await _dataService.GetScriptResult(commandId, orgId);
            if (!scriptResult.IsSuccess)
            {
                return NotFound();
            }
            return scriptResult.Value;
        }
        catch (TimeoutException)
        {
            return NotFound();
        }
        finally
        {
            AgentHub.ApiScriptCompletions.TryRemove(requestID, out _);
            if (redisSub != null && channel.HasValue)
            {
                try
                {
                    await redisSub.UnsubscribeAsync(channel.Value);
                }
                catch { /* ignore cleanup error */ }
            }
        }
    }
}
