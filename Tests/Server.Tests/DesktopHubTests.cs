using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Interfaces;

namespace Zepwire.Server.Tests;

// F-08: DesktopHub previously accepted any unauthenticated connection. It must
// now reject connections that do not present the enrolled-device verification
// token (sent by the desktop component as X-Device-Verification-Token).
[TestClass]
public class DesktopHubTests
{
    private TestData _testData = null!;
    private const string StoredToken = "DESKTOP_HUB_VALID_TOKEN";

    [TestInitialize]
    public async Task TestInit()
    {
        _testData = new TestData();
        await _testData.Init();

        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>();
        using var db = appDbFactory.GetContext();
        var dev = await db.Devices.FindAsync(_testData.Org1Device1.ID);
        dev!.ServerVerificationToken = StoredToken;
        await db.SaveChangesAsync();
    }

    [TestCleanup]
    public void TestCleanup() => _testData.ClearData();

    private (DesktopHub Hub, Mock<HubCallerContext> ContextMock) CreateHub(HttpContext httpContext)
    {
        var appDbFactory = IoCActivator.ServiceProvider.GetRequiredService<IAppDbFactory>();
        var hub = new DesktopHub(
            Mock.Of<IRemoteControlSessionCache>(),
            Mock.Of<IDesktopStreamCache>(),
            Mock.Of<IAgentHubSessionCache>(),
            Mock.Of<IHubContext<AgentHub, IAgentHubClient>>(),
            Mock.Of<IHubContext<ViewerHub, IViewerHubClient>>(),
            appDbFactory,
            Mock.Of<Zepwire.Server.Services.IServerInstanceInfo>(),
            Mock.Of<ILogger<DesktopHub>>());

        var contextMock = new Mock<HubCallerContext>();
        contextMock.Setup(c => c.Items).Returns(new Dictionary<object, object?>());
        contextMock.Setup(c => c.ConnectionId).Returns(Guid.NewGuid().ToString());
        var features = new FeatureCollection();
        var httpFeature = new Mock<IHttpContextFeature>();
        httpFeature.Setup(f => f.HttpContext).Returns(httpContext);
        features.Set(httpFeature.Object);
        contextMock.Setup(c => c.Features).Returns(features);
        hub.Context = contextMock.Object;
        return (hub, contextMock);
    }

    [TestMethod]
    public async Task OnConnectedAsync_WithoutDeviceToken_Aborts()
    {
        var httpContext = new DefaultHttpContext();
        var (hub, contextMock) = CreateHub(httpContext);

        await hub.OnConnectedAsync();

        contextMock.Verify(c => c.Abort(), Times.Once);
    }

    [TestMethod]
    public async Task OnConnectedAsync_WithWrongDeviceToken_Aborts()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[AppConstants.DeviceVerificationTokenHeaderName] = "WRONG_TOKEN";
        var (hub, contextMock) = CreateHub(httpContext);

        await hub.OnConnectedAsync();

        contextMock.Verify(c => c.Abort(), Times.Once);
    }

    [TestMethod]
    public async Task OnConnectedAsync_WithValidDeviceTokenFormatting_DoesNotAbort()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[AppConstants.DeviceVerificationTokenHeaderName] = StoredToken;
        httpContext.Request.Headers["X-OrganizationId"] = _testData.Org1Id;
        var (hub, contextMock) = CreateHub(httpContext);

        await hub.OnConnectedAsync();

        contextMock.Verify(c => c.Abort(), Times.Never);
    }
}
