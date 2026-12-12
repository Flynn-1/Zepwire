using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Server.API;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Zepwire.Server.Tests;

#pragma warning disable CS0618 // Type or member is obsolete

[TestClass]
public class LoginControllerTests
{
    private TestData _testData = null!;
    private LoginController _controller = null!;
    private UserManager<ZepwireUser> _userManager = null!;
    private Mock<IEmailSenderEx> _emailSenderMock = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();

        _userManager = IoCActivator.ServiceProvider.GetRequiredService<UserManager<ZepwireUser>>();
        var signInManager = IoCActivator.ServiceProvider.GetRequiredService<SignInManager<ZepwireUser>>();
        var dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        var desktopHub = new Mock<IHubContext<DesktopHub>>().Object;
        var viewerHub = new Mock<IHubContext<ViewerHub>>().Object;
        var rcCache = new Mock<IRemoteControlSessionCache>().Object;
        var logger = new Mock<ILogger<LoginController>>().Object;
        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>();
        var cache = new Mock<IDistributedCache>().Object;
        _emailSenderMock = new Mock<IEmailSenderEx>();
        _emailSenderMock
            .Setup(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
            .ReturnsAsync(true);

        _controller = new LoginController(signInManager, dataService, desktopHub, rcCache, viewerHub, logger, appDbFactory, cache, _emailSenderMock.Object);
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
    }

    [TestMethod]
    public async Task ResetPassword_Unauthenticated_ReturnsUnauthorized()
    {
        // Act
        var result = await _controller.ResetPassword(new LoginController.ResetPasswordDto
        {
            Email = _testData.Org1Admin1.UserName!,
            NewPassword = "NewPassword123!"
        });

        // Assert
        Assert.IsInstanceOfType(result, typeof(UnauthorizedResult));
    }

    [TestMethod]
    public async Task ResetPassword_NonAdmin_ReturnsForbid()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity(new Claim[]
        {
            new Claim(ClaimTypes.Name, _testData.Org2Admin1.UserName!)
        }, "mock"));

        _controller.ControllerContext.HttpContext.User = user;

        // Act
        var result = await _controller.ResetPassword(new LoginController.ResetPasswordDto
        {
            Email = _testData.Org1Admin1.UserName!,
            NewPassword = "NewPassword123!"
        });

        // Assert
        Assert.IsInstanceOfType(result, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task VerifyResetEmail_NonexistentUser_Returns200()
    {
        // Act
        var result = await _controller.VerifyResetEmail("nonexistent@test.com") as OkObjectResult;

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(200, result.StatusCode);

        var jsonProp = result.Value?.GetType().GetProperty("name");
        var nameValue = jsonProp?.GetValue(result.Value, null) as string;

        Assert.AreEqual("User", nameValue, "Should return generic name for nonexistent user.");
    }

    // F-09: existing and nonexistent emails must be indistinguishable.
    [TestMethod]
    public async Task VerifyResetEmail_ExistingAndNonexistentUsers_AreIndistinguishable()
    {
        var existing = await _controller.VerifyResetEmail(_testData.Org1Admin1.UserName!) as OkObjectResult;
        var nonexistent = await _controller.VerifyResetEmail("definitely-not-an-account@test.com") as OkObjectResult;

        Assert.IsNotNull(existing);
        Assert.IsNotNull(nonexistent);
        Assert.AreEqual(existing!.StatusCode, nonexistent!.StatusCode);

        var existingName = existing.Value?.GetType().GetProperty("name")?.GetValue(existing.Value) as string;
        var nonexistentName = nonexistent.Value?.GetType().GetProperty("name")?.GetValue(nonexistent.Value) as string;
        Assert.AreEqual(existingName, nonexistentName, "VerifyResetEmail must not leak whether an account exists (F-09).");
        Assert.AreEqual("User", existingName);
    }

    [TestMethod]
    public async Task Register_WhenPublicRegistrationDisabled_ReturnsBadRequest()
    {
        // Arrange — public registration must be off by default.
        var dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        var settings = await dataService.GetSettings();
        settings.AllowPublicRegistration = false;
        await dataService.SaveSettings(settings);

        var request = new LoginController.PublicRegisterRequest
        {
            Email = "newuser@test.com",
            Password = "Password123!",
            Name = "New User"
        };

        // Act
        var result = await _controller.Register(request);

        // Assert
        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult), "Registration must be rejected when AllowPublicRegistration is disabled.");
    }

    [TestMethod]
    public async Task Register_WhenEnabled_DoesNotCreateServerAdmin()
    {
        // Arrange
        var dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        var settings = await dataService.GetSettings();
        settings.AllowPublicRegistration = true;
        await dataService.SaveSettings(settings);

        var request = new LoginController.PublicRegisterRequest
        {
            Email = "operator@test.com",
            Password = "Password123!",
            Name = "Operator",
            Role = "System Administrator" // attacker-supplied claim must be ignored
        };

        // Act
        var result = await _controller.Register(request);

        // Assert
        Assert.IsInstanceOfType(result, typeof(OkObjectResult));

        var created = await _userManager.FindByEmailAsync("operator@test.com");
        Assert.IsNotNull(created, "User should be created when registration is enabled.");
        Assert.IsFalse(created.IsServerAdmin, "Self-registration must never grant server-admin privileges.");
        Assert.IsFalse(created.IsAdministrator, "Self-registration must never grant administrator privileges.");
        // P0-2: public registration must not auto-confirm the email address.
        Assert.IsFalse(created.EmailConfirmed, "Public registration must not auto-confirm the email address.");
    }

    [TestMethod]
    public async Task ConfirmEmail_ValidToken_ConfirmsEmail()
    {
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.EmailConfirmed = false;
        await _userManager.UpdateAsync(user);

        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        var encoded = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token));

        var result = await _controller.ConfirmEmail(new LoginController.ConfirmEmailRequest
        {
            Email = user.Email!,
            Token = encoded
        }) as OkObjectResult;

        Assert.IsNotNull(result);
        var updated = await _userManager.FindByNameAsync(user.UserName!);
        Assert.IsTrue(updated!.EmailConfirmed);
    }

    [TestMethod]
    public async Task ConfirmEmail_InvalidToken_ReturnsBadRequest()
    {
        var result = await _controller.ConfirmEmail(new LoginController.ConfirmEmailRequest
        {
            Email = _testData.Org1Admin1.UserName!,
            Token = "not-a-valid-token"
        }) as ObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
    }

    // FU5: resend must be indistinguishable for unknown/confirmed/unconfirmed.
    [TestMethod]
    public async Task ResendConfirmation_UnknownEmail_ReturnsGenericSuccessAndSendsNothing()
    {
        var result = await _controller.ResendConfirmation(new LoginController.ResendConfirmationRequest
        {
            Email = "definitely-not-an-account@test.com"
        }) as OkObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(200, result.StatusCode);
        var message = result.Value?.GetType().GetProperty("Message")?.GetValue(result.Value) as string;
        Assert.AreEqual("If an unconfirmed account exists for that email address, a confirmation email has been sent.", message);
        _emailSenderMock.Verify(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public async Task ResendConfirmation_UnconfirmedUser_SendsEmailAndReturnsSameGenericMessage()
    {
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.EmailConfirmed = false;
        await _userManager.UpdateAsync(user);

        var result = await _controller.ResendConfirmation(new LoginController.ResendConfirmationRequest
        {
            Email = user.Email!
        }) as OkObjectResult;

        Assert.IsNotNull(result);
        var message = result.Value?.GetType().GetProperty("Message")?.GetValue(result.Value) as string;
        Assert.AreEqual("If an unconfirmed account exists for that email address, a confirmation email has been sent.", message);
        _emailSenderMock.Verify(e => e.SendEmailAsync(user.Email!, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Once);
    }

    [TestMethod]
    public async Task ResendConfirmation_AlreadyConfirmedUser_SendsNothing()
    {
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.EmailConfirmed = true;
        await _userManager.UpdateAsync(user);

        var result = await _controller.ResendConfirmation(new LoginController.ResendConfirmationRequest
        {
            Email = user.Email!
        }) as OkObjectResult;

        Assert.IsNotNull(result);
        _emailSenderMock.Verify(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public async Task AdminConfirmEmail_ServerAdmin_ConfirmsUser()
    {
        // Org1Admin1 is a server admin in TestData. Target Org1Admin1 itself
        // (Org1Admin2 is created via DataService.CreateUser, not Identity).
        var target = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(target);
        target.Email = target.UserName;
        target.EmailConfirmed = false;
        await _userManager.UpdateAsync(target);

        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity(new Claim[] { new Claim(ClaimTypes.Name, _testData.Org1Admin1.UserName!) }, "mock"));

        var result = await _controller.AdminConfirmEmail(new LoginController.AdminConfirmEmailRequest
        {
            Email = target.Email!
        }) as OkObjectResult;

        Assert.IsNotNull(result);
        var updated = await _userManager.FindByNameAsync(target.UserName!);
        Assert.IsTrue(updated!.EmailConfirmed);
    }

    [TestMethod]
    public async Task AdminConfirmEmail_NonAdmin_Returns403()
    {
        // Org2Admin1 is not a server admin in TestData.
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity(new Claim[] { new Claim(ClaimTypes.Name, _testData.Org2Admin1.UserName!) }, "mock"));

        var result = await _controller.AdminConfirmEmail(new LoginController.AdminConfirmEmailRequest
        {
            Email = _testData.Org1Admin1.UserName!
        }) as ObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status403Forbidden, result.StatusCode);
    }

    [TestMethod]
    public async Task AdminConfirmEmail_UnknownUser_Returns404ForServerAdmin()
    {
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity(new Claim[] { new Claim(ClaimTypes.Name, _testData.Org1Admin1.UserName!) }, "mock"));

        var result = await _controller.AdminConfirmEmail(new LoginController.AdminConfirmEmailRequest
        {
            Email = "definitely-not-an-account@test.com"
        }) as ObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status404NotFound, result.StatusCode);
    }

    [TestMethod]
    public async Task TwoFactorDisable_PasswordOnly_WhenTwoFactorEnabled_ReturnsBadRequest()
    {
        // Arrange: user with 2FA enabled; global + org Require2FA off so the
        // policy block does not mask the password-only rejection.
        var dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        var settings = await dataService.GetSettings();
        settings.Require2FA = false;
        await dataService.SaveSettings(settings);
        await dataService.SaveOrganizationConfig(_testData.Org1Id, new Zepwire.Shared.Models.OrganizationConfig { Require2FA = false });

        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        Assert.IsTrue(user.TwoFactorEnabled);

        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity(new Claim[] { new Claim(ClaimTypes.Name, user.UserName!) }, "mock"));

        // Act: correct password but no authenticator code.
        var result = await _controller.TwoFactorDisable(new LoginController.TwoFactorDisableDto
        {
            Password = "Password123!"
        }) as ObjectResult;

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.IsTrue(result.Value!.ToString()!.Contains("authenticator verification code is required"));
    }

    [TestMethod]
    public async Task CompleteAdminPasswordSetup_MissingSetupToken_ReturnsBadRequest()
    {
        var request = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = _testData.Org1Admin1.Email!,
            SetupToken = "",
            NewPassword = "NewComplexPassword123!"
        };

        var result = await _controller.CompleteAdminPasswordSetup(request) as ObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.IsTrue(result.Value!.ToString()!.Contains("Email, setup token, and new password are required."));
    }

    [TestMethod]
    public async Task CompleteAdminPasswordSetup_InvalidSetupToken_ReturnsBadRequest()
    {
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.IsServerAdminApproved = true;
        await _userManager.UpdateAsync(user);

        var request = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = user.Email!,
            SetupToken = "InvalidBogusToken12345",
            NewPassword = "AttackerPassword123!"
        };

        var result = await _controller.CompleteAdminPasswordSetup(request) as ObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.AreEqual("Invalid or expired setup token.", result.Value);
    }

    [TestMethod]
    public async Task CompleteAdminPasswordSetup_ValidSetupToken_SucceedsAndRequiresSignIn()
    {
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.IsServerAdminApproved = true;
        await _userManager.UpdateAsync(user);

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        Assert.IsFalse(string.IsNullOrWhiteSpace(token));

        var request = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = user.Email!,
            SetupToken = token,
            NewPassword = "NewValidComplexPassword123!"
        };

        var actionResult = await _controller.CompleteAdminPasswordSetup(request);
        var okResult = actionResult as OkObjectResult;

        Assert.IsNotNull(okResult);
        Assert.AreEqual(StatusCodes.Status200OK, okResult.StatusCode);

        var responseData = okResult.Value;
        Assert.IsNotNull(responseData);
        var requiresSignInProp = responseData.GetType().GetProperty("requiresSignIn")?.GetValue(responseData);
        Assert.AreEqual(true, requiresSignInProp);

        var updatedUser = await _userManager.FindByNameAsync(user.UserName!);
        Assert.IsNotNull(updatedUser);
        Assert.IsTrue(updatedUser.EmailConfirmed);
        Assert.IsFalse(updatedUser.MustChangePasswordOnLogin);
        Assert.IsNull(updatedUser.TempPassword);
        Assert.IsNull(updatedUser.TempPasswordExpiresAt);

        var passwordCheck = await _userManager.CheckPasswordAsync(updatedUser, "NewValidComplexPassword123!");
        Assert.IsTrue(passwordCheck, "User password must be successfully updated to new password.");
    }
}
