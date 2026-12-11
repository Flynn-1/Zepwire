using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Utilities;
using RatePolicyNames = Zepwire.Server.RateLimiting.PolicyNames;

namespace Zepwire.Server.API;

public class MdmLockRequest
{
    public string Pin { get; set; } = string.Empty;
    public string? Message { get; set; }
}

public class MdmEraseRequest
{
    public string Pin { get; set; } = string.Empty;
}

public class MdmSettingsRequest
{
    public bool AutoPushPppcOnEnroll { get; set; }
}

public class MdmRemoveProfileRequest
{
    public string Identifier { get; set; } = string.Empty;
}

public class MdmSecurityPolicyRequest
{
    public bool EnableFirewall { get; set; } = true;
    public bool EnableStealthMode { get; set; } = true;
    public bool EnforceGatekeeper { get; set; } = true;
    public int MinPasscodeLength { get; set; } = 8;
    public int MaxInactivityMinutes { get; set; } = 15;
    public bool LockAgentLoginItem { get; set; } = true;
}

public class MdmRestrictionsRequest
{
    public bool AllowAirDrop { get; set; } = true;
    public bool AllowCloudDocumentSync { get; set; } = true;
    public bool AllowCamera { get; set; } = true;
    public bool AllowSafariAutoFill { get; set; } = true;
    public int OsUpdateDeferralDays { get; set; } = 0;
}

public class MdmWifiProfileRequest
{
    public string Ssid { get; set; } = string.Empty;
    public string EncryptionType { get; set; } = "WPA2";
    public string? Password { get; set; }
    public bool AutoJoin { get; set; } = true;
    public bool IsHidden { get; set; } = false;
}

public class MdmInstallUpdatesRequest
{
    public string? ProductKey { get; set; }
}

public class MdmPolicyTemplateRequest
{
    public string Name { get; set; } = string.Empty;
    public string PolicyType { get; set; } = "security";
    public string PayloadJson { get; set; } = "{}";
    public bool AutoApplyOnEnroll { get; set; } = false;
    public string? OrganizationId { get; set; }
}

public class MdmDeployTemplateRequest
{
    public List<string> Udids { get; set; } = new();
}

public class MdmBulkActionRequest
{
    public List<string> Udids { get; set; } = new();
    public string Action { get; set; } = string.Empty;
}

public class MdmInstallAppRequest
{
    public List<string> Udids { get; set; } = new();
    public string PkgUrl { get; set; } = string.Empty;
    public string? Title { get; set; }
    public string? BundleId { get; set; }
    public string? BundleVersion { get; set; }
    public string? Sha256 { get; set; }
}

public class MdmUnlockUserRequest
{
    public string UserName { get; set; } = string.Empty;
}

public class MdmCreateLocalUserRequest
{
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool IsAdmin { get; set; } = false;
}

public class MdmResetUserPasswordRequest
{
    public string UserName { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
    public string? AdminUser { get; set; }
    public string? AdminPassword { get; set; }
}

public class MdmRemoveAppRequest
{
    public string Identifier { get; set; } = string.Empty;
}

public class MdmVpnProfileRequest
{
    public string Name { get; set; } = "Zepwire VPN";
    public string ServerAddress { get; set; } = string.Empty;
    public string RemoteIdentifier { get; set; } = string.Empty;
    public string? LocalIdentifier { get; set; }
    public string? SharedSecret { get; set; }
}

public class MdmHttpProxyRequest
{
    public string ProxyType { get; set; } = "Manual";
    public string? ProxyServer { get; set; }
    public int? ProxyPort { get; set; }
    public string? PacUrl { get; set; }
}

public class MdmUpdateUserRoleRequest
{
    public string UserName { get; set; } = string.Empty;
    public bool MakeAdmin { get; set; }
}

public class MdmRenameUserRequest
{
    public string OldUserName { get; set; } = string.Empty;
    public string? NewUserName { get; set; }
    public string? NewFullName { get; set; }
}

public class MdmDeleteUserRequest
{
    public string UserName { get; set; } = string.Empty;
}

[ApiController]
[Route("api/[controller]")]
[IgnoreAntiforgeryToken]
public class MdmController : ControllerBase
{
    private readonly IAppDbFactory _appDbFactory;
    private readonly IAuthService _authService;
    private readonly MdmService _mdmService;
    private readonly ILogger<MdmController> _logger;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _serviceSessionCache;
    private readonly IExpiringTokenService _expiringTokenService;
    private readonly IDistributedCache _distributedCache;
    private readonly IDataService _dataService;

    public MdmController(
        IAppDbFactory appDbFactory,
        IAuthService authService,
        MdmService mdmService,
        ILogger<MdmController> logger,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IAgentHubSessionCache serviceSessionCache,
        IExpiringTokenService expiringTokenService,
        IDistributedCache distributedCache,
        IDataService dataService)
    {
        _appDbFactory = appDbFactory;
        _authService = authService;
        _mdmService = mdmService;
        _logger = logger;
        _agentHubContext = agentHubContext;
        _serviceSessionCache = serviceSessionCache;
        _expiringTokenService = expiringTokenService;
        _distributedCache = distributedCache;
        _dataService = dataService;
    }

    private async Task<string?> ResolveEffectiveOrgId()
    {
        if (Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId))
        {
            return headerOrgId;
        }
        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && userRes.Value != null && !string.IsNullOrWhiteSpace(userRes.Value.OrganizationID))
        {
            return userRes.Value.OrganizationID;
        }
        return null;
    }

    private async Task<bool> CanCallerEditSecretsAsync()
    {
        if (User?.Identity?.IsAuthenticated == true)
        {
            var userRes = await _authService.GetUser();
            if (!userRes.IsSuccess || userRes.Value == null) return false;
            if (userRes.Value.IsServerAdmin) return true;
            var role = PermissionResolver.ResolveEffectiveRole(userRes.Value);
            var permsCfg = await _dataService.GetRolePermissions();
            return PermissionResolver.ResolvePermissions(role, false, permsCfg).Contains("inventory:edit");
        }
        if (HttpContext.Items.TryGetValue("ValidatedApiToken", out var obj) && obj is ApiToken tok)
        {
            return tok.Scope == ApiTokenScope.FullAccess || tok.Scope.HasFlag(ApiTokenScope.DevicesWrite);
        }
        return false;
    }

    private async Task<bool> IsAuthorizedForOrgAsync(AppDb db, string? targetOrgId)
    {
        var effectiveOrgId = await ResolveEffectiveOrgId();
        if (User?.Identity?.IsAuthenticated == true)
        {
            var userRes = await _authService.GetUser();
            if (userRes.IsSuccess && userRes.Value != null && userRes.Value.IsServerAdmin)
            {
                return true;
            }
            if (string.IsNullOrWhiteSpace(effectiveOrgId))
            {
                return false;
            }
            if (string.Equals(targetOrgId, effectiveOrgId, StringComparison.Ordinal))
            {
                return true;
            }
            if (userRes.IsSuccess && userRes.Value != null && PermissionResolver.IsOrganizationAdmin(userRes.Value) && !string.IsNullOrWhiteSpace(targetOrgId))
            {
                return await db.Organizations.AsNoTracking()
                    .AnyAsync(o => o.ID == targetOrgId && o.ParentOrganizationId == userRes.Value.OrganizationID);
            }
            return false;
        }

        return !string.IsNullOrWhiteSpace(effectiveOrgId) &&
               string.Equals(targetOrgId, effectiveOrgId, StringComparison.Ordinal);
    }

    private async Task<MdmDevice?> GetAuthorizedMdmDeviceAsync(AppDb db, string udid)
    {
        var device = await db.MdmDevices.FindAsync(udid);
        if (device == null) return null;
        return await IsAuthorizedForOrgAsync(db, device.OrganizationID) ? device : null;
    }

    private async Task<MdmConfig?> GetOrCreateConfig(AppDb db, string? orgId)
    {
        var config = await db.MdmConfigs.FirstOrDefaultAsync(c => c.OrganizationID == orgId);
        if (config == null && !string.IsNullOrEmpty(orgId))
        {
            config = await db.MdmConfigs.FirstOrDefaultAsync(c => c.OrganizationID == null);
        }
        return config;
    }

    #region Admin Portal Endpoints

    [HttpGet("config")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetConfig()
    {
        var orgId = await ResolveEffectiveOrgId();
        using var db = _appDbFactory.GetContext();
        var config = await GetOrCreateConfig(db, orgId);

        if (config == null)
        {
            return Ok(new
            {
                hasPushCert = false,
                pushTopic = (string?)null,
                pushCertSubject = (string?)null,
                pushCertExpiresAt = (DateTimeOffset?)null,
                hasIdentityCa = false,
                autoPushPppcOnEnroll = true
            });
        }

        return Ok(new
        {
            hasPushCert = !string.IsNullOrWhiteSpace(config.PushCertP12Base64),
            pushTopic = config.PushTopic,
            pushCertSubject = config.PushCertSubject,
            pushCertExpiresAt = config.PushCertExpiresAt,
            hasIdentityCa = !string.IsNullOrWhiteSpace(config.IdentityCaP12Base64),
            autoPushPppcOnEnroll = config.AutoPushPppcOnEnroll
        });
    }

    [HttpPost("config/settings")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> UpdateSettings([FromBody] MdmSettingsRequest request)
    {
        var orgId = await ResolveEffectiveOrgId();
        using var db = _appDbFactory.GetContext();
        var config = await db.MdmConfigs.FirstOrDefaultAsync(c => c.OrganizationID == orgId);
        if (config == null)
        {
            config = new MdmConfig { OrganizationID = orgId };
            await db.MdmConfigs.AddAsync(config);
        }

        config.AutoPushPppcOnEnroll = request.AutoPushPppcOnEnroll;
        config.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        return Ok(new { autoPushPppcOnEnroll = config.AutoPushPppcOnEnroll });
    }

    [HttpPost("config/push-cert")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> UploadPushCertificate([FromForm] IFormFile file, [FromForm] string? password = null)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest("Please select a .p12 APNs Push Certificate file.");
        }

        byte[] p12Bytes;
        using (var ms = new MemoryStream())
        {
            await file.CopyToAsync(ms);
            p12Bytes = ms.ToArray();
        }

        var inspection = _mdmService.InspectPushCertificate(p12Bytes, password);
        if (!inspection.Success)
        {
            return BadRequest(inspection.Error ?? "Invalid push certificate.");
        }

        if (string.IsNullOrWhiteSpace(inspection.Topic))
        {
            return BadRequest("Could not extract APNs Topic (com.apple.mgmt.External.*) from the certificate Subject.");
        }

        var orgId = await ResolveEffectiveOrgId();
        using var db = _appDbFactory.GetContext();
        var config = await db.MdmConfigs.FirstOrDefaultAsync(c => c.OrganizationID == orgId);
        if (config == null)
        {
            config = new MdmConfig { OrganizationID = orgId };
            await db.MdmConfigs.AddAsync(config);
        }

        config.PushCertP12Base64 = _mdmService.SecretProtection.Protect(Convert.ToBase64String(p12Bytes));
        config.PushCertPassword = _mdmService.SecretProtection.Protect(password ?? string.Empty);
        config.PushTopic = inspection.Topic;
        config.PushCertSubject = inspection.Subject;
        config.PushCertExpiresAt = inspection.ExpiresAt;
        config.UpdatedAt = DateTimeOffset.UtcNow;

        _mdmService.EnsureIdentityCa(config);
        await db.SaveChangesAsync();

        return Ok(new
        {
            hasPushCert = true,
            pushTopic = config.PushTopic,
            pushCertSubject = config.PushCertSubject,
            pushCertExpiresAt = config.PushCertExpiresAt,
            hasIdentityCa = true
        });
    }

    [HttpGet("enroll-profile")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> DownloadEnrollmentProfile()
    {
        var orgId = await ResolveEffectiveOrgId();
        using var db = _appDbFactory.GetContext();
        var config = await GetOrCreateConfig(db, orgId);

        if (config == null || string.IsNullOrWhiteSpace(config.PushCertP12Base64) || string.IsNullOrWhiteSpace(config.PushTopic))
        {
            return BadRequest("Please upload your Apple APNs MDM Push Certificate (.p12) first.");
        }

        var (clientP12, clientPassword, caDer) = _mdmService.IssueEnrollmentIdentity(config, orgId ?? "global");
        await db.SaveChangesAsync();

        var settings = await _dataService.GetSettings();
        var serverBaseUrl = !string.IsNullOrWhiteSpace(settings.ServerUrl)
            ? settings.ServerUrl.TrimEnd('/')
            : $"{Request.Scheme}://{Request.Host.Value}";

        var profileXml = _mdmService.BuildEnrollmentProfile(serverBaseUrl, orgId ?? "", config.PushTopic, clientP12, clientPassword, caDer);
        var bytes = Encoding.UTF8.GetBytes(profileXml);
        return File(bytes, "application/x-apple-aspen-config", "Zepwire-MDM-Enroll.mobileconfig");
    }

    [HttpGet("devices")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetDevices()
    {
        var orgId = await ResolveEffectiveOrgId();
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        using var db = _appDbFactory.GetContext();
        var devices = await db.MdmDevices
            .AsNoTracking()
            .Where(d => d.OrganizationID == orgId)
            .OrderByDescending(d => d.LastCheckIn)
            .ToListAsync();

        var canEdit = await CanCallerEditSecretsAsync();
        foreach (var d in devices)
        {
            d.PushMagic = null;
            d.DeviceTokenBase64 = null;
            d.UnlockTokenBase64 = null;
            d.FileVaultRecoveryKey = canEdit ? _mdmService.SecretProtection.Unprotect(d.FileVaultRecoveryKey) : null;
            d.ActivationLockBypassCode = canEdit ? _mdmService.SecretProtection.Unprotect(d.ActivationLockBypassCode) : null;
        }

        return Ok(devices);
    }

    [HttpGet("devices/{udid}/commands")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetDeviceCommands(string udid)
    {
        using var db = _appDbFactory.GetContext();
        var device = await GetAuthorizedMdmDeviceAsync(db, udid);
        if (device == null) return NotFound("MDM device not found.");

        var commands = await db.MdmCommands
            .AsNoTracking()
            .Where(c => c.MdmDeviceUDID == udid && c.OrganizationID == device.OrganizationID)
            .OrderByDescending(c => c.CreatedAt)
            .Take(50)
            .ToListAsync();
        return Ok(commands);
    }

    [HttpPost("devices/{udid}/push-pppc")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> PushPppc(string udid)
    {
        var profileB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(MdmService.BuildPppcProfileXml()));
        var extraXml = $"<key>Payload</key><data>{profileB64}</data>";
        return await QueueAndWake(udid, "InstallProfile", "Push Full Disk Access & Accessibility (PPPC)", extraXml);
    }

    [HttpPost("devices/{udid}/push-filevault")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> PushFileVault(string udid)
    {
        var profileB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(MdmService.BuildFileVaultProfileXml()));
        var extraXml = $"<key>Payload</key><data>{profileB64}</data>";
        return await QueueAndWake(udid, "InstallProfile", "Enforce FileVault 2 & Key Escrow", extraXml);
    }

    [HttpPost("devices/{udid}/push-custom-profile")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> PushCustomProfile(string udid, [FromForm] IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest("Please select a .mobileconfig profile file.");
        }

        byte[] profileBytes;
        using (var ms = new MemoryStream())
        {
            await file.CopyToAsync(ms);
            profileBytes = ms.ToArray();
        }

        var profileB64 = Convert.ToBase64String(profileBytes);
        var extraXml = $"<key>Payload</key><data>{profileB64}</data>";
        return await QueueAndWake(udid, "InstallProfile", $"Install Profile: {file.FileName}", extraXml);
    }

    [HttpPost("devices/{udid}/sync")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> SyncDevice(string udid)
    {
        using (var db = _appDbFactory.GetContext())
        {
            if (await GetAuthorizedMdmDeviceAsync(db, udid) == null)
            {
                return NotFound("MDM device not found.");
            }
        }
        var queriesXml = """
            <key>Queries</key>
            <array>
                <string>UDID</string>
                <string>DeviceName</string>
                <string>OSVersion</string>
                <string>BuildVersion</string>
                <string>ModelName</string>
                <string>Model</string>
                <string>SerialNumber</string>
                <string>AvailableDeviceCapacity</string>
                <string>DeviceCapacity</string>
                <string>IsSupervised</string>
                <string>IsActivationLockManageable</string>
            </array>
            """;
        await QueueCommandOnly(udid, "DeviceInformation", "Sync Hardware & OS Info", queriesXml);
        return await QueueAndWake(udid, "SecurityInfo", "Sync FileVault & Security Info", "");
    }

    [HttpGet("templates")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetTemplates()
    {
        var orgId = await ResolveEffectiveOrgId();
        if (string.IsNullOrWhiteSpace(orgId)) return Forbid();
        using var db = _appDbFactory.GetContext();
        var templates = await db.MdmPolicyTemplates
            .Where(t => t.OrganizationID == orgId || t.OrganizationID == null)
            .OrderByDescending(t => t.UpdatedAt)
            .ToListAsync();
        return Ok(templates);
    }

    [HttpPost("templates")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> CreateTemplate([FromBody] MdmPolicyTemplateRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest("Template name is required.");
        }

        var orgId = await ResolveEffectiveOrgId();
        if (string.IsNullOrWhiteSpace(orgId)) return Forbid();
        using var db = _appDbFactory.GetContext();
        var template = new MdmPolicyTemplate
        {
            ID = Guid.NewGuid().ToString(),
            OrganizationID = orgId,
            Name = request.Name.Trim(),
            PolicyType = string.IsNullOrWhiteSpace(request.PolicyType) ? "security" : request.PolicyType.Trim().ToLowerInvariant(),
            PayloadJson = string.IsNullOrWhiteSpace(request.PayloadJson) ? "{}" : request.PayloadJson,
            AutoApplyOnEnroll = request.AutoApplyOnEnroll,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.MdmPolicyTemplates.Add(template);
        await db.SaveChangesAsync();
        return Ok(template);
    }

    [HttpPut("templates/{id}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> UpdateTemplate(string id, [FromBody] MdmPolicyTemplateRequest request)
    {
        using var db = _appDbFactory.GetContext();
        var template = await db.MdmPolicyTemplates.FindAsync(id);
        if (template == null) return NotFound("Template not found.");
        if (!await IsAuthorizedForOrgAsync(db, template.OrganizationID)) return Forbid();

        if (!string.IsNullOrWhiteSpace(request.Name)) template.Name = request.Name.Trim();
        if (!string.IsNullOrWhiteSpace(request.PolicyType)) template.PolicyType = request.PolicyType.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(request.PayloadJson)) template.PayloadJson = request.PayloadJson;
        template.AutoApplyOnEnroll = request.AutoApplyOnEnroll;
        template.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync();
        return Ok(template);
    }

    [HttpDelete("templates/{id}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DeleteTemplate(string id)
    {
        using var db = _appDbFactory.GetContext();
        var template = await db.MdmPolicyTemplates.FindAsync(id);
        if (template == null) return NotFound("Template not found.");
        if (!await IsAuthorizedForOrgAsync(db, template.OrganizationID)) return Forbid();
        db.MdmPolicyTemplates.Remove(template);
        await db.SaveChangesAsync();
        return Ok(new { deleted = true });
    }

    [HttpPost("templates/{id}/deploy")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DeployTemplate(string id, [FromBody] MdmDeployTemplateRequest request)
    {
        var orgId = await ResolveEffectiveOrgId();
        if (string.IsNullOrWhiteSpace(orgId)) return Forbid();

        using var db = _appDbFactory.GetContext();
        var template = await db.MdmPolicyTemplates.FindAsync(id);
        if (template == null) return NotFound("Template not found.");
        if (template.OrganizationID != null && !await IsAuthorizedForOrgAsync(db, template.OrganizationID)) return Forbid();

        var extraXml = BuildTemplateExtraXml(template);
        if (extraXml == null) return BadRequest("Invalid template payload.");

        var targetQuery = db.MdmDevices.Where(d => d.Status == "Enrolled" && d.OrganizationID == orgId);
        if (request?.Udids != null && request.Udids.Count > 0)
        {
            targetQuery = targetQuery.Where(d => request.Udids.Contains(d.UDID));
        }

        var devices = await targetQuery.ToListAsync();
        if (devices.Count == 0) return BadRequest("No enrolled Macs matched.");

        int pushedCount = 0;
        foreach (var dev in devices)
        {
            await QueueCommandOnly(dev.UDID, "InstallProfile", $"Deploy Template: {template.Name}", extraXml);
            var cfg = await GetOrCreateConfig(db, dev.OrganizationID);
            if (cfg != null)
            {
                var (ok, _) = await _mdmService.SendApnsWakeupAsync(cfg, dev);
                if (ok) pushedCount++;
            }
        }

        return Ok(new
        {
            queued = devices.Count,
            pushed = pushedCount > 0,
            message = $"Queued '{template.Name}' for {devices.Count} Mac(s) ({pushedCount} APNs push sent)."
        });
    }

    [HttpPost("devices/bulk")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> BulkAction([FromBody] MdmBulkActionRequest request)
    {
        if (request?.Udids == null || request.Udids.Count == 0)
        {
            return BadRequest("Select at least one Mac.");
        }

        var orgId = await ResolveEffectiveOrgId();
        if (string.IsNullOrWhiteSpace(orgId)) return Forbid();

        using var db = _appDbFactory.GetContext();
        var devices = await db.MdmDevices
            .Where(d => request.Udids.Contains(d.UDID) && d.Status == "Enrolled" && d.OrganizationID == orgId)
            .ToListAsync();
        if (devices.Count == 0) return BadRequest("No enrolled Macs selected.");

        var action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
        int pushedCount = 0;

        foreach (var dev in devices)
        {
            switch (action)
            {
                case "sync":
                    var queriesXml = """
                        <key>Queries</key>
                        <array>
                            <string>UDID</string>
                            <string>DeviceName</string>
                            <string>OSVersion</string>
                            <string>BuildVersion</string>
                            <string>ModelName</string>
                            <string>Model</string>
                            <string>SerialNumber</string>
                            <string>AvailableDeviceCapacity</string>
                            <string>DeviceCapacity</string>
                            <string>IsSupervised</string>
                            <string>IsActivationLockManageable</string>
                        </array>
                        """;
                    await QueueCommandOnly(dev.UDID, "DeviceInformation", "Bulk Sync Hardware & OS", queriesXml);
                    await QueueCommandOnly(dev.UDID, "SecurityInfo", "Bulk Sync Security Info", "");
                    break;
                case "push-pppc":
                    var pppcB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(MdmService.BuildPppcProfileXml()));
                    await QueueCommandOnly(dev.UDID, "InstallProfile", "Bulk Push PPPC Permissions", $"<key>Payload</key><data>{pppcB64}</data>");
                    break;
                case "push-filevault":
                    var fvB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(MdmService.BuildFileVaultProfileXml()));
                    await QueueCommandOnly(dev.UDID, "InstallProfile", "Bulk Enforce FileVault", $"<key>Payload</key><data>{fvB64}</data>");
                    break;
                case "refresh-profiles":
                    await QueueCommandOnly(dev.UDID, "ProfileList", "Bulk Refresh Installed Profiles", "");
                    break;
                case "check-updates":
                    await QueueCommandOnly(dev.UDID, "AvailableOSUpdates", "Bulk Check macOS Updates", "");
                    break;
                case "install-updates":
                    var updXml = "<key>Updates</key><array><dict><key>InstallAction</key><string>InstallASAP</string></dict></array>";
                    await QueueCommandOnly(dev.UDID, "ScheduleOSUpdate", "Bulk Install macOS Updates", updXml);
                    break;
                default:
                    return BadRequest($"Unsupported bulk action: {request.Action}");
            }

            var cfg = await GetOrCreateConfig(db, dev.OrganizationID);
            if (cfg != null)
            {
                var (ok, _) = await _mdmService.SendApnsWakeupAsync(cfg, dev);
                if (ok) pushedCount++;
            }
        }

        return Ok(new
        {
            queued = devices.Count,
            pushed = pushedCount > 0,
            message = $"Queued bulk '{action}' for {devices.Count} Mac(s) ({pushedCount} APNs push sent)."
        });
    }

    [HttpGet("manifest/{token}.plist")]
    [AllowAnonymous]
    public IActionResult GetSoftwareManifest(string token)
    {
        try
        {
            if (!_mdmService.SecretProtection.TryVerifySignedToken(token, out var json, TimeSpan.FromDays(30)) ||
                string.IsNullOrWhiteSpace(json))
            {
                return NotFound();
            }

            var req = System.Text.Json.JsonSerializer.Deserialize<MdmInstallAppRequest>(
                json,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (req == null ||
                string.IsNullOrWhiteSpace(req.PkgUrl) ||
                !Uri.TryCreate(req.PkgUrl.Trim(), UriKind.Absolute, out var pkgUri) ||
                pkgUri.Scheme != Uri.UriSchemeHttps)
            {
                return NotFound();
            }

            var plistXml = MdmService.BuildSoftwareManifestPlist(
                req.PkgUrl,
                req.Title ?? "Managed Package",
                req.BundleId ?? "com.zepwire.pkg.managed",
                req.BundleVersion ?? "1.0",
                req.Sha256);
            return Content(plistXml, "application/xml", Encoding.UTF8);
        }
        catch
        {
            return NotFound();
        }
    }

    [HttpPost("devices/install-app")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> InstallApplication([FromBody] MdmInstallAppRequest request)
    {
        if (request?.Udids == null || request.Udids.Count == 0)
        {
            return BadRequest("Select at least one Mac.");
        }
        if (string.IsNullOrWhiteSpace(request.PkgUrl) || !Uri.TryCreate(request.PkgUrl.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return BadRequest("A valid HTTPS URL to a signed .pkg installer is required.");
        }

        var orgId = await ResolveEffectiveOrgId();
        if (string.IsNullOrWhiteSpace(orgId)) return Forbid();

        using var db = _appDbFactory.GetContext();
        var devices = await db.MdmDevices
            .Where(d => request.Udids.Contains(d.UDID) && d.Status == "Enrolled" && d.OrganizationID == orgId)
            .ToListAsync();
        if (devices.Count == 0) return BadRequest("No enrolled Macs selected.");

        var bundleId = request.BundleId;
        var bundleVersion = request.BundleVersion;
        var title = request.Title;
        if (string.IsNullOrWhiteSpace(bundleId))
        {
            var (detectedId, detectedVer, detectedTitle) = await MdmService.TryExtractPkgMetadataAsync(request.PkgUrl.Trim());
            if (!string.IsNullOrWhiteSpace(detectedId)) bundleId = detectedId;
            if (string.IsNullOrWhiteSpace(bundleVersion) && !string.IsNullOrWhiteSpace(detectedVer)) bundleVersion = detectedVer;
            if (string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(detectedTitle)) title = detectedTitle;
        }

        var manifestPayload = System.Text.Json.JsonSerializer.Serialize(new
        {
            pkgUrl = request.PkgUrl.Trim(),
            title,
            bundleId,
            bundleVersion,
            sha256 = request.Sha256
        });
        var token = _mdmService.SecretProtection.SignToken(manifestPayload);

        var settings = await _dataService.GetSettings();
        var serverBaseUrl = !string.IsNullOrWhiteSpace(settings.ServerUrl)
            ? settings.ServerUrl.TrimEnd('/')
            : $"{Request.Scheme}://{Request.Host.Value}";
        var manifestUrl = $"{serverBaseUrl}/api/Mdm/manifest/{Uri.EscapeDataString(token)}.plist";
        var extraXml = MdmService.BuildInstallApplicationCommandExtraXml(manifestUrl);

        var label = $"Install PKG: {(string.IsNullOrWhiteSpace(request.Title) ? uri.Segments.LastOrDefault() : request.Title!.Trim())}";
        int pushedCount = 0;

        foreach (var dev in devices)
        {
            await QueueCommandOnly(dev.UDID, "InstallApplication", label, extraXml);
            var cfg = await GetOrCreateConfig(db, dev.OrganizationID);
            if (cfg != null)
            {
                var (ok, _) = await _mdmService.SendApnsWakeupAsync(cfg, dev);
                if (ok) pushedCount++;
            }
        }

        return Ok(new
        {
            queued = devices.Count,
            pushed = pushedCount > 0,
            message = $"Queued InstallApplication for {devices.Count} Mac(s) ({pushedCount} APNs push sent)."
        });
    }

    private static string? BuildTemplateExtraXml(MdmPolicyTemplate template)
    {
        try
        {
            var type = (template.PolicyType ?? "security").ToLowerInvariant();
            string xml;
            if (type == "security")
            {
                var req = System.Text.Json.JsonSerializer.Deserialize<MdmSecurityPolicyRequest>(
                    template.PayloadJson,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new MdmSecurityPolicyRequest();
                xml = MdmService.BuildSecurityProfileXml(
                    req.EnableFirewall,
                    req.EnableStealthMode,
                    req.EnforceGatekeeper,
                    req.MinPasscodeLength,
                    req.MaxInactivityMinutes,
                    req.LockAgentLoginItem);
            }
            else if (type == "restrictions")
            {
                var req = System.Text.Json.JsonSerializer.Deserialize<MdmRestrictionsRequest>(
                    template.PayloadJson,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new MdmRestrictionsRequest();
                xml = MdmService.BuildRestrictionsProfileXml(
                    req.AllowAirDrop,
                    req.AllowCloudDocumentSync,
                    req.AllowCamera,
                    req.AllowSafariAutoFill,
                    req.OsUpdateDeferralDays);
            }
            else if (type == "wifi")
            {
                var req = System.Text.Json.JsonSerializer.Deserialize<MdmWifiProfileRequest>(
                    template.PayloadJson,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new MdmWifiProfileRequest();
                if (string.IsNullOrWhiteSpace(req.Ssid)) return null;
                xml = MdmService.BuildWifiProfileXml(req.Ssid, req.EncryptionType, req.Password, req.AutoJoin, req.IsHidden);
            }
            else if (type == "custom")
            {
                var obj = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(template.PayloadJson);
                if (obj != null && obj.TryGetValue("base64", out var b64) && !string.IsNullOrWhiteSpace(b64))
                {
                    return $"<key>Payload</key><data>{b64}</data>";
                }
                return null;
            }
            else
            {
                return null;
            }

            var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));
            return $"<key>Payload</key><data>{encoded}</data>";
        }
        catch
        {
            return null;
        }
    }

    [HttpPost("devices/{udid}/lock")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> LockDevice(string udid, [FromBody] MdmLockRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Pin) || request.Pin.Trim().Length != 6 || !request.Pin.Trim().All(char.IsDigit))
        {
            return BadRequest("A 6-digit numeric PIN is required to lock a Mac.");
        }

        var msgXml = !string.IsNullOrWhiteSpace(request.Message)
            ? $"<key>Message</key><string>{SecurityElement.Escape(request.Message.Trim())}</string>"
            : string.Empty;
        var extraXml = $"<key>PIN</key><string>{request.Pin.Trim()}</string>{msgXml}";
        return await QueueAndWake(udid, "DeviceLock", "Lock Device", extraXml);
    }

    [HttpPost("devices/{udid}/restart")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> RestartDevice(string udid)
    {
        return await QueueAndWake(udid, "RestartDevice", "Restart Device", "");
    }

    [HttpPost("devices/{udid}/erase")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> EraseDevice(string udid, [FromBody] MdmEraseRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Pin) || request.Pin.Trim().Length != 6 || !request.Pin.Trim().All(char.IsDigit))
        {
            return BadRequest("A 6-digit numeric PIN is required to erase a Mac.");
        }

        var extraXml = $"<key>PIN</key><string>{request.Pin.Trim()}</string>";
        return await QueueAndWake(udid, "EraseDevice", "Erase Device (Factory Wipe)", extraXml);
    }

    [HttpPost("devices/{udid}/disenroll")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DisenrollDevice(string udid)
    {
        var extraXml = "<key>Identifier</key><string>com.zepwire.mdm.profile</string>";
        var res = await QueueAndWake(udid, "RemoveProfile", "Disenroll Device (Remove MDM)", extraXml);
        if (res is NotFoundObjectResult || res is ForbidResult)
        {
            return res;
        }

        using var db = _appDbFactory.GetContext();
        var device = await GetAuthorizedMdmDeviceAsync(db, udid);
        if (device != null)
        {
            device.Status = "Disenrolled";
            await db.SaveChangesAsync();
        }
        return res;
    }

    [HttpPost("devices/{udid}/refresh-users")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> RefreshUsers(string udid)
    {
        return await QueueAndWake(udid, "UserList", "Refresh Local User Accounts", "");
    }

    [HttpPost("devices/{udid}/unlock-user")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> UnlockUserAccount(string udid, [FromBody] MdmUnlockUserRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.UserName))
        {
            return BadRequest("Username is required.");
        }
        var userName = request.UserName.Trim();
        var extraXml = $"<key>UserName</key><string>{SecurityElement.Escape(userName)}</string>";
        return await QueueAndWake(udid, "UnlockUserAccount", $"Unlock User Account: {userName}", extraXml);
    }

    [HttpPost("devices/{udid}/create-user")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:run")]
    public async Task<IActionResult> CreateLocalUser(string udid, [FromBody] MdmCreateLocalUserRequest request)
    {
        var userName = (request?.UserName ?? string.Empty).Trim();
        var fullName = (request?.FullName ?? string.Empty).Trim();
        var password = request?.Password ?? string.Empty;

        if (string.IsNullOrWhiteSpace(userName) || !System.Text.RegularExpressions.Regex.IsMatch(userName, @"^[a-zA-Z0-9_.-]{1,64}$"))
        {
            return BadRequest("Username must be 1–64 alphanumeric, underscore, dot, or hyphen characters.");
        }
        if (string.IsNullOrEmpty(password))
        {
            return BadRequest("Password is required.");
        }

        static string ShQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";
        var adminFlag = request!.IsAdmin ? " -admin" : string.Empty;
        var display = string.IsNullOrWhiteSpace(fullName) ? userName : fullName;
        var bashCmd = $"sysadminctl -addUser {ShQuote(userName)} -fullName {ShQuote(display)} -password {ShQuote(password)}{adminFlag} 2>&1";

        var (ok, output, err) = await RunBashOnLinkedAgentAsync(udid, bashCmd);
        if (!ok)
        {
            return BadRequest(err ?? "Failed to create user via Zepwire Agent.");
        }

        await QueueAndWake(udid, "UserList", "Refresh Local User Accounts", "");
        return Ok(new { message = $"Created local {(request.IsAdmin ? "admin" : "standard")} account '{userName}'.", output });
    }

    [HttpPost("devices/{udid}/reset-password")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:run")]
    public async Task<IActionResult> ResetLocalUserPassword(string udid, [FromBody] MdmResetUserPasswordRequest request)
    {
        var userName = (request?.UserName ?? string.Empty).Trim();
        var newPassword = request?.NewPassword ?? string.Empty;
        var adminUser = (request?.AdminUser ?? string.Empty).Trim();
        var adminPassword = request?.AdminPassword ?? string.Empty;

        if (string.IsNullOrWhiteSpace(userName) || !System.Text.RegularExpressions.Regex.IsMatch(userName, @"^[a-zA-Z0-9_.-]{1,64}$"))
        {
            return BadRequest("Username must be 1–64 alphanumeric, underscore, dot, or hyphen characters.");
        }
        if (string.IsNullOrEmpty(newPassword))
        {
            return BadRequest("New password is required.");
        }

        static string ShQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";
        string bashCmd;
        if (!string.IsNullOrWhiteSpace(adminUser) && !string.IsNullOrEmpty(adminPassword))
        {
            bashCmd = $"sysadminctl -resetPasswordFor {ShQuote(userName)} -newPassword {ShQuote(newPassword)} -adminUser {ShQuote(adminUser)} -adminPassword {ShQuote(adminPassword)} 2>&1";
        }
        else
        {
            bashCmd = $"dscl . -passwd /Users/{ShQuote(userName)} {ShQuote(newPassword)} 2>&1";
        }

        var (ok, output, err) = await RunBashOnLinkedAgentAsync(udid, bashCmd);
        if (!ok)
        {
            return BadRequest(err ?? "Failed to reset password via Zepwire Agent.");
        }

        return Ok(new { message = $"Password updated for '{userName}'.", output });
    }

    [HttpPost("devices/{udid}/user-role")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:run")]
    public async Task<IActionResult> UpdateLocalUserRole(string udid, [FromBody] MdmUpdateUserRoleRequest request)
    {
        var userName = (request?.UserName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(userName) || !System.Text.RegularExpressions.Regex.IsMatch(userName, @"^[a-zA-Z0-9_.-]{1,64}$"))
        {
            return BadRequest("Username must be 1–64 alphanumeric, underscore, dot, or hyphen characters.");
        }
        if (string.Equals(userName, "root", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("Cannot modify root account group membership.");
        }

        static string ShQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";
        var flag = request!.MakeAdmin ? "-a" : "-d";
        var bashCmd = $"dseditgroup -o edit {flag} {ShQuote(userName)} -t user admin";

        var (ok, output, err) = await RunBashOnLinkedAgentAsync(udid, bashCmd);
        if (!ok)
        {
            return BadRequest(err ?? "Failed to update user group via Zepwire Agent.");
        }

        await QueueAndWake(udid, "UserList", "Refresh Local Users", "");
        return Ok(new
        {
            message = request.MakeAdmin
                ? $"Promoted '{userName}' to Administrator."
                : $"Changed '{userName}' to Standard user.",
            output
        });
    }

    [HttpPost("devices/{udid}/rename-user")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:run")]
    public async Task<IActionResult> RenameLocalUser(string udid, [FromBody] MdmRenameUserRequest request)
    {
        var oldUser = (request?.OldUserName ?? string.Empty).Trim();
        var newUser = (request?.NewUserName ?? string.Empty).Trim();
        var newFullName = (request?.NewFullName ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(oldUser) || !System.Text.RegularExpressions.Regex.IsMatch(oldUser, @"^[a-zA-Z0-9_.-]{1,64}$"))
        {
            return BadRequest("Existing username must be 1–64 valid characters.");
        }
        if (string.Equals(oldUser, "root", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("Cannot rename root account.");
        }
        if (!string.IsNullOrEmpty(newUser) && !System.Text.RegularExpressions.Regex.IsMatch(newUser, @"^[a-zA-Z0-9_.-]{1,64}$"))
        {
            return BadRequest("New username must be 1–64 alphanumeric, underscore, dot, or hyphen characters.");
        }
        if (string.IsNullOrEmpty(newUser) && string.IsNullOrEmpty(newFullName))
        {
            return BadRequest("Provide a new username or full name.");
        }

        static string ShQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";
        var commands = new List<string>();
        var targetUser = oldUser;

        if (!string.IsNullOrEmpty(newUser) && !string.Equals(oldUser, newUser, StringComparison.Ordinal))
        {
            commands.Add($"if who | grep -q \"^{oldUser} \"; then echo 'Cannot rename a currently logged-in user.' >&2; exit 1; fi");
            commands.Add($"if id {ShQuote(newUser)} >/dev/null 2>&1; then echo 'Target username already exists.' >&2; exit 1; fi");
            commands.Add($"dscl . -change /Users/{ShQuote(oldUser)} RecordName {ShQuote(oldUser)} {ShQuote(newUser)}");
            commands.Add($"if [ -d /Users/{ShQuote(oldUser)} ] && [ ! -e /Users/{ShQuote(newUser)} ]; then mv /Users/{ShQuote(oldUser)} /Users/{ShQuote(newUser)} && dscl . -create /Users/{ShQuote(newUser)} NFSHomeDirectory /Users/{ShQuote(newUser)}; fi");
            targetUser = newUser;
        }

        if (!string.IsNullOrEmpty(newFullName))
        {
            commands.Add($"dscl . -create /Users/{ShQuote(targetUser)} RealName {ShQuote(newFullName)}");
        }

        var bashCmd = string.Join(" && ", commands);
        var (ok, output, err) = await RunBashOnLinkedAgentAsync(udid, bashCmd);
        if (!ok)
        {
            return BadRequest(err ?? "Failed to update user via Zepwire Agent.");
        }

        await QueueAndWake(udid, "UserList", "Refresh Local Users", "");
        return Ok(new { message = $"Updated account '{targetUser}'.", output });
    }

    [HttpPost("devices/{udid}/delete-user")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:run")]
    public async Task<IActionResult> DeleteLocalUser(string udid, [FromBody] MdmDeleteUserRequest request)
    {
        var userName = (request?.UserName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(userName) || !System.Text.RegularExpressions.Regex.IsMatch(userName, @"^[a-zA-Z0-9_.-]{1,64}$"))
        {
            return BadRequest("Username must be 1–64 alphanumeric, underscore, dot, or hyphen characters.");
        }
        if (string.Equals(userName, "root", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("Cannot delete root account.");
        }

        static string ShQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";
        var bashCmd = $"if who | grep -q \"^{userName} \"; then echo 'Cannot delete a currently logged-in user.' >&2; exit 1; fi && sysadminctl -deleteUser {ShQuote(userName)} 2>&1";

        var (ok, output, err) = await RunBashOnLinkedAgentAsync(udid, bashCmd);
        if (ok)
        {
            await QueueAndWake(udid, "UserList", "Refresh Local Users", "");
            return Ok(new { message = $"Deleted local user '{userName}' via Zepwire Agent.", output });
        }

        if (err != null && err.Contains("logged-in", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(err);
        }

        // Only fall back to native Apple MDM DeleteUser when no Zepwire Agent is linked/online
        var agentUnavailable = err != null && (
            err.Contains("No Zepwire Agent", StringComparison.OrdinalIgnoreCase) ||
            err.Contains("currently offline", StringComparison.OrdinalIgnoreCase));
        if (!agentUnavailable)
        {
            return BadRequest(err ?? "Failed to delete user via Zepwire Agent.");
        }

        // Fallback to native Apple MDM DeleteUser (works without Zepwire Agent)
        var safeUser = System.Security.SecurityElement.Escape(userName) ?? userName;
        var extraXml = $"<key>UserName</key><string>{safeUser}</string><key>ForceDeletion</key><true/>";
        await QueueCommandOnly(udid, "DeleteUser", $"Delete User Account: {userName}", extraXml);
        return await QueueAndWake(udid, "UserList", "Refresh Local Users", "");
    }

    [HttpPost("devices/{udid}/refresh-apps")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> RefreshApps(string udid)
    {
        using (var db = _appDbFactory.GetContext())
        {
            if (await GetAuthorizedMdmDeviceAsync(db, udid) == null)
            {
                return NotFound("MDM device not found.");
            }
        }
        await QueueCommandOnly(udid, "ManagedApplicationList", "Query Managed Applications", "");
        return await QueueAndWake(udid, "InstalledApplicationList", "Query Installed Applications", "");
    }

    [HttpPost("devices/{udid}/remove-app")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> RemoveApp(string udid, [FromBody] MdmRemoveAppRequest request)
    {
        var identifier = (request?.Identifier ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return BadRequest("Application bundle identifier is required.");
        }

        var safeId = System.Security.SecurityElement.Escape(identifier) ?? identifier;
        var extraXml = $"<key>Identifier</key><string>{safeId}</string>";
        return await QueueAndWake(udid, "RemoveApplication", $"Remove Application: {identifier}", extraXml);
    }

    [HttpPost("devices/{udid}/refresh-certs")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> RefreshCerts(string udid)
    {
        return await QueueAndWake(udid, "CertificateList", "Query Installed Certificates", "");
    }

    [HttpPost("devices/{udid}/shutdown")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> ShutdownDevice(string udid)
    {
        return await QueueAndWake(udid, "ShutDownDevice", "Shut Down Device", "");
    }

    [HttpPost("devices/{udid}/activation-lock-bypass")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> RequestActivationLockBypass(string udid)
    {
        using var db = _appDbFactory.GetContext();
        var device = await GetAuthorizedMdmDeviceAsync(db, udid);
        if (device == null) return NotFound("MDM device not found.");
        if (device.IsSupervised == false)
        {
            return BadRequest("Activation Lock Bypass Code requires a Supervised Mac (enrolled via Apple Business Manager / Automated Device Enrollment or Apple Configurator).");
        }
        if (device.ActivationLockManageable == false)
        {
            return BadRequest("This Mac reports Activation Lock is not manageable via MDM (requires T2/Apple Silicon hardware with Supervised enrollment and Find My Mac / Activation Lock enabled).");
        }
        return await QueueAndWake(udid, "ActivationLockBypassCode", "Retrieve Activation Lock Bypass Code", "");
    }

    [HttpPost("devices/{udid}/push-vpn")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> PushVpnProfile(string udid, [FromBody] MdmVpnProfileRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.ServerAddress))
        {
            return BadRequest("VPN Server Address is required.");
        }

        var xml = MdmService.BuildVpnProfileXml(
            request.Name,
            request.ServerAddress,
            request.RemoteIdentifier,
            request.LocalIdentifier,
            request.SharedSecret);
        var profileB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));
        var extraXml = $"<key>Payload</key><data>{profileB64}</data>";
        var label = string.IsNullOrWhiteSpace(request.Name) ? "Zepwire VPN" : request.Name.Trim();
        return await QueueAndWake(udid, "InstallProfile", $"Push VPN Profile ({label})", extraXml);
    }

    [HttpPost("devices/{udid}/push-proxy")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> PushHttpProxyProfile(string udid, [FromBody] MdmHttpProxyRequest request)
    {
        var isAuto = string.Equals(request?.ProxyType?.Trim(), "Auto", StringComparison.OrdinalIgnoreCase);
        if (isAuto && string.IsNullOrWhiteSpace(request?.PacUrl))
        {
            return BadRequest("PAC URL is required for Auto proxy mode.");
        }
        if (!isAuto && string.IsNullOrWhiteSpace(request?.ProxyServer))
        {
            return BadRequest("Proxy Server is required for Manual proxy mode.");
        }

        var xml = MdmService.BuildHttpProxyProfileXml(
            request?.ProxyType ?? "Manual",
            request?.ProxyServer,
            request?.ProxyPort,
            request?.PacUrl);
        var profileB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));
        var extraXml = $"<key>Payload</key><data>{profileB64}</data>";
        return await QueueAndWake(udid, "InstallProfile", $"Push Global HTTP Proxy ({(isAuto ? "Auto PAC" : "Manual")})", extraXml);
    }

    private async Task<(bool Ok, string? Output, string? Error)> RunBashOnLinkedAgentAsync(string mdmUdid, string command)
    {
        using var db = _appDbFactory.GetContext();
        var mdmDevice = await GetAuthorizedMdmDeviceAsync(db, mdmUdid);
        if (mdmDevice == null) return (false, null, "MDM device not found.");

        var orgDevices = await db.Devices
            .Where(d => d.OrganizationID == mdmDevice.OrganizationID)
            .ToListAsync();

        var linkedDevice = orgDevices.FirstOrDefault(d =>
            (!string.IsNullOrWhiteSpace(mdmDevice.SerialNumber) &&
             string.Equals(d.SerialNumber, mdmDevice.SerialNumber, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(mdmDevice.DeviceName) &&
             string.Equals(d.DeviceName, mdmDevice.DeviceName, StringComparison.OrdinalIgnoreCase)));

        if (linkedDevice == null)
        {
            return (false, null, "No Zepwire Agent record matched this Mac. Install Zepwire Agent to run local user creation or password resets.");
        }

        if (!_serviceSessionCache.TryGetByDeviceId(linkedDevice.ID, out var onlineDev) ||
            !_serviceSessionCache.TryGetConnectionId(onlineDev.ID, out var connectionId) ||
            string.IsNullOrWhiteSpace(connectionId))
        {
            return (false, null, $"Zepwire Agent on '{linkedDevice.DeviceName ?? linkedDevice.ID}' is currently offline.");
        }

        var requestId = Guid.NewGuid().ToString();
        var authToken = _expiringTokenService.GetToken(Time.Now.AddMinutes(AppConstants.ScriptRunExpirationMinutes), mdmDevice.OrganizationID, linkedDevice.ID);
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        AgentHub.ApiScriptCompletions.TryAdd(requestId, tcs);

        try
        {
            await _agentHubContext.Clients.Client(connectionId).ExecuteCommandFromApi(
                ScriptingShell.Bash,
                authToken,
                requestId,
                command,
                User?.Identity?.Name ?? "Zepwire MDM");

            string? commandId = null;
            var timeout = DateTime.UtcNow.AddSeconds(25);
            while (DateTime.UtcNow < timeout)
            {
                if (tcs.Task.IsCompleted)
                {
                    commandId = tcs.Task.Result;
                    break;
                }
                commandId = await _distributedCache.GetStringAsync($"api_script_completion_{requestId}");
                if (!string.IsNullOrEmpty(commandId)) break;
                await Task.Delay(150);
            }

            if (string.IsNullOrEmpty(commandId))
            {
                return (false, null, "Timed out waiting for Zepwire Agent response.");
            }

            var res = await _dataService.GetScriptResult(commandId, mdmDevice.OrganizationID ?? string.Empty);
            if (!res.IsSuccess)
            {
                return (true, "Command executed.", null);
            }
            var errOut = string.Join("\n", res.Value.ErrorOutput ?? Array.Empty<string>()).Trim();
            var stdOut = string.Join("\n", res.Value.StandardOutput ?? Array.Empty<string>()).Trim();
            if (!string.IsNullOrEmpty(errOut) && string.IsNullOrEmpty(stdOut) &&
                (errOut.Contains("error", StringComparison.OrdinalIgnoreCase) || errOut.Contains("failed", StringComparison.OrdinalIgnoreCase)))
            {
                return (false, stdOut, errOut);
            }
            return (true, stdOut, null);
        }
        finally
        {
            AgentHub.ApiScriptCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("devices/{udid}/refresh-profiles")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> RefreshProfiles(string udid)
    {
        return await QueueAndWake(udid, "ProfileList", "Refresh Installed Profiles", "");
    }

    [HttpPost("devices/{udid}/remove-profile")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> RemoveProfile(string udid, [FromBody] MdmRemoveProfileRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Identifier))
        {
            return BadRequest("Profile Identifier is required.");
        }
        var extraXml = $"<key>Identifier</key><string>{SecurityElement.Escape(request.Identifier.Trim())}</string>";
        var res = await QueueAndWake(udid, "RemoveProfile", $"Remove Profile: {request.Identifier.Trim()}", extraXml);
        await QueueCommandOnly(udid, "ProfileList", "Refresh Installed Profiles", "");
        return res;
    }

    [HttpPost("devices/{udid}/check-updates")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> CheckUpdates(string udid)
    {
        return await QueueAndWake(udid, "AvailableOSUpdates", "Check Available macOS Updates", "");
    }

    [HttpPost("devices/{udid}/install-updates")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> InstallUpdates(string udid, [FromBody] MdmInstallUpdatesRequest? request = null)
    {
        var productXml = !string.IsNullOrWhiteSpace(request?.ProductKey)
            ? $"<key>ProductKey</key><string>{SecurityElement.Escape(request.ProductKey.Trim())}</string>"
            : "";
        var extraXml = $"""
            <key>Updates</key>
            <array>
                <dict>
                    {productXml}
                    <key>InstallAction</key>
                    <string>Default</string>
                </dict>
            </array>
            """;
        return await QueueAndWake(udid, "ScheduleOSUpdate", "Schedule macOS Software Update", extraXml);
    }

    [HttpPost("devices/{udid}/push-security")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> PushSecurityPolicy(string udid, [FromBody] MdmSecurityPolicyRequest request)
    {
        var xml = MdmService.BuildSecurityProfileXml(
            request.EnableFirewall,
            request.EnableStealthMode,
            request.EnforceGatekeeper,
            request.MinPasscodeLength,
            request.MaxInactivityMinutes,
            request.LockAgentLoginItem);
        var profileB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));
        var extraXml = $"<key>Payload</key><data>{profileB64}</data>";
        return await QueueAndWake(udid, "InstallProfile", "Push Security & Compliance Policy", extraXml);
    }

    [HttpPost("devices/{udid}/push-restrictions")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> PushRestrictions(string udid, [FromBody] MdmRestrictionsRequest request)
    {
        var xml = MdmService.BuildRestrictionsProfileXml(
            request.AllowAirDrop,
            request.AllowCloudDocumentSync,
            request.AllowCamera,
            request.AllowSafariAutoFill,
            request.OsUpdateDeferralDays);
        var profileB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));
        var extraXml = $"<key>Payload</key><data>{profileB64}</data>";
        return await QueueAndWake(udid, "InstallProfile", "Push Device Restrictions Policy", extraXml);
    }

    [HttpPost("devices/{udid}/push-wifi")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> PushWifi(string udid, [FromBody] MdmWifiProfileRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Ssid))
        {
            return BadRequest("Wi-Fi SSID is required.");
        }
        var xml = MdmService.BuildWifiProfileXml(request.Ssid.Trim(), request.EncryptionType, request.Password, request.AutoJoin, request.IsHidden);
        var profileB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));
        var extraXml = $"<key>Payload</key><data>{profileB64}</data>";
        return await QueueAndWake(udid, "InstallProfile", $"Push Wi-Fi Profile ({request.Ssid.Trim()})", extraXml);
    }

    [HttpDelete("devices/{udid}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> DeleteDevice(string udid)
    {
        using var db = _appDbFactory.GetContext();
        var device = await GetAuthorizedMdmDeviceAsync(db, udid);
        if (device == null) return NotFound();

        var cmds = await db.MdmCommands.Where(c => c.MdmDeviceUDID == udid).ToListAsync();
        db.MdmCommands.RemoveRange(cmds);
        db.MdmDevices.Remove(device);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task QueueCommandOnly(string udid, string requestType, string displayLabel, string extraXml)
    {
        using var db = _appDbFactory.GetContext();
        var device = await db.MdmDevices.FindAsync(udid);
        if (device == null) return;

        var cmdId = Guid.NewGuid().ToString().ToUpperInvariant();
        var plist = MdmService.BuildCommandPlist(cmdId, requestType, extraXml);
        db.MdmCommands.Add(new MdmCommand
        {
            ID = cmdId,
            MdmDeviceUDID = udid,
            OrganizationID = device.OrganizationID,
            RequestType = requestType,
            DisplayLabel = displayLabel,
            PayloadXml = plist,
            Status = "Pending",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private async Task<IActionResult> QueueAndWake(string udid, string requestType, string displayLabel, string extraXml)
    {
        using var db = _appDbFactory.GetContext();
        var device = await GetAuthorizedMdmDeviceAsync(db, udid);
        if (device == null)
        {
            return NotFound("MDM device not found.");
        }

        var cmdId = Guid.NewGuid().ToString().ToUpperInvariant();
        var plist = MdmService.BuildCommandPlist(cmdId, requestType, extraXml);
        db.MdmCommands.Add(new MdmCommand
        {
            ID = cmdId,
            MdmDeviceUDID = udid,
            OrganizationID = device.OrganizationID,
            RequestType = requestType,
            DisplayLabel = displayLabel,
            PayloadXml = plist,
            Status = "Pending",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var config = await GetOrCreateConfig(db, device.OrganizationID);
        if (config == null)
        {
            return Ok(new { commandId = cmdId, pushed = false, message = "Command queued, but APNs Push Certificate is not configured." });
        }

        var (pushed, err) = await _mdmService.SendApnsWakeupAsync(config, device);
        return Ok(new
        {
            commandId = cmdId,
            pushed,
            message = pushed ? $"{displayLabel} queued and APNs wakeup sent." : $"Command queued, APNs wakeup failed: {err}"
        });
    }

    #endregion

    #region Apple MDM Device Protocol Endpoints

    private async Task<(bool Authorized, string? VerifiedOrgId)> VerifyMdmProtocolRequestAsync(
        AppDb db,
        byte[] bodyBytes,
        string? udid,
        MdmDevice? existingDevice,
        string? enrollToken,
        bool allowEnrollTokenOnly)
    {
        string? tokenOrgId = null;
        var hasValidEnrollToken = !string.IsNullOrWhiteSpace(enrollToken) &&
            _mdmService.SecretProtection.TryVerifySignedToken(enrollToken, out tokenOrgId, TimeSpan.FromDays(30));

        var candidateOrgId = existingDevice?.OrganizationID ?? (hasValidEnrollToken ? tokenOrgId : null);
        var config = await GetOrCreateConfig(db, candidateOrgId);

        // 1. Try mTLS client certificate (direct Kestrel TLS or proxy-forwarded cert)
        var clientCert = HttpContext.Connection.ClientCertificate;
        if (clientCert != null && config != null && !string.IsNullOrWhiteSpace(config.IdentityCaP12Base64))
        {
            if (ValidateMdmClientCertificate(clientCert, config))
            {
                return (true, candidateOrgId);
            }
        }

        // 2. Try Apple MDM Mdm-Signature CMS detached signature over raw plist body
        if (Request.Headers.TryGetValue("Mdm-Signature", out var sigHeader) &&
            !string.IsNullOrWhiteSpace(sigHeader) &&
            config != null &&
            !string.IsNullOrWhiteSpace(config.IdentityCaP12Base64))
        {
            try
            {
                var sigBytes = Convert.FromBase64String(sigHeader.ToString().Trim());
                var contentInfo = new ContentInfo(bodyBytes);
                var signedCms = new SignedCms(contentInfo, detached: true);
                signedCms.Decode(sigBytes);
                signedCms.CheckSignature(verifySignatureOnly: true);

                foreach (var signerInfo in signedCms.SignerInfos)
                {
                    if (signerInfo.Certificate != null && ValidateMdmClientCertificate(signerInfo.Certificate, config))
                    {
                        return (true, candidateOrgId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "MDM signature verification failed for UDID {UDID}.", udid);
            }
        }

        // 3. Initial enrollment Authenticate check-in before device certificate is active:
        // require a valid server-signed enrollToken and prevent cross-org takeover.
        if (allowEnrollTokenOnly && hasValidEnrollToken)
        {
            if (existingDevice == null ||
                string.IsNullOrWhiteSpace(existingDevice.OrganizationID) ||
                string.Equals(existingDevice.OrganizationID, tokenOrgId, StringComparison.Ordinal))
            {
                return (true, tokenOrgId);
            }
        }

        return (false, null);
    }

    private bool ValidateMdmClientCertificate(X509Certificate2 clientCert, MdmConfig config)
    {
        try
        {
            var caB64 = _mdmService.SecretProtection.Unprotect(config.IdentityCaP12Base64);
            var caPass = _mdmService.SecretProtection.Unprotect(config.IdentityCaPassword);
            if (string.IsNullOrWhiteSpace(caB64)) return false;

            using var caCert = new X509Certificate2(
                Convert.FromBase64String(caB64),
                caPass ?? string.Empty,
                X509KeyStorageFlags.EphemeralKeySet);

            using var chain = new X509Chain();
            // F-20: check revocation when the issued certs carry a CRL/OCSP
            // endpoint; the built-in CA publishes neither today, so fall back
            // to NoCheck (compensated by CustomRootTrust + CA thumbprint
            // pinning below and short-lived client certs).
            // OID 2.5.29.31 = CRL Distribution Points; 1.3.6.1.5.5.7.1.1 = Authority Information Access.
            var hasRevocationEndpoint = clientCert.Extensions
                .Any(e => e.Oid?.Value is "2.5.29.31" or "1.3.6.1.5.5.7.1.1");
            chain.ChainPolicy.RevocationMode = hasRevocationEndpoint
                ? X509RevocationMode.Online
                : X509RevocationMode.NoCheck;
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(caCert);
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;

            if (!chain.Build(clientCert))
            {
                return false;
            }

            return chain.ChainElements
                .Cast<X509ChainElement>()
                .Any(e => string.Equals(e.Certificate.Thumbprint, caCert.Thumbprint, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    [AllowAnonymous]
    [EnableRateLimiting(RatePolicyNames.MdmProtocol)]
    [HttpPut("checkin")]
    [HttpPost("checkin")]
    public async Task<IActionResult> CheckIn([FromQuery] string? enrollToken = null, [FromQuery] string? orgId = null)
    {
        using var bodyStream = new MemoryStream();
        await Request.Body.CopyToAsync(bodyStream);
        var bodyBytes = bodyStream.ToArray();
        if (bodyBytes.Length == 0) return BadRequest();
        var body = Encoding.UTF8.GetString(bodyBytes);

        try
        {
            var dict = MdmService.ParsePlistDict(body);
            var messageType = dict.TryGetValue("MessageType", out var mt) ? mt?.ToString() : null;
            var udid = dict.TryGetValue("UDID", out var u) ? u?.ToString() : null;
            if (string.IsNullOrWhiteSpace(udid)) return BadRequest("Missing UDID.");

            using var db = _appDbFactory.GetContext();
            var device = await db.MdmDevices.FindAsync(udid);

            var isAuthenticate = string.Equals(messageType, "Authenticate", StringComparison.OrdinalIgnoreCase);
            var (authorized, verifiedOrgId) = await VerifyMdmProtocolRequestAsync(
                db,
                bodyBytes,
                udid,
                device,
                enrollToken,
                allowEnrollTokenOnly: isAuthenticate);

            if (!authorized)
            {
                _logger.LogWarning("Rejected unauthenticated MDM CheckIn ({MessageType}) for UDID {UDID}.", messageType, udid);
                return Unauthorized();
            }

            if (isAuthenticate)
            {
                if (device == null)
                {
                    device = new MdmDevice
                    {
                        UDID = udid,
                        OrganizationID = string.IsNullOrWhiteSpace(verifiedOrgId) ? null : verifiedOrgId,
                        EnrolledAt = DateTimeOffset.UtcNow
                    };
                    await db.MdmDevices.AddAsync(device);
                }
                else if (string.IsNullOrWhiteSpace(device.OrganizationID) && !string.IsNullOrWhiteSpace(verifiedOrgId))
                {
                    device.OrganizationID = verifiedOrgId;
                }

                device.SerialNumber = dict.TryGetValue("SerialNumber", out var sn) ? sn?.ToString() : device.SerialNumber;
                device.DeviceName = dict.TryGetValue("DeviceName", out var dn) ? dn?.ToString() : device.DeviceName;
                device.ModelName = dict.TryGetValue("ModelName", out var mn) ? mn?.ToString() : device.ModelName;
                device.Model = dict.TryGetValue("Model", out var m) ? m?.ToString() : device.Model;
                device.OSVersion = dict.TryGetValue("OSVersion", out var osv) ? osv?.ToString() : device.OSVersion;
                device.BuildVersion = dict.TryGetValue("BuildVersion", out var bv) ? bv?.ToString() : device.BuildVersion;
                device.Status = "Enrolled";
                device.LastCheckIn = DateTimeOffset.UtcNow;

                await db.SaveChangesAsync();
                _logger.LogInformation("MDM Authenticate succeeded for UDID {UDID} ({Serial})", udid, device.SerialNumber);
            }
            else if (string.Equals(messageType, "TokenUpdate", StringComparison.OrdinalIgnoreCase))
            {
                if (device == null)
                {
                    device = new MdmDevice
                    {
                        UDID = udid,
                        OrganizationID = string.IsNullOrWhiteSpace(verifiedOrgId) ? null : verifiedOrgId,
                        EnrolledAt = DateTimeOffset.UtcNow
                    };
                    await db.MdmDevices.AddAsync(device);
                }

                if (dict.TryGetValue("PushMagic", out var pm)) device.PushMagic = pm?.ToString();
                if (dict.TryGetValue("Token", out var tok) && tok is byte[] tokBytes)
                {
                    device.DeviceTokenBase64 = Convert.ToBase64String(tokBytes);
                }
                if (dict.TryGetValue("UnlockToken", out var utok) && utok is byte[] utokBytes)
                {
                    device.UnlockTokenBase64 = _mdmService.SecretProtection.Protect(Convert.ToBase64String(utokBytes));
                }
                device.Status = "Enrolled";
                device.LastCheckIn = DateTimeOffset.UtcNow;

                await db.SaveChangesAsync();
                _logger.LogInformation("MDM TokenUpdate succeeded for UDID {UDID}", udid);

                // Phase 2: Auto-push PPPC (Full Disk Access + Accessibility) & initial inventory sync on enrollment
                var cfg = await GetOrCreateConfig(db, device.OrganizationID);
                if (cfg == null || cfg.AutoPushPppcOnEnroll)
                {
                    var hasExistingPppc = await db.MdmCommands.AnyAsync(c =>
                        c.MdmDeviceUDID == udid &&
                        c.RequestType == "InstallProfile" &&
                        c.DisplayLabel.Contains("Full Disk Access") &&
                        (c.Status == "Pending" || c.Status == "Sent" || c.Status == "Acknowledged"));

                    if (!hasExistingPppc)
                    {
                        var profileB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(MdmService.BuildPppcProfileXml()));
                        await QueueCommandOnly(udid, "InstallProfile", "Auto-Push Full Disk Access & Accessibility (PPPC)", $"<key>Payload</key><data>{profileB64}</data>");
                        await QueueCommandOnly(udid, "ProfileList", "Refresh Installed Profiles", "");

                        var autoTemplates = await db.MdmPolicyTemplates
                            .Where(t => t.AutoApplyOnEnroll && (t.OrganizationID == device.OrganizationID || t.OrganizationID == null))
                            .ToListAsync();
                        foreach (var tpl in autoTemplates)
                        {
                            var extra = BuildTemplateExtraXml(tpl);
                            if (extra != null)
                            {
                                await QueueCommandOnly(udid, "InstallProfile", $"Auto-Apply Template: {tpl.Name}", extra);
                            }
                        }

                        if (cfg != null)
                        {
                            _ = _mdmService.SendApnsWakeupAsync(cfg, device);
                        }
                    }
                }
            }
            else if (string.Equals(messageType, "CheckOut", StringComparison.OrdinalIgnoreCase))
            {
                if (device != null)
                {
                    device.Status = "Disenrolled";
                    device.PushMagic = null;
                    device.DeviceTokenBase64 = null;
                    device.LastCheckIn = DateTimeOffset.UtcNow;
                    await db.SaveChangesAsync();
                    _logger.LogInformation("MDM CheckOut (disenrolled) for UDID {UDID}", udid);
                }
            }

            return Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling MDM CheckIn.");
            return BadRequest();
        }
    }

    [AllowAnonymous]
    [EnableRateLimiting(RatePolicyNames.MdmProtocol)]
    [HttpPut("server")]
    [HttpPost("server")]
    public async Task<IActionResult> ServerCheck([FromQuery] string? enrollToken = null, [FromQuery] string? orgId = null)
    {
        using var bodyStream = new MemoryStream();
        await Request.Body.CopyToAsync(bodyStream);
        var bodyBytes = bodyStream.ToArray();
        if (bodyBytes.Length == 0) return Ok();
        var body = Encoding.UTF8.GetString(bodyBytes);

        try
        {
            var dict = MdmService.ParsePlistDict(body);
            var udid = dict.TryGetValue("UDID", out var u) ? u?.ToString() : null;
            var status = dict.TryGetValue("Status", out var st) ? st?.ToString() : null;
            var commandUuid = dict.TryGetValue("CommandUUID", out var cu) ? cu?.ToString() : null;

            if (string.IsNullOrWhiteSpace(udid)) return BadRequest();

            using var db = _appDbFactory.GetContext();
            var device = await db.MdmDevices.FindAsync(udid);
            var (authorized, _) = await VerifyMdmProtocolRequestAsync(
                db,
                bodyBytes,
                udid,
                device,
                enrollToken,
                allowEnrollTokenOnly: false);

            if (!authorized || device == null)
            {
                _logger.LogWarning("Rejected unauthenticated MDM ServerCheck for UDID {UDID}.", udid);
                return Unauthorized();
            }

            device.LastCheckIn = DateTimeOffset.UtcNow;

            if (!string.IsNullOrWhiteSpace(commandUuid))
            {
                var cmd = await db.MdmCommands.FindAsync(commandUuid);
                if (cmd != null)
                {
                    if (string.Equals(status, "Acknowledged", StringComparison.OrdinalIgnoreCase))
                    {
                        cmd.Status = "Acknowledged";
                        cmd.CompletedAt = DateTimeOffset.UtcNow;

                        if (device != null)
                        {
                            if (dict.TryGetValue("QueryResponses", out var qrObj) && qrObj is Dictionary<string, object?> qr)
                            {
                                if (qr.TryGetValue("DeviceName", out var dn)) device.DeviceName = dn?.ToString();
                                if (qr.TryGetValue("SerialNumber", out var sn)) device.SerialNumber = sn?.ToString();
                                if (qr.TryGetValue("OSVersion", out var osv)) device.OSVersion = osv?.ToString();
                                if (qr.TryGetValue("BuildVersion", out var bv)) device.BuildVersion = bv?.ToString();
                                if (qr.TryGetValue("ModelName", out var mn)) device.ModelName = mn?.ToString();
                                if (qr.TryGetValue("Model", out var m)) device.Model = m?.ToString();
                                if (qr.TryGetValue("AvailableDeviceCapacity", out var adc) && double.TryParse(adc?.ToString(), out var adcVal))
                                    device.AvailableDeviceCapacityGb = Math.Round(adcVal, 1);
                                if (qr.TryGetValue("DeviceCapacity", out var dc) && double.TryParse(dc?.ToString(), out var dcVal))
                                    device.TotalDeviceCapacityGb = Math.Round(dcVal, 1);
                                if (qr.TryGetValue("IsSupervised", out var sup) && sup is bool bSup)
                                    device.IsSupervised = bSup;
                                if (qr.TryGetValue("IsActivationLockManageable", out var alm) && alm is bool bAlm)
                                    device.ActivationLockManageable = bAlm;
                            }

                            if (dict.TryGetValue("SecurityInfo", out var siObj) && siObj is Dictionary<string, object?> si)
                            {
                                if (si.TryGetValue("FDE_Enabled", out var fde) && fde is bool b)
                                {
                                    device.FileVaultEnabled = b;
                                }
                                if (si.TryGetValue("FDE_PersonalRecoveryKey", out var prk) && prk != null)
                                {
                                    device.FileVaultRecoveryKey = _mdmService.SecretProtection.Protect(prk.ToString());
                                }
                                if (si.TryGetValue("SystemIntegrityProtectionEnabled", out var sip) && sip is bool bSip)
                                {
                                    device.SipEnabled = bSip;
                                }
                            }

                            if (dict.TryGetValue("ProfileList", out var plObj) && plObj is List<object?> pl)
                            {
                                var profiles = pl
                                    .OfType<Dictionary<string, object?>>()
                                    .Select(p => new
                                    {
                                        identifier = p.TryGetValue("PayloadIdentifier", out var pi) ? pi?.ToString() : "",
                                        displayName = p.TryGetValue("PayloadDisplayName", out var pd) ? pd?.ToString() : "",
                                        organization = p.TryGetValue("PayloadOrganization", out var po) ? po?.ToString() : "",
                                        version = p.TryGetValue("PayloadVersion", out var pv) ? pv?.ToString() : ""
                                    })
                                    .ToList();
                                device.InstalledProfilesJson = System.Text.Json.JsonSerializer.Serialize(profiles);
                            }

                            if (dict.TryGetValue("AvailableOSUpdates", out var auObj) && auObj is List<object?> au)
                            {
                                var updates = au
                                    .OfType<Dictionary<string, object?>>()
                                    .Select(u => new
                                    {
                                        productKey = u.TryGetValue("ProductKey", out var pk) ? pk?.ToString() : "",
                                        humanReadableName = u.TryGetValue("HumanReadableName", out var hn) ? hn?.ToString() : "",
                                        version = u.TryGetValue("Version", out var v) ? v?.ToString() : "",
                                        build = u.TryGetValue("Build", out var b) ? b?.ToString() : "",
                                        isCritical = u.TryGetValue("IsCritical", out var ic) && ic is bool bCrit && bCrit
                                    })
                                    .ToList();
                                device.AvailableUpdatesJson = System.Text.Json.JsonSerializer.Serialize(updates);
                            }

                            if (dict.TryGetValue("Users", out var usersObj) && usersObj is List<object?> ul)
                            {
                                var users = ul
                                    .OfType<Dictionary<string, object?>>()
                                    .Select(u => new
                                    {
                                        userName = u.TryGetValue("UserName", out var un) ? un?.ToString() : "",
                                        fullName = u.TryGetValue("FullName", out var fn) ? fn?.ToString() : "",
                                        uid = u.TryGetValue("UID", out var uidObj) ? uidObj?.ToString() : "",
                                        isLoggedIn = u.TryGetValue("IsLoggedIn", out var ili) && ili is bool bLi && bLi,
                                        hasSecureToken = u.TryGetValue("HasSecureToken", out var hst) && hst is bool bSt && bSt,
                                        mobileAccount = u.TryGetValue("MobileAccount", out var ma) && ma is bool bMa && bMa
                                    })
                                    .Where(u => !string.IsNullOrWhiteSpace(u.userName))
                                    .ToList();
                                device.UsersJson = System.Text.Json.JsonSerializer.Serialize(users);
                            }

                            if (dict.TryGetValue("InstalledApplicationList", out var ialObj) && ialObj is List<object?> ial)
                            {
                                var apps = ial
                                    .OfType<Dictionary<string, object?>>()
                                    .Select(a => new
                                    {
                                        identifier = a.TryGetValue("Identifier", out var idObj) ? idObj?.ToString() : "",
                                        name = a.TryGetValue("Name", out var nObj) ? nObj?.ToString() : "",
                                        shortVersion = a.TryGetValue("ShortVersion", out var svObj) ? svObj?.ToString() : "",
                                        version = a.TryGetValue("Version", out var vObj) ? vObj?.ToString() : "",
                                        bundleSize = a.TryGetValue("BundleSize", out var bsObj) && long.TryParse(bsObj?.ToString(), out var bsz) ? bsz : 0L,
                                        isValidated = a.TryGetValue("IsValidated", out var ivObj) && ivObj is bool bIv && bIv,
                                        installing = a.TryGetValue("Installing", out var insObj) && insObj is bool bIns && bIns
                                    })
                                    .Where(a => !string.IsNullOrWhiteSpace(a.identifier) || !string.IsNullOrWhiteSpace(a.name))
                                    .ToList();
                                device.InstalledAppsJson = System.Text.Json.JsonSerializer.Serialize(apps);
                            }

                            if (dict.TryGetValue("ManagedApplicationList", out var malObj) && malObj is Dictionary<string, object?> mal)
                            {
                                var managedApps = mal
                                    .Select(kvp =>
                                    {
                                        var entry = kvp.Value as Dictionary<string, object?>;
                                        var appStatus = entry != null && entry.TryGetValue("Status", out var stObj) ? stObj?.ToString() : "Managed";
                                        return new
                                        {
                                            identifier = kvp.Key,
                                            status = appStatus ?? "Managed"
                                        };
                                    })
                                    .Where(m => !string.IsNullOrWhiteSpace(m.identifier))
                                    .ToList();
                                device.ManagedAppsJson = System.Text.Json.JsonSerializer.Serialize(managedApps);
                            }

                            if (dict.TryGetValue("CertificateList", out var clObj) && clObj is List<object?> cl)
                            {
                                var certs = cl
                                    .OfType<Dictionary<string, object?>>()
                                    .Select(c => new
                                    {
                                        commonName = c.TryGetValue("CommonName", out var cnObj) ? cnObj?.ToString() : "",
                                        isIdentity = c.TryGetValue("IsIdentity", out var iiObj) && iiObj is bool bIi && bIi
                                    })
                                    .Where(c => !string.IsNullOrWhiteSpace(c.commonName))
                                    .ToList();
                                device.InstalledCertsJson = System.Text.Json.JsonSerializer.Serialize(certs);
                            }

                            if (dict.TryGetValue("ActivationLockBypassCode", out var albcObj) && albcObj != null)
                            {
                                var code = albcObj.ToString();
                                if (!string.IsNullOrWhiteSpace(code))
                                {
                                    var trimmed = code.Length > 200 ? code[..200] : code;
                                    device.ActivationLockBypassCode = _mdmService.SecretProtection.Protect(trimmed);
                                }
                            }
                        }
                    }
                    else if (string.Equals(status, "Error", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(status, "CommandFormatError", StringComparison.OrdinalIgnoreCase))
                    {
                        cmd.Status = "Error";
                        cmd.CompletedAt = DateTimeOffset.UtcNow;
                        if (dict.TryGetValue("ErrorChain", out var ecObj) && ecObj is List<object?> ec && ec.FirstOrDefault() is Dictionary<string, object?> firstErr)
                        {
                            var desc = firstErr.TryGetValue("LocalizedDescription", out var ld) ? ld?.ToString() : status;
                            if (!string.IsNullOrEmpty(desc) && desc.Contains("12086", StringComparison.Ordinal))
                            {
                                desc += " — Activation Lock Bypass Code is only available on Supervised Macs (ABM/ADE or Apple Configurator) where Activation Lock is manageable.";
                            }
                            cmd.ErrorMessage = desc;
                        }
                        else
                        {
                            cmd.ErrorMessage = status;
                        }
                    }
                }
            }

            if (string.Equals(status, "NotNow", StringComparison.OrdinalIgnoreCase))
            {
                await db.SaveChangesAsync();
                return Ok();
            }

            var nextCmd = await db.MdmCommands
                .Where(c => c.MdmDeviceUDID == udid && c.Status == "Pending")
                .OrderBy(c => c.CreatedAt)
                .FirstOrDefaultAsync();

            if (nextCmd != null)
            {
                nextCmd.Status = "Sent";
                await db.SaveChangesAsync();
                return Content(nextCmd.PayloadXml, "application/x-apple-aspen-mdm-plist", Encoding.UTF8);
            }

            await db.SaveChangesAsync();
            return Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling MDM ServerCheck.");
            return BadRequest();
        }
    }

    #endregion
}
