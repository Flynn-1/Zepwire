using Bitbound.SimpleMessenger;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Zepwire.Server.API;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Server.Tests.Mocks;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Services;

namespace Zepwire.Server.Tests;

[TestClass]
public class SecurityHardeningTests
{
    private TestData _testData = null!;
    private IDataService _dataService = null!;
    private IAppDbFactory _appDbFactory = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        _appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _testData.ClearData();
    }

    private static ClaimsPrincipal CreateUserPrincipal(ZepwireUser user)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.Name, user.UserName ?? string.Empty),
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim("OrganizationID", user.OrganizationID ?? string.Empty)
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    [TestMethod]
    public void SecretProtectionService_ProtectsIdempotentlyAndVerifiesSignedTokens()
    {
        var dp = DataProtectionProvider.Create("Zepwire.SecurityTests");
        var protector = new SecretProtectionService(dp, _appDbFactory);

        const string secret = "super-sensitive-smtp-password";
        var cipher = protector.Protect(secret);
        Assert.IsNotNull(cipher);
        Assert.IsTrue(cipher!.StartsWith("enc:v1:", StringComparison.Ordinal));
        Assert.AreNotEqual(secret, cipher);

        // Idempotent when called twice
        var cipher2 = protector.Protect(cipher);
        Assert.AreEqual(cipher, cipher2);
        Assert.AreEqual(secret, protector.Unprotect(cipher));

        // Derived subkeys are deterministic per purpose and distinct across purposes
        var k1 = protector.DeriveSubkey("zepwire:p2p:org:1");
        var k2 = protector.DeriveSubkey("zepwire:p2p:org:1");
        var k3 = protector.DeriveSubkey("zepwire:p2p:org:2");
        CollectionAssert.AreEqual(k1, k2);
        Assert.IsFalse(k1.SequenceEqual(k3));

        // Signed token verification fails on tampering
        var signed = protector.SignToken("mdm:org1");
        Assert.IsTrue(protector.TryVerifySignedToken(signed, out var decoded));
        Assert.AreEqual("mdm:org1", decoded);
        Assert.IsFalse(protector.TryVerifySignedToken(signed + "tamper", out _));
    }

    // F-10: a DB-backed SecretProtectionService must fail closed when the
    // persisted master key cannot be loaded/created, never silently falling
    // back to a per-process ephemeral key.
    [TestMethod]
    public void SecretProtectionService_DbFailure_FailsClosed()
    {
        var dp = DataProtectionProvider.Create("Zepwire.SecurityTests.F10");
        var throwingFactory = new Mock<Zepwire.Server.Data.IAppDbFactory>();
        throwingFactory
            .Setup(f => f.GetContext())
            .Throws(new InvalidOperationException("simulated database outage"));

        var protector = new SecretProtectionService(dp, throwingFactory.Object);

        Assert.ThrowsExactly<InvalidOperationException>(() => protector.Protect("secret"));
    }

    [TestMethod]
    public async Task SafeOutboundHttpValidator_BlocksLoopbackPrivateLinkLocalAndNonHttp()
    {
        var blockedUrls = new[]
        {
            "http://127.0.0.1/webhook",
            "http://169.254.169.254/latest/meta-data/",
            "http://10.0.0.5:8080/hook",
            "http://172.16.0.1/hook",
            "http://192.168.1.1/hook",
            "http://[::1]/hook",
            "http://localhost:5000/api",
            "http://metadata.google.internal/computeMetadata/v1/",
            "https://user:pass@1.1.1.1/hook",
            "ftp://1.1.1.1/file"
        };

        foreach (var url in blockedUrls)
        {
            var (isValid, _, _) = await SafeOutboundHttpValidator.ValidateUrlAsync(url);
            Assert.IsFalse(isValid, $"Expected SSRF validator to block URL: {url}");
        }

        var (okPublic, err, parsed) = await SafeOutboundHttpValidator.ValidateUrlAsync("https://1.1.1.1/webhook", requireHttps: true);
        Assert.IsTrue(okPublic, $"Expected public HTTPS IP to succeed, got error: {err}");
        Assert.IsNotNull(parsed);
    }

    [TestMethod]
    public async Task OrganizationManagement_SetDefault_RejectsNonServerAdmin()
    {
        var userManager = IoCActivator.ServiceProvider.GetRequiredService<UserManager<ZepwireUser>>();
        var signInManager = IoCActivator.ServiceProvider.GetRequiredService<SignInManager<ZepwireUser>>();
        var controller = new OrganizationManagementController(
            userManager,
            signInManager,
            _dataService,
            new Mock<IEmailSenderEx>().Object,
            new Mock<IAgentHubSessionCache>().Object,
            new HubContextFixture<AgentHub, IAgentHubClient>().HubContextMock.Object,
            new Mock<IUpgradeService>().Object,
            new Mock<ILogger<OrganizationManagementController>>().Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = CreateUserPrincipal(_testData.Org1Admin2)
                }
            }
        };
        controller.Request.Headers["OrganizationID"] = _testData.Org1Id;

        var result = await controller.SetDefault(true);
        Assert.IsInstanceOfType(result, typeof(ObjectResult));
        Assert.AreEqual(StatusCodes.Status403Forbidden, ((ObjectResult)result).StatusCode);
    }

    [TestMethod]
    public async Task OrganizationManagement_DeleteSelfAccount_DeletesOnlyCallerAndPreservesOrganization()
    {
        var userManager = IoCActivator.ServiceProvider.GetRequiredService<UserManager<ZepwireUser>>();
        var signInManager = IoCActivator.ServiceProvider.GetRequiredService<SignInManager<ZepwireUser>>();
        var revocation = new Mock<ISessionRevocationService>();

        var tempUser = new ZepwireUser
        {
            UserName = $"selfdelete_{Guid.NewGuid():N}@test.com",
            Email = $"selfdelete_{Guid.NewGuid():N}@test.com",
            OrganizationID = _testData.Org1Id,
            UserOptions = new ZepwireUserOptions()
        };
        var createRes = await userManager.CreateAsync(tempUser);
        Assert.IsTrue(createRes.Succeeded);

        var controller = new OrganizationManagementController(
            userManager,
            signInManager,
            _dataService,
            new Mock<IEmailSenderEx>().Object,
            new Mock<IAgentHubSessionCache>().Object,
            new HubContextFixture<AgentHub, IAgentHubClient>().HubContextMock.Object,
            new Mock<IUpgradeService>().Object,
            new Mock<ILogger<OrganizationManagementController>>().Object,
            revocation.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = CreateUserPrincipal(tempUser)
                }
            }
        };

        var authServiceMock = new Mock<Microsoft.AspNetCore.Authentication.IAuthenticationService>();
        var spMock = new Mock<IServiceProvider>();
        spMock.Setup(s => s.GetService(typeof(Microsoft.AspNetCore.Authentication.IAuthenticationService)))
            .Returns(authServiceMock.Object);
        controller.HttpContext.RequestServices = spMock.Object;
        controller.Request.Headers["OrganizationID"] = _testData.Org1Id;
        signInManager.Context = controller.HttpContext;

        var result = await controller.DeleteSelfAccount();
        Assert.IsInstanceOfType(result, typeof(OkObjectResult));

        Assert.IsNull(await userManager.FindByIdAsync(tempUser.Id));
        var orgCheck = await _dataService.GetOrganizationById(_testData.Org1Id);
        Assert.IsTrue(orgCheck.IsSuccess);
        revocation.Verify(r => r.RevokeUserSessionsAsync(tempUser.Id), Times.Once);
    }

    [TestMethod]
    public async Task SelfServiceAppsController_UnauthenticatedRequestsWithoutDeviceToken_AreRejected()
    {
        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.GetUser()).ReturnsAsync(Shared.Primitives.Result.Fail<ZepwireUser>("Unauthenticated"));

        var controller = new SelfServiceAppsController(
            _appDbFactory,
            new Mock<ILogger<SelfServiceAppsController>>().Object,
            new HubContextFixture<AgentHub, IAgentHubClient>().HubContextMock.Object,
            new Mock<IAgentHubSessionCache>().Object,
            new Mock<IWebHostEnvironment>().Object,
            authMock.Object,
            _dataService,
            new Mock<IDistributedCache>().Object,
            new Mock<ISelfServiceWorkflowService>().Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var getRes = await controller.Get(deviceId: _testData.Org1Device1.ID);
        Assert.IsInstanceOfType(getRes.Result, typeof(UnauthorizedObjectResult));

        var installRes = await controller.InstallApp(new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            Name = "AnyApp"
        });
        Assert.IsInstanceOfType(installRes, typeof(ObjectResult));
        Assert.AreEqual(StatusCodes.Status403Forbidden, ((ObjectResult)installRes).StatusCode);

        var progressRes = await controller.GetProgress(_testData.Org1Device1.ID, "AnyApp");
        Assert.IsInstanceOfType(progressRes, typeof(UnauthorizedResult));
    }

    [TestMethod]
    public async Task TenantOrgControllers_RejectCrossTenantOrgIdRouteParameters()
    {
        using var db = _appDbFactory.GetContext();

        var patchController = new PatchController(
            db,
            new HubContextFixture<AgentHub, IAgentHubClient>().HubContextMock.Object,
            new Mock<IAgentHubSessionCache>().Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        patchController.Request.Headers["OrganizationID"] = _testData.Org1Id;
        Assert.IsInstanceOfType(await patchController.GetPatches(_testData.Org2Id), typeof(ForbidResult));

        var remediationController = new RemediationController(db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        remediationController.Request.Headers["OrganizationID"] = _testData.Org1Id;
        Assert.IsInstanceOfType(await remediationController.GetPolicies(_testData.Org2Id), typeof(ForbidResult));

        var webhookController = new WebhookController(db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        webhookController.Request.Headers["OrganizationID"] = _testData.Org1Id;
        Assert.IsInstanceOfType(await webhookController.GetWebhooks(_testData.Org2Id), typeof(ForbidResult));

        var ssrfResult = await webhookController.CreateWebhook(_testData.Org1Id, new WebhookEndpoint
        {
            Name = "SSRF",
            Url = "http://169.254.169.254/latest/meta-data/"
        });
        Assert.IsInstanceOfType(ssrfResult, typeof(BadRequestObjectResult));
    }

    [TestMethod]
    public async Task MdmController_CheckInAndServerCheck_RejectUnauthenticatedRequests()
    {
        var mdmService = new MdmService(new Mock<ILogger<MdmService>>().Object);
        var controller = new MdmController(
            _appDbFactory,
            new Mock<IAuthService>().Object,
            mdmService,
            new Mock<ILogger<MdmController>>().Object,
            new HubContextFixture<AgentHub, IAgentHubClient>().HubContextMock.Object,
            new Mock<IAgentHubSessionCache>().Object,
            new Mock<IExpiringTokenService>().Object,
            new Mock<IDistributedCache>().Object,
            _dataService)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var plist = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict><key>MessageType</key><string>Authenticate</string><key>UDID</key><string>UDID-ROGUE-1</string></dict></plist>";
        controller.HttpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(plist));
        var checkInRes = await controller.CheckIn();
        Assert.IsInstanceOfType(checkInRes, typeof(UnauthorizedResult));

        var statusPlist = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict><key>Status</key><string>Idle</string><key>UDID</key><string>UDID-ROGUE-1</string></dict></plist>";
        controller.HttpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(statusPlist));
        var serverRes = await controller.ServerCheck();
        Assert.IsInstanceOfType(serverRes, typeof(UnauthorizedResult));
    }

    [TestMethod]
    public async Task AgentHub_UnauthenticatedHeartbeatIgnored_AndVerifyServerChallengeUsesHmac()
    {
        var sessionCacheMock = new Mock<IAgentHubSessionCache>();
        var hub = new AgentHub(
            _dataService,
            sessionCacheMock.Object,
            new Mock<IHubContext<ViewerHub>>().Object,
            new Mock<ICircuitManager>().Object,
            new Mock<IExpiringTokenService>().Object,
            new Mock<IRemoteControlSessionCache>().Object,
            new Mock<IMessenger>().Object,
            new Mock<IServiceScopeFactory>().Object,
            new Mock<IDistributedCache>().Object,
            new Mock<ILogger<AgentHub>>().Object);

        var contextMock = new Mock<HubCallerContext>();
        var items = new Dictionary<object, object?>();
        contextMock.Setup(c => c.Items).Returns(items);
        contextMock.Setup(c => c.ConnectionId).Returns("conn-1");
        hub.Context = contextMock.Object;

        var hijacked = new DeviceClientDto
        {
            ID = _testData.Org1Device1.ID,
            OrganizationID = _testData.Org1Id
        };
        await hub.DeviceHeartbeat(hijacked);
        sessionCacheMock.Verify(s => s.AddOrUpdateByConnectionId(It.IsAny<string>(), It.IsAny<Device>()), Times.Never);

        _testData.Org1Device1.ServerVerificationToken = "secret-device-token-abc";
        items["Device"] = _testData.Org1Device1;
        var digest = hub.VerifyServerChallenge("nonce-123");
        Assert.AreNotEqual("secret-device-token-abc", digest);

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("secret-device-token-abc"));
        var expected = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes("zepwire-server-verify:nonce-123"))).ToLowerInvariant();
        Assert.AreEqual(expected, digest);
    }

    [TestMethod]
    public async Task ClientDownloadsController_NonGuidOrganizationId_ReturnsBadRequest()
    {
        var controller = new ClientDownloadsController(
            new Mock<IWebHostEnvironment>().Object,
            new Mock<IEmbeddedServerDataProvider>().Object,
            _dataService,
            new Mock<ILogger<ClientDownloadsController>>().Object,
            new Mock<IMsiPatcherService>().Object,
            new Mock<Zepwire.Server.Data.IAppDbFactory>().Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.GetInstaller("WindowsInstaller", "bad-org'; rm -rf / #");
        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
    }

    [TestMethod]
    public void Updater_ExtractZipWithBackup_BlocksZipSlipTraversal()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"zepwire_zipslip_{Guid.NewGuid():N}");
        var extractDir = Path.Combine(tempRoot, "extract");
        var zipPath = Path.Combine(tempRoot, "malicious.zip");
        Directory.CreateDirectory(extractDir);

        try
        {
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("../escaped_evil.txt");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("pwned");
            }

            Assert.ThrowsExactly<InvalidDataException>(() =>
                global::Updater.Program.ExtractZipWithBackup(zipPath, extractDir));
            Assert.IsFalse(File.Exists(Path.Combine(tempRoot, "escaped_evil.txt")));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, true);
            }
        }
    }
}
