using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Primitives;
using System;
using System.Threading.Tasks;

namespace Zepwire.Server.Tests;

[TestClass]
public class SavedScriptsControllerTests
{
    private Mock<IDataService> _mockDataService = null!;
    private SavedScriptsController _controller = null!;

    [TestInitialize]
    public void Setup()
    {
        _mockDataService = new Mock<IDataService>();
        _controller = new SavedScriptsController(_mockDataService.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [TestMethod]
    public async Task GetScript_ScriptExists_ReturnsScript()
    {
        var scriptId = Guid.NewGuid();
        var script = new SavedScript
        {
            Id = scriptId,
            Name = "Get System Update Status",
            Content = "Get-HotFix",
            OrganizationID = "org-1"
        };

        _mockDataService
            .Setup(s => s.GetSavedScript(scriptId))
            .ReturnsAsync(Result.Ok(script));

        _controller.Request.Headers["OrganizationID"] = "org-1";
        var actionResult = await _controller.GetScript(scriptId);

        Assert.IsNotNull(actionResult.Value);
        Assert.AreEqual(scriptId, actionResult.Value.Id);
        Assert.AreEqual("Get-HotFix", actionResult.Value.Content);

        _controller.Request.Headers["OrganizationID"] = "org-2";
        var crossTenantResult = await _controller.GetScript(scriptId);
        Assert.IsInstanceOfType(crossTenantResult.Result, typeof(UnauthorizedResult));
    }

    [TestMethod]
    public async Task GetScript_ScriptDoesNotExist_ReturnsNotFound()
    {
        var scriptId = Guid.NewGuid();

        _mockDataService
            .Setup(s => s.GetSavedScript(scriptId))
            .ReturnsAsync(Result.Fail<SavedScript>("Not found."));

        var actionResult = await _controller.GetScript(scriptId);

        Assert.IsNotNull(actionResult.Result);
        Assert.IsInstanceOfType(actionResult.Result, typeof(NotFoundResult));
    }
}
