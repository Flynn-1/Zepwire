using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Server.Hubs;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using Zepwire.Server.Extensions;
using Microsoft.Extensions.Caching.Memory;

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

    public SelfServiceAppsController(
        IAppDbFactory appDbFactory,
        ILogger<SelfServiceAppsController> logger,
        IHubContext<AgentHub, IAgentHubClient> hubContext,
        IAgentHubSessionCache agentSessionCache,
        IWebHostEnvironment env,
        IAuthService authService,
        IDataService dataService)
    {
        _appDbFactory = appDbFactory;
        _logger = logger;
        _hubContext = hubContext;
        _agentSessionCache = agentSessionCache;
        _env = env;
        _authService = authService;
        _dataService = dataService;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<SelfServiceApp>>> Get([FromQuery] string? deviceId = null, [FromQuery] string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();
        if (!string.IsNullOrEmpty(deviceId))
        {
            var device = await dbContext.Devices.FindAsync(deviceId);
            if (device == null)
            {
                return NotFound("Device not found.");
            }

            var deviceOrgId = device.OrganizationID;
            var groupId = device.DeviceGroupID;
            return await dbContext.SelfServiceApps
                .Where(x => x.OrganizationID == deviceOrgId && (x.TargetGroupId == null || x.TargetGroupId == "" || x.TargetGroupId == groupId))
                .ToListAsync();
        }

        string? effectiveOrgId = null;
        if (Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId))
        {
            effectiveOrgId = headerOrgId;
        }
        else if (!string.IsNullOrWhiteSpace(organizationId))
        {
            effectiveOrgId = organizationId;
        }
        else
        {
            var userRes = await _authService.GetUser();
            if (userRes.IsSuccess && !string.IsNullOrEmpty(userRes.Value.OrganizationID))
            {
                effectiveOrgId = userRes.Value.OrganizationID;
            }
        }

        if (!string.IsNullOrEmpty(effectiveOrgId))
        {
            return await dbContext.SelfServiceApps
                .Where(x => x.OrganizationID == effectiveOrgId)
                .ToListAsync();
        }

        return await dbContext.SelfServiceApps.ToListAsync();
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

        // Clean up physical file if it was uploaded locally
        if (!string.IsNullOrEmpty(existing.DownloadUrl) && existing.DownloadUrl.StartsWith("/Content/SelfServiceInstallers/", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var webRoot = _env.WebRootPath;
                if (string.IsNullOrEmpty(webRoot))
                {
                    webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                }
                
                var relativePath = existing.DownloadUrl.TrimStart('/');
                var filePath = Path.Combine(webRoot, relativePath);
                
                if (System.IO.File.Exists(filePath))
                {
                    System.IO.File.Delete(filePath);
                    _logger.LogInformation("Deleted installer binary file from disk: {FilePath}", filePath);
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
    public IActionResult GetProgress([FromQuery] string deviceId, [FromQuery] string appName)
    {
        if (string.IsNullOrEmpty(deviceId) || string.IsNullOrEmpty(appName))
            return BadRequest("deviceId and appName are required");

        if (AgentHub.AppProgressCache.TryGetValue($"{deviceId}_{appName}", out int progress))
        {
            return Ok(new { Progress = progress });
        }
        return NotFound(new { Message = "Progress not found" });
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

        // 1. Dual Identity Verification: Technician Session vs. Workstation Self-Service
        var userRes = await _authService.GetUser();
        if (userRes.IsSuccess && userRes.Value != null)
        {
            // Authenticated Technician: verify user has RBAC access to target device
            if (!_dataService.DoesUserHaveAccessToDevice(request.DeviceId, userRes.Value))
            {
                return StatusCode(StatusCodes.Status403Forbidden, "Access denied to target device.");
            }
        }
        else
        {
            // Workstation Self-Service Client: Verify optional device verification token header if present
            if (Request.Headers.TryGetValue("X-Device-Verification-Token", out var tokenHeader) &&
                !string.IsNullOrWhiteSpace(tokenHeader))
            {
                if (!string.IsNullOrEmpty(device.ServerVerificationToken) &&
                    !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        System.Text.Encoding.UTF8.GetBytes(device.ServerVerificationToken),
                        System.Text.Encoding.UTF8.GetBytes(tokenHeader.ToString())))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, "Invalid device verification credentials.");
                }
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

        // 4. Validate Integrity Attributes: Must have valid download URL and SHA256 hash
        if (string.IsNullOrWhiteSpace(app.DownloadUrl) || string.IsNullOrWhiteSpace(app.SHA256Hash))
        {
            _logger.LogError("Refusing to deploy app {AppName}: Missing DownloadUrl or SHA256 hash in database catalog.", app.Name);
            return StatusCode(StatusCodes.Status500InternalServerError, "Application catalog record is missing required integrity metadata.");
        }

        if (_agentSessionCache.TryGetConnectionId(request.DeviceId, out var connectionId))
        {
            var url = app.DownloadUrl;
            if (url.StartsWith("/"))
            {
                url = $"{Request.Scheme}://{Request.Host}{url}";
            }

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
            if (Request.Headers.TryGetValue("X-Device-Verification-Token", out var tokenHeader) &&
                !string.IsNullOrWhiteSpace(tokenHeader))
            {
                if (!string.IsNullOrEmpty(device.ServerVerificationToken) &&
                    !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                        System.Text.Encoding.UTF8.GetBytes(device.ServerVerificationToken),
                        System.Text.Encoding.UTF8.GetBytes(tokenHeader.ToString())))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, "Invalid device verification credentials.");
                }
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

        if (string.IsNullOrWhiteSpace(app.UninstallPath))
        {
            return BadRequest("Application does not define an uninstallation path.");
        }

        if (_agentSessionCache.TryGetConnectionId(request.DeviceId, out var connectionId))
        {
            await _hubContext.Clients.Client(connectionId).UninstallSelfServiceApp(
                app.Name, 
                app.UninstallPath, 
                app.UninstallArguments ?? string.Empty);
            return Ok(new { Message = "Uninstallation command sent to agent." });
        }

        return NotFound("Agent is offline or not found.");
    }

    [HttpPost("upload")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("self-service-apps")]
    [DisableRequestSizeLimit]
    [RequestFormLimits(MultipartBodyLengthLimit = 2_147_483_648, ValueLengthLimit = int.MaxValue, MultipartHeadersLengthLimit = int.MaxValue)]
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
                : Path.GetExtension(file.FileName).ToLowerInvariant();

            var allowedExtensions = new[] { ".exe", ".msi", ".deb", ".rpm", ".dmg", ".pkg", ".sh", ".zip", ".tar", ".gz", ".tar.gz" };
            if (!allowedExtensions.Contains(ext))
            {
                return BadRequest($"Only EXE, MSI, DEB, RPM, DMG, PKG, SH, ZIP, or TAR.GZ installers are allowed.");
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
            return Ok(new { DownloadUrl = downloadUrl, SHA256Hash = sha256Hash, downloadUrl = downloadUrl, sha256Hash = sha256Hash });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload self-service installer file.");
            return StatusCode(500, $"Upload failed: {ex.Message}");
        }
    }
}
