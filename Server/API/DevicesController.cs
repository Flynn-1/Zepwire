using Zepwire.Shared.Extensions;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;

namespace Zepwire.Server.API;

[ApiController]
[Route("api/[controller]")]
public class DevicesController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly ILogger<DevicesController> _logger;
    private readonly Microsoft.AspNetCore.SignalR.IHubContext<Zepwire.Server.Hubs.AgentHub, Zepwire.Shared.Interfaces.IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _serviceSessionCache;

    public DevicesController(
        IDataService dataService,
        Microsoft.AspNetCore.SignalR.IHubContext<Zepwire.Server.Hubs.AgentHub, Zepwire.Shared.Interfaces.IAgentHubClient> agentHubContext,
        IAgentHubSessionCache serviceSessionCache,
        ILogger<DevicesController> logger)
    {
        _dataService = dataService;
        _agentHubContext = agentHubContext;
        _serviceSessionCache = serviceSessionCache;
        _logger = logger;
    }


    // F-01: issue a one-time enrolment secret for a device. The plaintext is
    // returned exactly once to an authorized admin and must be delivered to
    // the agent via its protected identity store. Only its hash is persisted.
    [HttpPost("{deviceId}/enrollment-secret")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> IssueEnrollmentSecret(string deviceId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var result = await _dataService.IssueDeviceEnrollmentSecret(deviceId, orgId);
        if (!result.IsSuccess)
        {
            _logger.LogResult(result);
            return BadRequest(result.Reason);
        }

        return Ok(new
        {
            deviceId = result.Value.Device.ID,
            organizationId = result.Value.Device.OrganizationID,
            enrollmentSecret = result.Value.EnrollmentSecret
        });
    }

    // F-01: refused first-connect attempts for technician review.
    [HttpGet("pending-enrollments")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IEnumerable<PendingDeviceRequest>> GetPendingEnrollments()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Array.Empty<PendingDeviceRequest>();
        }

        return await _dataService.GetPendingDeviceRequests(orgId);
    }

    // F-01: approve a pending first-connect by issuing an enrolment secret for
    // its claimed device ID + organization (deliver via identity store).
    [HttpPost("pending-enrollments/{id}/approve")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> ApprovePendingEnrollment(string id)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var result = await _dataService.ApprovePendingDeviceRequest(id, orgId);
        if (!result.IsSuccess)
        {
            _logger.LogResult(result);
            return BadRequest(result.Reason);
        }

        return Ok(new
        {
            deviceId = result.Value.Device.ID,
            organizationId = result.Value.Device.OrganizationID,
            enrollmentSecret = result.Value.EnrollmentSecret
        });
    }

    [HttpPost("pending-enrollments/{id}/dismiss")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DismissPendingEnrollment(string id)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var result = await _dataService.DismissPendingDeviceRequest(id, orgId);
        if (!result.IsSuccess)
        {
            _logger.LogResult(result);
            return BadRequest(result.Reason);
        }

        return Ok();
    }

    [HttpPost("force-agent-update")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("deploy")]
    public async Task<IActionResult> ForceAgentUpdate()
    {
        if (User.Identity?.IsAuthenticated != true) return Forbid();
        var userRes = await _dataService.GetUserByName($"{User.Identity.Name}");
        if (!userRes.IsSuccess || userRes.Value is null || !userRes.Value.IsServerAdmin)
        {
            return Forbid();
        }

        var agentCleanPath = System.IO.Path.Combine(AppContext.BaseDirectory, "AgentClean", "*");
        var cmd = "$targetDir = if (Test-Path 'C:\\Program Files\\Zepwire\\Agent') { 'C:\\Program Files\\Zepwire\\Agent\\' } else { 'C:\\Program Files (x86)\\Zepwire\\Agent\\' }; " +
                  $"Copy-Item -Path '{agentCleanPath}' -Destination $targetDir -Force; Restart-Service Zepwire_Service";
        await _agentHubContext.Clients.All.ExecuteCommand(
            Zepwire.Shared.Enums.ScriptingShell.WinPS,
            cmd,
            "internal",
            "system",
            "internal",
            true
        );
        return Ok("Force agent update command dispatched.");
    }

    [HttpPost("trigger-update")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("deploy")]
    public async Task<IActionResult> TriggerUpdate()
    {
        if (User.Identity?.IsAuthenticated != true) return Forbid();
        var userRes = await _dataService.GetUserByName($"{User.Identity.Name}");
        if (!userRes.IsSuccess || userRes.Value is null || !userRes.Value.IsServerAdmin)
        {
            return Forbid();
        }

        await _agentHubContext.Clients.All.ReinstallAgent();
        return Ok("Agent update triggered for all connected devices.");
    }

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IEnumerable<Device>> Get()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            if (userResult.IsSuccess && userResult.Value != null)
            {
                if (Request.Headers.TryGetOrganizationId(out var headerOrgId) &&
                    !string.IsNullOrWhiteSpace(headerOrgId) &&
                    (userResult.Value.IsServerAdmin || PermissionResolver.IsOrganizationAdmin(userResult.Value)))
                {
                    return _dataService.GetAllDevices(headerOrgId);
                }

                return _dataService.GetDevicesForUser($"{User.Identity.Name}");
            }
        }

        if (Request.Headers.TryGetOrganizationId(out var orgId) && !string.IsNullOrWhiteSpace(orgId))
        {
            return _dataService.GetAllDevices(orgId);
        }

        return Array.Empty<Device>();
    }

    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    [HttpGet("{id}")]
    public async Task<ActionResult<Device>> Get(string id)
    {
        string? orgId = null;

        if (User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            _logger.LogResult(userResult);

            if (!userResult.IsSuccess)
            {
                return Unauthorized();
            }

            if (!_dataService.DoesUserHaveAccessToDevice(id, userResult.Value))
            {
                return Unauthorized();
            }
            
            orgId = userResult.Value.OrganizationID;
        }
        else if (!Request.Headers.TryGetOrganizationId(out orgId))
        {
            return Unauthorized();
        }

        var deviceResult = await _dataService.GetDevice(orgId, id);
        _logger.LogResult(deviceResult);

        if (!deviceResult.IsSuccess)
        {
            return NotFound();
        }

        return deviceResult.Value;
    }

    [HttpPut]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> Update([FromBody] DeviceSetupOptions deviceOptions)
    {
        if (string.IsNullOrWhiteSpace(deviceOptions?.DeviceID))
        {
            return BadRequest("DeviceId is required.");
        }

        string? orgId = null;

        if (User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            _logger.LogResult(userResult);

            if (!userResult.IsSuccess)
            {
                return Unauthorized();
            }

            if (!_dataService.DoesUserHaveAccessToDevice(deviceOptions.DeviceID, userResult.Value))
            {
                return Unauthorized();
            }
            
            orgId = userResult.Value.OrganizationID;

        }
        else if (!Request.Headers.TryGetOrganizationId(out orgId))
        {
            return Unauthorized();
        }

        var deviceResult = await _dataService.UpdateDevice(deviceOptions, orgId);
        _logger.LogResult(deviceResult);

        if (!deviceResult.IsSuccess)
        {
            return BadRequest();
        }
        return Created(Request.GetDisplayUrl(), deviceResult.Value);
    }

    [HttpPost]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    [Obsolete("Manual device creation is discontinued. Devices enroll automatically via the Zepwire Agent service.")]
    public async Task<IActionResult> Create([FromBody] DeviceSetupOptions deviceOptions)
    {
        if (deviceOptions == null || string.IsNullOrWhiteSpace(deviceOptions.DeviceID))
        {
            return BadRequest("DeviceID is required.");
        }

        var result = await _dataService.CreateDevice(deviceOptions);
        _logger.LogResult(result);

        if (!result.IsSuccess)
        {
            return BadRequest("Device already exists.  Use Put with authorization to update the device.");
        }
        return Created(Request.GetDisplayUrl(), result.Value);
    }

    [HttpDelete("{id}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:delete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            if (!userResult.IsSuccess || !_dataService.DoesUserHaveAccessToDevice(id, userResult.Value))
            {
                return Unauthorized();
            }
        }
        else if (Request.Headers.TryGetOrganizationId(out var orgId))
        {
            var devCheck = await _dataService.GetDevice(orgId, id);
            if (!devCheck.IsSuccess)
            {
                return NotFound();
            }
        }
        else
        {
            return Unauthorized();
        }

        try
        {
            if (_serviceSessionCache.TryGetConnectionId(id, out var connectionId))
            {
                await _agentHubContext.Clients.Client(connectionId).UninstallAgent();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send uninstall command to agent {DeviceId} before deletion (non-fatal).", id);
        }

        _dataService.RemoveDevices(new[] { id });
        return Ok();
    }

    [HttpPost("{deviceId}/winget-upgrade")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> TriggerWingetUpgrade(string deviceId)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            if (!userResult.IsSuccess || !_dataService.DoesUserHaveAccessToDevice(deviceId, userResult.Value))
            {
                return Unauthorized();
            }
        }
        else if (Request.Headers.TryGetOrganizationId(out var orgId))
        {
            var devCheck = await _dataService.GetDevice(orgId, deviceId);
            if (!devCheck.IsSuccess)
            {
                return NotFound();
            }
        }
        else
        {
            return Unauthorized();
        }

        if (_serviceSessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            await _agentHubContext.Clients.Client(connectionId).RunWingetUpgrade(string.Empty);
            return Ok(new { Message = "Winget upgrade command sent to agent." });
        }

        return NotFound("Agent is offline or not found.");
    }

    [HttpPost("{deviceId}/scan")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [ValidateDeviceAccess("deviceId")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> TriggerScan(string deviceId)
    {
        if (_serviceSessionCache.TryGetConnectionId(deviceId, out var connectionId))
        {
            await _agentHubContext.Clients.Client(connectionId).TriggerHeartbeat();
            return Ok(new { Message = "Scan command sent to agent." });
        }

        return NotFound("Agent is offline or not found.");
    }

    [HttpPut("{id}/Tags")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> UpdateTags(string id, [FromBody] string tags)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized();

        var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
        if (!userResult.IsSuccess || !_dataService.DoesUserHaveAccessToDevice(id, userResult.Value))
            return Unauthorized();

        await _dataService.UpdateTags(id, tags ?? string.Empty);
        return NoContent();
    }

    [HttpPut("{id}/Notes")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> UpdateNotes(string id, [FromBody] string notes)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Unauthorized();

        var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
        if (!userResult.IsSuccess || !_dataService.DoesUserHaveAccessToDevice(id, userResult.Value))
            return Unauthorized();

        await _dataService.UpdateDevice(id, null, null, null, notes);
        return NoContent();
    }
}
