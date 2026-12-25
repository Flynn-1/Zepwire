using Zepwire.Shared.Extensions;
using Microsoft.AspNetCore.DataProtection;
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
    private readonly IDataProtector _tokenProtector;

    public DevicesController(
        IDataService dataService,
        Microsoft.AspNetCore.SignalR.IHubContext<Zepwire.Server.Hubs.AgentHub, Zepwire.Shared.Interfaces.IAgentHubClient> agentHubContext,
        IAgentHubSessionCache serviceSessionCache,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<DevicesController> logger)
    {
        _dataService = dataService;
        _agentHubContext = agentHubContext;
        _serviceSessionCache = serviceSessionCache;
        _tokenProtector = dataProtectionProvider.CreateProtector("Zepwire.EnrollmentTokens.v1");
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

    public class CreateEnrollmentTokenRequest
    {
        public string Label { get; set; } = string.Empty;
        public string? DefaultDeviceGroupId { get; set; }
        public DateTimeOffset? ExpiresAt { get; set; }
        public int? MaxUses { get; set; }
    }

    public class EnrollDeviceWithTokenRequest
    {
        public string EnrollmentToken { get; set; } = string.Empty;
        public string? DeviceId { get; set; }
        public string? DeviceName { get; set; }
    }

    [HttpGet("enrollment-tokens")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetEnrollmentTokens()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var tokens = await _dataService.GetEnrollmentTokens(orgId);
        return Ok(tokens);
    }

    [HttpPost("enrollment-tokens")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> CreateEnrollmentToken([FromBody] CreateEnrollmentTokenRequest request)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var createdBy = User?.Identity?.Name ?? "Admin";
        var (summary, plaintextToken) = await _dataService.CreateEnrollmentToken(
            orgId,
            request.Label,
            request.DefaultDeviceGroupId,
            request.ExpiresAt,
            request.MaxUses,
            createdBy);

        var encrypted = _tokenProtector.Protect(plaintextToken);
        await _dataService.SetEnrollmentTokenEncrypted(orgId, summary.Id, encrypted);
        summary.CanReveal = true;

        return Ok(new
        {
            token = summary,
            plaintextToken
        });
    }

    [HttpDelete("enrollment-tokens/{id}/permanent")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DeleteEnrollmentToken(string id)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var ok = await _dataService.DeleteEnrollmentToken(orgId, id);
        if (!ok)
        {
            return NotFound("Revoked enrollment token not found.");
        }

        return Ok(new { success = true });
    }

    [HttpGet("enrollment-tokens/{id}/reveal")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> RevealEnrollmentToken(string id)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var token = await _dataService.GetEnrollmentTokenById(orgId, id);
        if (token is null)
        {
            return NotFound("Enrollment token not found.");
        }

        if (token.IsRevoked || (token.ExpiresAt.HasValue && token.ExpiresAt.Value <= DateTimeOffset.UtcNow))
        {
            return BadRequest("Enrollment token is revoked or expired.");
        }

        if (string.IsNullOrEmpty(token.EncryptedToken))
        {
            return BadRequest("This token was created before command reveal was enabled. Create a new token to copy commands anytime.");
        }

        try
        {
            var plaintext = _tokenProtector.Unprotect(token.EncryptedToken);
            return Ok(new { token = plaintext });
        }
        catch (Exception ex)
        {
            var safeTokenId = (id ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
            _logger.LogWarning(ex, "Failed to decrypt enrollment token {TokenId}.", safeTokenId);
            return StatusCode(500, "Could not decrypt enrollment token.");
        }
    }

    [HttpDelete("enrollment-tokens/{id}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> RevokeEnrollmentToken(string id)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var ok = await _dataService.RevokeEnrollmentToken(orgId, id);
        if (!ok)
        {
            return NotFound("Enrollment token not found.");
        }

        return Ok(new { success = true });
    }

    [HttpPost("enroll")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(Zepwire.Server.RateLimiting.PolicyNames.Login)]
    public async Task<IActionResult> EnrollWithToken([FromBody] EnrollDeviceWithTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.EnrollmentToken))
        {
            return BadRequest("Enrollment token is required.");
        }

        var tokenResult = await _dataService.ValidateEnrollmentTokenAsync(request.EnrollmentToken);
        if (!tokenResult.IsSuccess || tokenResult.Value == null)
        {
            return Unauthorized(tokenResult.Reason ?? "Invalid enrollment token.");
        }

        var token = tokenResult.Value;
        var deviceId = !string.IsNullOrWhiteSpace(request.DeviceId) && Guid.TryParse(request.DeviceId.Trim(), out _)
            ? request.DeviceId.Trim()
            : Guid.NewGuid().ToString();

        var issued = await _dataService.IssueDeviceEnrollmentSecret(deviceId, token.OrganizationID);
        if (!issued.IsSuccess)
        {
            _logger.LogResult(issued);
            return BadRequest(issued.Reason);
        }

        await _dataService.IncrementEnrollmentTokenUsageAsync(token.Id);

        if (!string.IsNullOrWhiteSpace(token.DefaultDeviceGroupId))
        {
            await _dataService.AddDeviceToGroup(issued.Value.Device.ID, token.DefaultDeviceGroupId);
        }

        return Ok(new
        {
            deviceId = issued.Value.Device.ID,
            organizationId = issued.Value.Device.OrganizationID,
            deviceGroupId = token.DefaultDeviceGroupId,
            enrollmentSecret = issued.Value.EnrollmentSecret
        });
    }

    [HttpGet("metadata")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetOrgAssetMetadata()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        var json = await _dataService.GetOrgAssetMetadataJson(orgId);
        return Content(json, "application/json");
    }

    [HttpPut("metadata")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> SaveOrgAssetMetadata([FromBody] System.Text.Json.JsonElement payload)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        if (payload.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            return BadRequest("Metadata payload must be a JSON object.");
        }

        await _dataService.SaveOrgAssetMetadataJson(orgId, payload.GetRawText());
        return Ok(new { success = true });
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
