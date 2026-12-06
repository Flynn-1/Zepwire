using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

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

[ApiController]
[Route("api/[controller]")]
[IgnoreAntiforgeryToken]
public class MdmController : ControllerBase
{
    private readonly IAppDbFactory _appDbFactory;
    private readonly IAuthService _authService;
    private readonly MdmService _mdmService;
    private readonly ILogger<MdmController> _logger;

    public MdmController(
        IAppDbFactory appDbFactory,
        IAuthService authService,
        MdmService mdmService,
        ILogger<MdmController> logger)
    {
        _appDbFactory = appDbFactory;
        _authService = authService;
        _mdmService = mdmService;
        _logger = logger;
    }

    private async Task<string?> ResolveEffectiveOrgId(string? queryOrgId = null)
    {
        if (Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId))
        {
            return headerOrgId;
        }
        if (!string.IsNullOrWhiteSpace(queryOrgId))
        {
            return queryOrgId;
        }
        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && !string.IsNullOrWhiteSpace(userRes.Value.OrganizationID))
        {
            return userRes.Value.OrganizationID;
        }
        return null;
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
    public async Task<IActionResult> GetConfig([FromQuery] string? organizationId = null)
    {
        var orgId = await ResolveEffectiveOrgId(organizationId);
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
    public async Task<IActionResult> UpdateSettings([FromBody] MdmSettingsRequest request, [FromQuery] string? organizationId = null)
    {
        var orgId = await ResolveEffectiveOrgId(organizationId);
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
    public async Task<IActionResult> UploadPushCertificate([FromForm] IFormFile file, [FromForm] string? password = null, [FromQuery] string? organizationId = null)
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

        var orgId = await ResolveEffectiveOrgId(organizationId);
        using var db = _appDbFactory.GetContext();
        var config = await db.MdmConfigs.FirstOrDefaultAsync(c => c.OrganizationID == orgId);
        if (config == null)
        {
            config = new MdmConfig { OrganizationID = orgId };
            await db.MdmConfigs.AddAsync(config);
        }

        config.PushCertP12Base64 = Convert.ToBase64String(p12Bytes);
        config.PushCertPassword = password ?? string.Empty;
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
    public async Task<IActionResult> DownloadEnrollmentProfile([FromQuery] string? organizationId = null)
    {
        var orgId = await ResolveEffectiveOrgId(organizationId);
        using var db = _appDbFactory.GetContext();
        var config = await GetOrCreateConfig(db, orgId);

        if (config == null || string.IsNullOrWhiteSpace(config.PushCertP12Base64) || string.IsNullOrWhiteSpace(config.PushTopic))
        {
            return BadRequest("Please upload your Apple APNs MDM Push Certificate (.p12) first.");
        }

        var (clientP12, clientPassword, caDer) = _mdmService.IssueEnrollmentIdentity(config, orgId ?? "global");
        await db.SaveChangesAsync();

        var scheme = Request.Headers["X-Forwarded-Proto"].FirstOrDefault() ?? Request.Scheme;
        var host = Request.Headers["X-Forwarded-Host"].FirstOrDefault() ?? Request.Host.Value;
        var serverBaseUrl = $"{scheme}://{host}";

        var profileXml = _mdmService.BuildEnrollmentProfile(serverBaseUrl, orgId ?? "", config.PushTopic, clientP12, clientPassword, caDer);
        var bytes = Encoding.UTF8.GetBytes(profileXml);
        return File(bytes, "application/x-apple-aspen-config", "Zepwire-MDM-Enroll.mobileconfig");
    }

    [HttpGet("devices")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetDevices([FromQuery] string? organizationId = null)
    {
        var orgId = await ResolveEffectiveOrgId(organizationId);
        using var db = _appDbFactory.GetContext();
        var query = db.MdmDevices.AsQueryable();
        if (!string.IsNullOrEmpty(orgId))
        {
            query = query.Where(d => d.OrganizationID == orgId);
        }

        var devices = await query.OrderByDescending(d => d.LastCheckIn).ToListAsync();
        return Ok(devices);
    }

    [HttpGet("devices/{udid}/commands")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetDeviceCommands(string udid)
    {
        using var db = _appDbFactory.GetContext();
        var commands = await db.MdmCommands
            .Where(c => c.MdmDeviceUDID == udid)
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
            </array>
            """;
        await QueueCommandOnly(udid, "DeviceInformation", "Sync Hardware & OS Info", queriesXml);
        return await QueueAndWake(udid, "SecurityInfo", "Sync FileVault & Security Info", "");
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

        using var db = _appDbFactory.GetContext();
        var device = await db.MdmDevices.FindAsync(udid);
        if (device != null)
        {
            device.Status = "Disenrolled";
            await db.SaveChangesAsync();
        }
        return res;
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
        var device = await db.MdmDevices.FindAsync(udid);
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
        var device = await db.MdmDevices.FindAsync(udid);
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

    [AllowAnonymous]
    [HttpPut("checkin")]
    [HttpPost("checkin")]
    public async Task<IActionResult> CheckIn([FromQuery] string? orgId = null)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(body)) return BadRequest();

        try
        {
            var dict = MdmService.ParsePlistDict(body);
            var messageType = dict.TryGetValue("MessageType", out var mt) ? mt?.ToString() : null;
            var udid = dict.TryGetValue("UDID", out var u) ? u?.ToString() : null;
            if (string.IsNullOrWhiteSpace(udid)) return BadRequest("Missing UDID.");

            using var db = _appDbFactory.GetContext();
            var device = await db.MdmDevices.FindAsync(udid);

            if (string.Equals(messageType, "Authenticate", StringComparison.OrdinalIgnoreCase))
            {
                if (device == null)
                {
                    device = new MdmDevice
                    {
                        UDID = udid,
                        OrganizationID = string.IsNullOrWhiteSpace(orgId) ? null : orgId,
                        EnrolledAt = DateTimeOffset.UtcNow
                    };
                    await db.MdmDevices.AddAsync(device);
                }
                else if (!string.IsNullOrWhiteSpace(orgId))
                {
                    device.OrganizationID = orgId;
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
                        OrganizationID = string.IsNullOrWhiteSpace(orgId) ? null : orgId,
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
                    device.UnlockTokenBase64 = Convert.ToBase64String(utokBytes);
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
    [HttpPut("server")]
    [HttpPost("server")]
    public async Task<IActionResult> ServerCheck([FromQuery] string? orgId = null)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync();
        if (string.IsNullOrWhiteSpace(body)) return Ok();

        try
        {
            var dict = MdmService.ParsePlistDict(body);
            var udid = dict.TryGetValue("UDID", out var u) ? u?.ToString() : null;
            var status = dict.TryGetValue("Status", out var st) ? st?.ToString() : null;
            var commandUuid = dict.TryGetValue("CommandUUID", out var cu) ? cu?.ToString() : null;

            if (string.IsNullOrWhiteSpace(udid)) return BadRequest();

            using var db = _appDbFactory.GetContext();
            var device = await db.MdmDevices.FindAsync(udid);
            if (device != null)
            {
                device.LastCheckIn = DateTimeOffset.UtcNow;
            }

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
                            }

                            if (dict.TryGetValue("SecurityInfo", out var siObj) && siObj is Dictionary<string, object?> si)
                            {
                                if (si.TryGetValue("FDE_Enabled", out var fde) && fde is bool b)
                                {
                                    device.FileVaultEnabled = b;
                                }
                                if (si.TryGetValue("FDE_PersonalRecoveryKey", out var prk) && prk != null)
                                {
                                    device.FileVaultRecoveryKey = prk.ToString();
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
                        }
                    }
                    else if (string.Equals(status, "Error", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(status, "CommandFormatError", StringComparison.OrdinalIgnoreCase))
                    {
                        cmd.Status = "Error";
                        cmd.CompletedAt = DateTimeOffset.UtcNow;
                        if (dict.TryGetValue("ErrorChain", out var ecObj) && ecObj is List<object?> ec && ec.FirstOrDefault() is Dictionary<string, object?> firstErr)
                        {
                            cmd.ErrorMessage = firstErr.TryGetValue("LocalizedDescription", out var ld) ? ld?.ToString() : status;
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
