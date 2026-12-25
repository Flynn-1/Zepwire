using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

public sealed class PublishSoftwareTemplateRequest
{
    public string TemplateId { get; set; } = string.Empty;
    public string? TargetGroupId { get; set; }
    public string? CustomName { get; set; }
    public string? CustomCategory { get; set; }
}

[ApiController]
[Route("api/[controller]")]
[ServiceFilter(typeof(ApiAuthorizationFilter))]
[RequiresPermission("self-service-apps")]
public class SoftwareTemplatesController : ControllerBase
{
    private readonly ISoftwareTemplateCatalogService _catalogService;
    private readonly IAppDbFactory _appDbFactory;
    private readonly IAuthService _authService;
    private readonly ILogger<SoftwareTemplatesController> _logger;

    public SoftwareTemplatesController(
        ISoftwareTemplateCatalogService catalogService,
        IAppDbFactory appDbFactory,
        IAuthService authService,
        ILogger<SoftwareTemplatesController> logger)
    {
        _catalogService = catalogService;
        _appDbFactory = appDbFactory;
        _authService = authService;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Search(
        [FromQuery] string? q = null,
        [FromQuery] string? platform = "All",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24)
    {
        return Ok(_catalogService.Search(q, platform, page, pageSize));
    }

    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        return Ok(_catalogService.GetStatus());
    }

    [HttpPost("sync")]
    public async Task<IActionResult> SyncNow(CancellationToken cancellationToken)
    {
        var status = await _catalogService.SyncNowAsync(cancellationToken);
        return Ok(status);
    }

    [HttpPost("publish")]
    public async Task<IActionResult> PublishToOrg([FromBody] PublishSoftwareTemplateRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.TemplateId))
        {
            return BadRequest("TemplateId is required.");
        }

        var template = _catalogService.GetById(request.TemplateId);
        if (template == null)
        {
            return NotFound("Software template not found.");
        }

        var userRes = await _authService.GetUser();
        if (!userRes.IsSuccess || userRes.Value == null)
        {
            return Unauthorized();
        }

        var orgId = userRes.Value.OrganizationID;
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return BadRequest("Caller does not belong to an organization.");
        }

        var appName = string.IsNullOrWhiteSpace(request.CustomName) ? template.Name : request.CustomName.Trim();
        var category = string.IsNullOrWhiteSpace(request.CustomCategory) ? template.Category : request.CustomCategory.Trim();

        using var dbContext = _appDbFactory.GetContext();
        var existing = await dbContext.SelfServiceApps
            .FirstOrDefaultAsync(a =>
                a.OrganizationID == orgId &&
                a.Name == appName &&
                a.TargetOS == template.Platform);

        if (existing != null)
        {
            return Conflict(new { message = $"{appName} ({template.Platform}) is already published in your organization." });
        }

        var newApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = appName,
            Description = template.Description,
            DownloadUrl = template.DownloadUrl,
            SHA256Hash = template.Sha256Hash,
            UninstallPath = template.UninstallPath,
            Category = category,
            TargetOS = template.Platform,
            TargetArchitecture = template.Architecture,
            TargetGroupId = string.IsNullOrWhiteSpace(request.TargetGroupId) ? null : request.TargetGroupId.Trim(),
            OrganizationID = orgId
        };

        dbContext.SelfServiceApps.Add(newApp);
        await dbContext.SaveChangesAsync();

        var safeTemplateId = (template.Id ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
        var safeAppName = (newApp.Name ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
        var safeOrgId = (orgId ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
        _logger.LogInformation("Published template {TemplateId} as SelfServiceApp {AppName} ({AppId}) for org {OrgId}.",
            safeTemplateId, safeAppName, newApp.ID, safeOrgId);

        return Ok(newApp);
    }
}
