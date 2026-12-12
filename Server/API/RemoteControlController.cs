using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Zepwire.Server.Hubs;
using Zepwire.Server.Models;
using Zepwire.Server.Services;
using Zepwire.Server.Auth;
using Zepwire.Shared.Helpers;
using RatePolicyNames = Zepwire.Server.RateLimiting.PolicyNames;
using Zepwire.Server.Extensions;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class RemoteControlController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHub;
    private readonly IRemoteControlSessionCache _remoteControlSessionCache;
    private readonly IAgentHubSessionCache _serviceSessionCache;
    private readonly IDataService _dataService;
    private readonly IOtpProvider _otpProvider;
    private readonly SignInManager<ZepwireUser> _signInManager;
    private readonly ILogger<RemoteControlController> _logger;
    private readonly IServerInstanceInfo _instanceInfo;

    public RemoteControlController(
        SignInManager<ZepwireUser> signInManager,
        IDataService dataService,
        IRemoteControlSessionCache remoteControlSessionCache,
        IHubContext<AgentHub, IAgentHubClient> agentHub,
        IAgentHubSessionCache serviceSessionCache,
        IOtpProvider otpProvider,
        ILogger<RemoteControlController> logger,
        IServerInstanceInfo instanceInfo)
    {
        _dataService = dataService;
        _agentHub = agentHub;
        _remoteControlSessionCache = remoteControlSessionCache;
        _serviceSessionCache = serviceSessionCache;
        _otpProvider = otpProvider;
        _signInManager = signInManager;
        _logger = logger;
        _instanceInfo = instanceInfo;
    }

    [HttpGet("{deviceID}")]
    [EnableRateLimiting(RatePolicyNames.RemoteControl)]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("remote-control:connect")]
    public async Task<IActionResult> Get(string deviceID)
    {
        if (_instanceInfo.IsDraining)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "Server instance is restarting; please retry.");
        }

        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }
        
        return await InitiateRemoteControl(deviceID, orgId);
    }

    [HttpPost]
    [EnableRateLimiting(RatePolicyNames.RemoteControl)]
    [Obsolete("This method is deprecated. Use the GET method along with API keys instead.")]
    public async Task<IActionResult> Post([FromBody] RemoteControlRequest rcRequest)
    {
        if (string.IsNullOrWhiteSpace(rcRequest.Email) ||
            string.IsNullOrWhiteSpace(rcRequest.Password) ||
            string.IsNullOrWhiteSpace(rcRequest.DeviceID))
        {
            return BadRequest("Request body is missing required values.");
        }

        var userResult = await _dataService.GetUserByName(rcRequest.Email);
        if (!userResult.IsSuccess || userResult.Value == null)
        {
            return NotFound();
        }

        var user = userResult.Value;
        var orgId = user.OrganizationID;

        var settings = await _dataService.GetSettings();
        var orgConfig = await _dataService.GetOrganizationConfig(orgId);
        if (!settings.AllowApiLogin && !orgConfig.AllowApiLogin)
        {
            return NotFound();
        }

        if (!user.IsServerAdminApproved || user.MustChangePasswordOnLogin)
        {
            return Forbid();
        }

        if (!user.IsServerAdmin)
        {
            var role = PermissionResolver.ResolveEffectiveRole(user);
            var roleConfig = await _dataService.GetRolePermissions();
            var perms = PermissionResolver.ResolvePermissions(role, isServerAdmin: false, roleConfig);
            if (!perms.Contains("remote-control:connect"))
            {
                return Forbid();
            }
        }

        var result = await _signInManager.PasswordSignInAsync(rcRequest.Email, rcRequest.Password, false, true);
        if (result.Succeeded &&
            _dataService.DoesUserHaveAccessToDevice(rcRequest.DeviceID, user))
        {
            _logger.LogInformation("API login successful for {rcRequestEmail}.", rcRequest.Email);
            return await InitiateRemoteControl(rcRequest.DeviceID, orgId);
        }
        else if (result.IsLockedOut)
        {
            _logger.LogInformation("API login successful for {rcRequestEmail}.", rcRequest.Email);
            return Unauthorized("Account is locked.");
        }
        else if (result.RequiresTwoFactor)
        {
            _logger.LogInformation("API login successful for {rcRequestEmail}.", rcRequest.Email);
            return Unauthorized("Account requires two-factor authentication.");
        }
        _logger.LogInformation("API login unsuccessful due to bad attempt for {rcRequestEmail}.", rcRequest.Email);
        return BadRequest();
    }

    private async Task<IActionResult> InitiateRemoteControl(string deviceID, string orgId)
    {
        if (!_serviceSessionCache.TryGetByDeviceId(deviceID, out var targetDevice) ||
            !_serviceSessionCache.TryGetConnectionId(deviceID, out var serviceConnectionId))
        {
            return NotFound("The target device couldn't be found.");
        }

        if (targetDevice.OrganizationID != orgId)
        {
            return Unauthorized();
        }

        if (User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");

            if (!userResult.IsSuccess)
            {
                return Unauthorized();
            }

            if (!_dataService.DoesUserHaveAccessToDevice(targetDevice.ID, userResult.Value))
            {
                return Unauthorized();
            }
        }

        var sessionCount = _remoteControlSessionCache.Sessions.Count(x => x.OrganizationId == orgId);

        var sessionId = Guid.NewGuid();
        var accessKey = RandomGenerator.GenerateAccessKey();
        var orgConfig = await _dataService.GetOrganizationConfig(orgId);

        var session = new RemoteControlSession()
        {
            UnattendedSessionId = sessionId,
            UserConnectionId = HttpContext.Connection.Id,
            AgentConnectionId = serviceConnectionId,
            DeviceId = deviceID,
            MachineName = !string.IsNullOrWhiteSpace(targetDevice.DeviceName) ? targetDevice.DeviceName : deviceID,
            SerialNumber = targetDevice.SerialNumber ?? string.Empty,
            RequesterUserName = User.Identity?.Name ?? string.Empty,
            RequesterName = !string.IsNullOrWhiteSpace(User.Identity?.Name) ? User.Identity.Name : "Technician",
            OrganizationId = orgId,
            AccessKey = accessKey,
            NotifyUserOnStart = orgConfig.RemoteControlNotifyUser,
            RequireConsent = orgConfig.EnforceAttendedAccess,
            RequireAuthentication = orgConfig.RemoteControlRequiresAuthentication
        };

        var orgNameResult = await _dataService.GetOrganizationNameById(orgId);

        if (!orgNameResult.IsSuccess)
        {
            return BadRequest("Failed to resolve organization name.");
        }

        _remoteControlSessionCache.AddOrUpdate($"{sessionId}", session, (k, v) =>
        {
            v.AgentConnectionId = serviceConnectionId;
            v.UserConnectionId = HttpContext.Connection.Id;
            return v;
        });

        await _agentHub.Clients.Client(serviceConnectionId).RemoteControl(
            sessionId,
            accessKey,
            HttpContext.Connection.Id,
            string.Empty,
            orgNameResult.Value,
            orgId);

        var waitResult = await session.WaitForSessionReady(TimeSpan.FromSeconds(60));
        if (!waitResult)
        {
            return StatusCode(408, "The remote control process failed to start in time on the remote device.");
        }
       
        var otp = _otpProvider.GetOtp(targetDevice.ID);

        // F-19: secrets must not travel in the URL query string (server/proxy
        // logs, browser history). The viewer parses accessKey/otp from the
        // fragment (#...), which is never sent to the server.
        return Ok($"/Viewer?mode=Unattended&sessionId={sessionId}#accessKey={Uri.EscapeDataString(accessKey)}&otp={Uri.EscapeDataString(otp)}");
    }
}
