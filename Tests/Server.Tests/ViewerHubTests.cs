using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Server.Enums;
using Zepwire.Server.Hubs;
using Zepwire.Server.Models;
using Zepwire.Server.Services;
using Zepwire.Server.Tests.Mocks;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Models;

namespace Zepwire.Server.Tests;

[TestClass]
public class ViewerHubTests
{
    private TestData _testData = null!;
    private IDataService _dataService = null!;
    private Mock<IRemoteControlSessionCache> _desktopSessionCacheMock = null!;
    private Mock<IDesktopStreamCache> _streamCacheMock = null!;
    private HubContextFixture<AgentHub, IAgentHubClient> _agentHubFixture = null!;
    private HubContextFixture<DesktopHub, IDesktopHubClient> _desktopHubFixture = null!;
    private Mock<ISessionRecordingSink> _recordingSinkMock = null!;
    private Mock<IAgentHubSessionCache> _agentSessionCacheMock = null!;
    private Mock<IExpiringTokenService> _expiringTokenServiceMock = null!;
    private Mock<ILogger<ViewerHub>> _loggerMock = null!;
    private ViewerHub _hub = null!;
    private Mock<HubCallerContext> _contextMock = null!;
    private Mock<IHubCallerClients<IViewerHubClient>> _clientsMock = null!;
    private Mock<IViewerHubClient> _callerClientMock = null!;
    private Mock<IGroupManager> _groupManagerMock = null!;
    private Dictionary<object, object?> _items = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();

        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        _desktopSessionCacheMock = new Mock<IRemoteControlSessionCache>();
        _streamCacheMock = new Mock<IDesktopStreamCache>();
        _agentHubFixture = new HubContextFixture<AgentHub, IAgentHubClient>();
        _desktopHubFixture = new HubContextFixture<DesktopHub, IDesktopHubClient>();
        _recordingSinkMock = new Mock<ISessionRecordingSink>();
        _agentSessionCacheMock = new Mock<IAgentHubSessionCache>();
        _expiringTokenServiceMock = new Mock<IExpiringTokenService>();
        _loggerMock = new Mock<ILogger<ViewerHub>>();

        _hub = new ViewerHub(
            _desktopSessionCacheMock.Object,
            _streamCacheMock.Object,
            _agentHubFixture.HubContextMock.Object,
            _desktopHubFixture.HubContextMock.Object,
            _recordingSinkMock.Object,
            _dataService,
            _agentSessionCacheMock.Object,
            _expiringTokenServiceMock.Object,
            _loggerMock.Object,
            new TenantContext(),
            Mock.Of<Zepwire.Server.Services.IServerInstanceInfo>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelaySelectionService>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelayTokenMinter>(),
            Mock.Of<Zepwire.Server.Services.Relay.IRelayRegistryReader>());

        _contextMock = new Mock<HubCallerContext>();
        _items = new Dictionary<object, object?>();
        var featuresMock = new Mock<Microsoft.AspNetCore.Http.Features.IFeatureCollection>();
        _contextMock.Setup(c => c.Features).Returns(featuresMock.Object);
        _contextMock.Setup(c => c.Items).Returns(_items);
        _contextMock.Setup(c => c.ConnectionId).Returns("viewer-conn-1");

        _clientsMock = new Mock<IHubCallerClients<IViewerHubClient>>();
        _callerClientMock = new Mock<IViewerHubClient>();
        _clientsMock.Setup(c => c.Caller).Returns(_callerClientMock.Object);
        _clientsMock.Setup(c => c.Client(It.IsAny<string>())).Returns(_callerClientMock.Object);

        _groupManagerMock = new Mock<IGroupManager>();

        _hub.Context = _contextMock.Object;
        _hub.Clients = _clientsMock.Object;
        _hub.Groups = _groupManagerMock.Object;
    }

    private void SetAuthenticatedUser(ZepwireUser user)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Name, user.UserName ?? string.Empty)
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        _contextMock.Setup(c => c.User).Returns(principal);
        _contextMock.Setup(c => c.UserIdentifier).Returns(user.Id);
    }

    private void SetUnauthenticatedUser()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity());
        _contextMock.Setup(c => c.User).Returns(principal);
        _contextMock.Setup(c => c.UserIdentifier).Returns((string?)null);
    }

    [TestMethod]
    public async Task SendScreenCastRequestToDevice_EmptySessionId_ReturnsFail()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);

        var result = await _hub.SendScreenCastRequestToDevice("", "key123", "Technician");

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Session ID cannot be empty.", result.Reason);
    }

    [TestMethod]
    public async Task SendScreenCastRequestToDevice_SessionNotFound_ReturnsFail()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        RemoteControlSession? session = null;
        _desktopSessionCacheMock
            .Setup(c => c.TryGetValue("unknown-session", out session))
            .Returns(false);

        var result = await _hub.SendScreenCastRequestToDevice("unknown-session", "key123", "Technician");

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Session ID not found.", result.Reason);
    }

    [TestMethod]
    public async Task SendScreenCastRequestToDevice_InvalidAccessKey_ReturnsFail()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID,
            AccessKey = "CorrectAccessKey123",
            Mode = RemoteControlMode.Unattended
        };
        _desktopSessionCacheMock
            .Setup(c => c.TryGetValue("session-1", out session))
            .Returns(true);

        var result = await _hub.SendScreenCastRequestToDevice("session-1", "WrongAccessKey", "Technician");

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Authorization failed.", result.Reason);
    }

    [TestMethod]
    public async Task SendScreenCastRequestToDevice_Unauthenticated_ReturnsFail()
    {
        SetUnauthenticatedUser();
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID,
            AccessKey = "ValidKey123",
            Mode = RemoteControlMode.Unattended
        };
        _desktopSessionCacheMock
            .Setup(c => c.TryGetValue("session-1", out session))
            .Returns(true);

        var result = await _hub.SendScreenCastRequestToDevice("session-1", "ValidKey123", "Technician");

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Authentication is required to view this session.", result.Reason);
    }

    [TestMethod]
    public async Task SendScreenCastRequestToDevice_UnauthorizedDevice_ReturnsFail()
    {
        // Org1 technician attempting to access session for Org2 device
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org2Device1.ID,
            AccessKey = "ValidKey123",
            Mode = RemoteControlMode.Unattended
        };
        _desktopSessionCacheMock
            .Setup(c => c.TryGetValue("session-1", out session))
            .Returns(true);

        var result = await _hub.SendScreenCastRequestToDevice("session-1", "ValidKey123", "Technician");

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Access denied to target device.", result.Reason);
    }

    [TestMethod]
    public async Task SendScreenCastRequestToDevice_AuthorizedTechnician_Succeeds()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID,
            AccessKey = "ValidKey123",
            Mode = RemoteControlMode.Unattended,
            DesktopConnectionId = "desktop-conn-1",
            RequireConsent = false
        };
        _desktopSessionCacheMock
            .Setup(c => c.TryGetValue("session-1", out session))
            .Returns(true);

        var result = await _hub.SendScreenCastRequestToDevice("session-1", "ValidKey123", "Technician");

        Assert.IsTrue(result.IsSuccess);
        _desktopHubFixture.SingleClientProxyMock.Verify(
            d => d.GetScreenCast("viewer-conn-1", "Technician", session.NotifyUserOnStart, session.StreamId),
            Times.Once);
    }

    [TestMethod]
    public async Task LaunchDiagnosticTool_Unauthenticated_ReturnsFail()
    {
        SetUnauthenticatedUser();
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID
        };
        _items["SessionInfo"] = session;

        var result = await _hub.LaunchDiagnosticTool("TaskMgr");

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Access denied to target device.", result.Reason);
    }

    [TestMethod]
    public async Task LaunchDiagnosticTool_UnauthorizedDevice_ReturnsFail()
    {
        // Org1 technician attempting to launch diagnostics on Org2 device
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org2Device1.ID
        };
        _items["SessionInfo"] = session;

        var result = await _hub.LaunchDiagnosticTool("EventVwr");

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Access denied to target device.", result.Reason);
    }

    [TestMethod]
    public async Task LaunchDiagnosticTool_Authorized_Succeeds()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID,
            DesktopConnectionId = "desktop-conn-tool"
        };
        _items["SessionInfo"] = session;

        var result = await _hub.LaunchDiagnosticTool("PowerShell", true);

        Assert.IsTrue(result.IsSuccess);
        _desktopHubFixture.SingleClientProxyMock.Verify(
            d => d.LaunchDiagnosticTool("PowerShell", true),
            Times.Once);
    }

    [TestMethod]
    public async Task RebootDevice_Unauthenticated_ReturnsFail()
    {
        SetUnauthenticatedUser();
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID
        };
        _items["SessionInfo"] = session;

        var result = await _hub.RebootDevice();

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Access denied to target device.", result.Reason);
    }

    [TestMethod]
    public async Task RebootDevice_UnauthorizedDevice_ReturnsFail()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org2Device1.ID
        };
        _items["SessionInfo"] = session;

        var result = await _hub.RebootDevice();

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Access denied to target device.", result.Reason);
    }

    [TestMethod]
    public async Task RebootDevice_Authorized_Succeeds()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID,
            AgentConnectionId = "agent-conn-reboot"
        };
        _items["SessionInfo"] = session;

        string? agentConnId = "agent-conn-reboot";
        _agentSessionCacheMock
            .Setup(c => c.TryGetConnectionId(_testData.Org1Device1.ID, out agentConnId))
            .Returns(true);

        var result = await _hub.RebootDevice();

        Assert.IsTrue(result.IsSuccess);
        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.RebootDevice(),
            Times.Once);
    }

    [TestMethod]
    public async Task InvokeCtrlAltDel_Unauthenticated_DoesNotDispatch()
    {
        SetUnauthenticatedUser();
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID,
            AgentConnectionId = "agent-conn-cad"
        };
        _items["SessionInfo"] = session;

        await _hub.InvokeCtrlAltDel();

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.InvokeCtrlAltDel(),
            Times.Never);
    }

    [TestMethod]
    public async Task InvokeCtrlAltDel_UnauthorizedDevice_DoesNotDispatch()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org2Device1.ID,
            AgentConnectionId = "agent-conn-cad"
        };
        _items["SessionInfo"] = session;

        await _hub.InvokeCtrlAltDel();

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.InvokeCtrlAltDel(),
            Times.Never);
    }

    [TestMethod]
    public async Task InvokeCtrlAltDel_Authorized_DispatchesToAgent()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID,
            AgentConnectionId = "agent-conn-cad"
        };
        _items["SessionInfo"] = session;

        string? agentConnId = "agent-conn-cad";
        _agentSessionCacheMock
            .Setup(c => c.TryGetConnectionId(_testData.Org1Device1.ID, out agentConnId))
            .Returns(true);

        await _hub.InvokeCtrlAltDel();

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.InvokeCtrlAltDel(),
            Times.Once);
    }

    [TestMethod]
    public async Task ChangeWindowsSession_Unauthenticated_ReturnsFail()
    {
        SetUnauthenticatedUser();
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org1Device1.ID
        };
        _items["SessionInfo"] = session;

        var result = await _hub.ChangeWindowsSession(1);

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Access denied to target device.", result.Reason);
    }

    [TestMethod]
    public async Task ChangeWindowsSession_UnauthorizedDevice_ReturnsFail()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);
        var session = new RemoteControlSession
        {
            DeviceId = _testData.Org2Device1.ID
        };
        _items["SessionInfo"] = session;

        var result = await _hub.ChangeWindowsSession(1);

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual("Access denied to target device.", result.Reason);
    }

    [TestMethod]
    public async Task StartInteractiveTerminal_Unauthorized_SendsAccessDeniedFeedback()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);

        await _hub.StartInteractiveTerminal(_testData.Org2Device1.ID, "powershell");

        _callerClientMock.Verify(
            c => c.TerminalDataReceived(It.Is<string>(msg => msg.Contains("Access denied"))),
            Times.Once);

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.StartInteractiveTerminal(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task JoinTerminalSession_Unauthorized_SendsAccessDeniedFeedback()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);

        await _hub.JoinTerminalSession(_testData.Org2Device1.ID);

        _callerClientMock.Verify(
            c => c.TerminalOutput(It.Is<string>(msg => msg.Contains("Access denied")), "text-danger"),
            Times.Once);

        _groupManagerMock.Verify(
            g => g.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), default),
            Times.Never);
    }

    [TestMethod]
    public async Task SendTerminalInput_Unauthorized_SendsAccessDeniedFeedback()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);

        await _hub.SendTerminalInput(_testData.Org2Device1.ID, "sess-123", "aW5wdXQ=");

        _callerClientMock.Verify(
            c => c.TerminalDataReceived(It.Is<string>(msg => msg.Contains("Access denied"))),
            Times.Once);

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.SendTerminalInput(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public async Task StopInteractiveTerminal_Unauthorized_DoesNotDispatch()
    {
        SetAuthenticatedUser(_testData.Org1Admin2);

        await _hub.StopInteractiveTerminal(_testData.Org2Device1.ID, "sess-123");

        _agentHubFixture.SingleClientProxyMock.Verify(
            a => a.StopInteractiveTerminal(It.IsAny<string>()),
            Times.Never);
    }
}
