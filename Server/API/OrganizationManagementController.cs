using Zepwire.Shared.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.WebUtilities;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.ViewModels;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class OrganizationManagementController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly IEmailSenderEx _emailSender;
    private readonly ILogger<OrganizationManagementController> _logger;
    private readonly UserManager<ZepwireUser> _userManager;
    private readonly SignInManager<ZepwireUser> _signInManager;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IUpgradeService _upgradeService;
    private readonly ISessionRevocationService? _sessionRevocation;

    public OrganizationManagementController(
        UserManager<ZepwireUser> userManager,
        SignInManager<ZepwireUser> signInManager,
        IDataService dataService,
        IEmailSenderEx emailSender,
        IAgentHubSessionCache sessionCache,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IUpgradeService upgradeService,
        ILogger<OrganizationManagementController> logger,
        ISessionRevocationService? sessionRevocation = null)
    {
        _dataService = dataService;
        _signInManager = signInManager;
        _userManager = userManager;
        _emailSender = emailSender;
        _sessionCache = sessionCache;
        _agentHubContext = agentHubContext;
        _upgradeService = upgradeService;
        _logger = logger;
        _sessionRevocation = sessionRevocation;
    }

    private static int GetRoleRank(string? role) => (role ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "root server administrator" => 120,
        "server administrator" => 120,
        "system administrator" => 100,
        "msp administrator" => 100,
        "tenant administrator" => 100,
        "it administrator" => 80,
        "it security specialist" => 60,
        "network engineer" => 40,
        "support technician" => 20,
        _ => 30
    };

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> GetOrganization()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var orgResult = await _dataService.GetOrganizationById(orgId);
        if (!orgResult.IsSuccess)
        {
            return NotFound();
        }

        var name = string.IsNullOrWhiteSpace(orgResult.Value.OrganizationName)
            ? "My Organization"
            : orgResult.Value.OrganizationName;

        return Ok(new
        {
            id = orgResult.Value.ID,
            name = name,
            isDefault = orgResult.Value.IsDefaultOrganization
        });
    }

    [HttpGet("GetOrganizationUsers")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:view")]
    public async Task<ActionResult<IEnumerable<ZepwireUser>>> GetOrganizationUsers()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var users = await _dataService.GetAllUsersInOrganization(orgId);
        return Ok(users);
    }

    public class RegisterUserRequest
    {
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }

    [HttpPost("RegisterUser")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:invite")]
    public async Task<IActionResult> RegisterUser([FromBody] RegisterUserRequest request)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest("Email and Password are required.");
        }

        if (string.Equals(request.Role, "Server Administrator", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.Role, "Root Server Administrator", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("Server Administrator accounts cannot be created here. Server Administrators can only be created by receiving an invitation from the root server admin.");
        }

        var targetRole = string.IsNullOrWhiteSpace(request.Role) ? "Support Technician" : request.Role.Trim();
        var targetRank = GetRoleRank(targetRole);
        ZepwireUser? caller = null;
        if (User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            var callerResult = await _dataService.GetUserByName(User.Identity.Name);
            if (callerResult.IsSuccess)
            {
                caller = callerResult.Value;
            }
        }

        var isCallerServerAdmin = caller?.IsServerAdmin == true || caller?.IsRootServerAdmin == true;
        if (!isCallerServerAdmin && targetRank >= 100)
        {
            return StatusCode(403, "Only Server Administrators can assign System, MSP, or Tenant Administrator roles.");
        }

        if (caller is null)
        {
            if (targetRank >= 80)
            {
                return StatusCode(403, "API keys cannot create administrator accounts.");
            }
        }
        else if (!isCallerServerAdmin)
        {
            var callerRole = PermissionResolver.ResolveEffectiveRole(caller);
            if (targetRank >= GetRoleRank(callerRole))
            {
                return StatusCode(403, "Hierarchy Restriction: You cannot create a user with a role rank equal to or higher than your own.");
            }
        }

        var existingUser = await _userManager.FindByEmailAsync(request.Email);
        if (existingUser != null)
        {
            return BadRequest("User already exists.");
        }

        var newUser = new ZepwireUser
        {
            UserName = request.Email,
            Email = request.Email,
            OrganizationID = orgId,
            IsAdministrator = string.Equals(targetRole, "IT Administrator", StringComparison.OrdinalIgnoreCase) || targetRank >= 100,
            IsL1Technician = string.Equals(targetRole, "Support Technician", StringComparison.OrdinalIgnoreCase),
            UserOptions = new Zepwire.Shared.Models.ZepwireUserOptions { Role = targetRole }
        };

        var result = await _userManager.CreateAsync(newUser, request.Password);
        if (!result.Succeeded)
        {
            return BadRequest(string.Join(", ", result.Errors.Select(e => e.Description)));
        }

        await _userManager.ConfirmEmailAsync(newUser, await _userManager.GenerateEmailConfirmationTokenAsync(newUser));

        return Ok(new { Message = "User registered successfully." });
    }

    public class UpdateUserRoleRequest
    {
        public string UserId { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }

    [HttpPut("UpdateUserRole")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> UpdateUserRole([FromBody] UpdateUserRoleRequest request)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (string.Equals(request.Role, "Server Administrator", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.Role, "Root Server Administrator", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("The Server Administrator role cannot be assigned. Server Administrators can only be created by receiving an invitation from the root server admin.");
        }

        var user = await _userManager.FindByIdAsync(request.UserId);
        if (user == null || user.OrganizationID != orgId)
        {
            return NotFound();
        }

        if (user.IsServerAdmin || user.IsRootServerAdmin)
        {
            return BadRequest("Server Administrator accounts cannot have their role changed through organization role assignment.");
        }

        var requestedRole = string.IsNullOrWhiteSpace(request.Role) ? "Support Technician" : request.Role.Trim();
        var requestedRank = GetRoleRank(requestedRole);
        var previousRank = GetRoleRank(PermissionResolver.ResolveEffectiveRole(user));

        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return StatusCode(403, "Interactive authentication is required to modify user roles.");
        }

        var callerResult = await _dataService.GetUserByName($"{User.Identity.Name}");
        if (!callerResult.IsSuccess || callerResult.Value == null)
        {
            return StatusCode(403, "Unable to resolve caller identity.");
        }

        var caller = callerResult.Value;
        if (caller.Id == user.Id)
        {
            return BadRequest("Self-Elevation Restriction: You cannot change your own role or elevate your permissions.");
        }

        var isCallerServerAdmin = caller.IsServerAdmin || caller.IsRootServerAdmin;
        if (!isCallerServerAdmin)
        {
            if (requestedRank >= 100)
            {
                return StatusCode(403, "Hierarchy Restriction: Only Server Administrators can grant System, MSP, or Tenant Administrator roles.");
            }

            var callerRole = PermissionResolver.ResolveEffectiveRole(caller);
            var targetRole = PermissionResolver.ResolveEffectiveRole(user);

            if (GetRoleRank(targetRole) >= GetRoleRank(callerRole))
            {
                return BadRequest("Hierarchy Restriction: You cannot change the role of a user with an equal or higher role rank.");
            }
            if (requestedRank >= GetRoleRank(callerRole))
            {
                return BadRequest("Hierarchy Restriction: You cannot grant a role rank equal to or higher than your own.");
            }
        }

        user.IsAdministrator = string.Equals(requestedRole, "IT Administrator", StringComparison.OrdinalIgnoreCase) || requestedRank >= 100;
        user.IsL1Technician = string.Equals(requestedRole, "Support Technician", StringComparison.OrdinalIgnoreCase);
        user.UserOptions ??= new Zepwire.Shared.Models.ZepwireUserOptions();
        user.UserOptions.Role = requestedRole;

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            return BadRequest(string.Join(", ", result.Errors.Select(e => e.Description)));
        }

        if (_sessionRevocation != null && requestedRank < previousRank)
        {
            await _sessionRevocation.RevokeUserSessionsAsync(user.Id);
        }

        return NoContent();
    }

    public class UpdateUserProfileRequest
    {
        public string UserId { get; set; } = string.Empty;
        public string CurrentEmail { get; set; } = string.Empty;
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string? Email { get; set; }
    }

    [HttpPut("UpdateUserProfile")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:view")]
    public async Task<IActionResult> UpdateUserProfile([FromBody] UpdateUserProfileRequest request)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        ZepwireUser? user = null;
        if (!string.IsNullOrWhiteSpace(request.UserId))
        {
            user = await _userManager.FindByIdAsync(request.UserId.Trim());
        }
        if (user == null && !string.IsNullOrWhiteSpace(request.CurrentEmail))
        {
            user = await _userManager.FindByEmailAsync(request.CurrentEmail.Trim());
        }
        if (user == null || user.OrganizationID != orgId)
        {
            return NotFound("User not found in this organization.");
        }

        if (User.Identity?.IsAuthenticated == true)
        {
            var callerResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            if (callerResult.IsSuccess)
            {
                var caller = callerResult.Value;
                var callerRole = caller.UserOptions?.Role ?? string.Empty;
                var isCallerAdmin = caller.IsAdministrator ||
                                    caller.IsServerAdmin ||
                                    caller.IsRootServerAdmin ||
                                    string.Equals(callerRole, "System Administrator", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(callerRole, "IT Administrator", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(callerRole, "MSP Administrator", StringComparison.OrdinalIgnoreCase);
                if (caller.Id != user.Id && !isCallerAdmin)
                {
                    return Forbid();
                }
            }
        }

        var trimmedEmail = request.Email?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmedEmail))
        {
            if (!string.Equals(user.Email, trimmedEmail, StringComparison.OrdinalIgnoreCase))
            {
                var existingByEmail = await _userManager.FindByEmailAsync(trimmedEmail);
                if (existingByEmail != null && existingByEmail.Id != user.Id)
                {
                    return BadRequest("That email address is already in use by another user.");
                }
                var emailResult = await _userManager.SetEmailAsync(user, trimmedEmail);
                if (!emailResult.Succeeded)
                {
                    return BadRequest(string.Join(", ", emailResult.Errors.Select(e => e.Description)));
                }
            }

            // Keep Identity UserName aligned with Email for email-only login
            if (!string.Equals(user.UserName, trimmedEmail, StringComparison.OrdinalIgnoreCase))
            {
                var userNameResult = await _userManager.SetUserNameAsync(user, trimmedEmail);
                if (!userNameResult.Succeeded)
                {
                    return BadRequest(string.Join(", ", userNameResult.Errors.Select(e => e.Description)));
                }
            }
        }

        user.UserOptions ??= new Zepwire.Shared.Models.ZepwireUserOptions();
        user.UserOptions.FirstName = request.FirstName?.Trim() ?? string.Empty;
        user.UserOptions.LastName = request.LastName?.Trim() ?? string.Empty;
        var combinedName = string.Join(" ", new[] { user.UserOptions.FirstName, user.UserOptions.LastName }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (!string.IsNullOrWhiteSpace(combinedName))
        {
            user.UserOptions.DisplayName = combinedName;
        }

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return BadRequest(string.Join(", ", updateResult.Errors.Select(e => e.Description)));
        }

        return Ok(new
        {
            user.Id,
            FirstName = user.UserOptions.FirstName,
            LastName = user.UserOptions.LastName,
            DisplayName = user.UserOptions.DisplayName,
            Email = user.Email,
            UserName = user.UserName
        });
    }

    [HttpGet("GetRolePermissions")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<ActionResult<Zepwire.Server.Models.RolePermissionConfig>> GetRolePermissions()
    {
        var config = await _dataService.GetRolePermissions();
        return Ok(config);
    }

    [HttpPost("SaveRolePermissions")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:manage-permissions")]
    public async Task<IActionResult> SaveRolePermissions([FromBody] Zepwire.Server.Models.RolePermissionConfig config)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return StatusCode(403, "API keys are not permitted to modify the global RBAC permission matrix.");
        }

        var callerResult = await _dataService.GetUserByName($"{User.Identity.Name}");
        if (!callerResult.IsSuccess || callerResult.Value == null)
        {
            return StatusCode(403, "Unable to resolve caller identity for permission check.");
        }

        var caller = callerResult.Value;
        if (!caller.IsServerAdmin && !caller.IsRootServerAdmin)
        {
            return StatusCode(403, "Hierarchy Restriction: Only Server Administrators can modify the global RBAC permission matrix.");
        }

        await _dataService.SaveRolePermissions(config);
        return NoContent();
    }

    [HttpGet("GetAllUsers")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:view")]
    public ActionResult<IEnumerable<ZepwireUser>> GetAllUsers()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var userResult = _dataService.GetUserByName($"{User.Identity.Name}").Result;
            if (!userResult.IsSuccess || !userResult.Value.IsServerAdmin)
            {
                return Unauthorized();
            }
        }
        else
        {
            return Unauthorized();
        }

        return Ok(_dataService.GetAllUsersForServer());
    }

    [HttpPost("ChangeIsAdmin/{userID}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:manage-permissions")]
    public async Task<IActionResult> ChangeIsAdmin(string userId, [FromBody] bool isAdmin)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return Unauthorized();
        }

        var callerResult = await _dataService.GetUserByName($"{User.Identity.Name}");
        if (!callerResult.IsSuccess || callerResult.Value == null)
        {
            return Unauthorized();
        }

        if (callerResult.Value.Id == userId)
        {
            return BadRequest("You can't remove administrator rights from yourself.");
        }

        await _dataService.ChangeUserIsAdmin(orgId, userId, isAdmin, callerResult.Value.Id);
        return NoContent();
    }

    [HttpDelete("DeleteInvite/{inviteID}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:invite")]
    public async Task<IActionResult> DeleteInvite(string inviteID)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var result = await _dataService.DeleteInvite(orgId, inviteID);
        _logger.LogResult(result);

        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        return NoContent();
    }

    [HttpGet("GetPendingInvitations")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:view")]
    public IActionResult GetPendingInvitations()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        return Ok(_dataService.GetAllInviteLinks(orgId));
    }


    [HttpDelete("DeleteUser/{userID}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:delete")]
    public async Task<IActionResult> DeleteUser(string userId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var targetUser = await _userManager.FindByIdAsync(userId);
        if (targetUser == null || targetUser.OrganizationID != orgId)
        {
            return NotFound("User not found in organization.");
        }

        if (targetUser.IsServerAdmin || targetUser.IsRootServerAdmin)
        {
            return StatusCode(403, "Server Administrator accounts must be removed from Server Configuration.");
        }

        if (User.Identity?.IsAuthenticated == true)
        {
            var caller = await _userManager.FindByNameAsync(User.Identity.Name ?? string.Empty);
            if (caller != null && caller.Id == userId)
            {
                return BadRequest("Security Guard: You cannot delete your own active session from the user management directory. Please use the Account Settings page.");
            }
        }

        var result = await _dataService.DeleteUser(orgId, userId);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        if (_sessionRevocation != null)
        {
            await _sessionRevocation.RevokeUserSessionsAsync(targetUser.Id);
        }

        return NoContent();
    }

    [HttpDelete("DeleteSelfAccount")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<IActionResult> DeleteSelfAccount()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (User.Identity?.IsAuthenticated == true)
        {
            var caller = await _userManager.FindByNameAsync(User.Identity.Name ?? string.Empty);
            if (caller != null && caller.OrganizationID == orgId)
            {
                if (caller.IsRootServerAdmin)
                {
                    return BadRequest("The primary Root Server Administrator account cannot be self-deleted.");
                }

                var deleteResult = await _userManager.DeleteAsync(caller);
                if (!deleteResult.Succeeded)
                {
                    return BadRequest(string.Join(", ", deleteResult.Errors.Select(e => e.Description)));
                }

                if (_sessionRevocation != null)
                {
                    await _sessionRevocation.RevokeUserSessionsAsync(caller.Id);
                }

                await _signInManager.SignOutAsync();
                return Ok(new { message = "Account successfully deleted." });
            }
        }

        return Unauthorized();
    }

    [HttpGet("DeviceGroup")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("groups:view")]
    public IActionResult DeviceGroup()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        return Ok(_dataService.GetDeviceGroupsForOrganization(orgId));
    }

    [HttpDelete("DeviceGroup")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("groups:delete")]
    public async Task<IActionResult> DeviceGroup([FromBody] string deviceGroupId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var result = await _dataService.DeleteDeviceGroup(orgId, deviceGroupId.Trim());
        _logger.LogResult(result);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }
        return NoContent();
    }

    public class DeviceGroupRequest
    {
        public string Name { get; set; } = "";
    }

    [HttpPost("DeviceGroup")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("groups:create")]
    public async Task<IActionResult> DeviceGroup([FromBody] DeviceGroupRequest request)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest("Name is required.");
        }

        var deviceGroup = new Zepwire.Shared.Entities.DeviceGroup
        {
            ID = Guid.NewGuid().ToString(),
            OrganizationID = orgId,
            Name = request.Name
        };

        var result = await _dataService.AddDeviceGroup(orgId, deviceGroup);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }
        return Ok(new { id = result.Value.ID });
    }

    [HttpDelete("DeviceGroup/{groupID}/Users/")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("groups:remove-device")]
    public async Task<IActionResult> DeviceGroupRemoveUser([FromBody] string userID, string groupID)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (!ModelState.IsValid)
        {
            return BadRequest();
        }

        if (!await _dataService.RemoveUserFromDeviceGroup(orgId, groupID, userID))
        {
            return BadRequest("Failed to remove user from group.");
        }
        return Ok();
    }

    [HttpPost("DeviceGroup/{groupID}/Users/")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("groups:assign")]
    public IActionResult DeviceGroupAddUser([FromBody] string userID, string groupID)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (!ModelState.IsValid)
        {
            return BadRequest();
        }

        var result = _dataService.AddUserToDeviceGroup(orgId, groupID, userID, out var resultMessage);
        if (!result)
        {
            return BadRequest(resultMessage);
        }

        return Ok(resultMessage);
    }

    [HttpGet("UserDeviceGroups/{userID}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("groups:view")]
    public async Task<IActionResult> UserDeviceGroups(string userID)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var isCallerServerAdmin = false;
        if (User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            var caller = await _userManager.FindByNameAsync(User.Identity.Name);
            isCallerServerAdmin = caller?.IsServerAdmin == true || caller?.IsRootServerAdmin == true;
        }

        var user = await _userManager.FindByIdAsync(userID);
        if (user == null || user.UserName == null || (!isCallerServerAdmin && user.OrganizationID != orgId))
            return NotFound("User not found.");

        var groups = _dataService.GetDeviceGroups(user.UserName);
        return Ok(groups.Select(g => g.ID).ToList());
    }



    private async Task<(ZepwireUser? User, ZepwireUser? Caller, IActionResult? ErrorResult)> ResolveUserForTwoFactorResetAsync(string userId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return (null, null, Unauthorized());
        }

        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return (null, null, Unauthorized());
        }

        var caller = await _userManager.FindByNameAsync(User.Identity.Name);
        if (caller == null)
        {
            return (null, null, Unauthorized());
        }

        var isCallerServerAdmin = caller.IsServerAdmin || caller.IsRootServerAdmin;

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null || (!isCallerServerAdmin && user.OrganizationID != orgId))
        {
            user = await _userManager.FindByEmailAsync(userId);
            if (user == null || (!isCallerServerAdmin && user.OrganizationID != orgId))
            {
                return (null, caller, NotFound("User not found in organization."));
            }
        }

        if ((user.IsServerAdmin || user.IsRootServerAdmin) && !caller.IsRootServerAdmin)
        {
            return (null, caller, StatusCode(403, "Only the Root Server Administrator can reset 2FA for Server Administrators."));
        }

        return (user, caller, null);
    }

    private async Task<IActionResult> FinalizeTwoFactorResetAsync(
        ZepwireUser user,
        ZepwireUser caller,
        UserAuthPreferences userPrefs,
        string resetLabel,
        bool revokeSessions)
    {
        var hasTotpKey = !string.IsNullOrEmpty(await _userManager.GetAuthenticatorKeyAsync(user));
        var hasAnyRemaining = hasTotpKey || userPrefs.EmailTwoFactorEnabled || userPrefs.Passkeys.Count > 0;
        await _userManager.SetTwoFactorEnabledAsync(user, hasAnyRemaining);

        if (!hasAnyRemaining)
        {
            // Clear recovery codes when no 2FA methods remain so old codes cannot be reused after reset.
            await _userManager.RemoveAuthenticationTokenAsync(user, "[AspNetUserStore]", "RecoveryCodes");
        }

        var isSelfReset = string.Equals(caller.Id, user.Id, StringComparison.Ordinal);
        var sessionsRevoked = false;
        if (revokeSessions && !isSelfReset && _sessionRevocation != null)
        {
            await _sessionRevocation.RevokeUserSessionsAsync(user.Id);
            sessionsRevoked = true;
        }

        var settings = await _dataService.GetSettings();
        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(user.OrganizationID ?? string.Empty, user.Id);
        var requiresReenrollment = !hasAnyRemaining && (settings.Require2FA || effectivePolicy.Require2FA);

        _logger.LogInformation(
            "{ResetLabel} reset for user {Email} by admin {Admin} (sessionsRevoked={SessionsRevoked}, isSelfReset={IsSelfReset}, hasAnyRemaining={HasAnyRemaining}).",
            resetLabel, user.Email, User.Identity?.Name, sessionsRevoked, isSelfReset, hasAnyRemaining);

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            try
            {
                var sessionNote = sessionsRevoked
                    ? " and revoked your active sessions"
                    : string.Empty;
                var reenrollNote = requiresReenrollment
                    ? "<p>Two-factor authentication is required by policy. Please enroll a new verification method before your next sign-in.</p>"
                    : string.Empty;
                var html = $@"
                    <p>Hello,</p>
                    <p><strong>Security Notice:</strong> An administrator ({System.Net.WebUtility.HtmlEncode(User.Identity?.Name ?? "Admin")}) reset your {System.Net.WebUtility.HtmlEncode(resetLabel)}{sessionNote}.</p>
                    {reenrollNote}
                    <p><strong>Time:</strong> {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss 'UTC'}</p>";
                await _emailSender.SendEmailAsync(
                    user.Email,
                    $"Zepwire Security Alert: {resetLabel} Reset",
                    html,
                    user.OrganizationID);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Non-fatal failure sending 2FA reset alert email to {Email}.", user.Email);
            }
        }

        var message = sessionsRevoked
            ? $"{resetLabel} reset and active sessions revoked for {user.Email}."
            : isSelfReset && requiresReenrollment
                ? $"{resetLabel} reset. Your current session remains active — please re-enroll a 2FA method in Settings before signing out."
                : $"{resetLabel} reset for {user.Email}. Active sessions were kept alive.";

        return Ok(new
        {
            Success = true,
            sessionsRevoked,
            hasAnyRemaining,
            requiresReenrollment,
            isSelfReset,
            Message = message
        });
    }

    [HttpPost("ResetUserTwoFactor/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> ResetUserTwoFactor(string userId, [FromQuery] bool? revokeSessions = null)
    {
        var (user, caller, error) = await ResolveUserForTwoFactorResetAsync(userId);
        if (error != null || user == null || caller == null) return error!;

        var userPrefs = await _dataService.GetUserAuthPreferences(user.Id);
        await _userManager.RemoveAuthenticationTokenAsync(user, "[AspNetUserStore]", "AuthenticatorKey");
        await _userManager.RemoveAuthenticationTokenAsync(user, "[AspNetUserStore]", "RecoveryCodes");
        userPrefs.EmailTwoFactorEnabled = false;
        userPrefs.Passkeys.Clear();
        await _dataService.SaveUserAuthPreferences(user.Id, userPrefs);

        var isSelfReset = string.Equals(caller.Id, user.Id, StringComparison.Ordinal);
        var effectiveRevoke = !isSelfReset && (revokeSessions ?? true);
        return await FinalizeTwoFactorResetAsync(user, caller, userPrefs, "All Two-Factor Authentication methods", effectiveRevoke);
    }

    [HttpPost("ResetUserTwoFactorTotp/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> ResetUserTwoFactorTotp(string userId, [FromQuery] bool revokeSessions = false)
    {
        var (user, caller, error) = await ResolveUserForTwoFactorResetAsync(userId);
        if (error != null || user == null || caller == null) return error!;

        var userPrefs = await _dataService.GetUserAuthPreferences(user.Id);
        await _userManager.RemoveAuthenticationTokenAsync(user, "[AspNetUserStore]", "AuthenticatorKey");

        return await FinalizeTwoFactorResetAsync(user, caller, userPrefs, "Authenticator App (TOTP)", revokeSessions);
    }

    [HttpPost("ResetUserTwoFactorEmail/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> ResetUserTwoFactorEmail(string userId, [FromQuery] bool revokeSessions = false)
    {
        var (user, caller, error) = await ResolveUserForTwoFactorResetAsync(userId);
        if (error != null || user == null || caller == null) return error!;

        var userPrefs = await _dataService.GetUserAuthPreferences(user.Id);
        userPrefs.EmailTwoFactorEnabled = false;
        await _dataService.SaveUserAuthPreferences(user.Id, userPrefs);

        return await FinalizeTwoFactorResetAsync(user, caller, userPrefs, "Email 2FA (OTP)", revokeSessions);
    }

    [HttpPost("ResetUserTwoFactorPasskeys/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> ResetUserTwoFactorPasskeys(string userId, [FromQuery] string? credentialId = null, [FromQuery] bool revokeSessions = false)
    {
        var (user, caller, error) = await ResolveUserForTwoFactorResetAsync(userId);
        if (error != null || user == null || caller == null) return error!;

        var userPrefs = await _dataService.GetUserAuthPreferences(user.Id);
        string resetLabel;
        if (!string.IsNullOrWhiteSpace(credentialId))
        {
            userPrefs.Passkeys.RemoveAll(p => p.CredentialId == credentialId);
            resetLabel = "Passkey";
        }
        else
        {
            userPrefs.Passkeys.Clear();
            resetLabel = "All FIDO2 / WebAuthn Passkeys";
        }
        await _dataService.SaveUserAuthPreferences(user.Id, userPrefs);

        return await FinalizeTwoFactorResetAsync(user, caller, userPrefs, resetLabel, revokeSessions);
    }

    [HttpPost("RevokeUserSessions/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> RevokeUserSessions(string userId)
    {
        var (user, caller, error) = await ResolveUserForTwoFactorResetAsync(userId);
        if (error != null || user == null || caller == null) return error!;

        if (string.Equals(caller.Id, user.Id, StringComparison.Ordinal))
        {
            return BadRequest("Use Sign Out to end your own active session.");
        }

        if (_sessionRevocation != null)
        {
            await _sessionRevocation.RevokeUserSessionsAsync(user.Id);
        }

        _logger.LogInformation("Active sessions revoked for user {Email} by admin {Admin}.", user.Email, User.Identity?.Name);
        return Ok(new { Success = true, Message = $"Active sessions revoked for {user.Email}." });
    }

    public class AssignUserAuthPolicyDto
    {
        public string? AuthPolicyId { get; set; }
    }

    [HttpGet("AuthPolicies")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<IActionResult> GetAuthPolicies()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }
        var policies = await _dataService.GetOrgAuthPolicies(orgId);
        return Ok(policies);
    }

    [HttpPost("AuthPolicies")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> SaveAuthPolicy([FromBody] AuthenticationPolicy dto)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }
        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            return BadRequest("Policy name is required.");
        }
        if (!dto.AllowAuthenticatorApp && !dto.AllowEmailOtp && !dto.AllowPasskey)
        {
            return BadRequest("At least one 2FA method (Authenticator App, Email 2FA, or Passkey) must be allowed.");
        }

        var policies = await _dataService.GetOrgAuthPolicies(orgId);
        var id = string.IsNullOrWhiteSpace(dto.Id) ? Guid.NewGuid().ToString() : dto.Id.Trim();
        var existingIdx = policies.FindIndex(p => p.Id == id);

        var updated = new AuthenticationPolicy
        {
            Id = id,
            OrganizationID = orgId,
            Name = dto.Name.Trim(),
            Description = (dto.Description ?? string.Empty).Trim(),
            IsDefault = dto.IsDefault || policies.Count == 0,
            Require2FA = dto.Require2FA,
            AllowAuthenticatorApp = dto.AllowAuthenticatorApp,
            AllowEmailOtp = dto.AllowEmailOtp,
            AllowPasskey = dto.AllowPasskey,
            AllowSelfService2FAReset = dto.AllowSelfService2FAReset,
            RememberDeviceDays = Math.Clamp(dto.RememberDeviceDays, 0, 90),
            UpdatedAt = DateTimeOffset.UtcNow
        };

        if (updated.IsDefault)
        {
            foreach (var p in policies) p.IsDefault = false;
        }

        if (existingIdx >= 0)
        {
            policies[existingIdx] = updated;
        }
        else
        {
            policies.Add(updated);
        }

        if (!policies.Any(p => p.IsDefault))
        {
            policies[0].IsDefault = true;
        }

        await _dataService.SaveOrgAuthPolicies(orgId, policies);
        return Ok(updated);
    }

    [HttpDelete("AuthPolicies/{policyId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> DeleteAuthPolicy(string policyId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }
        var policies = await _dataService.GetOrgAuthPolicies(orgId);
        var target = policies.FirstOrDefault(p => p.Id == policyId);
        if (target == null)
        {
            return NotFound("Authentication policy not found.");
        }
        if (target.IsDefault || policies.Count <= 1)
        {
            return BadRequest("The default organization authentication policy cannot be deleted.");
        }

        policies.Remove(target);
        await _dataService.SaveOrgAuthPolicies(orgId, policies);
        return Ok(new { Success = true });
    }

    [HttpGet("UserAuthPolicy/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<IActionResult> GetUserAuthPolicy(string userId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }
        var user = await _userManager.FindByIdAsync(userId) ?? await _userManager.FindByEmailAsync(userId);
        if (user == null)
        {
            return NotFound("User not found.");
        }
        var targetOrgId = !string.IsNullOrWhiteSpace(user.OrganizationID) ? user.OrganizationID : orgId;
        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(targetOrgId, user.Id);
        var hasTotpKey = !string.IsNullOrEmpty(await _userManager.GetAuthenticatorKeyAsync(user));
        return Ok(new
        {
            assignedPolicyId = prefs.AuthPolicyId,
            effectivePolicy,
            authenticatorEnabled = user.TwoFactorEnabled && hasTotpKey,
            emailTwoFactorEnabled = prefs.EmailTwoFactorEnabled,
            passkeyCount = prefs.Passkeys.Count,
            passkeys = prefs.Passkeys.Select(p => new
            {
                credentialId = p.CredentialId,
                name = p.Name,
                createdAt = p.CreatedAt,
                lastUsedAt = p.LastUsedAt
            })
        });
    }

    [HttpPost("UserAuthPolicy/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> AssignUserAuthPolicy(string userId, [FromBody] AssignUserAuthPolicyDto dto)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }
        var user = await _userManager.FindByIdAsync(userId) ?? await _userManager.FindByEmailAsync(userId);
        if (user == null)
        {
            return NotFound("User not found.");
        }

        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        prefs.AuthPolicyId = string.IsNullOrWhiteSpace(dto.AuthPolicyId) ? null : dto.AuthPolicyId.Trim();
        await _dataService.SaveUserAuthPreferences(user.Id, prefs);

        var targetOrgId = !string.IsNullOrWhiteSpace(user.OrganizationID) ? user.OrganizationID : orgId;
        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(targetOrgId, user.Id);
        return Ok(new { Success = true, assignedPolicyId = prefs.AuthPolicyId, effectivePolicy });
    }

    [HttpGet("GenerateResetUrl/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> GenerateResetUrl(string userId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return Unauthorized();
        }

        var caller = await _userManager.FindByNameAsync(User.Identity.Name);
        if (caller == null)
        {
            return Unauthorized();
        }

        var isCallerServerAdmin = caller.IsServerAdmin || caller.IsRootServerAdmin;

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            user = await _userManager.FindByEmailAsync(userId);
        }

        if (user is null)
        {
            return NotFound();
        }

        if (!isCallerServerAdmin && user.OrganizationID != orgId)
        {
            return Unauthorized();
        }

        if ((user.IsServerAdmin || user.IsRootServerAdmin) && !caller.IsRootServerAdmin)
        {
            return StatusCode(403, "Only the Root Server Administrator can generate reset links for Server Administrators.");
        }

        var code = await _userManager.GeneratePasswordResetTokenAsync(user);
        code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));
        var callbackUrl = Url.Page(
            "/Account/ResetPassword",
            pageHandler: null,
            values: new { area = "Identity", code },
            protocol: Request.Scheme);

        return Ok(callbackUrl);
    }

    [HttpPut("Name")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> Name([FromBody] string organizationName)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (organizationName.Length > 25)
        {
            return BadRequest();
        }

        var result = await _dataService.UpdateOrganizationName(orgId, organizationName.Trim());
        _logger.LogResult(result);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }
        return NoContent();
    }

    [HttpPut("SetDefault")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> SetDefault([FromBody] bool isDefault)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return StatusCode(403, "Only Server Administrators can change the default organization.");
        }

        var callerResult = await _dataService.GetUserByName(User.Identity.Name);
        if (!callerResult.IsSuccess || (!callerResult.Value.IsServerAdmin && !callerResult.Value.IsRootServerAdmin))
        {
            return StatusCode(403, "Only Server Administrators can change the default organization.");
        }

        await _dataService.SetIsDefaultOrganization(orgId, isDefault);
        return NoContent();
    }

    [HttpPost("SendInvite")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:invite")]
    public async Task<IActionResult> SendInvite([FromBody] InviteViewModel invite)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(invite.InvitedUser))
        {
            return BadRequest();
        }


        if (!_dataService.DoesUserExist(invite.InvitedUser))
        {
            var result = await _dataService.CreateUser(invite.InvitedUser, invite.IsAdmin, orgId);
            if (!result.IsSuccess)
            {
                return BadRequest("There was an issue creating the new account.");
            }

            var user = await _userManager.FindByEmailAsync(invite.InvitedUser);

            if (user is null)
            {
                return BadRequest("User not found.");
            }

            await _userManager.ConfirmEmailAsync(user, await _userManager.GenerateEmailConfirmationTokenAsync(user));

            return Ok();
        }
        else
        {
            var newInvite = await _dataService.AddInvite(orgId, invite);

            if (!newInvite.IsSuccess)
            {
                return BadRequest(newInvite.Reason);
            }

            var settings = await _dataService.GetSettings();
            var baseUrl = !string.IsNullOrWhiteSpace(settings.ServerUrl)
                ? settings.ServerUrl.TrimEnd('/')
                : $"{Request.Scheme}://{Request.Host}";
            var inviteURL = $"{baseUrl}/Invite/{newInvite.Value.ID}";
            var logoUrl = $"{baseUrl}/images/Zepwire_Logo.png";
            var emailResult = await _emailSender.SendEmailAsync(invite.InvitedUser, "Invitation to Organization in Zepwire",
                        $@"<img src='{HtmlEncoder.Default.Encode(logoUrl)}'/>
                            <br><br>
                            Hello!
                            <br><br>
                            You've been invited to join an organization in Zepwire.
                            <br><br>
                            You can join the organization by <a href='{HtmlEncoder.Default.Encode(inviteURL)}'>clicking here</a>.",
                        orgId);

            if (!emailResult)
            {
                return Problem("There was an error sending the invitation email.");
            }

            return Ok();
        }

    }

    [HttpPost("Join/{inviteId}")]
    [Microsoft.AspNetCore.Authorization.Authorize]
    public async Task<IActionResult> Join(string inviteId)
    {
        if (string.IsNullOrWhiteSpace(inviteId))
        {
            return BadRequest("Invitation ID is missing.");
        }

        var userName = User.Identity?.Name;
        if (string.IsNullOrWhiteSpace(userName))
        {
            return Unauthorized("User is not authenticated.");
        }

        var result = await _dataService.JoinViaInvitation(userName, inviteId);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        return Ok(new { Message = "Successfully joined organization." });
    }

    [HttpGet("Config")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<ActionResult<Zepwire.Shared.Models.OrganizationConfig>> GetConfig()
    {
        var orgId = await ResolveOrganizationId();
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return Unauthorized();
        }

        var config = await _dataService.GetOrganizationConfig(orgId);
        return Ok(config);
    }

    [HttpPost("Config")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> SaveConfig([FromBody] Zepwire.Shared.Models.OrganizationConfig config)
    {
        var orgId = await ResolveOrganizationId();
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return Unauthorized();
        }

        var existingConfig = await _dataService.GetOrganizationConfig(orgId);
        if (string.IsNullOrWhiteSpace(config.P2PHmacKey))
        {
            config.P2PHmacKey = !string.IsNullOrWhiteSpace(existingConfig.P2PHmacKey)
                ? existingConfig.P2PHmacKey
                : (config.EnableP2PCache ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) : string.Empty);
        }

        await _dataService.SaveOrganizationConfig(orgId, config);
        return Ok();
    }

    [HttpGet("AgentStats")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> GetAgentStats()
    {
        var orgId = await ResolveOrganizationId();
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return Unauthorized();
        }

        var orgDevices = _dataService.GetAllDevices(orgId);
        var onlineDevices = _sessionCache.GetAllDevices().Where(d => d.OrganizationID == orgId).ToList();
        var currentVersion = _upgradeService.GetCurrentVersion();

        var outdatedCount = onlineDevices.Count(d => _upgradeService.IsVersionOutdated(d.AgentVersion, currentVersion));

        return Ok(new
        {
            totalDevices = orgDevices.Length,
            onlineDevices = onlineDevices.Count,
            outdatedDevices = outdatedCount,
            currentVersion = _upgradeService.GetCurrentVersionString()
        });
    }

    [HttpPost("UpdateOutdatedAgents")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> UpdateOutdatedAgents()
    {
        var orgId = await ResolveOrganizationId();
        if (string.IsNullOrWhiteSpace(orgId))
        {
            return Unauthorized();
        }

        var currentVersion = _upgradeService.GetCurrentVersion();
        var outdatedDevices = _sessionCache.GetAllDevices().Where(d =>
            d.OrganizationID == orgId &&
            _upgradeService.IsVersionOutdated(d.AgentVersion, currentVersion)
        ).ToList();

        foreach (var device in outdatedDevices)
        {
            if (_sessionCache.TryGetConnectionId(device.ID, out var connId))
            {
                await _agentHubContext.Clients.Client(connId).ReinstallAgent();
            }
        }

        return Ok(new { updatedCount = outdatedDevices.Count });
    }

    [HttpGet("AllOrganizations")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<ActionResult<Zepwire.Shared.Models.MultiOrgOverviewDto>> GetAllOrganizations()
    {
        var callerResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!callerResult.IsSuccess)
        {
            return Unauthorized();
        }

        var user = callerResult.Value;
        var overview = await _dataService.GetMultiOrgOverview(user.OrganizationID, user.IsServerAdmin);
        return Ok(overview);
    }

    public class CreateOrgRequest
    {
        public string Name { get; set; } = string.Empty;
    }

    [HttpPost("CreateOrganization")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<IActionResult> CreateOrganization([FromBody] CreateOrgRequest request)
    {
        var callerResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!callerResult.IsSuccess)
        {
            return Unauthorized();
        }

        var user = callerResult.Value;
        if (!user.IsServerAdmin && !user.IsAdministrator)
        {
            return Unauthorized();
        }

        var parentOrgId = user.IsServerAdmin ? null : user.OrganizationID;
        var result = await _dataService.CreateOrganization(request.Name, parentOrgId);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        return Ok(new
        {
            id = result.Value.ID,
            name = result.Value.OrganizationName,
            isDefault = result.Value.IsDefaultOrganization
        });
    }

    [HttpDelete("{orgId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<IActionResult> DeleteOrganization(string orgId)
    {
        var callerResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!callerResult.IsSuccess)
        {
            return Unauthorized();
        }

        var user = callerResult.Value;

        if (!user.IsServerAdmin)
        {
            var targetOrgResult = await _dataService.GetOrganizationById(orgId);
            if (!targetOrgResult.IsSuccess)
            {
                return NotFound("Organization not found.");
            }

            var targetOrg = targetOrgResult.Value;
            if (targetOrg.ParentOrganizationId != user.OrganizationID)
            {
                return Unauthorized("You do not have permission to delete this organization.");
            }

            if (targetOrg.ID == user.OrganizationID)
            {
                return BadRequest("Primary MSP Root organization cannot be deleted directly.");
            }
        }

        var result = await _dataService.DeleteOrganization(orgId);
        if (!result.IsSuccess)
        {
            return BadRequest(result.Reason);
        }

        return Ok(new { success = true, message = "Organization deleted successfully." });
    }

    private async Task<string?> ResolveOrganizationId()
    {
        if (Request.Headers.TryGetOrganizationId(out var orgId) && !string.IsNullOrWhiteSpace(orgId))
        {
            return orgId;
        }

        if (User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            var userResult = await _dataService.GetUserByName(User.Identity.Name);
            if (userResult.IsSuccess && !string.IsNullOrWhiteSpace(userResult.Value.OrganizationID))
            {
                return userResult.Value.OrganizationID;
            }
        }

        return null;
    }
}
