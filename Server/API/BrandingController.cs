using Zepwire.Shared.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Zepwire.Server.Auth;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class BrandingController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly ILogger<BrandingController> _logger;
    private readonly IHubContext<AgentHub, IAgentHubClient>? _agentHubContext;
    private readonly IAgentHubSessionCache? _sessionCache;

    public BrandingController(
        IDataService dataService,
        ILogger<BrandingController> logger,
        IHubContext<AgentHub, IAgentHubClient>? agentHubContext = null,
        IAgentHubSessionCache? sessionCache = null)
    {
        _dataService = dataService;
        _logger = logger;
        _agentHubContext = agentHubContext;
        _sessionCache = sessionCache;
    }


    [HttpGet("{organizationId}")]
    public async Task<ActionResult<BrandingInfo>> Get(string organizationId)
    {
        var result = await _dataService.GetBrandingInfo(organizationId);
        _logger.LogResult(result);
        if (!result.IsSuccess)
        {
            return NotFound();
        }
        return result.Value;
    }

    [HttpGet]
    public async Task<BrandingInfo> GetDefault()
    {
        var orgResult = await _dataService.GetDefaultOrganization();
        if (!orgResult.IsSuccess)
        {
            return new();
        }

        var brandingResult = await _dataService.GetBrandingInfo(orgResult.Value.ID);
        if (!brandingResult.IsSuccess || brandingResult.Value is null)
        {
            return new();
        }

        return brandingResult.Value;
    }

    [HttpPost("{organizationId}")]
    [ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]
    [RequiresPermission("branding")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Post(
        string organizationId,
        [FromForm] string? productName,
        [FromForm] IFormFile? icon,
        [FromForm] string? primaryColor = null,
        [FromForm] string? secondaryColor = null)
    {
        var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
        if (string.IsNullOrWhiteSpace(safeOrgId))
        {
            return BadRequest("Invalid organization identifier.");
        }

        var authFailure = await AuthorizeOrganizationBrandingAdminAsync(safeOrgId);
        if (authFailure is not null)
        {
            return authFailure;
        }

        byte[] iconBytes = Array.Empty<byte>();
        if (icon is not null)
        {
            if (icon.Length > 5 * 1024 * 1024)
            {
                return BadRequest("File size must be under 5 MB.");
            }

            var ext = Path.GetExtension(icon.FileName).ToLowerInvariant();
            var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };
            if (!allowedImageExts.Contains(ext))
            {
                return BadRequest("Only PNG, JPEG, ICO, GIF, or WEBP images are allowed (SVG is not supported for security reasons).");
            }

            using (var checkStream = icon.OpenReadStream())
            {
                if (!FileUploadSecurity.ValidateImageSignature(checkStream, ext))
                {
                    return BadRequest("Uploaded file content does not match the image signature.");
                }
            }

            using var stream = new MemoryStream();
            await icon.CopyToAsync(stream);
            iconBytes = stream.ToArray();
        }

        await _dataService.UpdateBrandingInfo(safeOrgId, productName, iconBytes, primaryColor, secondaryColor);
        await NotifyOrgAgentsBrandingUpdatedAsync(safeOrgId);
        return Ok();
    }

    [HttpDelete("{organizationId}")]
    [ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]
    [RequiresPermission("branding")]
    public async Task<IActionResult> Delete(string organizationId)
    {
        var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
        if (string.IsNullOrWhiteSpace(safeOrgId))
        {
            return BadRequest("Invalid organization identifier.");
        }

        var authFailure = await AuthorizeOrganizationBrandingAdminAsync(safeOrgId);
        if (authFailure is not null)
        {
            return authFailure;
        }

        await _dataService.ResetBranding(safeOrgId);
        await NotifyOrgAgentsBrandingUpdatedAsync(safeOrgId);
        return Ok();
    }

    private async Task NotifyOrgAgentsBrandingUpdatedAsync(string orgId)
    {
        try
        {
            if (_sessionCache == null || _agentHubContext == null)
            {
                return;
            }
            var onlineDevices = _sessionCache.GetAllDevices()
                .Where(d => string.Equals(d.OrganizationID, orgId, StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var dev in onlineDevices)
            {
                if (_sessionCache.TryGetConnectionId(dev.ID, out var connId) && !string.IsNullOrWhiteSpace(connId))
                {
                    await _agentHubContext.Clients.Client(connId).BrandingUpdated();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to broadcast BrandingUpdated to agents for org {OrgId}", orgId);
        }
    }

    private async Task<IActionResult?> AuthorizeOrganizationBrandingAdminAsync(string targetOrgId)
    {
        if (User?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return Forbid();
        }

        var userResult = await _dataService.GetUserByName(User.Identity.Name);
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Forbid();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        if (user.IsServerAdmin || user.IsRootServerAdmin || string.Equals(user.OrganizationID, targetOrgId, StringComparison.Ordinal))
        {
            return null;
        }

        var targetOrgResult = await _dataService.GetOrganizationById(targetOrgId);
        var isChild = targetOrgResult.IsSuccess &&
                      targetOrgResult.Value is not null &&
                      !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) &&
                      string.Equals(targetOrgResult.Value.ParentOrganizationId, user.OrganizationID, StringComparison.Ordinal);
        if (!isChild)
        {
            return Forbid();
        }

        return null;
    }
}
