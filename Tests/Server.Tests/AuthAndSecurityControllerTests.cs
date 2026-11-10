// Suppress CS0618: LoginController is marked [Obsolete] (kept for legacy support
// only). Tests exercise its public-registration gate for security coverage.
#pragma warning disable CS0618

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Threading.Tasks;
using Zepwire.Server.API;
using static Zepwire.Server.API.LoginController;
using Zepwire.Server.Models;
using Zepwire.Server.Services;

namespace Zepwire.Server.Tests;

[TestClass]
public class AuthAndSecurityControllerTests
{
    private Mock<IDataService> _dataService = null!;
    private Mock<ILogger<LoginController>> _loginLogger = null!;
    private Mock<IDistributedCache> _distributedCache = null!;

    [TestInitialize]
    public void Setup()
    {
        _dataService = new Mock<IDataService>();
        _loginLogger = new Mock<ILogger<LoginController>>();
        _distributedCache = new Mock<IDistributedCache>();
    }

    [TestMethod]
    public async Task Register_WhenPublicRegistrationDisabled_ReturnsBadRequest()
    {
        var settings = new SettingsModel { AllowPublicRegistration = false };
        _dataService.Setup(s => s.GetSettings()).ReturnsAsync(settings);

        var controller = new LoginController(
            null!, // signInManager
            _dataService.Object,
            null!, // casterHubContext
            null!, // remoteControlSessionCache
            null!, // viewerHubContext
            _loginLogger.Object,
            null!, // appDbFactory
            _distributedCache.Object,
            null!) // emailSender
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var request = new PublicRegisterRequest
        {
            Email = "attacker@example.com",
            Password = "Password123!",
            Name = "MaliciousUser"
        };

        var result = await controller.Register(request);

        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        var badRequest = (BadRequestObjectResult)result;
        Assert.IsTrue(badRequest.Value?.ToString()?.Contains("disabled") == true);
    }

    [TestMethod]
    public void ExpiringTokenService_GeneratedToken_ValidatesSuccessfullyBeforeExpiration()
    {
        var service = new ExpiringTokenService(_distributedCache.Object);
        var expiration = DateTimeOffset.Now.AddMinutes(5);

        var bytes = System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(expiration));
        _distributedCache.Setup(c => c.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync(bytes);

        var isValid = service.TryGetExpiration("dummy-token", out var tokenExpiration);

        Assert.IsTrue(isValid, "Fresh token before expiration must yield an expiration.");
        Assert.IsTrue(tokenExpiration > DateTimeOffset.Now, "Expiration must be in the future.");
    }

    [TestMethod]
    public void ExpiringTokenService_ExpiredToken_FailsValidation()
    {
        var service = new ExpiringTokenService(_distributedCache.Object);

        _distributedCache.Setup(c => c.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        var isValid = service.TryGetExpiration("nonexistent-token", out _);

        Assert.IsFalse(isValid, "Expired or missing token must fail TryGetExpiration.");
    }
}
