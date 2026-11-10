using Microsoft.Extensions.Caching.Distributed;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Zepwire.Server.API;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Interfaces;
using System;
using System.IO;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Zepwire.Shared;

namespace Zepwire.Server.Tests;

[TestClass]
public class ScriptingControllerTests
{
    private TestData _testData = null!;
    private ScriptingController _controller = null!;
    private Mock<IAgentHubSessionCache> _sessionCacheMock = null!;
    private Mock<IHubContext<AgentHub, IAgentHubClient>> _hubContextMock = null!;
    private Mock<IAgentHubClient> _hubClientMock = null!;

    [TestInitialize]
    public async Task Init()
    {
        _testData = new TestData();
        await _testData.Init();

        _sessionCacheMock = new Mock<IAgentHubSessionCache>();
        _hubContextMock = new Mock<IHubContext<AgentHub, IAgentHubClient>>();
        _hubClientMock = new Mock<IAgentHubClient>();

        _hubContextMock.Setup(x => x.Clients.Client(It.IsAny<string>())).Returns(_hubClientMock.Object);

        var dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        var userManager = IoCActivator.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ZepwireUser>>();
        var tokenService = new Mock<IExpiringTokenService>().Object;

        var distributedCache = new Mock<IDistributedCache>();
        _controller = new ScriptingController(userManager, dataService, _sessionCacheMock.Object, tokenService, _hubContextMock.Object, distributedCache.Object);

        var user = new ClaimsPrincipal(new ClaimsIdentity(new Claim[]
        {
            new Claim(ClaimTypes.Name, _testData.Org1Admin1.UserName!)
        }, "mock"));

        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = user }
        };
    }

    [TestMethod]
    public async Task ExecuteCommand_DeviceOffline_ReturnsNotFound()
    {
        // Arrange
        var deviceId = _testData.Org1Device1.ID;
        Device? outDevice;
        _sessionCacheMock.Setup(x => x.TryGetByDeviceId(deviceId, out outDevice)).Returns(false);

        _controller.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("echo 1"));

        // Act
        var result = await _controller.ExecuteCommand("PSCore", deviceId);

        // Assert
        Assert.IsInstanceOfType(result.Result, typeof(NotFoundResult));
    }

    [TestMethod]
    public async Task ExecuteCommand_InvalidShell_ReturnsBadRequest()
    {
        // Arrange
        var deviceId = _testData.Org1Device1.ID;

        // Act
        var result = await _controller.ExecuteCommand("InvalidShell", deviceId);

        // Assert
        Assert.IsInstanceOfType(result.Result, typeof(BadRequestObjectResult));
    }
}
