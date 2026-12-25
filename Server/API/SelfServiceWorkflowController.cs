using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Interfaces;

namespace Zepwire.Server.API;

public sealed class ResolveApprovalRequest
{
    public string? Note { get; set; }
}

public sealed class ToggleApprovalPolicyRequest
{
    public string AppId { get; set; } = string.Empty;
    public bool RequiresApproval { get; set; }
}

[ApiController]
[Route("api/[controller]")]
[ServiceFilter(typeof(ApiAuthorizationFilter))]
[RequiresPermission("self-service-apps")]
public class SelfServiceWorkflowController : ControllerBase
{
    private readonly ISelfServiceWorkflowService _workflowService;
    private readonly IAppDbFactory _appDbFactory;
    private readonly IAuthService _authService;
    private readonly IDataService _dataService;
    private readonly IHubContext<AgentHub, IAgentHubClient> _hubContext;
    private readonly IAgentHubSessionCache _agentSessionCache;
    private readonly IDistributedCache _distributedCache;
    private readonly IWebHostEnvironment _env;

    public SelfServiceWorkflowController(
        ISelfServiceWorkflowService workflowService,
        IAppDbFactory appDbFactory,
        IAuthService authService,
        IDataService dataService,
        IHubContext<AgentHub, IAgentHubClient> hubContext,
        IAgentHubSessionCache agentSessionCache,
        IDistributedCache distributedCache,
        IWebHostEnvironment env)
    {
        _workflowService = workflowService;
        _appDbFactory = appDbFactory;
        _authService = authService;
        _dataService = dataService;
        _hubContext = hubContext;
        _agentSessionCache = agentSessionCache;
        _distributedCache = distributedCache;
        _env = env;
    }

    [HttpGet("featured")]
    [AllowAnonymous]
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
            using var db = _appDbFactory.GetContext();
            var device = await db.Devices.FindAsync(deviceId.Trim());
            if (device != null &&
                Request.Headers.TryGetValue(AppConstants.DeviceVerificationTokenHeaderName, out var tok) &&
                !string.IsNullOrWhiteSpace(tok) &&
                !string.IsNullOrWhiteSpace(device.ServerVerificationToken))
            {
                var expected = Encoding.UTF8.GetBytes(device.ServerVerificationToken);
                var actual = Encoding.UTF8.GetBytes(tok.ToString().Trim());
                if (expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual))
                {
                    orgId = device.OrganizationID;
                }
            }
            if (string.IsNullOrWhiteSpace(orgId)) return Unauthorized();
        }
        else
        {
            return Unauthorized();
        }

        return Ok(_workflowService.GetFeaturedConfig(orgId ?? string.Empty));
    }

    [HttpPost("featured")]
    public async Task<IActionResult> SaveFeatured([FromBody] SelfServiceFeaturedConfig request)
    {
        var userRes = await _authService.GetUser();
        if (!userRes.IsSuccess || userRes.Value == null) return Unauthorized();
        var orgId = userRes.Value.IsServerAdmin
            ? (Request.Headers["OrganizationID"].FirstOrDefault() ?? userRes.Value.OrganizationID)
            : userRes.Value.OrganizationID;
        if (string.IsNullOrWhiteSpace(orgId)) return BadRequest("Organization is required.");

        _workflowService.SetFeaturedConfig(orgId, request ?? new SelfServiceFeaturedConfig());
        return Ok(_workflowService.GetFeaturedConfig(orgId));
    }

    [HttpPost("featured/background")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadFeaturedBackground([FromForm] IFormFile file)
    {
        var userRes = await _authService.GetUser();
        if (!userRes.IsSuccess || userRes.Value == null) return Unauthorized();

        if (file == null || file.Length == 0) return BadRequest("No image uploaded.");
        if (file.Length > 5 * 1024 * 1024) return BadRequest("Image must be 5 MB or smaller.");

        var safeExt = Path.GetExtension(file.FileName).ToLowerInvariant() switch
        {
            ".png" => ".png",
            ".jpg" => ".jpg",
            ".jpeg" => ".jpeg",
            ".webp" => ".webp",
            _ => null
        };
        if (safeExt is null)
            return BadRequest("Only PNG, JPG, and WebP images are allowed.");

        var orgId = userRes.Value.IsServerAdmin
            ? (Request.Headers["OrganizationID"].FirstOrDefault() ?? userRes.Value.OrganizationID)
            : userRes.Value.OrganizationID;
        var orgFolder = Guid.TryParse(orgId, out var orgGuid)
            ? orgGuid.ToString("D")
            : "global";

        var webRoot = string.IsNullOrEmpty(_env.WebRootPath)
            ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
            : _env.WebRootPath;
        var baseDir = Path.GetFullPath(Path.Combine(webRoot, "Content", "FeaturedBanners"));
        var dir = Path.GetFullPath(Path.Combine(baseDir, orgFolder));
        if (!dir.StartsWith(baseDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return BadRequest("Invalid organization path.");
        Directory.CreateDirectory(dir);

        var fileName = $"{Guid.NewGuid():N}{safeExt}";
        var filePath = Path.GetFullPath(Path.Combine(dir, fileName));
        if (!filePath.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return BadRequest("Invalid file path.");
        await using (var fs = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write))
        {
            await file.CopyToAsync(fs);
        }

        return Ok(new { backgroundImageUrl = $"/Content/FeaturedBanners/{orgFolder}/{fileName}" });
    }

    [HttpGet("history")]
    public async Task<IActionResult> GetHistory(
        [FromQuery] string? deviceId = null,
        [FromQuery] string? status = "All",
        [FromQuery] int limit = 200)
    {
        var userRes = await _authService.GetUser();
        if (!userRes.IsSuccess || userRes.Value == null) return Unauthorized();
        var orgId = userRes.Value.IsServerAdmin ? (Request.Headers["OrganizationID"].FirstOrDefault() ?? userRes.Value.OrganizationID) : userRes.Value.OrganizationID;
        return Ok(_workflowService.GetHistory(orgId ?? string.Empty, deviceId, status, limit));
    }

    [HttpGet("approvals")]
    public async Task<IActionResult> GetApprovals([FromQuery] string? status = "All")
    {
        var userRes = await _authService.GetUser();
        if (!userRes.IsSuccess || userRes.Value == null) return Unauthorized();
        var orgId = userRes.Value.IsServerAdmin ? (Request.Headers["OrganizationID"].FirstOrDefault() ?? userRes.Value.OrganizationID) : userRes.Value.OrganizationID;
        return Ok(_workflowService.GetApprovalRequests(orgId ?? string.Empty, status));
    }

    [HttpGet("policies")]
    public IActionResult GetPolicies()
    {
        return Ok(new { approvalRequiredAppIds = _workflowService.GetApprovalRequiredAppIds() });
    }

    [HttpPost("policies/toggle")]
    public IActionResult TogglePolicy([FromBody] ToggleApprovalPolicyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.AppId)) return BadRequest("AppId is required.");
        _workflowService.SetApprovalRequired(request.AppId, request.RequiresApproval);
        return Ok(new { appId = request.AppId, requiresApproval = request.RequiresApproval });
    }

    [HttpPost("approvals/{id}/approve")]
    public async Task<IActionResult> Approve(string id, [FromBody] ResolveApprovalRequest? request)
    {
        var userRes = await _authService.GetUser();
        if (!userRes.IsSuccess || userRes.Value == null) return Unauthorized();
        var orgId = userRes.Value.IsServerAdmin ? (Request.Headers["OrganizationID"].FirstOrDefault() ?? userRes.Value.OrganizationID) : userRes.Value.OrganizationID;

        var resolved = _workflowService.ResolveApprovalRequest(
            orgId ?? string.Empty,
            id,
            approved: true,
            resolvedBy: userRes.Value.UserName ?? userRes.Value.Email ?? "Admin",
            adminNote: request?.Note);

        if (resolved == null) return NotFound("Pending approval request not found.");

        using var db = _appDbFactory.GetContext();
        var app = await db.SelfServiceApps.FindAsync(resolved.AppId);
        if (app != null && _agentSessionCache.TryGetConnectionId(resolved.DeviceId, out var connectionId))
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
                resolved.OrganizationID,
                resolved.DeviceId,
                resolved.DeviceName,
                app.Name,
                "install",
                $"Approved by {resolved.ResolvedBy}");

            var queuedPayload = JsonSerializer.Serialize(new
            {
                state = "queued",
                progress = 0,
                error = (string?)null,
                updatedAt = DateTimeOffset.UtcNow
            });
            await _distributedCache.SetStringAsync($"app_progress_{resolved.DeviceId}_{app.Name}", queuedPayload, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
            });

            await _hubContext.Clients.Client(connectionId).InstallSelfServiceApp(app.Name, url, app.SHA256Hash);
        }

        return Ok(resolved);
    }

    [HttpPost("approvals/{id}/deny")]
    public async Task<IActionResult> Deny(string id, [FromBody] ResolveApprovalRequest? request)
    {
        var userRes = await _authService.GetUser();
        if (!userRes.IsSuccess || userRes.Value == null) return Unauthorized();
        var orgId = userRes.Value.IsServerAdmin ? (Request.Headers["OrganizationID"].FirstOrDefault() ?? userRes.Value.OrganizationID) : userRes.Value.OrganizationID;

        var resolved = _workflowService.ResolveApprovalRequest(
            orgId ?? string.Empty,
            id,
            approved: false,
            resolvedBy: userRes.Value.UserName ?? userRes.Value.Email ?? "Admin",
            adminNote: request?.Note);

        if (resolved == null) return NotFound("Pending approval request not found.");
        return Ok(resolved);
    }
}
