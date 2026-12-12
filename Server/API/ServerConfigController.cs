using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Models;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using System.Net;
using System.Security.Cryptography;
using MailKit.Net.Smtp;
using MimeKit;
using MimeKit.Text;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
[ServiceFilter(typeof(ApiAuthorizationFilter))]
public class ServerConfigController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IUpgradeService _upgradeService;
    private readonly ILogger<ServerConfigController> _logger;
    private readonly UserManager<ZepwireUser> _userManager;
    private readonly IAppDbFactory _appDbFactory;
    private readonly IEmailSenderEx _emailSender;
    private readonly ISessionRevocationService? _sessionRevocation;

    public ServerConfigController(
        IDataService dataService,
        IAgentHubSessionCache sessionCache,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IUpgradeService upgradeService,
        ILogger<ServerConfigController> logger,
        UserManager<ZepwireUser> userManager,
        IAppDbFactory appDbFactory,
        IEmailSenderEx emailSender,
        ISessionRevocationService? sessionRevocation = null)
    {
        _dataService = dataService;
        _sessionCache = sessionCache;
        _agentHubContext = agentHubContext;
        _upgradeService = upgradeService;
        _logger = logger;
        _userManager = userManager;
        _appDbFactory = appDbFactory;
        _emailSender = emailSender;
        _sessionRevocation = sessionRevocation;
    }

    [HttpGet]
    public async Task<ActionResult<SettingsModel>> Get()
    {
        var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!userResult.IsSuccess || !userResult.Value.IsServerAdmin)
        {
            return Unauthorized();
        }
        var current = await _dataService.GetSettings();
        var serialized = System.Text.Json.JsonSerializer.Serialize(current);
        var masked = System.Text.Json.JsonSerializer.Deserialize<SettingsModel>(serialized) ?? new SettingsModel();
        if (!string.IsNullOrWhiteSpace(masked.SmtpPassword))
        {
            masked.SmtpPassword = "********";
        }
        if (!string.IsNullOrWhiteSpace(masked.StorageSecretKey))
        {
            masked.StorageSecretKey = "********";
        }
        return Ok(masked);
    }

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] SettingsModel settings)
    {
        var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!userResult.IsSuccess || !userResult.Value.IsServerAdmin)
        {
            return Unauthorized();
        }
        if (settings.SmtpPassword == "********")
        {
            var existing = await _dataService.GetSettings();
            settings.SmtpPassword = existing.SmtpPassword;
        }
        if (settings.StorageSecretKey == "********")
        {
            var existing = await _dataService.GetSettings();
            settings.StorageSecretKey = existing.StorageSecretKey;
        }
        await _dataService.SaveSettings(settings);
        return Ok();
    }

    [HttpPost("TestSmtp")]
    public async Task<IActionResult> TestSmtp([FromBody] SettingsModel settings)
    {
        var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!userResult.IsSuccess || !userResult.Value.IsServerAdmin)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(settings.SmtpHost))
        {
            return BadRequest("SMTP host is required.");
        }

        var trimmedHost = settings.SmtpHost.Trim();
        var probeUrl = IPAddress.TryParse(trimmedHost, out var ipAddr) && ipAddr.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
            ? $"http://[{trimmedHost}]:{Math.Clamp(settings.SmtpPort, 1, 65535)}"
            : $"http://{trimmedHost}:{Math.Clamp(settings.SmtpPort, 1, 65535)}";
        var (isValidHost, hostError, _) = await SafeOutboundHttpValidator.ValidateUrlAsync(probeUrl, requireHttps: false, HttpContext.RequestAborted);
        if (!isValidHost)
        {
            return BadRequest(hostError ?? "Invalid or forbidden SMTP host.");
        }

        if (settings.SmtpPassword == "********")
        {
            var existing = await _dataService.GetSettings();
            settings.SmtpPassword = existing.SmtpPassword;
        }
        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(settings.SmtpDisplayName, settings.SmtpEmail));
            message.To.Add(MailboxAddress.Parse(settings.SmtpEmail));
            message.Subject = "Zepwire SMTP Test";
            message.Body = new TextPart(TextFormat.Html) { Text = "This is a test email from Zepwire." };

            using var client = new SmtpClient();
            if (!string.IsNullOrWhiteSpace(settings.SmtpLocalDomain))
            {
                client.LocalDomain = settings.SmtpLocalDomain;
            }
            client.CheckCertificateRevocation = settings.SmtpCheckCertificateRevocation;

            await client.ConnectAsync(settings.SmtpHost, settings.SmtpPort);

            if (!string.IsNullOrWhiteSpace(settings.SmtpUserName) &&
                !string.IsNullOrWhiteSpace(settings.SmtpPassword))
            {
                await client.AuthenticateAsync(settings.SmtpUserName, settings.SmtpPassword);
            }

            await client.SendAsync(message);
            await client.DisconnectAsync(true);
            return Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SMTP test failed.");
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("Admins")]
    public async Task<IActionResult> GetAdmins()
    {
        var callerResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!callerResult.IsSuccess || !callerResult.Value.IsServerAdmin) return Unauthorized();

        using var db = _appDbFactory.GetContext();
        var admins = await db.Users
            .AsNoTracking()
            .Where(u => u.IsServerAdmin || !string.IsNullOrEmpty(u.TempPassword))
            .Select(u => new
            {
                u.Id,
                u.UserName,
                u.Email,
                u.IsServerAdmin,
                u.IsRootServerAdmin,
                u.IsServerAdminApproved,
                u.MustChangePasswordOnLogin,
                u.HasAttemptedFirstLogin,
                u.FirstLoginAttemptedAt,
                u.TempPasswordExpiresAt,
                HasTempPassword = !string.IsNullOrEmpty(u.TempPassword)
            })
            .ToListAsync();

        return Ok(admins);
    }

    [HttpPost("CreateAdmin")]
    public async Task<IActionResult> CreateAdmin([FromBody] CreateServerAdminRequest request)
    {
        var callerResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!callerResult.IsSuccess || !callerResult.Value.IsRootServerAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Only the Root Server Administrator can invite Server Administrators.");
        }

        if (string.IsNullOrWhiteSpace(request.Email)) return BadRequest("Email is required.");

        var existingUser = await _userManager.FindByEmailAsync(request.Email.Trim());
        if (existingUser != null) return BadRequest("An account with this email address already exists.");

        using var db = _appDbFactory.GetContext();
        var defaultOrg = await db.Organizations.FirstOrDefaultAsync(o => o.IsDefaultOrganization)
            ?? await db.Organizations.FirstOrDefaultAsync();
        var orgId = defaultOrg?.ID ?? callerResult.Value.OrganizationID;

        // Generate cryptographically random, 12-character OTP compliant with all Identity rules
        var otp = GenerateSecureOtp(12);
        var expiresAt = DateTimeOffset.UtcNow.AddHours(24);

        var newAdmin = new ZepwireUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            OrganizationID = orgId,
            IsAdministrator = true,
            IsServerAdmin = true,
            IsRootServerAdmin = false,
            IsServerAdminApproved = false,
            MustChangePasswordOnLogin = true,
            TempPasswordExpiresAt = expiresAt,
            UserOptions = new Zepwire.Shared.Models.ZepwireUserOptions
            {
                Role = "Server Administrator"
            }
        };
        newAdmin.TempPassword = _userManager.PasswordHasher.HashPassword(newAdmin, otp);

        var createResult = await _userManager.CreateAsync(newAdmin, otp);
        if (!createResult.Succeeded)
        {
            return BadRequest(string.Join(", ", createResult.Errors.Select(e => e.Description)));
        }

        await LogAdminActivityAsync(
            "addition",
            $"Invited new Server Administrator {newAdmin.Email} (1-Time OTP generated).",
            newAdmin.Email,
            "Success",
            callerResult.Value.Email,
            callerResult.Value.UserName,
            orgId
        );

        return Ok(new
        {
            id = newAdmin.Id,
            email = newAdmin.Email,
            name = request.Name,
            temporaryPassword = otp,
            expiresAt = expiresAt
        });
    }

    [HttpPost("RegenerateAdminOtp/{userId}")]
    public async Task<IActionResult> RegenerateAdminOtp(string userId)
    {
        var callerResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!callerResult.IsSuccess || !callerResult.Value.IsRootServerAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Only the Root Server Administrator can regenerate Server Administrator credentials.");
        }

        var targetUser = await _userManager.FindByIdAsync(userId);
        if (targetUser == null) return NotFound("User not found.");

        if (targetUser.IsRootServerAdmin)
        {
            return BadRequest("Cannot regenerate temporary OTP for the protected Root Server Administrator.");
        }

        var otp = GenerateSecureOtp(12);
        var expiresAt = DateTimeOffset.UtcNow.AddHours(24);

        targetUser.TempPassword = _userManager.PasswordHasher.HashPassword(targetUser, otp);
        targetUser.TempPasswordExpiresAt = expiresAt;
        targetUser.MustChangePasswordOnLogin = true;
        targetUser.IsServerAdminApproved = false;
        targetUser.HasAttemptedFirstLogin = false;
        targetUser.FirstLoginAttemptedAt = null;

        var token = await _userManager.GeneratePasswordResetTokenAsync(targetUser);
        await _userManager.ResetPasswordAsync(targetUser, token, otp);
        await _userManager.UpdateAsync(targetUser);

        if (_sessionRevocation != null)
        {
            await _sessionRevocation.RevokeUserSessionsAsync(targetUser.Id);
        }

        await LogAdminActivityAsync(
            "maintenance",
            $"Regenerated temporary OTP for Server Administrator {targetUser.Email}.",
            targetUser.Email ?? "Security",
            "Updated",
            callerResult.Value.Email,
            callerResult.Value.UserName,
            callerResult.Value.OrganizationID
        );

        return Ok(new
        {
            temporaryPassword = otp,
            expiresAt = expiresAt
        });
    }

    [HttpPost("ApproveAdmin/{userId}")]
    public async Task<IActionResult> ApproveAdmin(string userId)
    {
        var callerResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!callerResult.IsSuccess || !callerResult.Value.IsRootServerAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Only the Root Server Administrator can approve Server Administrators.");
        }

        var targetUser = await _userManager.FindByIdAsync(userId);
        if (targetUser == null) return NotFound("User not found.");

        targetUser.IsServerAdminApproved = true;
        targetUser.IsServerAdmin = true;
        await _userManager.UpdateAsync(targetUser);

        await LogAdminActivityAsync(
            "maintenance",
            $"Approved Server Administrator {targetUser.Email}.",
            targetUser.Email ?? "Security",
            "Approved",
            callerResult.Value.Email,
            callerResult.Value.UserName,
            callerResult.Value.OrganizationID
        );

        try
        {
            var settings = await _dataService.GetSettings();
            if (!string.IsNullOrWhiteSpace(settings.SmtpHost) && !string.IsNullOrWhiteSpace(targetUser.Email))
            {
                await _emailSender.SendEmailAsync(
                    targetUser.Email,
                    "Zepwire Server Administrator Access Approved",
                    $"Hello,<br/><br/>Your Server Administrator access on <b>Zepwire</b> has been approved by {callerResult.Value.Email}. You may now sign in using your temporary password and configure your permanent credentials.<br/><br/>Regards,<br/>Zepwire Security Team"
                );
            }
        }
        catch { /* non-fatal email issue */ }

        return Ok(new { success = true });
    }

    [HttpDelete("DeleteAdmin/{userId}")]
    public async Task<IActionResult> DeleteAdmin(string userId)
    {
        var callerResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!callerResult.IsSuccess || !callerResult.Value.IsRootServerAdmin)
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Only the Root Server Administrator can revoke Server Administrators.");
        }

        if (callerResult.Value.Id == userId)
        {
            return BadRequest("You cannot delete your own active Server Administrator account.");
        }

        var targetUser = await _userManager.FindByIdAsync(userId);
        if (targetUser == null) return NotFound("User not found.");

        if (targetUser.IsRootServerAdmin)
        {
            return BadRequest("The primary/root company Server Administrator is protected and cannot be deleted or revoked.");
        }

        await _userManager.DeleteAsync(targetUser);

        if (_sessionRevocation != null)
        {
            await _sessionRevocation.RevokeUserSessionsAsync(targetUser.Id);
        }

        await LogAdminActivityAsync(
            "error",
            $"Revoked and deleted Server Administrator {targetUser.Email}.",
            targetUser.Email ?? "Security",
            "Revoked",
            callerResult.Value.Email,
            callerResult.Value.UserName,
            callerResult.Value.OrganizationID
        );

        return Ok(new { success = true });
    }

    private async Task LogAdminActivityAsync(string type, string text, string entityName, string statusLabel, string? actorEmail, string? actorName, string? orgId)
    {
        try
        {
            using var db = _appDbFactory.GetContext();
            db.Activities.Add(new Activity
            {
                OrganizationID = orgId ?? string.Empty,
                Type = type,
                Text = text,
                EntityName = entityName,
                StatusLabel = statusLabel,
                TimeAgo = "Just now",
                ActorEmail = actorEmail,
                ActorName = actorName ?? actorEmail
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record admin activity.");
        }
    }

    private static string GenerateSecureOtp(int length = 12)
    {
        const string uppers = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lowers = "abcdefghijkmnopqrstuvwxyz";
        const string digits = "23456789";
        const string specials = "!@#$%&*";
        const string allChars = uppers + lowers + digits + specials;

        var chars = new char[length];

        // Ensure at least 1 from each category
        chars[0] = uppers[RandomNumberGenerator.GetInt32(uppers.Length)];
        chars[1] = lowers[RandomNumberGenerator.GetInt32(lowers.Length)];
        chars[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        chars[3] = specials[RandomNumberGenerator.GetInt32(specials.Length)];

        for (int i = 4; i < length; i++)
        {
            chars[i] = allChars[RandomNumberGenerator.GetInt32(allChars.Length)];
        }

        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }

    [HttpPut("SetIsServerAdmin")]
    public async Task<IActionResult> SetIsServerAdmin([FromBody] SetServerAdminRequest request)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var callerResult = await _dataService.GetUserByName($"{User.Identity.Name}");
            if (!callerResult.IsSuccess || !callerResult.Value.IsRootServerAdmin)
            {
                return StatusCode(StatusCodes.Status403Forbidden, "Only the Root Server Administrator can modify Server Administrator status.");
            }

            var targetUser = await _userManager.FindByIdAsync(request.UserId);
            if (targetUser == null) return NotFound();

            if (targetUser.IsRootServerAdmin && !request.IsServerAdmin)
            {
                return BadRequest("The primary/root company Server Administrator is protected and cannot be demoted.");
            }

            if (callerResult.Value.Id == request.UserId && !request.IsServerAdmin)
            {
                return BadRequest("You cannot remove Server Administrator permissions from yourself.");
            }

            targetUser.IsServerAdmin = request.IsServerAdmin;
            await _userManager.UpdateAsync(targetUser);
            if (_sessionRevocation != null)
            {
                await _sessionRevocation.RevokeUserSessionsAsync(targetUser.Id);
            }
            return Ok();
        }
        return Unauthorized();
    }

    [HttpGet("Stats")]
    public ActionResult GetStats()
    {
        var onlineCount = _sessionCache.GetAllDevices().Count;
        var totalCount = _dataService.GetTotalDevices();
        var activeUsers = _dataService.GetAllUsersForServer().Length;

        var currentVersion = _upgradeService.GetCurrentVersion();
        var outdatedCount = _sessionCache.GetAllDevices().Count(d => _upgradeService.IsVersionOutdated(d.AgentVersion, currentVersion));

        return Ok(new
        {
            devicesOnline = onlineCount,
            devicesOutdated = outdatedCount,
            devicesTotal = totalCount,
            activeUsers = activeUsers
        });
    }

    [HttpPost("UpdateAllOutdated")]
    public async Task<IActionResult> UpdateAllOutdated()
    {
        var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!userResult.IsSuccess || !userResult.Value.IsServerAdmin)
        {
            return Unauthorized();
        }
        var currentVersion = _upgradeService.GetCurrentVersion();
        var outdatedDevices = _sessionCache.GetAllDevices().Where(d => _upgradeService.IsVersionOutdated(d.AgentVersion, currentVersion)).ToList();

        foreach (var device in outdatedDevices)
        {
            if (_sessionCache.TryGetConnectionId(device.ID, out var connId))
            {
                await _agentHubContext.Clients.Client(connId).ReinstallAgent();
            }
        }

        return Ok();
    }

    [HttpGet("TenantsDirectory")]
    public async Task<IActionResult> GetTenantsDirectory()
    {
        var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!userResult.IsSuccess || !userResult.Value.IsServerAdmin)
        {
            return Unauthorized();
        }

        var directory = await _dataService.GetServerTenantsDirectory();
        return Ok(directory);
    }
}

public class SetServerAdminRequest
{
    public string UserId { get; set; } = string.Empty;
    public bool IsServerAdmin { get; set; }
}

public class CreateServerAdminRequest
{
    public string Email { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}
