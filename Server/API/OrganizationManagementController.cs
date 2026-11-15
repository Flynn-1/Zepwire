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
using Zepwire.Shared.ViewModels;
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

    public OrganizationManagementController(
        UserManager<ZepwireUser> userManager,
        SignInManager<ZepwireUser> signInManager,
        IDataService dataService,
        IEmailSenderEx emailSender,
        IAgentHubSessionCache sessionCache,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IUpgradeService upgradeService,
        ILogger<OrganizationManagementController> logger)
    {
        _dataService = dataService;
        _signInManager = signInManager;
        _userManager = userManager;
        _emailSender = emailSender;
        _sessionCache = sessionCache;
        _agentHubContext = agentHubContext;
        _upgradeService = upgradeService;
        _logger = logger;
    }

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
            IsAdministrator = request.Role == "IT Administrator",
            IsL1Technician = request.Role == "Support Technician",
            UserOptions = new Zepwire.Shared.Models.ZepwireUserOptions { Role = string.IsNullOrWhiteSpace(request.Role) ? "Support Technician" : request.Role }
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

        if (User.Identity?.IsAuthenticated == true)
        {
            var callerResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            if (callerResult.IsSuccess)
            {
                var caller = callerResult.Value;
                if (caller.Id == user.Id)
                {
                    return BadRequest("Self-Elevation Restriction: You cannot change your own role or elevate your permissions.");
                }

                var callerRole = caller.UserOptions?.Role ?? (caller.IsServerAdmin ? "System Administrator" : (caller.IsAdministrator ? "IT Administrator" : "Support Technician"));
                var targetRole = user.UserOptions?.Role ?? (user.IsServerAdmin ? "System Administrator" : (user.IsAdministrator ? "IT Administrator" : "Support Technician"));

                static int GetRank(string role) => role switch
                {
                    "System Administrator" => 100,
                    "IT Administrator" => 80,
                    "IT Security Specialist" => 60,
                    "Network Engineer" => 40,
                    "Support Technician" => 20,
                    _ => 30
                };

                if (!caller.IsServerAdmin && callerRole != "System Administrator")
                {
                    if (GetRank(targetRole) >= GetRank(callerRole))
                    {
                        return BadRequest("Hierarchy Restriction: You cannot change the role of a user with an equal or higher role rank.");
                    }
                    if (GetRank(request.Role) >= GetRank(callerRole))
                    {
                        return BadRequest("Hierarchy Restriction: You cannot grant a role rank equal to or higher than your own.");
                    }
                }
            }
        }

        user.IsAdministrator = request.Role == "IT Administrator";
        user.IsL1Technician = request.Role == "Support Technician";
        user.UserOptions ??= new Zepwire.Shared.Models.ZepwireUserOptions();
        user.UserOptions.Role = request.Role;

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            return BadRequest(string.Join(", ", result.Errors.Select(e => e.Description)));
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
        public string? Username { get; set; }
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
        if (!string.IsNullOrWhiteSpace(trimmedEmail) &&
            !string.Equals(user.Email, trimmedEmail, StringComparison.OrdinalIgnoreCase))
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

        var trimmedUsername = request.Username?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmedUsername) &&
            !string.Equals(user.UserName, trimmedUsername, StringComparison.OrdinalIgnoreCase))
        {
            var existingByName = await _userManager.FindByNameAsync(trimmedUsername);
            if (existingByName != null && existingByName.Id != user.Id)
            {
                return BadRequest("That username is already in use by another user.");
            }
            var userNameResult = await _userManager.SetUserNameAsync(user, trimmedUsername);
            if (!userNameResult.Succeeded)
            {
                return BadRequest(string.Join(", ", userNameResult.Errors.Select(e => e.Description)));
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
        var callerRole = caller.UserOptions?.Role ?? (caller.IsServerAdmin ? "System Administrator" : (caller.IsAdministrator ? "IT Administrator" : "Support Technician"));
        if (!caller.IsServerAdmin && !caller.IsAdministrator && callerRole != "System Administrator" && callerRole != "IT Administrator")
        {
            return StatusCode(403, "Hierarchy Restriction: Only Administrators can modify the global RBAC permission matrix.");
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
                var deleteResult = await _dataService.DeleteOrganization(orgId);
                if (!deleteResult.IsSuccess)
                {
                    return BadRequest(deleteResult.Reason);
                }

                await _signInManager.SignOutAsync();
                return Ok(new { message = "Full Organization and Account successfully deleted." });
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
        var user = await _userManager.FindByIdAsync(userID);
        if (user == null || user.UserName == null)
            return NotFound("User not found.");

        var groups = _dataService.GetDeviceGroups(user.UserName);
        return Ok(groups.Select(g => g.ID).ToList());
    }



    [HttpPost("ResetUserTwoFactor/{userId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("users:change-role")]
    public async Task<IActionResult> ResetUserTwoFactor(string userId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var callerName = User.Identity?.Name ?? string.Empty;
        var caller = await _userManager.FindByNameAsync(callerName);
        var isCallerServerAdmin = caller?.IsServerAdmin == true;

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null || (!isCallerServerAdmin && user.OrganizationID != orgId && !string.IsNullOrEmpty(user.OrganizationID)))
        {
            user = await _userManager.FindByEmailAsync(userId);
            if (user == null || (!isCallerServerAdmin && user.OrganizationID != orgId && !string.IsNullOrEmpty(user.OrganizationID)))
            {
                return NotFound("User not found in organization.");
            }
        }

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);
        _logger.LogInformation("Two-factor authentication reset for user {Email} by admin {Admin}.", user.Email, User.Identity?.Name);

        return Ok(new { Success = true, Message = $"Two-factor authentication has been successfully reset for {user.Email}." });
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

        var callerName = User.Identity?.Name ?? string.Empty;
        var caller = await _userManager.FindByNameAsync(callerName);
        var isCallerServerAdmin = caller?.IsServerAdmin == true;

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            user = await _userManager.FindByEmailAsync(userId);
        }

        if (user is null)
        {
            return NotFound();
        }

        if (!isCallerServerAdmin && user.OrganizationID != orgId && !string.IsNullOrEmpty(user.OrganizationID))
        {
            return Unauthorized();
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

            var inviteURL = $"{Request.Scheme}://{Request.Host}/Invite/{newInvite.Value.ID}";
            var emailResult = await _emailSender.SendEmailAsync(invite.InvitedUser, "Invitation to Organization in Zepwire",
                        $@"<img src='{Request.Scheme}://{Request.Host}/images/Zepwire_Logo.png'/>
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

        if (Request.Headers.TryGetValue("X-OrganizationId", out var customOrg) && !string.IsNullOrWhiteSpace(customOrg))
        {
            return customOrg.ToString();
        }

        if (User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            if (userResult.IsSuccess && !string.IsNullOrWhiteSpace(userResult.Value.OrganizationID))
            {
                return userResult.Value.OrganizationID;
            }
        }

        var defaultOrg = await _dataService.GetDefaultOrganization();
        if (defaultOrg.IsSuccess)
        {
            return defaultOrg.Value.ID;
        }

        return null;
    }
}
