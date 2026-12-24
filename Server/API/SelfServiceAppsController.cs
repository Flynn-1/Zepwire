using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Server.Hubs;
using System.Security.Cryptography;
using System.Text;
using Zepwire.Shared;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using Zepwire.Server.Extensions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

namespace Zepwire.Server.API;

public class SelfServiceInstallRequest
{
    public string DeviceId { get; set; } = string.Empty;
    public string? AppId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? DownloadUrl { get; set; }
    public string? SHA256Hash { get; set; }
}

public class SelfServiceUninstallRequest
{
    public string DeviceId { get; set; } = string.Empty;
    public string? AppId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? UninstallPath { get; set; }
    public string? UninstallArguments { get; set; }
}

public class SyncIconRequest
{
    public string? AppId { get; set; }
    public string AppName { get; set; } = string.Empty;
    public string IconBase64 { get; set; } = string.Empty;
}

[ApiController]
[Route("api/[controller]")]
[IgnoreAntiforgeryToken]
public class SelfServiceAppsController : ControllerBase
{
    private readonly IAppDbFactory _appDbFactory;
    private readonly ILogger<SelfServiceAppsController> _logger;
    private readonly IHubContext<AgentHub, IAgentHubClient> _hubContext;
    private readonly IAgentHubSessionCache _agentSessionCache;
    private readonly IWebHostEnvironment _env;
    private readonly IAuthService _authService;
    private readonly IDataService _dataService;
    private readonly IDistributedCache _distributedCache;
    private readonly ISelfServiceWorkflowService _workflowService;

    public SelfServiceAppsController(
        IAppDbFactory appDbFactory,
        ILogger<SelfServiceAppsController> logger,
        IHubContext<AgentHub, IAgentHubClient> hubContext,
        IAgentHubSessionCache agentSessionCache,
        IWebHostEnvironment env,
        IAuthService authService,
        IDataService dataService,
        IDistributedCache distributedCache,
        ISelfServiceWorkflowService workflowService)
    {
        _appDbFactory = appDbFactory;
        _logger = logger;
        _hubContext = hubContext;
        _agentSessionCache = agentSessionCache;
        _env = env;
        _authService = authService;
        _dataService = dataService;
        _distributedCache = distributedCache;
        _workflowService = workflowService;
    }

    private bool VerifyDeviceTokenHeader(Device device)
    {
        if (!Request.Headers.TryGetValue(AppConstants.DeviceVerificationTokenHeaderName, out var tokenHeader) ||
            string.IsNullOrWhiteSpace(tokenHeader) ||
            string.IsNullOrWhiteSpace(device.ServerVerificationToken))
        {
            return false;
        }

        var expected = Encoding.UTF8.GetBytes(device.ServerVerificationToken);
        var actual = Encoding.UTF8.GetBytes(tokenHeader.ToString().Trim());
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<SelfServiceApp>>> Get(
        [FromQuery] string? deviceId = null,
        [FromQuery] string? organizationId = null,
        [FromQuery] string? os = null,
        [FromQuery] string? arch = null)
    {
        using var dbContext = _appDbFactory.GetContext();
        List<SelfServiceApp> apps;
        string? effectiveOs = os;
        string? effectiveArch = arch;

        var userRes = await _authService.GetUser();
        var isAuthenticatedUser = userRes.IsSuccess && userRes.Value != null;

        if (!string.IsNullOrEmpty(deviceId))
        {
            var device = await dbContext.Devices.FindAsync(deviceId);
            if (device == null)
            {
                return Unauthorized("Invalid device credentials.");
            }

            if (isAuthenticatedUser)
            {
                if (!_dataService.DoesUserHaveAccessToDevice(deviceId, userRes.Value!))
                {
                    return Forbid();
                }
            }
            else if (!VerifyDeviceTokenHeader(device))
            {
                return Unauthorized("Device verification credentials are required.");
            }

            var deviceOrgId = device.OrganizationID;
            var groupId = device.DeviceGroupID;
            if (string.IsNullOrWhiteSpace(effectiveOs))
            {
                effectiveOs = device.Platform;
            }
            if (string.IsNullOrWhiteSpace(effectiveArch) && !string.IsNullOrWhiteSpace(device.Platform))
            {
                effectiveArch = device.OSArchitecture.ToString();
            }

            apps = await dbContext.SelfServiceApps
                .Where(x => x.OrganizationID == deviceOrgId && (x.TargetGroupId == null || x.TargetGroupId == "" || x.TargetGroupId == groupId))
                .ToListAsync();
        }
        else
        {
            if (!isAuthenticatedUser)
            {
                return Unauthorized("Authentication or verified deviceId is required.");
            }

            var caller = userRes.Value!;
            string effectiveOrgId = caller.OrganizationID;

            if (Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId))
            {
                if (caller.IsServerAdmin)
                {
                    effectiveOrgId = headerOrgId;
                }
                else if (PermissionResolver.IsOrganizationAdmin(caller))
                {
                    var org = await dbContext.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.ID == headerOrgId);
                    if (org != null && (org.ID == caller.OrganizationID || org.ParentOrganizationId == caller.OrganizationID))
                    {
                        effectiveOrgId = headerOrgId;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(effectiveOrgId))
            {
                return Forbid();
            }

            apps = await dbContext.SelfServiceApps
                .Where(x => x.OrganizationID == effectiveOrgId)
                .ToListAsync();
        }

        if (!string.IsNullOrWhiteSpace(effectiveOs) || !string.IsNullOrWhiteSpace(effectiveArch))
        {
            apps = apps.Where(a => IsAppCompatible(a, effectiveOs, effectiveArch)).ToList();
        }

        PopulateIconUrls(apps);
        return apps;
    }

    private static string NormalizeOS(string? os)
    {
        if (string.IsNullOrWhiteSpace(os)) return "All";
        var v = os.Trim().ToLowerInvariant();
        if (v is "all" or "any" or "universal") return "All";
        if (v is "windows" or "win" or "win32" or "win64") return "Windows";
        if (v is "macos" or "mac" or "osx" or "darwin" or "maccatalyst") return "MacOS";
        if (v is "linux" or "ubuntu" or "debian" or "rhel" or "centos" or "fedora" or "arch") return "Linux";
        return os.Trim();
    }

    private static string NormalizeArchitecture(string? arch)
    {
        if (string.IsNullOrWhiteSpace(arch)) return "All";
        var v = arch.Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("_", "");
        if (v is "all" or "any" or "universal") return "All";
        if (v is "x64" or "amd64" or "x8664" or "intel" or "intel64") return "x64";
        if (v is "arm64" or "aarch64" or "applesilicon" or "m1" or "m2" or "m3" or "m4") return "arm64";
        if (v is "x86" or "i386" or "i686" or "32bit") return "x86";
        if (v is "arm" or "armhf" or "armv7") return "arm";
        return arch.Trim().ToLowerInvariant();
    }

    public static bool IsAppCompatible(SelfServiceApp app, string? deviceOs, string? deviceArch)
    {
        var appOs = NormalizeOS(app.TargetOS);
        var normDeviceOs = NormalizeOS(deviceOs);
        if (appOs != "All" && normDeviceOs != "All" &&
            !string.Equals(appOs, normDeviceOs, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var appArch = NormalizeArchitecture(app.TargetArchitecture);
        var normDeviceArch = NormalizeArchitecture(deviceArch);
        if (appArch != "All" && normDeviceArch != "All" &&
            !string.Equals(appArch, normDeviceArch, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    [HttpPost]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("self-service-apps")]
    public async Task<ActionResult<SelfServiceApp>> Create(SelfServiceApp app)
    {
        using var dbContext = _appDbFactory.GetContext();
        string? targetOrgId = null;
        if (Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId))
        {
            targetOrgId = headerOrgId;
        }
        else if (!string.IsNullOrWhiteSpace(app.OrganizationID))
        {
            targetOrgId = app.OrganizationID;
        }
        else
        {
            var userRes = await _authService.GetUser();
            if (userRes.IsSuccess && !string.IsNullOrEmpty(userRes.Value.OrganizationID))
            {
                targetOrgId = userRes.Value.OrganizationID;
            }
        }

        app.OrganizationID = targetOrgId;
        app.TargetOS = NormalizeOS(app.TargetOS);
        app.TargetArchitecture = NormalizeArchitecture(app.TargetArchitecture);
        app.ID = Guid.NewGuid().ToString();
        await dbContext.SelfServiceApps.AddAsync(app);
        await dbContext.SaveChangesAsync();
        return Ok(app);
    }

    [HttpPut("{id}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("self-service-apps")]
    public async Task<IActionResult> Update(string id, SelfServiceApp app)
    {
        using var dbContext = _appDbFactory.GetContext();
        var existing = await dbContext.SelfServiceApps.FindAsync(id);
        if (existing == null)
        {
            return NotFound();
        }

        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && !userRes.Value.IsServerAdmin)
        {
            var callerOrgId = userRes.Value.OrganizationID;
            var isSameOrg = !string.IsNullOrEmpty(callerOrgId) && existing.OrganizationID == callerOrgId;
            var isMspParent = false;
            if (!isSameOrg && !string.IsNullOrEmpty(callerOrgId) && !string.IsNullOrEmpty(existing.OrganizationID))
            {
                var targetOrg = await dbContext.Organizations.FindAsync(existing.OrganizationID);
                if (targetOrg != null && targetOrg.ParentOrganizationId == callerOrgId)
                {
                    isMspParent = true;
                }
            }

            if (!isSameOrg && !isMspParent)
            {
                return Forbid();
            }
        }

        existing.Name = app.Name;
        existing.Description = app.Description;
        existing.DownloadUrl = app.DownloadUrl;
        existing.Category = app.Category;
        existing.UninstallPath = app.UninstallPath;
        existing.UninstallArguments = app.UninstallArguments;
        existing.TargetGroupId = app.TargetGroupId;
        existing.TargetOS = NormalizeOS(app.TargetOS);
        existing.TargetArchitecture = NormalizeArchitecture(app.TargetArchitecture);
        if (!string.IsNullOrEmpty(app.SHA256Hash))
        {
            existing.SHA256Hash = app.SHA256Hash;
        }

        await dbContext.SaveChangesAsync();
        return Ok(existing);
    }

    [HttpDelete("{id}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("self-service-apps")]
    public async Task<IActionResult> Delete(string id)
    {
        using var dbContext = _appDbFactory.GetContext();
        var existing = await dbContext.SelfServiceApps.FindAsync(id);
        if (existing == null)
        {
            return NotFound();
        }

        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && !userRes.Value.IsServerAdmin)
        {
            var callerOrgId = userRes.Value.OrganizationID;
            var isSameOrg = !string.IsNullOrEmpty(callerOrgId) && existing.OrganizationID == callerOrgId;
            var isMspParent = false;
            if (!isSameOrg && !string.IsNullOrEmpty(callerOrgId) && !string.IsNullOrEmpty(existing.OrganizationID))
            {
                var targetOrg = await dbContext.Organizations.FindAsync(existing.OrganizationID);
                if (targetOrg != null && targetOrg.ParentOrganizationId == callerOrgId)
                {
                    isMspParent = true;
                }
            }

            if (!isSameOrg && !isMspParent)
            {
                return Forbid();
            }
        }

        // Clean up physical file strictly within SelfServiceInstallers directory
        if (!string.IsNullOrEmpty(existing.DownloadUrl) && existing.DownloadUrl.StartsWith("/Content/SelfServiceInstallers/", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var webRoot = _env.WebRootPath;
                if (string.IsNullOrEmpty(webRoot))
                {
                    webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                }

                var allowedRoot = Path.GetFullPath(Path.Combine(webRoot, "Content", "SelfServiceInstallers"));
                var relativePath = existing.DownloadUrl.TrimStart('/');
                var candidatePath = Path.GetFullPath(Path.Combine(webRoot, relativePath));

                if (!candidatePath.StartsWith(allowedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Blocked path traversal attempt in SelfServiceAppsController.Delete: {Url}", existing.DownloadUrl);
                }
                else if (System.IO.File.Exists(candidatePath))
                {
                    System.IO.File.Delete(candidatePath);
                    _logger.LogInformation("Deleted installer binary file from disk: {FilePath}", candidatePath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to delete installer file {FilePath} from disk", existing.DownloadUrl);
            }
        }

        dbContext.SelfServiceApps.Remove(existing);
        await dbContext.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("progress")]
    public async Task<IActionResult> GetProgress([FromQuery] string deviceId, [FromQuery] string appName)
    {
        if (string.IsNullOrEmpty(deviceId) || string.IsNullOrEmpty(appName))
            return BadRequest("deviceId and appName are required");

        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && userRes.Value != null)
        {
            if (!_dataService.DoesUserHaveAccessToDevice(deviceId, userRes.Value))
            {
                return Forbid();
            }
        }
        else
        {
            using var dbContext = _appDbFactory.GetContext();
            var device = await dbContext.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.ID == deviceId);
            if (device == null || !VerifyDeviceTokenHeader(device))
            {
                return Unauthorized();
            }
        }

        var raw = await _distributedCache.GetStringAsync($"app_progress_{deviceId}_{appName}");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            if (int.TryParse(raw, out var legacyProgress))
            {
                return Ok(new
                {
                    state = legacyProgress >= 100 ? "installing" : "downloading",
                    progress = legacyProgress,
                    error = (string?)null
                });
            }
            return Content(raw, "application/json");
        }
        return NotFound(new { Message = "Progress not found" });
    }

    [HttpGet("featured")]
    public async Task<IActionResult> GetFeatured([FromQuery] string? deviceId = null)
    {
        string? orgId = null;
        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && userRes.Value != null)
        {
            orgId = userRes.Value.IsServerAdmin
                ? (Request.Headers["OrganizationID"].FirstOrDefault() ?? userRes.Value.OrganizationID)
                : userRes.Value.OrganizationID;
        }
        else if (!string.IsNullOrWhiteSpace(deviceId))
        {
            using var dbContext = _appDbFactory.GetContext();
            var device = await dbContext.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.ID == deviceId.Trim());
            if (device == null || !VerifyDeviceTokenHeader(device))
            {
                return Unauthorized();
            }
            orgId = device.OrganizationID;
        }
        else
        {
            return Unauthorized();
        }

        return Ok(_workflowService.GetFeaturedConfig(orgId ?? string.Empty));
    }

    [HttpPost("install")]
    public async Task<IActionResult> InstallApp([FromBody] SelfServiceInstallRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId))
        {
            return BadRequest("DeviceId is required.");
        }

        if (string.IsNullOrWhiteSpace(request.AppId) && string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest("Either AppId or application Name is required.");
        }

        using var dbContext = _appDbFactory.GetContext();
        var device = await dbContext.Devices.FindAsync(request.DeviceId);
        if (device == null)
        {
            return NotFound("Target device not found.");
        }

        // 1. Dual Identity Verification: Technician Session vs. Workstation Self-Service (fail closed)
        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && userRes.Value != null)
        {
            if (!_dataService.DoesUserHaveAccessToDevice(request.DeviceId, userRes.Value))
            {
                return StatusCode(StatusCodes.Status403Forbidden, "Access denied to target device.");
            }
        }
        else
        {
            if (!VerifyDeviceTokenHeader(device))
            {
                return StatusCode(StatusCodes.Status403Forbidden, "Invalid device verification credentials.");
            }
        }

        // 2. Resolve Verified Application Record from Database Catalog
        SelfServiceApp? app = null;
        if (!string.IsNullOrWhiteSpace(request.AppId))
        {
            var appIdStr = request.AppId.Trim();
            app = await dbContext.SelfServiceApps.FindAsync(appIdStr);
        }
        else if (!string.IsNullOrWhiteSpace(request.Name))
        {
            app = await dbContext.SelfServiceApps.FirstOrDefaultAsync(a =>
                a.Name == request.Name &&
                (a.OrganizationID == device.OrganizationID || a.OrganizationID == null));
        }

        if (app == null)
        {
            return NotFound("Requested self-service application is not available in the catalog.");
        }

        // 3. Enforce Tenant Scoping: App must belong to device's organization or global catalog
        if (!string.IsNullOrEmpty(app.OrganizationID) && app.OrganizationID != device.OrganizationID)
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Application is not authorized for this device organization.");
        }

        // 4. Validate Integrity Attributes: Must have valid download URL and SHA-256 hash
        if (string.IsNullOrWhiteSpace(app.DownloadUrl))
        {
            _logger.LogError("Refusing to deploy app {AppName}: Missing DownloadUrl in database catalog.", app.Name);
            return StatusCode(StatusCodes.Status500InternalServerError, "Application catalog record is missing required download URL.");
        }

        var isLocalUpload = app.DownloadUrl.StartsWith("/Content/SelfServiceInstallers/", StringComparison.OrdinalIgnoreCase);
        var isExternalHttps = app.DownloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(app.SHA256Hash) && (isLocalUpload || !isExternalHttps))
        {
            _logger.LogError("Refusing to deploy app {AppName}: Missing SHA256Hash in database catalog.", app.Name);
            return StatusCode(StatusCodes.Status500InternalServerError, "Application catalog record is missing required integrity metadata.");
        }

        var requestedBy = userRes.IsSuccess && userRes.Value != null
            ? (userRes.Value.UserName ?? userRes.Value.Email ?? "Admin")
            : (!string.IsNullOrWhiteSpace(device.CurrentUser) ? device.CurrentUser : "End User");

        if ((!userRes.IsSuccess || userRes.Value == null) && _workflowService.IsApprovalRequired(app.ID))
        {
            var req = _workflowService.CreateOrGetPendingRequest(
                device.OrganizationID ?? string.Empty,
                device.ID,
                device.DeviceName ?? device.ID,
                app.ID,
                app.Name,
                requestedBy);
            return Accepted(new { Message = "Approval required. Request submitted to administrator.", approvalRequestId = req.Id, status = "pending_approval" });
        }

        if (_agentSessionCache.TryGetConnectionId(request.DeviceId, out var connectionId))
        {
            var url = app.DownloadUrl;
            if (url.StartsWith("/"))
            {
                var settings = await _dataService.GetSettings();
                var baseUrl = !string.IsNullOrWhiteSpace(settings.ServerUrl)
                    ? settings.ServerUrl.TrimEnd('/')
                    : $"{Request.Scheme}://{Request.Host}";
                url = $"{baseUrl}{url}";
            }

            _workflowService.RecordDeploymentStart(
                device.OrganizationID ?? string.Empty,
                device.ID,
                device.DeviceName ?? device.ID,
                app.Name,
                "install",
                requestedBy);

            var queuedPayload = JsonSerializer.Serialize(new
            {
                state = "queued",
                progress = 0,
                error = (string?)null,
                updatedAt = DateTimeOffset.UtcNow
            });
            await _distributedCache.SetStringAsync($"app_progress_{request.DeviceId}_{app.Name}", queuedPayload, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
            });

            // STRICT SECURITY GUARANTEE: Deploy strictly verified catalog values (app.Name, url, app.SHA256Hash)
            await _hubContext.Clients.Client(connectionId).InstallSelfServiceApp(app.Name, url, app.SHA256Hash);
            return Ok(new { Message = "Installation command sent to agent." });
        }

        return NotFound("Agent is offline or not found.");
    }

    [HttpPost("uninstall")]
    public async Task<IActionResult> UninstallApp([FromBody] SelfServiceUninstallRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId))
        {
            return BadRequest("DeviceId is required.");
        }

        if (string.IsNullOrWhiteSpace(request.AppId) && string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest("Either AppId or application Name is required.");
        }

        using var dbContext = _appDbFactory.GetContext();
        var device = await dbContext.Devices.FindAsync(request.DeviceId);
        if (device == null)
        {
            return NotFound("Target device not found.");
        }

        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && userRes.Value != null)
        {
            if (!_dataService.DoesUserHaveAccessToDevice(request.DeviceId, userRes.Value))
            {
                return StatusCode(StatusCodes.Status403Forbidden, "Access denied to target device.");
            }
        }
        else
        {
            if (!VerifyDeviceTokenHeader(device))
            {
                return StatusCode(StatusCodes.Status403Forbidden, "Invalid device verification credentials.");
            }
        }

        SelfServiceApp? app = null;
        if (!string.IsNullOrWhiteSpace(request.AppId))
        {
            var appIdStr = request.AppId.Trim();
            app = await dbContext.SelfServiceApps.FindAsync(appIdStr);
        }
        else if (!string.IsNullOrWhiteSpace(request.Name))
        {
            app = await dbContext.SelfServiceApps.FirstOrDefaultAsync(a =>
                a.Name == request.Name &&
                (a.OrganizationID == device.OrganizationID || a.OrganizationID == null));
        }

        if (app == null)
        {
            return NotFound("Requested application record not found.");
        }

        if (!string.IsNullOrEmpty(app.OrganizationID) && app.OrganizationID != device.OrganizationID)
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Application is not authorized for this device organization.");
        }

        var isMacDevice = !string.IsNullOrWhiteSpace(device.Platform) &&
                          (device.Platform.Contains("mac", StringComparison.OrdinalIgnoreCase) ||
                           device.Platform.Contains("darwin", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(app.UninstallPath) && !isMacDevice)
        {
            return BadRequest("Application does not define an uninstallation path.");
        }

        if (_agentSessionCache.TryGetConnectionId(request.DeviceId, out var connectionId))
        {
            var requestedBy = userRes.IsSuccess && userRes.Value != null
                ? (userRes.Value.UserName ?? userRes.Value.Email ?? "Admin")
                : (!string.IsNullOrWhiteSpace(device.CurrentUser) ? device.CurrentUser : "End User");
            _workflowService.RecordDeploymentStart(
                device.OrganizationID ?? string.Empty,
                device.ID,
                device.DeviceName ?? device.ID,
                app.Name,
                "uninstall",
                requestedBy);

            var uninstallPayload = JsonSerializer.Serialize(new
            {
                state = "uninstalling",
                progress = 0,
                error = (string?)null,
                updatedAt = DateTimeOffset.UtcNow
            });
            await _distributedCache.SetStringAsync($"app_progress_{request.DeviceId}_{app.Name}", uninstallPayload, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
            });

            await _hubContext.Clients.Client(connectionId).UninstallSelfServiceApp(
                app.Name, 
                app.UninstallPath ?? string.Empty, 
                app.UninstallArguments ?? string.Empty);
            return Ok(new { Message = "Uninstallation command sent to agent." });
        }

        return NotFound("Agent is offline or not found.");
    }

    [HttpPost("upload")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("self-service-apps")]
    [RequestSizeLimit(AppConstants.MaxUploadFileSize)]
    [RequestFormLimits(MultipartBodyLengthLimit = AppConstants.MaxUploadFileSize, ValueLengthLimit = int.MaxValue, MultipartHeadersLengthLimit = int.MaxValue)]
    public async Task<IActionResult> UploadInstaller([FromForm] IFormFile file)
    {
        try
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest("No file was uploaded.");
            }

            var ext = file.FileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
                ? ".tar.gz"
                : (file.FileName.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase)
                    ? ".tar.xz"
                    : Path.GetExtension(file.FileName).ToLowerInvariant());

            var allowedExtensions = new[] { ".exe", ".msi", ".deb", ".rpm", ".appimage", ".dmg", ".pkg", ".sh", ".zip", ".tar", ".gz", ".tar.gz", ".xz", ".tar.xz" };
            if (!allowedExtensions.Contains(ext))
            {
                return BadRequest($"Only EXE, MSI, DMG, PKG, DEB, RPM, AppImage, SH, ZIP, TAR.GZ, or TAR.XZ installers are allowed.");
            }

            using (var checkStream = file.OpenReadStream())
            {
                if (!FileUploadSecurity.ValidateInstallerSignature(checkStream, ext))
                {
                    _logger.LogWarning("Rejected installer upload with invalid signature for extension {Extension}.", ext);
                    return BadRequest($"Uploaded file content does not match the expected binary signature for extension '{ext}'.");
                }
            }

            var webRoot = _env.WebRootPath;
            if (string.IsNullOrEmpty(webRoot))
            {
                webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            }

            var userRes = await _authService.GetUser();
            string rawOrg = (userRes.IsSuccess && !string.IsNullOrEmpty(userRes.Value.OrganizationID))
                ? userRes.Value.OrganizationID
                : "global";
            string orgFolder = FileUploadSecurity.SanitizePathSegment(rawOrg);

            var targetDir = Path.Combine(webRoot, "Content", "SelfServiceInstallers", orgFolder);
            if (!Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            var safeFileName = Guid.NewGuid().ToString("N") + ext;
            var filePath = Path.Combine(targetDir, safeFileName);

            using (var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true))
            {
                await file.CopyToAsync(stream);
            }

            string sha256Hash = string.Empty;
            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            using (var stream = System.IO.File.OpenRead(filePath))
            {
                var hashBytes = await sha256.ComputeHashAsync(stream);
                sha256Hash = Convert.ToHexString(hashBytes).ToLowerInvariant();
            }

            var downloadUrl = $"/Content/SelfServiceInstallers/{orgFolder}/{safeFileName}";
            return Ok(new { downloadUrl, sha256Hash });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload self-service installer file.");
            return StatusCode(500, $"Upload failed: {ex.Message}");
        }
    }

    [HttpPost("sync-icon")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("self-service-apps")]
    public async Task<IActionResult> SyncIcon([FromBody] SyncIconRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.AppName) && string.IsNullOrWhiteSpace(request.AppId))
        {
            return BadRequest("AppName or AppId is required.");
        }

        if (string.IsNullOrWhiteSpace(request.IconBase64))
        {
            return BadRequest("IconBase64 is required.");
        }

        try
        {
            var base64Data = request.IconBase64;
            var commaIdx = base64Data.IndexOf(',');
            if (commaIdx >= 0)
            {
                base64Data = base64Data.Substring(commaIdx + 1);
            }

            var imageBytes = Convert.FromBase64String(base64Data);
            if (imageBytes.Length == 0 || imageBytes.Length > 2 * 1024 * 1024)
            {
                return BadRequest("Invalid image size (must be > 0 and <= 2MB).");
            }

            if (!IsValidImageHeader(imageBytes))
            {
                return BadRequest("Invalid image format (must be valid PNG or JPEG).");
            }

            var webRoot = _env.WebRootPath;
            if (string.IsNullOrEmpty(webRoot))
            {
                webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            }

            var iconsDir = Path.Combine(webRoot, "Content", "AppIcons");
            if (!Directory.Exists(iconsDir))
            {
                Directory.CreateDirectory(iconsDir);
            }

            using var dbContext = _appDbFactory.GetContext();
            Request.Headers.TryGetOrganizationId(out var authorizedOrgId);
            SelfServiceApp? targetApp = null;
            if (!string.IsNullOrWhiteSpace(request.AppId))
            {
                targetApp = await dbContext.SelfServiceApps.FindAsync(request.AppId);
            }

            if (targetApp == null && !string.IsNullOrWhiteSpace(request.AppName))
            {
                var appNameLower = request.AppName.Trim().ToLowerInvariant();
                targetApp = await dbContext.SelfServiceApps
                    .FirstOrDefaultAsync(x => x.Name.ToLower() == appNameLower &&
                                              (string.IsNullOrEmpty(authorizedOrgId) || x.OrganizationID == authorizedOrgId));
            }

            if (targetApp != null &&
                !string.IsNullOrWhiteSpace(authorizedOrgId) &&
                !string.IsNullOrWhiteSpace(targetApp.OrganizationID) &&
                !string.Equals(targetApp.OrganizationID, authorizedOrgId, StringComparison.Ordinal))
            {
                return Forbid();
            }

            var fileName = targetApp != null ? $"{targetApp.ID}.png" : $"{SanitizeFileName(request.AppName)}.png";
            var filePath = Path.Combine(iconsDir, fileName);

            await System.IO.File.WriteAllBytesAsync(filePath, imageBytes);

            // Also save clean app name alias
            if (targetApp != null)
            {
                var cleanName = SanitizeFileName(targetApp.Name);
                if (!string.IsNullOrEmpty(cleanName))
                {
                    var nameAliasPath = Path.Combine(iconsDir, $"{cleanName}.png");
                    try { System.IO.File.Copy(filePath, nameAliasPath, true); } catch { }
                }
            }

            var iconUrl = $"/Content/AppIcons/{fileName}";
            _logger.LogInformation("Saved synchronized app icon for '{App}' -> {IconUrl}", request.AppName, iconUrl);

            return Ok(new { success = true, iconUrl });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to sync icon for '{App}'", request.AppName);
            return StatusCode(500, ex.Message);
        }
    }

    private void PopulateIconUrls(IEnumerable<SelfServiceApp> apps)
    {
        var webRoot = _env.WebRootPath;
        if (string.IsNullOrEmpty(webRoot))
        {
            webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        }

        var iconsDir = Path.Combine(webRoot, "Content", "AppIcons");
        var appList = apps.ToList();
        var missingApps = new List<(SelfServiceApp App, Guid GlobalKey)>();

        foreach (var app in appList)
        {
            // 1. Org-specific override by App ID: {app.ID}.png
            if (Directory.Exists(iconsDir))
            {
                var idPath = Path.Combine(iconsDir, $"{app.ID}.png");
                if (System.IO.File.Exists(idPath))
                {
                    app.IconUrl = $"/Content/AppIcons/{app.ID}.png";
                    continue;
                }
            }

            // 2. Queue for single batched lookup against Global App Icon Library
            var globalKey = AppIconsController.NormalizeKey(app.Name);
            if (!string.IsNullOrEmpty(globalKey))
            {
                missingApps.Add((app, AppIconsController.ToDeterministicGuid(globalKey)));
            }
        }

        if (missingApps.Count > 0)
        {
            try
            {
                using var db = _appDbFactory.GetContext();
                var lookupKeys = missingApps.Select(x => x.GlobalKey).Distinct().ToList();
                var foundKeys = db.KeyValueRecords
                    .AsNoTracking()
                    .Where(r => lookupKeys.Contains(r.Key))
                    .Select(r => r.Key)
                    .ToHashSet();

                foreach (var (app, key) in missingApps)
                {
                    if (foundKeys.Contains(key))
                    {
                        app.IconUrl = $"/api/AppIcons/{key}";
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Global App Icon Library lookup failed during PopulateIconUrls.");
            }
        }

        if (!Directory.Exists(iconsDir)) return;

        foreach (var app in appList)
        {
            if (!string.IsNullOrEmpty(app.IconUrl)) continue;

            // 3. Fallback: local clean Name: {cleanName}.png
            var cleanName = SanitizeFileName(app.Name);
            var namePath = Path.Combine(iconsDir, $"{cleanName}.png");
            if (System.IO.File.Exists(namePath))
            {
                app.IconUrl = $"/Content/AppIcons/{cleanName}.png";
                continue;
            }

            // 4. Match common enterprise aliases
            var n = app.Name.ToLowerInvariant();
            string? alias = null;
            if (n.Contains("chrome")) alias = "chrome.png";
            else if (n.Contains("slack")) alias = "slack.png";
            else if (n.Contains("code") || n.Contains("visual studio")) alias = "vscode.png";
            else if (n.Contains("docker")) alias = "docker.png";
            else if (n.Contains("zscaler")) alias = "zscaler.png";
            else if (n.Contains("wireguard")) alias = "wireguard.png";

            if (alias != null && System.IO.File.Exists(Path.Combine(iconsDir, alias)))
            {
                app.IconUrl = $"/Content/AppIcons/{alias}";
            }
        }
    }

    private static bool IsValidImageHeader(byte[] bytes)
    {
        if (bytes.Length < 8) return false;

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return true;
        }

        // JPEG: FF D8 FF
        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return true;
        }

        return false;
    }

    private static string SanitizeFileName(string name)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var clean = new string(name.Where(c => !invalidChars.Contains(c) && !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
        return string.IsNullOrEmpty(clean) ? "app_icon" : clean;
    }
}
