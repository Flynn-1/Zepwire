using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Hosting;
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
public class AdversarialSecurityChallengeTests
{
    private TestData _testData = null!;
    private UserManager<ZepwireUser> _userManager = null!;
    private SignInManager<ZepwireUser> _signInManager = null!;
    private IAppDbFactory _appDbFactory = null!;
    private IDataService _dataService = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();

        _userManager = IoCActivator.ServiceProvider.GetRequiredService<UserManager<ZepwireUser>>();
        _signInManager = IoCActivator.ServiceProvider.GetRequiredService<SignInManager<ZepwireUser>>();
        _appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
    }

    #region Finding 1: LoginController Setup Token Adversarial Challenges

    private LoginController CreateLoginController()
    {
        var desktopHub = new Mock<IHubContext<DesktopHub>>().Object;
        var viewerHub = new Mock<IHubContext<ViewerHub>>().Object;
        var rcCache = new Mock<IRemoteControlSessionCache>().Object;
        var logger = new Mock<ILogger<LoginController>>().Object;
        var cache = new Mock<IDistributedCache>().Object;
        var emailSender = new Mock<IEmailSenderEx>().Object;

        var controller = new LoginController(
            _signInManager,
            _dataService,
            desktopHub,
            rcCache,
            viewerHub,
            logger,
            _appDbFactory,
            cache,
            emailSender);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        return controller;
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("   ")]
    [DataRow("\t\n")]
    [DataRow("\r\n\t ")]
    public async Task Finding1_SetupToken_WhitespaceAndNullVariations_RejectedWithBadRequest(string? setupToken)
    {
        var controller = CreateLoginController();

        var request = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = _testData.Org1Admin1.Email!,
            SetupToken = setupToken!,
            NewPassword = "ComplexPassword123!"
        };

        var result = await controller.CompleteAdminPasswordSetup(request) as ObjectResult;

        Assert.IsNotNull(result, $"SetupToken '{setupToken}' must produce an ObjectResult.");
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.IsTrue(result.Value!.ToString()!.Contains("Email, setup token, and new password are required."));
    }

    [TestMethod]
    public async Task Finding1_SetupToken_NonExistentEmail_ReturnsUniformErrorPreventingOracle()
    {
        var controller = CreateLoginController();

        var request = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = "completely_nonexistent_admin@targetorg.com",
            SetupToken = "FakeToken12345",
            NewPassword = "ComplexPassword123!"
        };

        var result = await controller.CompleteAdminPasswordSetup(request) as ObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.AreEqual("Invalid or expired setup token.", result.Value);
    }

    [TestMethod]
    public async Task Finding1_SetupToken_UnapprovedAdmin_RejectsWithApprovalNotice()
    {
        var controller = CreateLoginController();
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.IsServerAdminApproved = false; // Disapprove admin
        await _userManager.UpdateAsync(user);

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);

        var request = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = user.Email!,
            SetupToken = token,
            NewPassword = "ComplexPassword123!"
        };

        var result = await controller.CompleteAdminPasswordSetup(request) as ObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.IsTrue(result.Value!.ToString()!.Contains("Account is awaiting approval by an existing Server Administrator."));
    }

    [TestMethod]
    public async Task Finding1_SetupToken_ReplayAttack_SecondAttemptWithSameTokenFails()
    {
        var controller = CreateLoginController();
        var user = await _userManager.FindByNameAsync(_testData.Org1Admin1.UserName!);
        Assert.IsNotNull(user);
        user.Email = user.UserName;
        user.IsServerAdminApproved = true;
        await _userManager.UpdateAsync(user);

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);

        var request1 = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = user.Email!,
            SetupToken = token,
            NewPassword = "FirstValidPassword123!"
        };

        // First attempt succeeds
        var result1 = await controller.CompleteAdminPasswordSetup(request1) as OkObjectResult;
        Assert.IsNotNull(result1);
        Assert.AreEqual(StatusCodes.Status200OK, result1.StatusCode);

        // Replay attempt with same token MUST be rejected
        var request2 = new LoginController.CompleteAdminPasswordSetupRequest
        {
            Email = user.Email!,
            SetupToken = token,
            NewPassword = "AttackerReplayPassword456!"
        };

        var result2 = await controller.CompleteAdminPasswordSetup(request2) as ObjectResult;
        Assert.IsNotNull(result2);
        Assert.AreEqual(StatusCodes.Status400BadRequest, result2.StatusCode);
        Assert.AreEqual("Invalid or expired setup token.", result2.Value);
    }

    #endregion

    #region Finding 2: SelfServiceAppsController Adversarial Challenges

    private (SelfServiceAppsController Controller,
             HubContextFixture<AgentHub, IAgentHubClient> HubFixture,
             Mock<IAgentHubSessionCache> AgentCacheMock,
             Mock<IAuthService> AuthMock) CreateSelfServiceController(DefaultHttpContext httpContext)
    {
        var loggerMock = new Mock<ILogger<SelfServiceAppsController>>();
        var hubFixture = new HubContextFixture<AgentHub, IAgentHubClient>();
        var agentCacheMock = new Mock<IAgentHubSessionCache>();
        var envMock = new Mock<IWebHostEnvironment>();
        var authMock = new Mock<IAuthService>();

        var controller = new SelfServiceAppsController(
            _appDbFactory,
            loggerMock.Object,
            hubFixture.HubContextMock.Object,
            agentCacheMock.Object,
            envMock.Object,
            authMock.Object,
            _dataService,
            new Mock<IDistributedCache>().Object,
            new Mock<ISelfServiceWorkflowService>().Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            }
        };

        return (controller, hubFixture, agentCacheMock, authMock);
    }

    [TestMethod]
    public async Task Finding2_InstallApp_CrossTenantTechnicianWithValidDeviceToken_CannotBypassRBAC()
    {
        // Attack scenario: Technician belongs to Org1, attempts to access device in Org2.
        // Even if technician presents the Org2 device's valid X-Device-Verification-Token,
        // technician authentication must take precedence and reject with 403 Forbidden.
        var httpContext = new DefaultHttpContext();
        var validToken = "Org2SecretVerificationToken999";

        using (var db = _appDbFactory.GetContext())
        {
            var org2Device = await db.Devices.FindAsync(_testData.Org2Device1.ID);
            Assert.IsNotNull(org2Device);
            org2Device.ServerVerificationToken = validToken;
            await db.SaveChangesAsync();
        }

        httpContext.Request.Headers["X-Device-Verification-Token"] = validToken;

        var (controller, _, _, authMock) = CreateSelfServiceController(httpContext);
        // Authenticated as Org1 Admin
        authMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org2Device1.ID,
            Name = "AnyApp"
        };

        var result = await controller.InstallApp(request) as ObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual(StatusCodes.Status403Forbidden, result.StatusCode);
        Assert.AreEqual("Access denied to target device.", result.Value);
    }

    [TestMethod]
    public async Task Finding2_InstallApp_AppInDifferentOrgRequestedByName_ReturnsNotFound()
    {
        // Attack scenario: Org2 has a private app named "ConfidentialTool".
        // Org1 technician requests install on Org1 device specifying Name = "ConfidentialTool".
        // The lookup filter must prevent returning the Org2 application.
        var httpContext = new DefaultHttpContext();
        var (controller, _, _, authMock) = CreateSelfServiceController(httpContext);
        authMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var org2PrivateApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "ConfidentialTool",
            OrganizationID = _testData.Org2Id,
            DownloadUrl = "https://example.com/confidential.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(org2PrivateApp);
            await db.SaveChangesAsync();
        }

        var request = new SelfServiceInstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            Name = "ConfidentialTool"
        };

        var result = await controller.InstallApp(request) as NotFoundObjectResult;

        Assert.IsNotNull(result);
        Assert.AreEqual("Requested self-service application is not available in the catalog.", result.Value);
    }

    [TestMethod]
    public async Task Finding2_UninstallApp_ClientSuppliedPayloadInjection_StrictlyDispatchesCatalogMetadata()
    {
        // Attack scenario: Attacker supplies dangerous command-line arguments in UninstallRequest.
        // Controller must ignore request parameters and dispatch strictly catalog parameters.
        var httpContext = new DefaultHttpContext();
        var (controller, hubFixture, agentCacheMock, authMock) = CreateSelfServiceController(httpContext);
        authMock.Setup(a => a.GetUser()).ReturnsAsync(Result.Ok(_testData.Org1Admin2));

        var catalogApp = new SelfServiceApp
        {
            ID = Guid.NewGuid().ToString(),
            Name = "CatalogTool",
            OrganizationID = _testData.Org1Id,
            DownloadUrl = "https://example.com/tool.exe",
            SHA256Hash = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899",
            UninstallPath = @"C:\SafeApps\uninstall.exe",
            UninstallArguments = "--clean"
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.SelfServiceApps.AddAsync(catalogApp);
            await db.SaveChangesAsync();
        }

        string? connId = "agent-conn-adversarial";
        agentCacheMock.Setup(s => s.TryGetConnectionId(_testData.Org1Device1.ID, out connId)).Returns(true);

        var request = new SelfServiceUninstallRequest
        {
            DeviceId = _testData.Org1Device1.ID,
            AppId = catalogApp.ID,
            UninstallPath = @"..\..\..\Windows\System32\cmd.exe",
            UninstallArguments = @"/c del /f /q C:\Windows"
        };

        var result = await controller.UninstallApp(request) as OkObjectResult;

        Assert.IsNotNull(result);
        hubFixture.SingleClientProxyMock.Verify(
            c => c.UninstallSelfServiceApp("CatalogTool", @"C:\SafeApps\uninstall.exe", "--clean"),
            Times.Once);

        hubFixture.SingleClientProxyMock.Verify(
            c => c.UninstallSelfServiceApp(It.IsAny<string>(), It.Is<string>(p => p.Contains("cmd.exe")), It.IsAny<string>()),
            Times.Never);
    }

    #endregion

    #region Finding 3: ViewerHub Adversarial Challenges

    private (ViewerHub Hub,
             Mock<HubCallerContext> ContextMock,
             Mock<IViewerHubClient> CallerClientMock,
             HubContextFixture<AgentHub, IAgentHubClient> AgentHubFixture,
             HubContextFixture<DesktopHub, IDesktopHubClient> DesktopHubFixture,
             Mock<IRemoteControlSessionCache> DesktopSessionCacheMock,
             Dictionary<object, object?> Items) CreateViewerHub()
    {
        var desktopSessionCacheMock = new Mock<IRemoteControlSessionCache>();
        var streamCacheMock = new Mock<IDesktopStreamCache>();
        var agentHubFixture = new HubContextFixture<AgentHub, IAgentHubClient>();
        var desktopHubFixture = new HubContextFixture<DesktopHub, IDesktopHubClient>();
        var recordingSinkMock = new Mock<ISessionRecordingSink>();
        var agentSessionCacheMock = new Mock<IAgentHubSessionCache>();
        var expiringTokenServiceMock = new Mock<IExpiringTokenService>();
        var loggerMock = new Mock<ILogger<ViewerHub>>();

        var hub = new ViewerHub(
            desktopSessionCacheMock.Object,
            streamCacheMock.Object,
            agentHubFixture.HubContextMock.Object,
            desktopHubFixture.HubContextMock.Object,
            recordingSinkMock.Object,
            _dataService,
            agentSessionCacheMock.Object,
            expiringTokenServiceMock.Object,
            loggerMock.Object,
            new TenantContext(),
            Mock.Of<Zepwire.Server.Services.IServerInstanceInfo>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelaySelectionService>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelayTokenMinter>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelayRegistryReader>());

        var contextMock = new Mock<HubCallerContext>();
        var items = new Dictionary<object, object?>();
        var featuresMock = new Mock<Microsoft.AspNetCore.Http.Features.IFeatureCollection>();
        contextMock.Setup(c => c.Features).Returns(featuresMock.Object);
        contextMock.Setup(c => c.Items).Returns(items);
        contextMock.Setup(c => c.ConnectionId).Returns("viewer-test-conn");

        var clientsMock = new Mock<IHubCallerClients<IViewerHubClient>>();
        var callerClientMock = new Mock<IViewerHubClient>();
        clientsMock.Setup(c => c.Caller).Returns(callerClientMock.Object);
        clientsMock.Setup(c => c.Client(It.IsAny<string>())).Returns(callerClientMock.Object);

        var groupManagerMock = new Mock<IGroupManager>();

        hub.Context = contextMock.Object;
        hub.Clients = clientsMock.Object;
        hub.Groups = groupManagerMock.Object;

        return (hub, contextMock, callerClientMock, agentHubFixture, desktopHubFixture, desktopSessionCacheMock, items);
    }

    private void SetAuthUser(Mock<HubCallerContext> contextMock, ZepwireUser user)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Name, user.UserName ?? string.Empty)
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        contextMock.Setup(c => c.User).Returns(principal);
        contextMock.Setup(c => c.UserIdentifier).Returns(user.Id);
    }

    private void SetUnauthUser(Mock<HubCallerContext> contextMock)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity());
        contextMock.Setup(c => c.User).Returns(principal);
        contextMock.Setup(c => c.UserIdentifier).Returns((string?)null);
    }

    [TestMethod]
    public async Task Finding3_ViewerHub_NullOrEmptyDeviceIdInSession_SafelyRejectedWithoutCrashing()
    {
        // Adversarial scenario: Tampered SessionInfo has null or empty DeviceId.
        // Methods must handle this gracefully without throwing NullReferenceException.
        var (hub, contextMock, _, _, _, _, items) = CreateViewerHub();
        SetAuthUser(contextMock, _testData.Org1Admin2);

        var sessionWithNullDevice = new RemoteControlSession
        {
            DeviceId = null!
        };
        items["SessionInfo"] = sessionWithNullDevice;

        var diagResult = await hub.LaunchDiagnosticTool("TaskMgr");
        Assert.IsFalse(diagResult.IsSuccess);
        Assert.AreEqual("Access denied to target device.", diagResult.Reason);

        var rebootResult = await hub.RebootDevice();
        Assert.IsFalse(rebootResult.IsSuccess);
        Assert.AreEqual("Access denied to target device.", rebootResult.Reason);

        var sessionResult = await hub.ChangeWindowsSession(1);
        Assert.IsFalse(sessionResult.IsSuccess);
        Assert.AreEqual("Access denied to target device.", sessionResult.Reason);
    }

    [TestMethod]
    public async Task Finding3_ViewerHub_TerminalMethods_UnauthenticatedCallers_RejectedWithAccessDenied()
    {
        var (hub, contextMock, callerClientMock, agentHubFixture, _, _, _) = CreateViewerHub();
        SetUnauthUser(contextMock);

        // 1. StartInteractiveTerminal
        await hub.StartInteractiveTerminal(_testData.Org1Device1.ID, "powershell");
        callerClientMock.Verify(
            c => c.TerminalDataReceived(It.Is<string>(msg => msg.Contains("Access denied"))),
            Times.Once);
        agentHubFixture.SingleClientProxyMock.Verify(
            a => a.StartInteractiveTerminal(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);

        // 2. JoinTerminalSession
        await hub.JoinTerminalSession(_testData.Org1Device1.ID);
        callerClientMock.Verify(
            c => c.TerminalOutput(It.Is<string>(msg => msg.Contains("Access denied")), "text-danger"),
            Times.Once);

        // 3. SendTerminalInput
        await hub.SendTerminalInput(_testData.Org1Device1.ID, "sess-1", "dGVzdA==");
        callerClientMock.Verify(
            c => c.TerminalDataReceived(It.Is<string>(msg => msg.Contains("Access denied"))),
            Times.Exactly(2));
        agentHubFixture.SingleClientProxyMock.Verify(
            a => a.SendTerminalInput(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task Finding3_ViewerHub_L1Technician_StartInteractiveTerminal_ExecutionDenied()
    {
        var (hub, contextMock, callerClientMock, agentHubFixture, _, _, _) = CreateViewerHub();

        // Create L1 Technician in Org1
        var l1User = new ZepwireUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "l1tech@org1.local",
            OrganizationID = _testData.Org1Id,
            IsL1Technician = true
        };

        using (var db = _appDbFactory.GetContext())
        {
            await db.Users.AddAsync(l1User);
            await db.SaveChangesAsync();
        }

        SetAuthUser(contextMock, l1User);

        await hub.StartInteractiveTerminal(_testData.Org1Device1.ID, "cmd");

        callerClientMock.Verify(
            c => c.TerminalDataReceived(It.Is<string>(msg => msg.Contains("Execution denied. L1 Technicians are restricted"))),
            Times.Once);

        agentHubFixture.SingleClientProxyMock.Verify(
            a => a.StartInteractiveTerminal(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    #endregion
}
