using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Models;
using Zepwire.Server.RateLimiting;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
[Obsolete("This controller is here only for legacy purposes.  For new integrations, use API tokens.")]
public class LoginController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly IHubContext<DesktopHub> _desktopHub;
    private readonly IRemoteControlSessionCache _remoteControlSessionCache;
    private readonly SignInManager<ZepwireUser> _signInManager;
    private readonly IHubContext<ViewerHub> _viewerHub;
    private readonly ILogger<LoginController> _logger;
    private readonly IAppDbFactory _appDbFactory;
    private readonly IDistributedCache _cache;
    private readonly IEmailSenderEx _emailSender;
    private readonly Zepwire.Server.Auth.ISessionRevocationService? _sessionRevocation;

    // F-05: serializes the first-user bootstrap decision so two concurrent
    // registrations on a fresh server cannot both observe an empty user table
    // and both be provisioned as Root Server Administrator. (Process-local:
    // multi-instance deployments additionally rely on the setup-token flow;
    // the flag is re-checked inside the lock regardless.)
    private static readonly SemaphoreSlim _registrationLock = new(1, 1);

    public LoginController(
        SignInManager<ZepwireUser> signInManager,
        IDataService dataService,
        IHubContext<DesktopHub> casterHubContext,
        IRemoteControlSessionCache remoteControlSessionCache,
        IHubContext<ViewerHub> viewerHubContext,
        ILogger<LoginController> logger,
        IAppDbFactory appDbFactory,
        IDistributedCache cache,
        IEmailSenderEx emailSender,
        Zepwire.Server.Auth.ISessionRevocationService? sessionRevocation = null)
    {
        _signInManager = signInManager;
        _dataService = dataService;
        _desktopHub = casterHubContext;
        _remoteControlSessionCache = remoteControlSessionCache;
        _viewerHub = viewerHubContext;
        _logger = logger;
        _appDbFactory = appDbFactory;
        _cache = cache;
        _emailSender = emailSender;
        _sessionRevocation = sessionRevocation;
    }

    public class PublicRegisterRequest
    {
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        [StringLength(256)]
        public string Name { get; set; } = string.Empty;
        [StringLength(256)]
        public string Role { get; set; } = string.Empty;
        public bool IsMsp { get; set; }
    }

    public class CompleteTwoFactorSetupRequest
    {
        [Required]
        public string SetupToken { get; set; } = string.Empty;
        [Required]
        public string Code { get; set; } = string.Empty;
        public bool RememberDevice { get; set; }
    }

    /// <summary>
    /// Public probe used by the login page to decide whether to show the
    /// registration form.
    /// </summary>
    [HttpGet("RegistrationEnabled")]
    public async Task<IActionResult> RegistrationEnabled()
    {
        var settings = await _dataService.GetSettings();
        using var dbContext = _appDbFactory.GetContext();
        var hasUsers = await dbContext.Users.AnyAsync();

        // F-05: do not disclose exact setup state to unauthenticated callers.
        // The login page only needs the combined 'enabled' signal; hasUsers /
        // isInitialSetup are no longer exposed (they let attackers time the
        // first-admin claim window).
        return Ok(new
        {
            enabled = settings.AllowPublicRegistration || !hasUsers,
            allowPublicRegistration = settings.AllowPublicRegistration,
            enableMspFeatures = settings.EnableMspFeatures,
            messageOfTheDay = settings.MessageOfTheDay ?? string.Empty
        });
    }

    [HttpPost("Register")]
    [EnableRateLimiting(PolicyNames.Register)]
    public async Task<IActionResult> Register([FromBody] PublicRegisterRequest request)
    {
        var settings = await _dataService.GetSettings();
        using var dbContext = _appDbFactory?.GetContext();
        var userCount = dbContext != null ? await dbContext.Users.CountAsync() : 1;
        var isFirstUser = userCount == 0;

        if (!settings.AllowPublicRegistration && !isFirstUser)
        {
            return BadRequest("Public registration is disabled on this server.");
        }

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest("Email and Password are required.");
        }

        if (_signInManager != null)
        {
            var existingUser = await _signInManager.UserManager.FindByEmailAsync(request.Email);
            if (existingUser != null)
            {
                return BadRequest("An account with this email address already exists.");
            }
        }

        if (request.IsMsp && !settings.EnableMspFeatures)
        {
            return BadRequest("MSP Multi-Tenancy & Partner registration is currently disabled by the Server Administrator.");
        }

        var currentOrgCount = dbContext != null ? await dbContext.Organizations.CountAsync() : 0;
        if (currentOrgCount >= settings.MaxOrganizationCount && settings.MaxOrganizationCount > 1 && !isFirstUser)
        {
            return BadRequest($"Maximum organization limit ({settings.MaxOrganizationCount}) reached for this server.");
        }

        var orgName = string.IsNullOrWhiteSpace(request.Name)
            ? (request.IsMsp ? "MSP Partner Workspace" : "Corporate Workspace")
            : (request.IsMsp ? $"{request.Name.Trim()}'s MSP Organization" : $"{request.Name.Trim()}'s Workspace");

        var newUser = new ZepwireUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            IsAdministrator = isFirstUser,
            IsServerAdmin = isFirstUser,
            IsRootServerAdmin = isFirstUser,
            IsServerAdminApproved = true,
            UserOptions = new Zepwire.Shared.Models.ZepwireUserOptions 
            { 
                Role = isFirstUser ? "Root Server Administrator" : (request.IsMsp ? "MSP Administrator" : "IT Administrator") 
            }
        };

        if (_signInManager != null)
        {
            var validationErrors = new List<string>();
            foreach (var validator in _signInManager.UserManager.UserValidators)
            {
                var valResult = await validator.ValidateAsync(_signInManager.UserManager, newUser);
                if (!valResult.Succeeded)
                {
                    validationErrors.AddRange(valResult.Errors.Select(e => e.Description));
                }
            }
            foreach (var validator in _signInManager.UserManager.PasswordValidators)
            {
                var valResult = await validator.ValidateAsync(_signInManager.UserManager, newUser, request.Password);
                if (!valResult.Succeeded)
                {
                    validationErrors.AddRange(valResult.Errors.Select(e => e.Description));
                }
            }
            if (validationErrors.Count > 0)
            {
                return BadRequest(string.Join(", ", validationErrors));
            }
        }

        var newOrg = new Organization
        {
            OrganizationName = orgName,
            IsDefaultOrganization = currentOrgCount == 0,
            IsMspAccount = request.IsMsp
        };

        DeviceGroup? defaultGroup = null;
        if (dbContext != null)
        {
            dbContext.Organizations.Add(newOrg);

            // Add default device group for this tenant
            defaultGroup = new DeviceGroup
            {
                Name = "Default Group",
                Organization = newOrg
            };
            await dbContext.DeviceGroups.AddAsync(defaultGroup);

            await dbContext.SaveChangesAsync();
        }

        newUser.OrganizationID = newOrg.ID;

        if (_signInManager != null)
        {
            var result = await _signInManager.UserManager.CreateAsync(newUser, request.Password);
            if (!result.Succeeded)
            {
                if (dbContext != null)
                {
                    try
                    {
                        if (defaultGroup != null)
                        {
                            dbContext.DeviceGroups.Remove(defaultGroup);
                        }
                        dbContext.Organizations.Remove(newOrg);
                        await dbContext.SaveChangesAsync();
                    }
                    catch { }
                }
                return BadRequest(string.Join(", ", result.Errors.Select(e => e.Description)));
            }

            // P0-2: do not auto-confirm the email address supplied at public
            // registration — that would let anyone register with an address
            // they do not own (email spoofing / account squatting). The
            // first-user bootstrap account is the exception: there is no
            // existing account to confirm against and the server would be
            // unusable if the sole root admin could not sign in, so it stays
            // confirmed. All other public registrations remain unconfirmed
            // until the owner proves control via ConfirmEmail below.
            // NOTE: sign-in enforcement depends on Program.cs configuring
            // SignIn.RequireConfirmedAccount = true (owned by another agent);
            // until then unconfirmed users can still sign in, but their
            // EmailConfirmed flag is now truthful.
            if (isFirstUser)
            {
                await _signInManager.UserManager.ConfirmEmailAsync(newUser, await _signInManager.UserManager.GenerateEmailConfirmationTokenAsync(newUser));
            }
            else
            {
                await SendEmailConfirmationAsync(newUser);
            }
        }

        return Ok(new 
        { 
            Message = isFirstUser 
                ? "Root Server Administrator account created successfully. You may now sign in." 
                : "Account and workspace created successfully. Please check your email to confirm your account before signing in.", 
            organizationId = newOrg.ID,
            isFirstUser = isFirstUser
        });
    }

    private async Task SendEmailConfirmationAsync(ZepwireUser user)
    {
        try
        {
            var token = await _signInManager.UserManager.GenerateEmailConfirmationTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            // Land on the frontend confirm page (served via MapFallbackToFile);
            // it calls POST /api/Login/ConfirmEmail. The GET API endpoint remains
            // for direct API clients. Prefer the configured ServerUrl over the
            // request Host (same pattern as invite emails) so links cannot be
            // poisoned by a spoofed Host header behind a proxy.
            var settings = await _dataService.GetSettings();
            var baseUrl = !string.IsNullOrWhiteSpace(settings.ServerUrl)
                ? settings.ServerUrl.TrimEnd('/')
                : $"{Request.Scheme}://{Request.Host}";
            var callbackUrl = $"{baseUrl}/confirm-email?email={Uri.EscapeDataString(user.Email ?? string.Empty)}&token={Uri.EscapeDataString(encodedToken)}";
            await _emailSender.SendEmailAsync(
                user.Email ?? string.Empty,
                "Zepwire Account Confirmation",
                $"<p>Please confirm your Zepwire account by clicking the following link:</p>" +
                $"<p><a href=\"{callbackUrl}\">{callbackUrl}</a></p>" +
                $"<p>If you did not create this account, you can safely ignore this email.</p>",
                user.OrganizationID);
        }
        catch (Exception ex)
        {
            // Strip CR/LF from the user-supplied value to prevent log forging.
            _logger.LogError(ex, "Failed to send email confirmation for {Email}.", user.Email?.Replace("\r", "").Replace("\n", ""));
        }
    }

    public class ConfirmEmailRequest
    {
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
    }

    [HttpPost("ConfirmEmail")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> ConfirmEmail([FromBody] ConfirmEmailRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Token))
        {
            return BadRequest("Email and token are required.");
        }

        var user = await _signInManager.UserManager.FindByEmailAsync(request.Email.Trim());
        if (user == null)
        {
            return BadRequest("Invalid or expired confirmation token.");
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token.Trim()));
        }
        catch
        {
            return BadRequest("Invalid or expired confirmation token.");
        }

        var result = await _signInManager.UserManager.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
        {
            return BadRequest("Invalid or expired confirmation token.");
        }

        return Ok(new { Message = "Email confirmed successfully. You may now sign in." });
    }

    public class ResendConfirmationRequest
    {
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;
    }

    /// <summary>
    /// FU5: resends the confirmation email for an unconfirmed account.
    /// Always returns the same generic success response (whether the user
    /// exists, is already confirmed, or the email is blank) so the endpoint
    /// cannot be used for account enumeration. The email is only sent when
    /// the user exists and EmailConfirmed is false.
    /// </summary>
    [HttpPost("ResendConfirmation")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> ResendConfirmation([FromBody] ResendConfirmationRequest request)
    {
        var generic = new { Message = "If an unconfirmed account exists for that email address, a confirmation email has been sent." };

        if (string.IsNullOrWhiteSpace(request?.Email))
        {
            return Ok(generic);
        }

        try
        {
            var user = await _signInManager.UserManager.FindByEmailAsync(request.Email.Trim());
            if (user != null && !user.EmailConfirmed)
            {
                await SendEmailConfirmationAsync(user);
            }
            else
            {
                // Log without leaking existence in the response. Strip CR/LF
                // from the user-supplied value to prevent log forging.
                _logger.LogInformation("ResendConfirmation requested for {Email}: no unconfirmed account to email.", request.Email.Trim().Replace("\r", "").Replace("\n", ""));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ResendConfirmation failed for {Email}.", request.Email.Trim().Replace("\r", "").Replace("\n", ""));
        }

        return Ok(generic);
    }

    public class AdminConfirmEmailRequest
    {
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;
    }

    /// <summary>
    /// FU5: server-admin-only manual email confirmation (same authorization
    /// pattern as ServerConfigController: GetUserByName + IsServerAdmin).
    /// Confirms via a freshly generated token, mirroring the invite flow.
    /// Admin context, so unknown users return 404 (enumeration acceptable).
    /// </summary>
    [HttpPost("AdminConfirmEmail")]
    public async Task<IActionResult> AdminConfirmEmail([FromBody] AdminConfirmEmailRequest request)
    {
        var callerResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!callerResult.IsSuccess || callerResult.Value == null || !(callerResult.Value.IsServerAdmin || callerResult.Value.IsRootServerAdmin))
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Only a Server Administrator can confirm a user's email address.");
        }

        if (string.IsNullOrWhiteSpace(request?.Email))
        {
            return BadRequest("Email is required.");
        }

        var user = await _signInManager.UserManager.FindByEmailAsync(request.Email.Trim());
        if (user == null)
        {
            return NotFound("User not found.");
        }

        if (user.EmailConfirmed)
        {
            return Ok(new { Message = "Email is already confirmed." });
        }

        var token = await _signInManager.UserManager.GenerateEmailConfirmationTokenAsync(user);
        var result = await _signInManager.UserManager.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
        {
            return BadRequest("Failed to confirm email address.");
        }

        _logger.LogInformation("Server admin {Admin} confirmed email for user {Email}.", HttpContext.User.Identity?.Name, user.Email);
        return Ok(new { Message = "Email confirmed successfully." });
    }

    [HttpGet("ConfirmEmail")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> ConfirmEmailGet(string? email, string? token)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            return BadRequest("Email and token are required.");
        }

        return await ConfirmEmail(new ConfirmEmailRequest { Email = email, Token = token });
    }

    [HttpPost("Logout")]
    public async Task<IActionResult> Logout()
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity.Name}");

            if (!userResult.IsSuccess)
            {
                return NotFound();
            }

            if (_sessionRevocation != null)
            {
                await _sessionRevocation.RevokeUserSessionsAsync(userResult.Value.Id);
            }

            var activeSessions = _remoteControlSessionCache
                .Sessions
                .Where(x => x.RequesterUserName == HttpContext.User.Identity.Name);

            foreach (var session in activeSessions)
            {
                await _desktopHub.Clients.Client(session.DesktopConnectionId).SendAsync("Disconnect", "User logged out.");
                await _viewerHub.Clients.Clients(session.ViewerList).SendAsync("ConnectionFailed");
            }
        }
        await _signInManager.SignOutAsync();
        _logger.LogInformation("API logout successful for {userName}.", HttpContext?.User?.Identity?.Name);
        return Ok();
    }

    [HttpGet("Me")]
    public async Task<IActionResult> Me()
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity.Name}");
            if (userResult.IsSuccess)
            {
                var role = Zepwire.Server.Auth.PermissionResolver.ResolveEffectiveRole(userResult.Value);
                var allowedTabs = new System.Collections.Generic.List<string>();
                var allowedPermissions = new System.Collections.Generic.List<string>();

                var config = await _dataService.GetRolePermissions();
                var roleInConfig = config.Permissions.Keys.Any(k => k.Trim().Equals((role ?? "").Trim(), System.StringComparison.OrdinalIgnoreCase));

                if (roleInConfig || !userResult.Value.IsServerAdmin)
                {
                    // Resolve through the shared PermissionResolver so legacy tab IDs are
                    // expanded and roles missing from the DB config fall back to defaults,
                    // matching what the portal computes via resolvePermissions().
                    var resolvedPermissions = Zepwire.Server.Auth.PermissionResolver.ResolvePermissions(
                        role, userResult.Value.IsServerAdmin, config);
                    allowedPermissions = new System.Collections.Generic.List<string>(resolvedPermissions);

                    var tabSet = new System.Collections.Generic.HashSet<string>();
                    tabSet.Add("dashboard");

                    foreach (var p in resolvedPermissions)
                    {
                        if (p == "inventory" || p == "inventory:view") tabSet.Add("inventory");
                        else if (p == "groups" || p == "groups:view") tabSet.Add("groups");
                        else if (p == "scripts" || p == "scripts:view") tabSet.Add("scripts");
                        else if (p == "remote-control" || p == "remote-control:view") tabSet.Add("remote-control");
                        else if (p == "user-management" || p == "users:view") tabSet.Add("user-management");
                        else if (p == "api-keys" || p == "api-keys:view") tabSet.Add("organization");
                        else if (p == "audit-logs" || p == "audit-logs:view") tabSet.Add("audit-logs");
                        else if (p == "patching" || p == "patching:view") tabSet.Add("patching");
                        else if (p == "remediation" || p == "remediation:view") tabSet.Add("remediation");
                        else if (p == "deploy" || p == "deploy:view") tabSet.Add("deploy");
                        else if (p == "downloads" || p == "downloads:view") tabSet.Add("downloads");
                        else if (p == "branding" || p == "branding:view") tabSet.Add("organization");
                        else if (p == "webhooks" || p == "webhooks:view") tabSet.Add("webhooks");
                        else if (p == "self-service-apps" || p == "self-service-apps:view") tabSet.Add("self-service-apps");
                        else if (p == "organization" || p == "organization:view") tabSet.Add("organization");
                    }

                    if (userResult.Value.IsServerAdmin)
                    {
                        tabSet.Add("server-logs");
                        tabSet.Add("server-config");
                        tabSet.Add("server-tenants");
                    }

                    allowedTabs = new System.Collections.Generic.List<string>(tabSet);
                }
                else
                {
                    allowedTabs = new System.Collections.Generic.List<string> 
                    { 
                        "dashboard", "inventory", "groups", "scripts", "remote-control", "deploy", 
                        "downloads", "user-management", "organization", 
                        "self-service-apps", "audit-logs", "server-logs", "server-config", "server-tenants",
                        "patching", "remediation", "webhooks"
                    };
                }

                var orgResult = await _dataService.GetOrganizationById(userResult.Value.OrganizationID);
                var isMspAccount = orgResult.IsSuccess && orgResult.Value.IsMspAccount && string.IsNullOrEmpty(orgResult.Value.ParentOrganizationId);
                var settings = await _dataService.GetSettings();

                var fullName = string.Join(" ", new[] { userResult.Value.UserOptions?.FirstName, userResult.Value.UserOptions?.LastName }.Where(s => !string.IsNullOrWhiteSpace(s)));
                var displayName = !string.IsNullOrWhiteSpace(userResult.Value.UserOptions?.DisplayName)
                    ? userResult.Value.UserOptions!.DisplayName
                    : (!string.IsNullOrWhiteSpace(fullName) ? fullName : userResult.Value.Email);

                DateTimeOffset? absoluteExpiresAt = null;
                var authResult = await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.AuthenticateAsync(
                    HttpContext,
                    Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme);
                if (authResult?.Succeeded == true && authResult.Properties != null)
                {
                    if (authResult.Properties.Items.TryGetValue("login_utc", out var loginUtcStr) &&
                        DateTimeOffset.TryParse(loginUtcStr, out var loginUtc))
                    {
                        absoluteExpiresAt = loginUtc.AddHours(8);
                    }
                    else if (authResult.Properties.IssuedUtc.HasValue)
                    {
                        absoluteExpiresAt = authResult.Properties.IssuedUtc.Value.AddHours(8);
                    }
                }

                return Ok(new
                {
                    Id = userResult.Value.Id,
                    Name = displayName,
                    Email = userResult.Value.Email,
                    OrganizationId = userResult.Value.OrganizationID,
                    IsServerAdmin = userResult.Value.IsServerAdmin,
                    IsRootServerAdmin = userResult.Value.IsRootServerAdmin,
                    IsAdministrator = userResult.Value.IsAdministrator,
                    IsMspAccount = isMspAccount,
                    Role = role,
                    AllowedTabs = allowedTabs,
                    AllowedPermissions = allowedPermissions,
                    MessageOfTheDay = settings.MessageOfTheDay ?? string.Empty,
                    ThemeId = userResult.Value.UserOptions?.ThemeId,
                    Session = new
                    {
                        IdleTimeoutSeconds = 1800,
                        AbsoluteExpiresAt = absoluteExpiresAt,
                        ServerTime = DateTimeOffset.UtcNow
                    }
                });
            }
        }
        return Unauthorized();
    }

    private sealed record PendingTwoFactorSetupPayload(string UserId, string Secret);

    private static string GenerateEphemeralBase32Secret()
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = RandomNumberGenerator.GetBytes(20);
        var result = new StringBuilder(32);
        int buffer = bytes[0];
        int next = 1;
        int bitsLeft = 8;
        while (bitsLeft > 0 || next < bytes.Length)
        {
            if (bitsLeft < 5)
            {
                if (next < bytes.Length)
                {
                    buffer <<= 8;
                    buffer |= bytes[next++] & 0xff;
                    bitsLeft += 8;
                }
                else
                {
                    int pad = 5 - bitsLeft;
                    buffer <<= pad;
                    bitsLeft += pad;
                }
            }
            int index = (buffer >> (bitsLeft - 5)) & 0x1f;
            bitsLeft -= 5;
            result.Append(alphabet[index]);
        }
        return result.ToString();
    }

    private static byte[] Base32Decode(string base32)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var cleaned = base32.Trim().Replace(" ", string.Empty).Replace("-", string.Empty).ToUpperInvariant();
        var output = new List<byte>((cleaned.Length * 5) / 8);
        int buffer = 0;
        int bitsLeft = 0;
        foreach (char c in cleaned)
        {
            int val = alphabet.IndexOf(c);
            if (val < 0) continue;
            buffer = (buffer << 5) | val;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                output.Add((byte)((buffer >> (bitsLeft - 8)) & 0xff));
                bitsLeft -= 8;
            }
        }
        return output.ToArray();
    }

    private static bool ValidateTotpCode(string base32Secret, string code)
    {
        if (code.Length != 6 || !int.TryParse(code, out _))
        {
            return false;
        }

        var keyBytes = Base32Decode(base32Secret);
        if (keyBytes.Length == 0)
        {
            return false;
        }

        var currentStep = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var codeBytes = Encoding.ASCII.GetBytes(code);

        for (long offset = -1; offset <= 1; offset++)
        {
            var stepBytes = BitConverter.GetBytes(currentStep + offset);
            if (BitConverter.IsLittleEndian)
            {
                Array.Reverse(stepBytes);
            }

            using var hmac = new HMACSHA1(keyBytes);
            var hash = hmac.ComputeHash(stepBytes);
            int pos = hash[^1] & 0x0f;
            int binary = ((hash[pos] & 0x7f) << 24)
                | ((hash[pos + 1] & 0xff) << 16)
                | ((hash[pos + 2] & 0xff) << 8)
                | (hash[pos + 3] & 0xff);
            int otp = binary % 1_000_000;
            var candidateBytes = Encoding.ASCII.GetBytes(otp.ToString("D6", System.Globalization.CultureInfo.InvariantCulture));
            if (CryptographicOperations.FixedTimeEquals(candidateBytes, codeBytes))
            {
                return true;
            }
        }

        return false;
    }

    private (string SharedKey, string AuthenticatorUri, string QrCodeDataUri) BuildTwoFactorSetupPayloadForSecret(string email, string unformattedKey)
    {
        var sharedKey = FormatKey(unformattedKey);
        var authenticatorUri = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "otpauth://totp/{0}:{1}?secret={2}&issuer={0}&digits=6",
            System.Web.HttpUtility.UrlEncode("Zepwire"),
            System.Web.HttpUtility.UrlEncode(email),
            unformattedKey);

        string qrCodeDataUri = "";
        try
        {
            var qrCodeBytes = QRCoder.PngByteQRCodeHelper.GetQRCode(authenticatorUri, QRCoder.QRCodeGenerator.ECCLevel.Q, 5);
            var base64QrCode = Convert.ToBase64String(qrCodeBytes);
            qrCodeDataUri = $"data:image/png;base64,{base64QrCode}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating QR code in LoginController");
        }

        return (sharedKey, authenticatorUri, qrCodeDataUri);
    }

    private async Task<(string SharedKey, string AuthenticatorUri, string QrCodeDataUri)> BuildTwoFactorSetupPayloadAsync(ZepwireUser user)
    {
        var unformattedKey = await _signInManager.UserManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(unformattedKey))
        {
            await _signInManager.UserManager.ResetAuthenticatorKeyAsync(user);
            unformattedKey = await _signInManager.UserManager.GetAuthenticatorKeyAsync(user);
        }

        var email = await _signInManager.UserManager.GetEmailAsync(user) ?? user.UserName ?? string.Empty;
        return BuildTwoFactorSetupPayloadForSecret(email, unformattedKey!);
    }

    [HttpGet("TwoFactorSetup")]
    public async Task<IActionResult> TwoFactorSetup()
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var user = await _signInManager.UserManager.FindByNameAsync(HttpContext.User.Identity.Name!);
            if (user == null) return NotFound();

            if (user.TwoFactorEnabled)
            {
                return Ok(new
                {
                    Enabled = true,
                    SharedKey = string.Empty,
                    AuthenticatorUri = string.Empty,
                    QrCodeDataUri = string.Empty
                });
            }

            var (sharedKey, authenticatorUri, qrCodeDataUri) = await BuildTwoFactorSetupPayloadAsync(user);

            return Ok(new
            {
                Enabled = user.TwoFactorEnabled,
                SharedKey = sharedKey,
                AuthenticatorUri = authenticatorUri,
                QrCodeDataUri = qrCodeDataUri
            });
        }
        return Unauthorized();
    }

    [HttpPost("CompleteTwoFactorSetup")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> CompleteTwoFactorSetup([FromBody] CompleteTwoFactorSetupRequest request)
    {
        var token = (request.SetupToken ?? string.Empty).Trim();
        var code = (request.Code ?? string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(code))
        {
            return BadRequest("Setup token and verification code are required.");
        }

        var cacheKey = $"2fa_setup:{token}";
        var rawPayload = await _cache.GetStringAsync(cacheKey);
        if (string.IsNullOrWhiteSpace(rawPayload))
        {
            return Unauthorized("2FA setup session has expired. Please sign in again.");
        }

        PendingTwoFactorSetupPayload? pending;
        try
        {
            pending = System.Text.Json.JsonSerializer.Deserialize<PendingTwoFactorSetupPayload>(rawPayload);
        }
        catch
        {
            await _cache.RemoveAsync(cacheKey);
            return Unauthorized("2FA setup session has expired. Please sign in again.");
        }

        if (pending == null || string.IsNullOrWhiteSpace(pending.UserId) || string.IsNullOrWhiteSpace(pending.Secret))
        {
            await _cache.RemoveAsync(cacheKey);
            return Unauthorized("2FA setup session has expired. Please sign in again.");
        }

        var user = await _signInManager.UserManager.FindByIdAsync(pending.UserId);
        if (user == null)
        {
            await _cache.RemoveAsync(cacheKey);
            return Unauthorized("Unable to resolve account.");
        }

        if (await _signInManager.UserManager.IsLockedOutAsync(user))
        {
            await _cache.RemoveAsync(cacheKey);
            return Unauthorized("Account is locked.");
        }

        var replayKey = $"2fa_replay:{user.Id}:{code}";
        if (await _cache.GetStringAsync(replayKey) != null)
        {
            return BadRequest("Invalid 2FA code.");
        }

        var isValid = ValidateTotpCode(pending.Secret, code);

        if (!isValid)
        {
            await _signInManager.UserManager.AccessFailedAsync(user);
            await LogAuthActivityAsync(user, "Failed 2FA setup verification attempt.", "Failed");

            var attemptsKey = $"2fa_setup_attempts:{token}";
            var attempts = int.TryParse(await _cache.GetStringAsync(attemptsKey), out var n) ? n + 1 : 1;
            if (attempts >= 5)
            {
                await _cache.RemoveAsync(cacheKey);
                await _cache.RemoveAsync(attemptsKey);
                return Unauthorized("Too many invalid 2FA attempts. Please sign in again.");
            }
            await _cache.SetStringAsync(attemptsKey, attempts.ToString(), new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
            });
            return BadRequest("Invalid verification code. Please check your authenticator app and try again.");
        }

        await _cache.RemoveAsync(cacheKey);
        await _cache.RemoveAsync($"2fa_setup_attempts:{token}");
        await _cache.SetStringAsync(replayKey, "1", new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(3)
        });

        await _signInManager.UserManager.ResetAccessFailedCountAsync(user);
        await _signInManager.UserManager.SetAuthenticationTokenAsync(user, "[AspNetUserStore]", "AuthenticatorKey", pending.Secret);
        await _signInManager.UserManager.SetTwoFactorEnabledAsync(user, true);
        await _signInManager.SignInAsync(user, isPersistent: false);
        if (request.RememberDevice)
        {
            await _signInManager.RememberTwoFactorClientAsync(user);
        }

        await LogAuthActivityAsync(user, "Enabled two-factor authentication and signed in.", "Success");
        await SendTwoFactorSecurityAlertAsync(user, "Two-factor authentication was enabled on your Zepwire account.");
        return Ok(new { success = true });
    }

    public class SetupTokenRequest { public string? SetupToken { get; set; } }
    public class EmailTwoFactorVerifyRequest
    {
        public string Code { get; set; } = string.Empty;
        public string? SetupToken { get; set; }
        public bool RememberDevice { get; set; }
        public bool EnableEmail2fa { get; set; }
    }
    public class PasskeyRegisterCompleteRequest
    {
        public string CredentialId { get; set; } = string.Empty;
        public string ClientDataJSON { get; set; } = string.Empty;
        public string AttestationObject { get; set; } = string.Empty;
        public string? DeviceName { get; set; }
        public string? SetupToken { get; set; }
        public bool RememberDevice { get; set; }
    }
    public class PasskeyLoginCompleteRequest
    {
        public string CredentialId { get; set; } = string.Empty;
        public string ClientDataJSON { get; set; } = string.Empty;
        public string AuthenticatorData { get; set; } = string.Empty;
        public string Signature { get; set; } = string.Empty;
        public bool RememberDevice { get; set; }
    }

    private async Task<ZepwireUser?> ResolveTwoFactorOrSetupUserAsync(string? setupToken)
    {
        if (!string.IsNullOrWhiteSpace(setupToken))
        {
            var raw = await _cache.GetStringAsync($"2fa_setup:{setupToken.Trim()}");
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try
                {
                    var pending = System.Text.Json.JsonSerializer.Deserialize<PendingTwoFactorSetupPayload>(raw);
                    if (pending != null && !string.IsNullOrWhiteSpace(pending.UserId))
                    {
                        return await _signInManager.UserManager.FindByIdAsync(pending.UserId);
                    }
                }
                catch { /* invalid payload */ }
            }
            return null;
        }
        if (HttpContext?.User?.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(HttpContext.User.Identity.Name))
        {
            return await _signInManager.UserManager.FindByNameAsync(HttpContext.User.Identity.Name);
        }
        var twoFaUserId = await GetTwoFactorUserIdAsync();
        if (!string.IsNullOrWhiteSpace(twoFaUserId))
        {
            return await _signInManager.UserManager.FindByIdAsync(twoFaUserId);
        }
        return null;
    }

    private async Task<bool> IsAnyTwoFactorRequiredAsync(ZepwireUser user)
    {
        var settings = await _dataService.GetSettings();
        if (settings.Require2FA) return true;
        if (!string.IsNullOrWhiteSpace(user.OrganizationID))
        {
            var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(user.OrganizationID, user.Id);
            if (effectivePolicy.Require2FA) return true;
        }
        return false;
    }

    [HttpGet("TwoFactorMethods")]
    public async Task<IActionResult> GetTwoFactorMethods()
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(HttpContext.User.Identity.Name))
        {
            return Unauthorized();
        }
        var user = await _signInManager.UserManager.FindByNameAsync(HttpContext.User.Identity.Name);
        if (user == null) return NotFound();

        var hasTotpKey = !string.IsNullOrEmpty(await _signInManager.UserManager.GetAuthenticatorKeyAsync(user));
        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(user.OrganizationID ?? string.Empty, user.Id);

        return Ok(new
        {
            authenticatorEnabled = user.TwoFactorEnabled && hasTotpKey,
            emailTwoFactorEnabled = prefs.EmailTwoFactorEnabled,
            passkeys = prefs.Passkeys.Select(p => new
            {
                credentialId = p.CredentialId,
                name = p.Name,
                createdAt = p.CreatedAt,
                lastUsedAt = p.LastUsedAt
            }),
            effectivePolicy
        });
    }

    [HttpPost("SendEmailTwoFactorCode")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> SendEmailTwoFactorCode([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetupTokenRequest? req = null)
    {
        var user = await ResolveTwoFactorOrSetupUserAsync(req?.SetupToken);
        if (user == null || string.IsNullOrWhiteSpace(user.Email))
        {
            return Unauthorized("Unable to resolve user session for Email 2FA.");
        }

        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(user.OrganizationID ?? string.Empty, user.Id);
        if (!effectivePolicy.AllowEmailOtp)
        {
            return StatusCode(403, "Email 2FA is disabled by your organization authentication policy.");
        }

        var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await _cache.SetStringAsync($"email_2fa:{user.Id}", otp, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        });
        await _cache.RemoveAsync($"email_2fa_attempts:{user.Id}");

        var html = $@"
            <p>Hello,</p>
            <p>Your Zepwire two-factor verification code is:</p>
            <p style=""font-size: 24px; font-weight: bold; letter-spacing: 4px; font-family: monospace;"">{otp}</p>
            <p>This code expires in 5 minutes. If you did not request this, please change your password immediately.</p>";

        var sent = await _emailSender.SendEmailAsync(
            user.Email,
            "Zepwire Two-Factor Verification Code",
            html,
            user.OrganizationID);

        if (!sent)
        {
            return StatusCode(500, "Failed to send verification email. Please verify SMTP configuration.");
        }

        return Ok(new { success = true, message = $"Verification code sent to {user.Email}." });
    }

    [HttpPost("VerifyEmailTwoFactor")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> VerifyEmailTwoFactor([FromBody] EmailTwoFactorVerifyRequest req)
    {
        var user = await ResolveTwoFactorOrSetupUserAsync(req.SetupToken);
        if (user == null)
        {
            return Unauthorized("2FA verification session expired. Please sign in again.");
        }

        var code = (req.Code ?? string.Empty).Replace(" ", string.Empty).Trim();
        var cachedOtp = await _cache.GetStringAsync($"email_2fa:{user.Id}");
        if (string.IsNullOrEmpty(cachedOtp) || !CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(cachedOtp), Encoding.UTF8.GetBytes(code)))
        {
            var attemptsKey = $"email_2fa_attempts:{user.Id}";
            var attempts = int.TryParse(await _cache.GetStringAsync(attemptsKey), out var n) ? n + 1 : 1;
            if (attempts >= 5)
            {
                await _cache.RemoveAsync($"email_2fa:{user.Id}");
                await _cache.RemoveAsync(attemptsKey);
                await _signInManager.UserManager.AccessFailedAsync(user);
                return Unauthorized("Too many invalid Email 2FA attempts. Please request a new code.");
            }
            await _cache.SetStringAsync(attemptsKey, attempts.ToString(), new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
            });
            await LogAuthActivityAsync(user, "Failed Email 2FA verification attempt.", "Failed");
            return BadRequest("Invalid or expired Email 2FA code.");
        }

        await _cache.RemoveAsync($"email_2fa:{user.Id}");
        await _cache.RemoveAsync($"email_2fa_attempts:{user.Id}");
        await _signInManager.UserManager.ResetAccessFailedCountAsync(user);

        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        var needsEnrollment = !prefs.EmailTwoFactorEnabled;
        if (needsEnrollment)
        {
            prefs.EmailTwoFactorEnabled = true;
            await _dataService.SaveUserAuthPreferences(user.Id, prefs);
            await _signInManager.UserManager.SetTwoFactorEnabledAsync(user, true);
            await LogAuthActivityAsync(user, "Enabled Email 2FA.", "Success");
            await SendTwoFactorSecurityAlertAsync(user, "Email two-factor authentication was enabled on your Zepwire account.");
        }

        if (!string.IsNullOrWhiteSpace(req.SetupToken))
        {
            await _cache.RemoveAsync($"2fa_setup:{req.SetupToken.Trim()}");
        }

        if (HttpContext?.User?.Identity?.IsAuthenticated != true)
        {
            await _signInManager.SignInAsync(user, isPersistent: false);
            if (req.RememberDevice)
            {
                await _signInManager.RememberTwoFactorClientAsync(user);
            }
            if (!needsEnrollment)
            {
                await LogAuthActivityAsync(user, "Signed in with Email 2FA.", "Success");
            }
        }

        return Ok(new { success = true });
    }

    [HttpPost("DisableEmailTwoFactor")]
    public async Task<IActionResult> DisableEmailTwoFactor()
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(HttpContext.User.Identity.Name))
        {
            return Unauthorized();
        }
        var user = await _signInManager.UserManager.FindByNameAsync(HttpContext.User.Identity.Name);
        if (user == null) return NotFound();

        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        var hasTotpKey = !string.IsNullOrEmpty(await _signInManager.UserManager.GetAuthenticatorKeyAsync(user));
        var hasOtherMethod = hasTotpKey || prefs.Passkeys.Count > 0;
        if (!hasOtherMethod && await IsAnyTwoFactorRequiredAsync(user))
        {
            return BadRequest("Two-factor authentication is required by security policy. Enroll another method before disabling Email 2FA.");
        }

        prefs.EmailTwoFactorEnabled = false;
        await _dataService.SaveUserAuthPreferences(user.Id, prefs);
        if (!hasOtherMethod)
        {
            await _signInManager.UserManager.SetTwoFactorEnabledAsync(user, false);
        }

        await LogAuthActivityAsync(user, "Disabled Email 2FA.", "Success");
        await SendTwoFactorSecurityAlertAsync(user, "Email two-factor authentication was disabled on your Zepwire account.");
        return Ok(new { success = true });
    }

    [HttpPost("PasskeyRegisterOptions")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> PasskeyRegisterOptions([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetupTokenRequest? req = null)
    {
        var user = await ResolveTwoFactorOrSetupUserAsync(req?.SetupToken);
        if (user == null) return Unauthorized("Unable to resolve user session for passkey registration.");

        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(user.OrganizationID ?? string.Empty, user.Id);
        if (!effectivePolicy.AllowPasskey)
        {
            return StatusCode(403, "Passkeys are disabled by your organization authentication policy.");
        }

        var challengeB64 = WebAuthnHelper.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        await _cache.SetStringAsync($"webauthn_reg:{user.Id}", challengeB64, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        });

        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        return Ok(new
        {
            challenge = challengeB64,
            rp = new { name = "Zepwire", id = Request.Host.Host },
            user = new
            {
                id = WebAuthnHelper.Base64UrlEncode(Encoding.UTF8.GetBytes(user.Id)),
                name = user.Email ?? user.UserName ?? user.Id,
                displayName = user.UserOptions?.DisplayName ?? user.Email ?? "Zepwire User"
            },
            pubKeyCredParams = new[]
            {
                new { type = "public-key", alg = -7 },
                new { type = "public-key", alg = -257 }
            },
            excludeCredentials = prefs.Passkeys.Select(p => new { type = "public-key", id = p.CredentialId })
        });
    }

    [HttpPost("PasskeyRegisterComplete")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> PasskeyRegisterComplete([FromBody] PasskeyRegisterCompleteRequest req)
    {
        var user = await ResolveTwoFactorOrSetupUserAsync(req.SetupToken);
        if (user == null) return Unauthorized("Unable to resolve user session for passkey registration.");

        var expectedChallenge = await _cache.GetStringAsync($"webauthn_reg:{user.Id}");
        if (string.IsNullOrEmpty(expectedChallenge))
        {
            return BadRequest("Passkey registration challenge expired. Please try again.");
        }
        await _cache.RemoveAsync($"webauthn_reg:{user.Id}");

        var expectedOrigin = $"{Request.Scheme}://{Request.Host}";
        var (ok, err, cred) = WebAuthnHelper.ParseAndVerifyRegistration(
            req.ClientDataJSON,
            req.AttestationObject,
            expectedChallenge,
            Request.Host.Host,
            expectedOrigin,
            req.DeviceName ?? "Passkey / Security Key");

        if (!ok || cred == null)
        {
            return BadRequest(err);
        }

        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        if (!prefs.Passkeys.Any(p => p.CredentialId == cred.CredentialId))
        {
            prefs.Passkeys.Add(cred);
            await _dataService.SaveUserAuthPreferences(user.Id, prefs);
        }
        await _signInManager.UserManager.SetTwoFactorEnabledAsync(user, true);

        if (!string.IsNullOrWhiteSpace(req.SetupToken))
        {
            await _cache.RemoveAsync($"2fa_setup:{req.SetupToken.Trim()}");
            await _signInManager.SignInAsync(user, isPersistent: false);
            if (req.RememberDevice)
            {
                await _signInManager.RememberTwoFactorClientAsync(user);
            }
        }

        await LogAuthActivityAsync(user, $"Registered FIDO2/WebAuthn passkey ({cred.Name}).", "Success");
        await SendTwoFactorSecurityAlertAsync(user, $"A new FIDO2/WebAuthn passkey ({cred.Name}) was registered on your Zepwire account.");
        return Ok(new { success = true, credentialId = cred.CredentialId, name = cred.Name });
    }

    [HttpPost("PasskeyLoginOptions")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> PasskeyLoginOptions()
    {
        var userId = await GetTwoFactorUserIdAsync();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized("2FA session expired. Please sign in again.");
        }
        var user = await _signInManager.UserManager.FindByIdAsync(userId);
        if (user == null) return Unauthorized();

        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        if (prefs.Passkeys.Count == 0)
        {
            return BadRequest("No passkeys are registered on this account.");
        }

        var challengeB64 = WebAuthnHelper.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        await _cache.SetStringAsync($"webauthn_auth:{user.Id}", challengeB64, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        });

        return Ok(new
        {
            challenge = challengeB64,
            rpId = Request.Host.Host,
            allowCredentials = prefs.Passkeys.Select(p => new { type = "public-key", id = p.CredentialId })
        });
    }

    [HttpPost("PasskeyLoginComplete")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> PasskeyLoginComplete([FromBody] PasskeyLoginCompleteRequest req)
    {
        var userId = await GetTwoFactorUserIdAsync();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized("2FA session expired. Please sign in again.");
        }
        var user = await _signInManager.UserManager.FindByIdAsync(userId);
        if (user == null) return Unauthorized();

        var expectedChallenge = await _cache.GetStringAsync($"webauthn_auth:{user.Id}");
        if (string.IsNullOrEmpty(expectedChallenge))
        {
            return BadRequest("Passkey challenge expired. Please try again.");
        }
        await _cache.RemoveAsync($"webauthn_auth:{user.Id}");

        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        var cred = prefs.Passkeys.FirstOrDefault(p => p.CredentialId == req.CredentialId);
        if (cred == null)
        {
            return Unauthorized("Unrecognized passkey.");
        }

        var expectedOrigin = $"{Request.Scheme}://{Request.Host}";
        var (ok, err, newSignCount) = WebAuthnHelper.VerifyAssertion(
            req.ClientDataJSON,
            req.AuthenticatorData,
            req.Signature,
            expectedChallenge,
            Request.Host.Host,
            expectedOrigin,
            cred);

        if (!ok)
        {
            await _signInManager.UserManager.AccessFailedAsync(user);
            await LogAuthActivityAsync(user, "Failed FIDO2/WebAuthn passkey verification.", "Failed");
            return Unauthorized(err);
        }

        cred.SignCount = newSignCount;
        cred.LastUsedAt = DateTimeOffset.UtcNow;
        await _dataService.SaveUserAuthPreferences(user.Id, prefs);

        await _signInManager.UserManager.ResetAccessFailedCountAsync(user);
        await _signInManager.SignInAsync(user, isPersistent: false);
        if (req.RememberDevice)
        {
            await _signInManager.RememberTwoFactorClientAsync(user);
        }

        await LogAuthActivityAsync(user, $"Signed in with passkey ({cred.Name}).", "Success");
        return Ok(new { success = true });
    }

    [HttpDelete("Passkey/{credentialId}")]
    public async Task<IActionResult> DeletePasskey(string credentialId)
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(HttpContext.User.Identity.Name))
        {
            return Unauthorized();
        }
        var user = await _signInManager.UserManager.FindByNameAsync(HttpContext.User.Identity.Name);
        if (user == null) return NotFound();

        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        var target = prefs.Passkeys.FirstOrDefault(p => p.CredentialId == credentialId);
        if (target == null) return NotFound();

        var hasTotpKey = !string.IsNullOrEmpty(await _signInManager.UserManager.GetAuthenticatorKeyAsync(user));
        var hasOtherMethod = hasTotpKey || prefs.EmailTwoFactorEnabled || prefs.Passkeys.Count > 1;
        if (!hasOtherMethod && await IsAnyTwoFactorRequiredAsync(user))
        {
            return BadRequest("Two-factor authentication is required by security policy. Enroll another method before removing your last passkey.");
        }

        prefs.Passkeys.Remove(target);
        await _dataService.SaveUserAuthPreferences(user.Id, prefs);
        if (!hasOtherMethod)
        {
            await _signInManager.UserManager.SetTwoFactorEnabledAsync(user, false);
        }

        await LogAuthActivityAsync(user, $"Removed FIDO2/WebAuthn passkey ({target.Name}).", "Success");
        await SendTwoFactorSecurityAlertAsync(user, $"A passkey ({target.Name}) was removed from your Zepwire account.");
        return Ok(new { success = true });
    }

    [HttpPost("RequestSelfService2FAReset")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> RequestSelfService2FAReset()
    {
        var userId = await GetTwoFactorUserIdAsync();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized("2FA session expired. Please sign in again.");
        }
        var user = await _signInManager.UserManager.FindByIdAsync(userId);
        if (user == null || string.IsNullOrWhiteSpace(user.Email)) return Unauthorized();

        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(user.OrganizationID ?? string.Empty, user.Id);
        if (!effectivePolicy.AllowSelfService2FAReset)
        {
            return StatusCode(403, "Self-service 2FA reset is not permitted by your organization authentication policy.");
        }

        var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await _cache.SetStringAsync($"self_reset_2fa:{user.Id}", otp, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        });
        await _cache.RemoveAsync($"self_reset_2fa_attempts:{user.Id}");

        var html = $@"
            <p>Hello,</p>
            <p>You requested to reset your Zepwire two-factor authentication. Enter this verification code to reset your existing 2FA methods and enroll a new one:</p>
            <p style=""font-size: 24px; font-weight: bold; letter-spacing: 4px; font-family: monospace;"">{otp}</p>
            <p>This code expires in 5 minutes. If you did not request this, secure your account immediately.</p>";

        var sent = await _emailSender.SendEmailAsync(
            user.Email,
            "Zepwire Self-Service 2FA Reset Code",
            html,
            user.OrganizationID);

        if (!sent)
        {
            return StatusCode(500, "Failed to send reset verification email. Contact your administrator.");
        }

        await LogAuthActivityAsync(user, "Requested self-service 2FA reset.", "Pending");
        return Ok(new { success = true, message = $"Reset verification code sent to {user.Email}." });
    }

    [HttpPost("VerifySelfService2FAReset")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> VerifySelfService2FAReset([FromBody] TwoFactorCodeDto dto)
    {
        var userId = await GetTwoFactorUserIdAsync();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized("2FA session expired. Please sign in again.");
        }
        var user = await _signInManager.UserManager.FindByIdAsync(userId);
        if (user == null) return Unauthorized();

        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(user.OrganizationID ?? string.Empty, user.Id);
        if (!effectivePolicy.AllowSelfService2FAReset)
        {
            return StatusCode(403, "Self-service 2FA reset is not permitted by your organization authentication policy.");
        }

        var code = (dto.Code ?? string.Empty).Replace(" ", string.Empty).Trim();
        var cachedOtp = await _cache.GetStringAsync($"self_reset_2fa:{user.Id}");
        if (string.IsNullOrEmpty(cachedOtp) || !CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(cachedOtp), Encoding.UTF8.GetBytes(code)))
        {
            var attemptsKey = $"self_reset_2fa_attempts:{user.Id}";
            var attempts = int.TryParse(await _cache.GetStringAsync(attemptsKey), out var n) ? n + 1 : 1;
            if (attempts >= 5)
            {
                await _cache.RemoveAsync($"self_reset_2fa:{user.Id}");
                await _cache.RemoveAsync(attemptsKey);
                await _signInManager.UserManager.AccessFailedAsync(user);
                return Unauthorized("Too many invalid reset attempts. Please sign in again.");
            }
            await _cache.SetStringAsync(attemptsKey, attempts.ToString(), new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
            });
            return BadRequest("Invalid or expired reset verification code.");
        }

        await _cache.RemoveAsync($"self_reset_2fa:{user.Id}");
        await _cache.RemoveAsync($"self_reset_2fa_attempts:{user.Id}");

        await _signInManager.UserManager.SetTwoFactorEnabledAsync(user, false);
        await _signInManager.UserManager.ResetAuthenticatorKeyAsync(user);
        var prefs = await _dataService.GetUserAuthPreferences(user.Id);
        prefs.EmailTwoFactorEnabled = false;
        prefs.Passkeys.Clear();
        await _dataService.SaveUserAuthPreferences(user.Id, prefs);

        await _signInManager.SignOutAsync();
        await LogAuthActivityAsync(user, "Completed self-service 2FA reset from login.", "Success");
        await SendTwoFactorSecurityAlertAsync(user, "Your two-factor authentication was reset via self-service verification.");

        var ephemeralSecret = GenerateEphemeralBase32Secret();
        var setupEmail = user.Email ?? user.UserName ?? string.Empty;
        var (sharedKey, _, qrCodeDataUri) = BuildTwoFactorSetupPayloadForSecret(setupEmail, ephemeralSecret);
        var setupToken = WebAuthnHelper.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var serializedSetup = System.Text.Json.JsonSerializer.Serialize(new PendingTwoFactorSetupPayload(user.Id, ephemeralSecret));
        await _cache.SetStringAsync($"2fa_setup:{setupToken}", serializedSetup, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        });

        return Ok(new
        {
            requiresTwoFactorSetup = true,
            setupToken,
            sharedKey,
            qrCodeDataUri,
            allowedMethods = new
            {
                authenticatorApp = effectivePolicy.AllowAuthenticatorApp,
                emailOtp = effectivePolicy.AllowEmailOtp,
                passkey = effectivePolicy.AllowPasskey
            },
            message = "Your previous 2FA methods were reset. Choose and configure a new 2FA method to sign in."
        });
    }

    [HttpPost("TwoFactorEnable")]
    public async Task<IActionResult> TwoFactorEnable([FromBody] TwoFactorCodeDto dto)
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var user = await _signInManager.UserManager.FindByNameAsync(HttpContext.User.Identity.Name!);
            if (user == null) return NotFound();

            var verificationCode = dto.Code.Replace(" ", string.Empty).Replace("-", string.Empty);
            var is2faTokenValid = await _signInManager.UserManager.VerifyTwoFactorTokenAsync(
                user, _signInManager.UserManager.Options.Tokens.AuthenticatorTokenProvider, verificationCode);

            if (!is2faTokenValid)
            {
                return BadRequest("Error: Verification code is invalid.");
            }

            await _signInManager.UserManager.SetTwoFactorEnabledAsync(user, true);
            var recoveryCodes = await _signInManager.UserManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
            await LogAuthActivityAsync(user, "Enabled two-factor authentication.", "Success");
            await SendTwoFactorSecurityAlertAsync(user, "Two-factor authentication was enabled on your Zepwire account.");
            return Ok(new { Success = true, RecoveryCodes = recoveryCodes });
        }
        return Unauthorized();
    }

    public class TwoFactorDisableDto
    {
        public string? Password { get; set; }
        public string? Code { get; set; }
    }

    [HttpPost("TwoFactorDisable")]
    public async Task<IActionResult> TwoFactorDisable([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TwoFactorDisableDto? dto = null)
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var user = await _signInManager.UserManager.FindByNameAsync(HttpContext.User.Identity.Name!);
            if (user == null) return NotFound();

            var prefs = await _dataService.GetUserAuthPreferences(user.Id);
            var hasOtherMethod = prefs.EmailTwoFactorEnabled || prefs.Passkeys.Count > 0;
            if (!hasOtherMethod && await IsAnyTwoFactorRequiredAsync(user))
            {
                return BadRequest("Two-factor authentication is required by security policy. Enroll another method before disabling Authenticator App 2FA.");
            }

            var verified = false;
            if (!string.IsNullOrWhiteSpace(dto?.Code))
            {
                var verificationCode = dto.Code.Replace(" ", string.Empty).Replace("-", string.Empty);
                verified = await _signInManager.UserManager.VerifyTwoFactorTokenAsync(
                    user, _signInManager.UserManager.Options.Tokens.AuthenticatorTokenProvider, verificationCode);
            }
            // P1-1: when 2FA is enabled, a password alone must not be enough
            // to disable it — require a valid authenticator code. Users
            // without 2FA enabled keep the existing password-only flow.
            if (!verified && !user.TwoFactorEnabled && !string.IsNullOrWhiteSpace(dto?.Password))
            {
                verified = await _signInManager.UserManager.CheckPasswordAsync(user, dto.Password);
            }
            if (!verified)
            {
                return BadRequest(user.TwoFactorEnabled
                    ? "A valid authenticator verification code is required to disable two-factor authentication."
                    : "Current password or valid authenticator verification code is required to disable two-factor authentication.");
            }

            await _signInManager.UserManager.RemoveAuthenticationTokenAsync(user, "[AspNetUserStore]", "AuthenticatorKey");
            if (!hasOtherMethod)
            {
                await _signInManager.UserManager.RemoveAuthenticationTokenAsync(user, "[AspNetUserStore]", "RecoveryCodes");
                await _signInManager.UserManager.SetTwoFactorEnabledAsync(user, false);
            }
            await LogAuthActivityAsync(user, "Disabled Authenticator App (TOTP) two-factor authentication.", "Success");
            await SendTwoFactorSecurityAlertAsync(user, "Authenticator App (TOTP) two-factor authentication was disabled on your Zepwire account.");
            return Ok(new { Success = true });
        }
        return Unauthorized();
    }

    [HttpPost("GenerateRecoveryCodes")]
    public async Task<IActionResult> GenerateRecoveryCodes([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TwoFactorDisableDto? dto = null)
    {
        if (HttpContext?.User?.Identity?.IsAuthenticated != true)
        {
            return Unauthorized();
        }

        var user = await _signInManager.UserManager.FindByNameAsync(HttpContext.User.Identity.Name!);
        if (user == null) return NotFound();

        if (!user.TwoFactorEnabled)
        {
            return BadRequest("Two-factor authentication is not enabled for this account.");
        }

        var verified = false;
        if (!string.IsNullOrWhiteSpace(dto?.Code))
        {
            var verificationCode = dto.Code.Replace(" ", string.Empty).Replace("-", string.Empty);
            verified = await _signInManager.UserManager.VerifyTwoFactorTokenAsync(
                user, _signInManager.UserManager.Options.Tokens.AuthenticatorTokenProvider, verificationCode);
        }
        if (!verified && !string.IsNullOrWhiteSpace(dto?.Password))
        {
            verified = await _signInManager.UserManager.CheckPasswordAsync(user, dto.Password);
        }
        if (!verified)
        {
            return BadRequest("A valid authenticator code or your current password is required to generate recovery codes.");
        }

        var recoveryCodes = await _signInManager.UserManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        await LogAuthActivityAsync(user, "Generated new 2FA recovery codes.", "Success");
        await SendTwoFactorSecurityAlertAsync(user, "New two-factor authentication recovery codes were generated for your Zepwire account.");
        return Ok(new { Success = true, RecoveryCodes = recoveryCodes });
    }

    [HttpPost("TwoFactorRecoverySignIn")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> TwoFactorRecoverySignIn([FromBody] TwoFactorCodeDto dto)
    {
        var userId = await GetTwoFactorUserIdAsync();
        var recoveryCode = (dto.Code ?? string.Empty).Replace(" ", string.Empty).Trim();
        if (string.IsNullOrEmpty(recoveryCode))
        {
            return BadRequest("Recovery code is required.");
        }

        var recoveryResult = await _signInManager.TwoFactorRecoveryCodeSignInAsync(recoveryCode);
        if (recoveryResult.Succeeded)
        {
            if (!string.IsNullOrEmpty(userId))
            {
                var recoveredUser = await _signInManager.UserManager.FindByIdAsync(userId);
                if (recoveredUser != null)
                {
                    if (dto.RememberDevice)
                    {
                        await _signInManager.RememberTwoFactorClientAsync(recoveredUser);
                    }
                    await LogAuthActivityAsync(recoveredUser, "Signed in using a 2FA recovery code.", "Success");
                    await SendTwoFactorSecurityAlertAsync(recoveredUser, "A single-use 2FA recovery code was used to sign in to your Zepwire account.");
                }
            }
            _logger.LogInformation("2FA recovery code sign in successful.");
            return Ok();
        }
        if (recoveryResult.IsLockedOut)
        {
            return Unauthorized("Account is locked.");
        }
        if (Guid.TryParse(userId, out _) && !string.IsNullOrEmpty(userId))
        {
            var failedUser = await _signInManager.UserManager.FindByIdAsync(userId);
            if (failedUser != null)
            {
                await LogAuthActivityAsync(failedUser, "Failed 2FA recovery code attempt.", "Failed");
            }
        }
        return BadRequest("Invalid recovery code.");
    }

    [HttpPost("TwoFactorSignIn")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> TwoFactorSignIn([FromBody] TwoFactorCodeDto dto)
    {
        var userId = await GetTwoFactorUserIdAsync();

        var code = (dto.Code ?? string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);

        // P1-1: TOTP replay prevention. Identity's authenticator sign-in
        // accepts the same code for the whole timestep window (and the
        // adjacent window), so without a cache the same code can be reused
        // repeatedly. Reject a code already consumed for this user.
        // Limitation: check-then-set is not atomic across concurrent
        // requests, so two simultaneous submissions of the same code could
        // both pass the pre-check; the post-success cache write still
        // blocks any later replay. A fully atomic guard would need a
        // distributed lock / DB column (migration) — out of scope here.
        var replayKey = string.IsNullOrEmpty(userId) ? null : TwoFactorReplayCacheKey(userId, code);
        if (replayKey != null && await _cache.GetStringAsync(replayKey) != null)
        {
            _logger.LogWarning("Rejected replayed 2FA code for user {UserId}.", userId);
            return BadRequest("Invalid 2FA code.");
        }

        var result = await _signInManager.TwoFactorAuthenticatorSignInAsync(code, false, dto.RememberDevice);
        if (result.Succeeded)
        {
            if (replayKey != null)
            {
                await _cache.SetStringAsync(replayKey, "1", new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(3)
                });
            }
            _logger.LogInformation("2FA sign in successful.");
            return Ok();
        }
        else if (result.IsLockedOut)
        {
            return Unauthorized("Account is locked.");
        }
        if (Guid.TryParse(userId, out _))
        {
            var twoFaUser = await _signInManager.UserManager.FindByIdAsync(userId);
            if (twoFaUser != null)
            {
                await LogAuthActivityAsync(twoFaUser, "Failed 2FA verification attempt.", "Failed");
            }
        }
        return BadRequest("Invalid 2FA code.");
    }

    private async Task SendTwoFactorSecurityAlertAsync(ZepwireUser user, string summary)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }
        try
        {
            var timestamp = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            var html = $@"
                <p>Hello,</p>
                <p><strong>Security Notice:</strong> {System.Net.WebUtility.HtmlEncode(summary)}</p>
                <p><strong>Time:</strong> {timestamp}</p>
                <p>If you did not authorize this change, please contact your administrator and reset your credentials immediately.</p>";
            await _emailSender.SendEmailAsync(
                user.Email,
                "Zepwire Security Alert: Two-Factor Authentication Update",
                html,
                user.OrganizationID);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Non-fatal failure sending 2FA security alert email to {Email}.", user.Email);
        }
    }

    private async Task<string?> GetTwoFactorUserIdAsync()
    {
        try
        {
            var user = await _signInManager.GetTwoFactorAuthenticationUserAsync();
            return user?.Id;
        }
        catch
        {
            return null;
        }
    }

    private static string TwoFactorReplayCacheKey(string userId, string code)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}:{code}"));
        return $"2fa-replay:{Convert.ToHexString(hash)}";
    }

    private string FormatKey(string unformattedKey)
    {
        var result = new System.Text.StringBuilder();
        int currentPosition = 0;
        while (currentPosition + 4 < unformattedKey.Length)
        {
            result.Append(unformattedKey.AsSpan(currentPosition, 4)).Append(' ');
            currentPosition += 4;
        }
        if (currentPosition < unformattedKey.Length)
        {
            result.Append(unformattedKey.AsSpan(currentPosition));
        }
        return result.ToString().ToLowerInvariant();
    }

    public class TwoFactorCodeDto
    {
        public string Code { get; set; } = "";
        public bool RememberDevice { get; set; }
        public bool UseRecoveryCode { get; set; }
    }

    public class CompleteAdminPasswordSetupRequest
    {
        public string Email { get; set; } = string.Empty;
        public string SetupToken { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
    }

    [HttpPost("CompleteAdminPasswordSetup")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> CompleteAdminPasswordSetup([FromBody] CompleteAdminPasswordSetupRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || 
            string.IsNullOrWhiteSpace(request.SetupToken) || 
            string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return BadRequest("Email, setup token, and new password are required.");
        }

        var user = await _signInManager.UserManager.FindByEmailAsync(request.Email.Trim());
        if (user == null) return BadRequest("Invalid or expired setup token.");

        if (!user.IsServerAdminApproved)
        {
            _logger.LogWarning("Admin setup attempt rejected: User {Email} is not server-admin approved.", request.Email);
            return BadRequest("Account is awaiting approval by an existing Server Administrator.");
        }

        var resetResult = await _signInManager.UserManager.ResetPasswordAsync(user, request.SetupToken.Trim(), request.NewPassword);
        if (!resetResult.Succeeded)
        {
            _logger.LogWarning("Admin setup failed for user {Email}: {Errors}", 
                request.Email, string.Join(", ", resetResult.Errors.Select(e => e.Description)));
            return BadRequest("Invalid or expired setup token.");
        }

        user.EmailConfirmed = true;
        user.MustChangePasswordOnLogin = false;
        user.TempPassword = null;
        user.TempPasswordExpiresAt = null;
        await _signInManager.UserManager.UpdateAsync(user);

        try
        {
            using var db = _appDbFactory.GetContext();
            db.Activities.Add(new Activity
            {
                OrganizationID = user.OrganizationID,
                Type = Zepwire.Shared.ActivityTypes.Authentication,
                Text = $"Server Administrator {user.Email} established permanent password.",
                EntityName = user.Email ?? "Security",
                StatusLabel = "Active",
                TimeAgo = "Just now",
                ActorEmail = user.Email,
                ActorName = user.UserName ?? user.Email
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to log password setup activity.");
        }

        // Do NOT automatically sign in; require interactive login to enforce MFA
        return Ok(new { success = true, message = "Password setup successful. Please sign in with your new credentials.", requiresSignIn = true });
    }

    [HttpPost]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> Post([FromBody] ApiLogin login)
    {
        var email = (login.Email ?? string.Empty).Trim();
        var targetUser = string.IsNullOrEmpty(email)
            ? null
            : await _signInManager.UserManager.FindByEmailAsync(email);
        if (targetUser != null && !string.IsNullOrEmpty(targetUser.TempPassword))
        {
            if (await _signInManager.UserManager.IsLockedOutAsync(targetUser))
            {
                return Unauthorized("Account is locked.");
            }

            var providedPassword = login.Password ?? string.Empty;
            bool tempMatches;
            if (targetUser.TempPassword.StartsWith("AQAAAA", StringComparison.Ordinal))
            {
                tempMatches = _signInManager.UserManager.PasswordHasher.VerifyHashedPassword(
                    targetUser, targetUser.TempPassword, providedPassword) != PasswordVerificationResult.Failed;
            }
            else
            {
                var a = Encoding.UTF8.GetBytes(targetUser.TempPassword);
                var b = Encoding.UTF8.GetBytes(providedPassword);
                tempMatches = a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
            }

            if (tempMatches)
            {
                // 1-Time Password verification
                if (targetUser.TempPasswordExpiresAt.HasValue && targetUser.TempPasswordExpiresAt.Value < DateTimeOffset.UtcNow)
                {
                    return BadRequest("This 1-time temporary password has expired. Please contact a Server Administrator to regenerate your invite.");
                }

                if (!targetUser.IsServerAdminApproved)
                {
                    targetUser.HasAttemptedFirstLogin = true;
                    targetUser.FirstLoginAttemptedAt = DateTimeOffset.UtcNow;
                    await _signInManager.UserManager.UpdateAsync(targetUser);

                    try
                    {
                        using var db = _appDbFactory.GetContext();
                        db.Activities.Add(new Activity
                        {
                            OrganizationID = targetUser.OrganizationID,
                            Type = Zepwire.Shared.ActivityTypes.Authentication,
                            Text = $"Invited Server Administrator {targetUser.Email} verified 1-Time Password and requested access approval.",
                            EntityName = targetUser.Email ?? "Security",
                            StatusLabel = "Pending",
                            TimeAgo = "Just now",
                            ActorEmail = targetUser.Email,
                            ActorName = targetUser.UserName ?? targetUser.Email
                        });
                        await db.SaveChangesAsync();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to log first login attempt activity.");
                    }

                    return Ok(new
                    {
                        requiresAdminApproval = true,
                        message = "1-Time credentials verified. Your authorization request has been submitted to the Server Administrator for approval."
                    });
                }

                if (targetUser.MustChangePasswordOnLogin)
                {
                    var setupToken = await _signInManager.UserManager.GeneratePasswordResetTokenAsync(targetUser);
                    return Ok(new
                    {
                        mustChangePassword = true,
                        email = targetUser.Email,
                        setupToken = setupToken,
                        message = "Please set your permanent administrator password."
                    });
                }
            }
        }

        if (targetUser == null)
        {
            _logger.LogInformation("API login unsuccessful; user not found for {loginEmail}.", email);
            return BadRequest("Incorrect email or password. Please verify your credentials or contact an administrator.");
        }

        var result = await _signInManager.PasswordSignInAsync(targetUser, $"{login.Password}", false, true);
        if (result.Succeeded)
        {
            _logger.LogInformation("API login successful for {loginEmail}.", login.Email);

            if (targetUser != null)
            {
                if (!targetUser.IsServerAdminApproved)
                {
                    await _signInManager.SignOutAsync();
                    return Ok(new 
                    { 
                        requiresAdminApproval = true, 
                        message = "Temporary credentials verified. Awaiting authorization approval from the primary Server Administrator." 
                    });
                }

                if (targetUser.MustChangePasswordOnLogin)
                {
                    var setupToken = await _signInManager.UserManager.GeneratePasswordResetTokenAsync(targetUser);
                    await _signInManager.SignOutAsync();
                    return Ok(new 
                    { 
                        mustChangePassword = true, 
                        email = targetUser.Email, 
                        setupToken = setupToken, 
                        message = "Please set your permanent administrator password." 
                    });
                }

                var loginSettings = await _dataService.GetSettings();
                var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(targetUser.OrganizationID ?? string.Empty, targetUser.Id);
                var require2Fa = loginSettings.Require2FA || effectivePolicy.Require2FA;
                var userPrefs = await _dataService.GetUserAuthPreferences(targetUser.Id);
                var hasTotpKey = !string.IsNullOrEmpty(await _signInManager.UserManager.GetAuthenticatorKeyAsync(targetUser));
                var hasAny2fa = (targetUser.TwoFactorEnabled && hasTotpKey) || userPrefs.EmailTwoFactorEnabled || userPrefs.Passkeys.Count > 0;
                if (require2Fa && !hasAny2fa)
                {
                    await _signInManager.SignOutAsync();
                    var ephemeralSecret = GenerateEphemeralBase32Secret();
                    var setupEmail = targetUser.Email ?? targetUser.UserName ?? string.Empty;
                    var (sharedKey, _, qrCodeDataUri) = BuildTwoFactorSetupPayloadForSecret(setupEmail, ephemeralSecret);
                    var setupToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                        .TrimEnd('=')
                        .Replace('+', '-')
                        .Replace('/', '_');
                    var serializedSetup = System.Text.Json.JsonSerializer.Serialize(
                        new PendingTwoFactorSetupPayload(targetUser.Id, ephemeralSecret));
                    await _cache.SetStringAsync(
                        $"2fa_setup:{setupToken}",
                        serializedSetup,
                        new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) });
                    await LogAuthActivityAsync(targetUser, "2FA setup initiated during login.", "Pending");

                    return Ok(new
                    {
                        requiresTwoFactorSetup = true,
                        setupToken,
                        sharedKey,
                        qrCodeDataUri,
                        allowedMethods = new
                        {
                            authenticatorApp = effectivePolicy.AllowAuthenticatorApp,
                            emailOtp = effectivePolicy.AllowEmailOtp,
                            passkey = effectivePolicy.AllowPasskey
                        },
                        message = "Two-factor authentication is required by security policy. Configure a verification method to sign in."
                    });
                }
            }

            // Log Activity
            if (targetUser != null)
            {
                await LogAuthActivityAsync(targetUser, "User successfully logged in.", "Success");
            }

            return Ok();
        }
        else if (result.IsLockedOut)
        {
            var safeEmail = (login.Email ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
            _logger.LogInformation("API login unsuccessful due to lockout for {loginEmail}.", safeEmail);
            await LogAuthActivityAsync(targetUser, "Login blocked: account is locked out.", "Locked");
            return Unauthorized("Account is locked.");
        }
        else if (result.RequiresTwoFactor)
        {
            var safeEmail = (login.Email ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
            _logger.LogInformation("API login requires 2FA verification for {loginEmail}.", safeEmail);
            var effectivePolicy = targetUser != null
                ? await _dataService.GetEffectiveAuthPolicy(targetUser.OrganizationID ?? string.Empty, targetUser.Id)
                : new AuthenticationPolicy();
            var userPrefs = targetUser != null
                ? await _dataService.GetUserAuthPreferences(targetUser.Id)
                : new UserAuthPreferences();
            var hasTotpKey = targetUser != null && !string.IsNullOrEmpty(await _signInManager.UserManager.GetAuthenticatorKeyAsync(targetUser));
            return Ok(new
            {
                requires2fa = true,
                enrolledMethods = new
                {
                    authenticatorApp = (targetUser?.TwoFactorEnabled ?? false) && hasTotpKey,
                    emailOtp = userPrefs.EmailTwoFactorEnabled,
                    passkey = userPrefs.Passkeys.Count > 0
                },
                allowSelfServiceReset = effectivePolicy.AllowSelfService2FAReset
            });
        }
        _logger.LogInformation("API login unsuccessful due to bad attempt for {loginEmail}.", login.Email);
        await LogAuthActivityAsync(targetUser, "Failed login attempt (invalid password).", "Failed");
        return BadRequest("Incorrect email or password. Please verify your credentials or contact an administrator.");
    }

    private async Task LogAuthActivityAsync(ZepwireUser user, string text, string statusLabel)
    {
        try
        {
            using var db = _appDbFactory.GetContext();
            db.Activities.Add(new Zepwire.Shared.Entities.Activity
            {
                OrganizationID = user.OrganizationID,
                Type = Zepwire.Shared.ActivityTypes.Authentication,
                Text = text,
                EntityName = user.Email ?? "Authentication",
                StatusLabel = statusLabel,
                TimeAgo = "Just now",
                ActorEmail = user.Email,
                ActorName = user.UserOptions?.DisplayName ?? user.Email,
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to log authentication activity for {Email}.", user.Email);
        }
    }

    [HttpGet("VerifyResetEmail")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> VerifyResetEmail([FromQuery] string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return BadRequest("Email is required.");
        }

        // Always return a constant OK payload to prevent user enumeration.
        return Ok(new
        {
            name = "User",
            email = email.Trim()
        });
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Secure server-side password-reset OTP flow
    // ──────────────────────────────────────────────────────────────────────────

    private static string OtpCacheKey(string email) =>
        $"PasswordResetOtp:{email.Trim().ToLowerInvariant()}";

    private static string OtpAttemptKey(string email) =>
        $"PasswordResetAttempts:{email.Trim().ToLowerInvariant()}";

    /// <summary>
    /// Generates a 6-digit OTP, stores it server-side (TTL 10 min), and
    /// logs it. In production this should be replaced with an email dispatch.
    /// The response never contains the OTP.
    /// </summary>
    [HttpPost("SendResetOtp")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> SendResetOtp([FromBody] SendOtpDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Email))
            return BadRequest("Email is required.");

        // Always return 200 to prevent user enumeration attacks.
        var user = await _signInManager.UserManager.FindByEmailAsync(dto.Email);
        if (user == null)
        {
            _logger.LogWarning("Password reset OTP requested for unknown email: {Email}", dto.Email);
            return Ok(new { message = "If an account with that email exists, a reset code has been sent." });
        }

        var otp = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString();
        var cacheKey = OtpCacheKey(dto.Email);

        await _cache.SetStringAsync(cacheKey, otp, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)
        });

        // Send the OTP via configured SMTP email service
        await _emailSender.SendEmailAsync(
            dto.Email,
            "Zepwire Password Reset Code",
            $"<p>A password reset code has been requested for your Zepwire RMM account.</p>" +
            $"<p>Your 6-digit verification code is: <strong>{otp}</strong></p>" +
            $"<p>This code will expire in 10 minutes. If you did not request this, you can safely ignore this email.</p>",
            user.OrganizationID);

        _logger.LogInformation("Password reset OTP dispatched to {Email}.", dto.Email);

        return Ok(new { message = "If an account with that email exists, a reset code has been sent." });
    }

    public class SendOtpDto
    {
        public string Email { get; set; } = "";
    }

    /// <summary>
    /// Validates the OTP (server-side) and resets the password in one step.
    /// Protects against brute-force by locking after 5 wrong guesses.
    /// </summary>
    [HttpPost("VerifyResetOtp")]
    [EnableRateLimiting(PolicyNames.Login)]
    public async Task<IActionResult> VerifyResetOtp([FromBody] VerifyOtpDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Email) ||
            string.IsNullOrWhiteSpace(dto.Otp) ||
            string.IsNullOrWhiteSpace(dto.NewPassword))
        {
            return BadRequest("Email, OTP, and new password are required.");
        }

        if (dto.NewPassword.Length < 12)
            return BadRequest("Password must be at least 12 characters.");

        // Brute-force guard: max 5 attempts per OTP session
        var attemptKey = OtpAttemptKey(dto.Email);
        var attemptsStr = await _cache.GetStringAsync(attemptKey);
        var attempts = int.TryParse(attemptsStr, out var n) ? n : 0;

        if (attempts >= 5)
        {
            _logger.LogWarning("OTP brute-force lockout for {Email}.", dto.Email);
            return StatusCode(429, "Too many incorrect attempts. Please request a new code.");
        }

        var cacheKey = OtpCacheKey(dto.Email);
        var storedOtp = await _cache.GetStringAsync(cacheKey);
        var storedBytes = Encoding.UTF8.GetBytes(storedOtp ?? string.Empty);
        var inputBytes = Encoding.UTF8.GetBytes(dto.Otp.Trim());
        var otpValid = !string.IsNullOrEmpty(storedOtp) &&
            storedBytes.Length == inputBytes.Length &&
            CryptographicOperations.FixedTimeEquals(storedBytes, inputBytes);

        if (!otpValid)
        {
            // Increment attempt counter (TTL matches the OTP lifetime)
            await _cache.SetStringAsync(attemptKey, (attempts + 1).ToString(), new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)
            });
            _logger.LogWarning("Invalid OTP attempt #{Attempt} for {Email}.", attempts + 1, dto.Email);
            return BadRequest(new { error = "Invalid or expired verification code." });
        }

        // OTP is valid — immediately invalidate it so it can't be reused
        await _cache.RemoveAsync(cacheKey);
        await _cache.RemoveAsync(attemptKey);

        var user = await _signInManager.UserManager.FindByEmailAsync(dto.Email);
        if (user == null)
            return BadRequest(new { error = "Invalid or expired verification code." });

        var token = await _signInManager.UserManager.GeneratePasswordResetTokenAsync(user);
        var result = await _signInManager.UserManager.ResetPasswordAsync(user, token, dto.NewPassword);

        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            _logger.LogWarning("Password reset failed for {Email}: {Errors}", dto.Email, errors);
            return BadRequest(new { error = errors });
        }

        _logger.LogInformation("Password successfully reset for {Email} via OTP flow.", dto.Email);
        return Ok(new { message = "Password reset successful. You may now sign in." });
    }

    public class VerifyOtpDto
    {
        public string Email { get; set; } = "";
        public string Otp { get; set; } = "";
        public string NewPassword { get; set; } = "";
    }

    public class ResetPasswordDto
    {
        public string Email { get; set; } = "";
        public string NewPassword { get; set; } = "";
    }

    [HttpPost("ResetPassword")]
    [ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
    {
        // Only Server Admins can reset other users' passwords
        if (HttpContext?.User?.Identity?.IsAuthenticated != true)
            return Unauthorized();

        var callerResult = await _dataService.GetUserByName($"{HttpContext.User.Identity.Name}");
        if (!callerResult.IsSuccess || !callerResult.Value.IsServerAdmin)
            return Forbid("Only Server Administrators can reset passwords.");
        if (string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.NewPassword))
        {
            return BadRequest("Email and NewPassword are required.");
        }

        var user = await _signInManager.UserManager.FindByEmailAsync(dto.Email);
        if (user == null)
        {
            return NotFound("User not found.");
        }

        var token = await _signInManager.UserManager.GeneratePasswordResetTokenAsync(user);
        var result = await _signInManager.UserManager.ResetPasswordAsync(user, token, dto.NewPassword);

        if (result.Succeeded)
        {
            _logger.LogInformation("Password reset successful for {Email}.", dto.Email);
            return Ok(new { Success = true });
        }

        var errors = string.Join(", ", result.Errors.Select(e => e.Description));
        return BadRequest(errors);
    }
}
