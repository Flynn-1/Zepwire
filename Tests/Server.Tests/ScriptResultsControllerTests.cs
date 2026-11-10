using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Primitives;
using System.Threading.Tasks;

namespace Zepwire.Server.Tests;

[TestClass]
public class ScriptResultsControllerTests
{
    private Mock<IDataService> _mockDataService = null!;
    private Mock<IEmailSenderEx> _mockEmailSender = null!;
    private Mock<ILogger<ScriptResultsController>> _mockLogger = null!;
    private ScriptResultsController _controller = null!;

    [TestInitialize]
    public void Setup()
    {
        _mockDataService = new Mock<IDataService>();
        _mockEmailSender = new Mock<IEmailSenderEx>();
        _mockLogger = new Mock<ILogger<ScriptResultsController>>();

        _controller = new ScriptResultsController(
            _mockDataService.Object,
            _mockEmailSender.Object,
            _mockLogger.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [TestMethod]
    public void DownloadAll_WithOrganizationHeader_ReturnsJsonFile()
    {
        _controller.Request.Headers["OrganizationID"] = "ORG-1";
        
        var results = new ScriptResult[]
        {
            new() { ID = "RES-01", DeviceID = "DEV-01", OrganizationID = "ORG-1" }
        };

        _mockDataService
            .Setup(s => s.GetAllCommandResults("ORG-1"))
            .Returns(results);

        var actionResult = _controller.DownloadAll();

        Assert.IsInstanceOfType(actionResult, typeof(FileContentResult));
        var fileResult = (FileContentResult)actionResult;
        Assert.AreEqual("application/octet-stream", fileResult.ContentType);
        Assert.AreEqual("ScriptHistory.json", fileResult.FileDownloadName);
    }

    [TestMethod]
    public void DownloadAll_MissingOrganizationHeader_ReturnsUnauthorized()
    {
        _controller.Request.Headers.Clear();

        var actionResult = _controller.DownloadAll();

        Assert.IsInstanceOfType(actionResult, typeof(UnauthorizedResult));
    }
}
