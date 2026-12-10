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

// F-04: legacy shared files have a null OrganizationID and must be denied
// (previously any authenticated caller with any valid expiring token could
// download them cross-tenant). Matching-org downloads still work; cross-org
// and token-bound-to-another-org downloads are forbidden.
[TestClass]
public class FileSharingControllerTests
{
    private Mock<IDataService> _mockDataService = null!;
    private FileSharingController _controller = null!;

    private static SharedFile MakeFile(string? organizationId) => new()
    {
        ID = "file-1",
        FileName = "payload.txt",
        ContentType = "text/plain",
        OrganizationID = organizationId
    };

    [TestInitialize]
    public void Setup()
    {
        _mockDataService = new Mock<IDataService>();
        _controller = new FileSharingController(_mockDataService.Object, Mock.Of<Microsoft.Extensions.Logging.ILogger<FileSharingController>>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [TestMethod]
    public async Task Get_LegacyFileWithoutOrganization_ReturnsForbid()
    {
        _mockDataService
            .Setup(s => s.GetSharedFiled("file-1"))
            .ReturnsAsync(Result.Ok(MakeFile(null)));

        _controller.Request.Headers["OrganizationID"] = "org-1";

        var result = await _controller.Get("file-1");

        Assert.IsInstanceOfType(result, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task Get_FileWithMatchingOrganization_ReturnsFile()
    {
        _mockDataService
            .Setup(s => s.GetSharedFiled("file-1"))
            .ReturnsAsync(Result.Ok(MakeFile("org-1")));
        _mockDataService
            .Setup(s => s.GetSharedFileContents("file-1"))
            .ReturnsAsync(new byte[] { 1, 2, 3 });

        _controller.Request.Headers["OrganizationID"] = "org-1";

        var result = await _controller.Get("file-1");

        Assert.IsInstanceOfType(result, typeof(FileContentResult));
    }

    [TestMethod]
    public async Task Get_FileWithDifferentOrganization_ReturnsForbid()
    {
        _mockDataService
            .Setup(s => s.GetSharedFiled("file-1"))
            .ReturnsAsync(Result.Ok(MakeFile("org-2")));

        _controller.Request.Headers["OrganizationID"] = "org-1";

        var result = await _controller.Get("file-1");

        Assert.IsInstanceOfType(result, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task Get_TokenBoundToDifferentOrganization_ReturnsForbid()
    {
        _mockDataService
            .Setup(s => s.GetSharedFiled("file-1"))
            .ReturnsAsync(Result.Ok(MakeFile("org-1")));

        _controller.Request.Headers["OrganizationID"] = "org-1";
        _controller.HttpContext.Items["ExpiringTokenContext"] =
            new ExpiringTokenContext(DateTimeOffset.UtcNow.AddMinutes(5), OrganizationId: "org-2");

        var result = await _controller.Get("file-1");

        Assert.IsInstanceOfType(result, typeof(ForbidResult));
    }
}
