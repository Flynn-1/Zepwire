using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Helpers;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class ApiKeysController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly ILogger<ApiKeysController> _logger;

    public ApiKeysController(IDataService dataService, ILogger<ApiKeysController> logger)
    {
        _dataService = dataService;
        _logger = logger;
    }

    [HttpGet]
    [RequiresPermission("api-keys:view")]
    public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var apiTokens = _dataService.GetAllApiTokens(user.Id, targetOrgId);
        return Ok(apiTokens);
    }

    [HttpPost]
    [RequiresPermission("api-keys:create")]
    public async Task<IActionResult> Create([FromBody] CreateKeyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.Name))
        {
            return BadRequest("Key name is required.");
        }

        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var secret = RandomGenerator.GenerateString(48);
        var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, secret);
        var requestedScope = request.Scope ?? ApiTokenScope.DevicesRead;
        if (requestedScope == ApiTokenScope.None)
        {
            return BadRequest("API token scope cannot be None.");
        }

        var result = await _dataService.CreateApiToken(user.UserName ?? "", request.Name, secretHash, targetOrgId, requestedScope, request.ExpiresAt);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        return Ok(new
        {
            Token = result.Value,
            Secret = secret,
            Message = "Key created successfully."
        });
    }

    [HttpPut("{keyId}/rename")]
    [RequiresPermission("api-keys:create")]
    public async Task<IActionResult> Rename(string keyId, [FromBody] RenameKeyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.NewName))
        {
            return BadRequest("New name is required.");
        }

        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var renameResult = await _dataService.RenameApiToken(user.UserName ?? "", keyId, request.NewName, targetOrgId);
        if (!renameResult.IsSuccess)
        {
            return BadRequest(renameResult.Reason);
        }

        return Ok(new { Message = "Key renamed successfully." });
    }

    [HttpDelete("{keyId}")]
    [RequiresPermission("api-keys:delete")]
    public async Task<IActionResult> Delete(string keyId)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var deleteResult = await _dataService.DeleteApiToken(user.UserName ?? "", keyId, targetOrgId);
        if (!deleteResult.IsSuccess)
        {
            return BadRequest(deleteResult.Reason);
        }

        return Ok(new { Message = "Key deleted successfully." });
    }

    private async Task<string> ResolveTargetOrganizationIdAsync(ZepwireUser user)
    {
        if (Request?.Headers != null &&
            Request.Headers.TryGetOrganizationId(out var requestedOrgId) &&
            !string.IsNullOrWhiteSpace(requestedOrgId) &&
            !string.Equals(requestedOrgId, user.OrganizationID, StringComparison.Ordinal))
        {
            if (user.IsServerAdmin || user.IsRootServerAdmin)
            {
                return requestedOrgId;
            }

            var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
            var isChild = targetOrgResult.IsSuccess &&
                          targetOrgResult.Value is not null &&
                          !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) &&
                          string.Equals(targetOrgResult.Value.ParentOrganizationId, user.OrganizationID, StringComparison.Ordinal);
            if (isChild)
            {
                return requestedOrgId;
            }
        }

        return user.OrganizationID;
    }

    public class CreateKeyRequest
    {
        public string Name { get; set; } = string.Empty;
        public ApiTokenScope? Scope { get; set; }
        public DateTimeOffset? ExpiresAt { get; set; }
    }

    public class RenameKeyRequest
    {
        public string NewName { get; set; } = string.Empty;
    }
}
