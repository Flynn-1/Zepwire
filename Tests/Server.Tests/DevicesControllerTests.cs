using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.SignalR;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Server.Hubs;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Primitives;
using System.Threading.Tasks;

namespace Zepwire.Server.Tests;

[TestClass]
public class DevicesControllerTests
{
    private Mock<IDataService> _mockDataService = null!;
    private Mock<ILogger<DevicesController>> _mockLogger = null!;
    private Mock<IHubContext<AgentHub, IAgentHubClient>> _mockHubContext = null!;
    private Mock<IAgentHubSessionCache> _mockSessionCache = null!;
    private DevicesController _controller = null!;

    [TestInitialize]
    public void Setup()
    {
        _mockDataService = new Mock<IDataService>();
        _mockLogger = new Mock<ILogger<DevicesController>>();
        _mockHubContext = new Mock<IHubContext<AgentHub, IAgentHubClient>>();
        _mockSessionCache = new Mock<IAgentHubSessionCache>();

        _controller = new DevicesController(
            _mockDataService.Object,
            _mockHubContext.Object,
            _mockSessionCache.Object,
            new Mock<IDataProtectionProvider>().Object,
            _mockLogger.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [TestMethod]
    public async Task GetDevice_WithOrganizationHeader_ReturnsDevice()
    {
        var device = new Device
        {
            ID = "DEV-001",
            DeviceName = "Server-01",
            OrganizationID = "ORG-1"
        };

        _controller.Request.Headers["OrganizationID"] = "ORG-1";

        _mockDataService
            .Setup(s => s.GetDevice("ORG-1", "DEV-001"))
            .ReturnsAsync(Result.Ok(device));

        var actionResult = await _controller.Get("DEV-001");

        Assert.IsNotNull(actionResult.Value);
        Assert.AreEqual("DEV-001", actionResult.Value.ID);
        Assert.AreEqual("Server-01", actionResult.Value.DeviceName);
    }

    [TestMethod]
    public async Task GetDevice_MissingOrganizationHeader_ReturnsUnauthorized()
    {
        _controller.Request.Headers.Clear();

        var actionResult = await _controller.Get("DEV-001");

        Assert.IsNotNull(actionResult.Result);
        Assert.IsInstanceOfType(actionResult.Result, typeof(UnauthorizedResult));
    }

    [TestMethod]
    public async Task GetDevice_DeviceNotFound_ReturnsNotFound()
    {
        _controller.Request.Headers["OrganizationID"] = "ORG-1";

        _mockDataService
            .Setup(s => s.GetDevice("ORG-1", "DEV-999"))
            .ReturnsAsync(Result.Fail<Device>("Device not found."));

        var actionResult = await _controller.Get("DEV-999");

        Assert.IsNotNull(actionResult.Result);
        Assert.IsInstanceOfType(actionResult.Result, typeof(NotFoundResult));
    }
}
