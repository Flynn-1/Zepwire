using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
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
using Zepwire.Server.API;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Enums;
using Zepwire.Server.Hubs;
using Zepwire.Server.Models;
using Zepwire.Server.Services;
using Zepwire.Server.Tests.Mocks;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;
using Zepwire.Shared.Primitives;

namespace Zepwire.Server.Tests;

#pragma warning disable CS0618

[TestClass]
public class AdversarialChallengeTests
{
    private TestData _testData = null!;
    private UserManager<ZepwireUser> _userManager = null!;
    private SignInManager<ZepwireUser> _signInManager = null!;
    private IDataService _dataService = null!;
    private IAppDbFactory _appDbFactory = null!;

    // LoginController test fixtures
    private LoginController _loginController = null!;

    // SelfServiceAppsController test fixtures
    private Mock<ILogger<SelfServiceAppsController>> _selfServiceLoggerMock = null!;
    private HubContextFixture<AgentHub, IAgentHubClient> _agentHubFixture = null!;
    private Mock<IAgentHubSessionCache> _agentSessionCacheMock = null!;
    private Mock<IWebHostEnvironment> _envMock = null!;
    private Mock<IAuthService> _authServiceMock = null!;
    private SelfServiceAppsController _selfServiceController = null!;
    private DefaultHttpContext _selfServiceHttpContext = null!;

    // ViewerHub test fixtures
    private Mock<IRemoteControlSessionCache> _desktopSessionCacheMock = null!;
    private Mock<IDesktopStreamCache> _streamCacheMock = null!;
    private HubContextFixture<DesktopHub, IDesktopHubClient> _desktopHubFixture = null!;
    private Mock<ISessionRecordingSink> _recordingSinkMock = null!;
    private Mock<IExpiringTokenService> _expiringTokenServiceMock = null!;
    private Mock<ILogger<ViewerHub>> _viewerLoggerMock = null!;
    private ViewerHub _viewerHub = null!;
    private Mock<HubCallerContext> _viewerContextMock = null!;
    private Mock<IHubCallerClients<IViewerHubClient>> _viewerClientsMock = null!;
    private Mock<IViewerHubClient> _viewerCallerClientMock = null!;
    private Mock<IGroupManager> _viewerGroupManagerMock = null!;
    private Dictionary<object, object?> _viewerItems = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();

        _userManager = IoCActivator.ServiceProvider.GetRequiredService<UserManager<ZepwireUser>>();
        _signInManager = IoCActivator.ServiceProvider.GetRequiredService<SignInManager<ZepwireUser>>();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        _appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>();

        // 1. Initialize LoginController
        var desktopHubMock = new Mock<IHubContext<DesktopHub>>().Object;
        var viewerHubMock = new Mock<IHubContext<ViewerHub>>().Object;
        var rcCacheMock = new Mock<IRemoteControlSessionCache>().Object;
        var loginLoggerMock = new Mock<ILogger<LoginController>>().Object;
        var cacheMock = new Mock<IDistributedCache>().Object;
        var emailSenderMock = new Mock<IEmailSenderEx>().Object;

        _loginController = new LoginController(
            _signInManager,
            _dataService,
            desktopHubMock,
            rcCacheMock,
            viewerHubMock,
            loginLoggerMock,
            _appDbFactory,
            cacheMock,
            emailSenderMock)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        // 2. Initialize SelfServiceAppsController
        _selfServiceLoggerMock = new Mock<ILogger<SelfServiceAppsController>>();
        _agentHubFixture = new HubContextFixture<AgentHub, IAgentHubClient>();
        _agentSessionCacheMock = new Mock<IAgentHubSessionCache>();
        _envMock = new Mock<IWebHostEnvironment>();
        _authServiceMock = new Mock<IAuthService>();

        _selfServiceHttpContext = new DefaultHttpContext();
        _selfServiceHttpContext.Request.Scheme = "https";
        _selfServiceHttpContext.Request.Host = new HostString("rmm.example.com");

        _selfServiceController = new SelfServiceAppsController(
            _appDbFactory,
            _selfServiceLoggerMock.Object,
            _agentHubFixture.HubContextMock.Object,
            _agentSessionCacheMock.Object,
            _envMock.Object,
            _authServiceMock.Object,
            _dataService,
            new Mock<Microsoft.Extensions.Caching.Distributed.IDistributedCache>().Object,
            new Mock<ISelfServiceWorkflowService>().Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = _selfServiceHttpContext
            }
        };

        // 3. Initialize ViewerHub
        _desktopSessionCacheMock = new Mock<IRemoteControlSessionCache>();
        _streamCacheMock = new Mock<IDesktopStreamCache>();
        _desktopHubFixture = new HubContextFixture<DesktopHub, IDesktopHubClient>();
        _recordingSinkMock = new Mock<ISessionRecordingSink>();
        _expiringTokenServiceMock = new Mock<IExpiringTokenService>();
        _viewerLoggerMock = new Mock<ILogger<ViewerHub>>();

        _viewerHub = new ViewerHub(
            _desktopSessionCacheMock.Object,
            _streamCacheMock.Object,
            _agentHubFixture.HubContextMock.Object,
            _desktopHubFixture.HubContextMock.Object,
            _recordingSinkMock.Object,
            _dataService,
            _agentSessionCacheMock.Object,
            _expiringTokenServiceMock.Object,
            _viewerLoggerMock.Object,
            new TenantContext(),
            Mock.Of<Zepwire.Server.Services.IServerInstanceInfo>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelaySelectionService>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelayTokenMinter>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelayRegistryReader>());

        _viewerContextMock = new Mock<HubCallerContext>();
        _viewerItems = new Dictionary<object, object?>();
        var featuresMock = new Mock<Microsoft.AspNetCore.Http.Features.IFeatureCollection>();
        _viewerContextMock.Setup(c => c.Features).Returns(featuresMock.Object);
        _viewerContextMock.Setup(c => c.Items).Returns(_viewerItems);
        _viewerContextMock.Setup(c => c.ConnectionId).Returns("viewer-conn-adversarial-1");

        _viewerClientsMock = new Mock<IHubCallerClients<IViewerHubClient>>();
        _viewerCallerClientMock = new Mock<IViewerHubClient>();
        _viewerClientsMock.Setup(c => c.Caller).Returns(_viewerCallerClientMock.Object);
        _viewerClientsMock.Setup(c => c.Client(It.IsAny<string>())).Returns(_viewerCallerClientMock.Object);

        _viewerGroupManagerMock = new Mock<IGroupManager>();

        _viewerHub.Context = _viewerContextMock.Object;
        _viewerHub.Clients = _viewerClientsMock.Object;
        _viewerHub.Groups = _viewerGroupManagerMock.Object;
    }

    private void SetViewerAuthenticatedUser(ZepwireUser user)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Name, user.UserName ?? string.Empty)
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        _viewerContextMock.Setup(c => c.User).Returns(principal);
        _viewerContextMock.Setup(c => c.UserIdentifier).Returns(user.Id);
    }

    private void SetViewerUnauthenticatedUser()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity());
        _viewerContextMock.Setup(c => c.User).Returns(principal);
        _viewerContextMock.Setup(c => c.UserIdentifier).Returns((string?)null);
    }

    // =========================================================================
    // FINDING 1: LoginController Adversarial Challenges
    // =========================================================================

    [TestMethod]
    public async Task Login_CompleteAdminPasswordSetup_NullEmail_RejectsWithBadRequest()
    {
        var req = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = null!,
            SetupToken = "ValidLookingToken123",
            NewPassword = "NewComplexPassword123!"
        };

        var result = await _loginController.CompleteAdminPasswordSetup(req) as ObjectResult;
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.AreEqual("Email, setup token, and new password are required.", result.Value);
    }

    [TestMethod]
    public async Task Login_CompleteAdminPasswordSetup_WhitespaceOnlyEmail_RejectsWithBadRequest()
    {
        var req = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = "    \t\r\n   ",
            SetupToken = "ValidLookingToken123",
            NewPassword = "NewComplexPassword123!"
        };

        var result = await _loginController.CompleteAdminPasswordSetup(req) as ObjectResult;
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.AreEqual("Email, setup token, and new password are required.", result.Value);
    }

    [TestMethod]
    public async Task Login_CompleteAdminPasswordSetup_NullSetupToken_RejectsWithBadRequest()
    {
        var req = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = "admin@example.com",
            SetupToken = null!,
            NewPassword = "NewComplexPassword123!"
        };

        var result = await _loginController.CompleteAdminPasswordSetup(req) as ObjectResult;
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.AreEqual("Email, setup token, and new password are required.", result.Value);
    }

    [TestMethod]
    public async Task Login_CompleteAdminPasswordSetup_WhitespaceOnlySetupToken_RejectsWithBadRequest()
    {
        var req = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = "admin@example.com",
            SetupToken = " \t ",
            NewPassword = "NewComplexPassword123!"
        };

        var result = await _loginController.CompleteAdminPasswordSetup(req) as ObjectResult;
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.AreEqual("Email, setup token, and new password are required.", result.Value);
    }

    [TestMethod]
    public async Task Login_CompleteAdminPasswordSetup_NullOrWhitespaceNewPassword_RejectsWithBadRequest()
    {
        var req = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = "admin@example.com",
            SetupToken = "ValidToken123",
            NewPassword = "   "
        };

        var result = await _loginController.CompleteAdminPasswordSetup(req) as ObjectResult;
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.AreEqual("Email, setup token, and new password are required.", result.Value);
    }

    [TestMethod]
    public async Task Login_CompleteAdminPasswordSetup_NonExistentEmail_ReturnsUniformError()
    {
        var req = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = "ghost-admin-nonexistent@example.com",
            SetupToken = "AnyToken123",
            NewPassword = "NewComplexPassword123!"
        };

        var result = await _loginController.CompleteAdminPasswordSetup(req) as ObjectResult;
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        // Error message MUST match invalid token error to prevent enumeration oracle
        Assert.AreEqual("Invalid or expired setup token.", result.Value);
    }

    [TestMethod]
    public async Task Login_CompleteAdminPasswordSetup_InvalidToken_ReturnsUniformError()
    {
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.IsServerAdminApproved = true;
        await _userManager.UpdateAsync(user);

        var req = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = user.Email!,
            SetupToken = "ForgedMaliciousToken9999",
            NewPassword = "NewComplexPassword123!"
        };

        var result = await _loginController.CompleteAdminPasswordSetup(req) as ObjectResult;
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.AreEqual("Invalid or expired setup token.", result.Value);
    }

    [TestMethod]
    public async Task Login_CompleteAdminPasswordSetup_WhitespacePaddedInputs_TrimsProperlyAndSucceeds()
    {
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.IsServerAdminApproved = true;
        await _userManager.UpdateAsync(user);

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        Assert.IsFalse(string.IsNullOrWhiteSpace(token));

        var req = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = $"   {user.Email}   ",
            SetupToken = $"  {token}  ",
            NewPassword = "ValidTrimmedPassword123!"
        };

        var result = await _loginController.CompleteAdminPasswordSetup(req) as OkObjectResult;
        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status200OK, result.StatusCode);

        var updatedUser = await _userManager.FindByNameAsync(user.UserName!);
        Assert.IsNotNull(updatedUser);
        var passwordValid = await _userManager.CheckPasswordAsync(updatedUser, "ValidTrimmedPassword123!");
        Assert.IsTrue(passwordValid);
    }

    // =========================================================================
    // FINDING 2: SelfServiceAppsController Adversarial Challenges
    // =========================================================================

    [TestMethod]
    public async Task SelfService_InstallApp_WhitespaceDeviceId_ReturnsBadRequest()
    {
        var req = new SelfServiceInstallRequest
        {
            DeviceId = "   \t  ",
            AppId = "app-1"
        };

        var result = await _selfServiceController.InstallApp(req);
        Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
        var badReq = (BadRequestObjectResult)result;
        Assert.AreEqual("DeviceId is required.", badReq.Value);
    }

    [TestMethod]
    public async Task SelfService_InstallApp_MissingCatalogEntry_ReturnsNotFound()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var req = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = "non-existent-catalog-app-guid-12345"
        };

        var result = await _selfServiceController.InstallApp(req);
        Assert.IsInstanceOfType(result, typeof(NotFoundObjectResult));
        var notFound = (NotFoundObjectResult)result;
        Assert.AreEqual("Requested self-service application is not available in the catalog.", notFound.Value);
    }

    [TestMethod]
    public async Task SelfService_InstallApp_OfflineAgent_ReturnsNotFound()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var catalogApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "OfflineAgentApp",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "https://cdn.example.com/offline.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(catalogApp);
            await db.SaveChangesAsync();
        }

        string? connId = null;
        _agentSessionCacheMock
            .Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connId))
            .Returns(false);

        var req = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = catalogApp.ID
        };

        var result = await _selfServiceController.InstallApp(req);
        Assert.IsInstanceOfType(result, typeof(NotFoundObjectResult));
        var notFound = (NotFoundObjectResult)result;
        Assert.AreEqual("Agent is offline or not found.", notFound.Value);
    }

    [TestMethod]
    public async Task SelfService_InstallApp_WorkstationTimingSafety_ConstantTimeRejection()
    {
        // Challenge constant-time comparison when token differs by 1 byte vs many bytes
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Fail<ZepwireUser>("Unauthenticated"));

        var realSecretToken = "S3cr3tT0k3nF0rW0rkst4t10nV3r1f1c4t10n!";
        using (var db = _appDbFactory.GetContext())
        {
            var device = await db.Devices.FindAsync(_testData.Org1Device1.ID);
            Assert.IsNotNull(device);
            device.ServerVerificationToken = realSecretToken;
            await db.SaveChangesAsync();
        }

        // Test 1: Single byte difference at the very end
        _selfServiceHttpContext.Request.Headers["X-Device-Verification-Token"] = "S3cr3tT0k3nF0rW0rkst4t10nV3r1f1c4t10n?";

        var req = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            Name = "AnyApp"
        };

        var result1 = await _selfServiceController.InstallApp(req) as ObjectResult;
        Assert.IsNotNull(result1);
        Assert.AreEqual(StatusCodes.Status403Forbidden, result1.StatusCode);
        Assert.AreEqual("Invalid device verification credentials.", result1.Value);

        // Test 2: Different length / prefix mismatch
        _selfServiceHttpContext.Request.Headers["X-Device-Verification-Token"] = "TotallyDifferentToken";

        var result2 = await _selfServiceController.InstallApp(req) as ObjectResult;
        Assert.IsNotNull(result2);
        Assert.AreEqual(StatusCodes.Status403Forbidden, result2.StatusCode);
        Assert.AreEqual("Invalid device verification credentials.", result2.Value);

        // Confirm agent dispatch was never invoked
        _agentHubFixture.SingleClientProxyMock.Verify(
            c => c.InstallSelfServiceApp(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task SelfService_InstallApp_GlobalCatalogApp_SucceedsForTenantDevice()
    {
        // Global catalog app (OrganizationID == null) must be available to devices of any tenant
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var globalApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "GlobalSharedTool",
            OrganizationID = null, // Global
            DownloadUrl = "https://cdn.example.com/globaltool.exe",
            SHA256Hash = "1234567890abcdef1234567890abcdef1234567890abcdef1234567890abcdef"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(globalApp);
            await db.SaveChangesAsync();
        }

        string? connId = "agent-global-conn";
        _agentSessionCacheMock
            .Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connId))
            .Returns(true);

        var req = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = globalApp.ID
        };

        var result = await _selfServiceController.InstallApp(req);
        Assert.IsInstanceOfType(result, typeof(OkObjectResult));

        _agentHubFixture.SingleClientProxyMock.Verify(
            c => c.InstallSelfServiceApp(globalApp.Name, globalApp.DownloadUrl, globalApp.SHA256Hash),
            Times.Once);
    }

    [TestMethod]
    public async Task SelfService_UninstallApp_OfflineAgent_ReturnsNotFound()
    {
        _authServiceMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var app = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "AppForOfflineUninstall",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "https://cdn.example.com/app.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899",
            UninstallPath = @"C:\Program Files\App\uninstall.exe"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(app);
            await db.SaveChangesAsync();
        }

        string? connId = null;
        _agentSessionCacheMock
            .Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connId))
            .Returns(false);

        var req = new SelfServiceUninstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = app.ID
        };

        var result = await _selfServiceController.UninstallApp(req);
        Assert.IsInstanceOfType(result, typeof(NotFoundObjectResult));
        var notFound = (NotFoundObjectResult)result;
        Assert.AreEqual("Agent is offline or not found.", notFound.Value);
    }

    // =========================================================================
    // FINDING 3: ViewerHub Unauthenticated and Unauthorized Rejections
    // =========================================================================

    [TestMethod]
    public async Task ViewerHub_SendScreenCast_Unauthenticated_ReturnsFail()
    {
        SetViewerUnauthenticatedUser();
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID,
            AccessKey = "ValidKey",
            Mode = RemoteControlMode.Unattended
        };
        _desktopSessionCacheMock.Setup(c => c.TryGetValue("s1", out session)).Returns(true);

        var res = await _viewerHub.SendScreenCastRequestToDevice("s1", "ValidKey", "Anon");
        Assert.IsFalse(res.IsSuccess);
        Assert.AreEqual("Authentication is required to view this session.", res.Reason);
    }

    [TestMethod]
    public async Task ViewerHub_LaunchDiagnosticTool_Unauthenticated_ReturnsFail()
    {
        SetViewerUnauthenticatedUser();
        _viewerItems["SessionInfo"] = new RemoteControlSession { DeviceId = _testData.Org1Device1.ID };

        var res = await _viewerHub.LaunchDiagnosticTool("TaskMgr", false);
        Assert.IsFalse(res.IsSuccess);
        Assert.AreEqual("Access denied to target device.", res.Reason);
    }

    [TestMethod]
    public async Task ViewerHub_LaunchDiagnosticTool_NullDeviceId_ReturnsFail()
    {
        SetViewerAuthenticatedUser(_testData.Org1Admin2);
        _viewerItems["SessionInfo"] = new RemoteControlSession { DeviceId = null! };

        var res = await _viewerHub.LaunchDiagnosticTool("TaskMgr", false);
        Assert.IsFalse(res.IsSuccess);
        Assert.AreEqual("Access denied to target device.", res.Reason);
    }

    [TestMethod]
    public async Task ViewerHub_RebootDevice_Unauthenticated_ReturnsFail()
    {
        SetViewerUnauthenticatedUser();
        _viewerItems["SessionInfo"] = new RemoteControlSession { DeviceId = _testData.Org1Device1.ID };

        var res = await _viewerHub.RebootDevice();
        Assert.IsFalse(res.IsSuccess);
        Assert.AreEqual("Access denied to target device.", res.Reason);
    }

    [TestMethod]
    public async Task ViewerHub_RebootDevice_NullDeviceId_ReturnsFail()
    {
        SetViewerAuthenticatedUser(_testData.Org1Admin2);
        _viewerItems["SessionInfo"] = new RemoteControlSession { DeviceId = "" };

        var res = await _viewerHub.RebootDevice();
        Assert.IsFalse(res.IsSuccess);
        Assert.AreEqual("Access denied to target device.", res.Reason);
    }

    [TestMethod]
    public async Task ViewerHub_InvokeCtrlAltDel_Unauthenticated_RejectsSilentlyWithoutDispatch()
    {
        SetViewerUnauthenticatedUser();
        _viewerItems["SessionInfo"] = new RemoteControlSession { DeviceId = _testData.Org1Device1.ID };

        await _viewerHub.InvokeCtrlAltDel();

        _agentHubFixture.SingleClientProxyMock.Verify(a => a.InvokeCtrlAltDel(), Times.Never);
    }

    [TestMethod]
    public async Task ViewerHub_InvokeCtrlAltDel_NullDeviceId_RejectsSilentlyWithoutDispatch()
    {
        SetViewerAuthenticatedUser(_testData.Org1Admin2);
        _viewerItems["SessionInfo"] = new RemoteControlSession { DeviceId = "   " };

        await _viewerHub.InvokeCtrlAltDel();

        _agentHubFixture.SingleClientProxyMock.Verify(a => a.InvokeCtrlAltDel(), Times.Never);
    }

    [TestMethod]
    public async Task ViewerHub_ChangeWindowsSession_Unauthenticated_ReturnsFail()
    {
        SetViewerUnauthenticatedUser();
        _viewerItems["SessionInfo"] = new RemoteControlSession { DeviceId = _testData.Org1Device1.ID };

        var res = await _viewerHub.ChangeWindowsSession(1);
        Assert.IsFalse(res.IsSuccess);
        Assert.AreEqual("Access denied to target device.", res.Reason);
    }

    [TestMethod]
    public async Task ViewerHub_ExecuteCommandOnAgent_Unauthenticated_OutputsAuthRequiredError()
    {
        SetViewerUnauthenticatedUser();

        await _viewerHub.ExecuteCommandOnAgent(_testData.Org1Device1.ID, ScriptingShell.WinPS, "whoami");

        _viewerCallerClientMock.Verify(
            c => c.TerminalOutput(It.Is<string>(s => s.Contains("Authentication required")), "text-danger"),
            Times.Once);

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.ExecuteCommand(It.IsAny<ScriptingShell>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ViewerHub_JoinTerminalSession_Unauthenticated_OutputsAccessDenied()
    {
        SetViewerUnauthenticatedUser();

        await _viewerHub.JoinTerminalSession(_testData.Org1Device1.ID);

        _viewerCallerClientMock.Verify(
            c => c.TerminalOutput(It.Is<string>(s => s.Contains("Access denied")), "text-danger"),
            Times.Once);

        _viewerGroupManagerMock.Verify(
            g => g.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), default),
            Times.Never);
    }

    [TestMethod]
    public async Task ViewerHub_StartInteractiveTerminal_Unauthenticated_OutputsAccessDenied()
    {
        SetViewerUnauthenticatedUser();

        await _viewerHub.StartInteractiveTerminal(_testData.Org1Device1.ID, "powershell");

        _viewerCallerClientMock.Verify(
            c => c.TerminalDataReceived(It.Is<string>(s => s.Contains("Access denied"))),
            Times.Once);

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.StartInteractiveTerminal(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ViewerHub_SendTerminalInput_Unauthenticated_OutputsAccessDenied()
    {
        SetViewerUnauthenticatedUser();

        await _viewerHub.SendTerminalInput(_testData.Org1Device1.ID, "sess-123", "input-base64");

        _viewerCallerClientMock.Verify(
            c => c.TerminalDataReceived(It.Is<string>(s => s.Contains("Access denied"))),
            Times.Once);

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.SendTerminalInput(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ViewerHub_StopInteractiveTerminal_Unauthenticated_DoesNotDispatch()
    {
        SetViewerUnauthenticatedUser();

        await _viewerHub.StopInteractiveTerminal(_testData.Org1Device1.ID, "sess-123");

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.StopInteractiveTerminal(It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ViewerHub_ResizeTerminal_Unauthenticated_DoesNotDispatch()
    {
        SetViewerUnauthenticatedUser();

        await _viewerHub.ResizeTerminal(_testData.Org1Device1.ID, "sess-123", 80, 24);

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.ResizeTerminal(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public async Task ViewerHub_WakeDevice_Unauthenticated_ReturnsUnauthorized()
    {
        SetViewerUnauthenticatedUser();

        var res = await _viewerHub.WakeDevice(_testData.Org1Device1.ID);

        Assert.IsFalse(res.IsSuccess);
        Assert.AreEqual("Unauthorized.", res.Reason);
    }

    [TestMethod]
    public async Task ViewerHub_TransferFileFromBrowserToAgent_Unauthenticated_ReturnsFalse()
    {
        SetViewerUnauthenticatedUser();

        var res = await _viewerHub.TransferFileFromBrowserToAgent(
            _testData.Org1Device1.ID,
            "transfer-123",
            new[] { "file-1" });

        Assert.IsFalse(res);
    }

    [TestMethod]
    public async Task ViewerHub_UninstallAgents_Unauthenticated_DoesNotDispatch()
    {
        SetViewerUnauthenticatedUser();

        await _viewerHub.UninstallAgents(new[] { _testData.Org1Device1.ID });

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.UninstallAgent(),
            Times.Never);
    }
}
