using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Tests;

[TestClass]
public class BrandingControllerTests
{
    private TestData _testData = null!;
    private IDataService _dataService = null!;

    private static readonly byte[] ValidPngBytes = new byte[]
    {
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
        0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
        0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
        0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
        0x42, 0x60, 0x82
    };

    [TestInitialize]
    public async Task TestInit()
    {
        _testData = new TestData();
        await _testData.Init();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        var settings = await _dataService.GetSettings();
        settings.MaxOrganizationCount = 10;
        await _dataService.SaveSettings(settings);
    }

    [TestCleanup]
    public void TestCleanup()
    {
        _testData.ClearData();
    }

    private BrandingController CreateController(ZepwireUser? user, string? orgIdHeader = null)
    {
        var logger = new Mock<ILogger<BrandingController>>();
        var controller = new BrandingController(_dataService, logger.Object);
        var httpContext = new DefaultHttpContext();
        if (user != null && !string.IsNullOrWhiteSpace(user.UserName))
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.UserName),
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim("OrganizationID", user.OrganizationID ?? string.Empty)
            };
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
        }
        if (!string.IsNullOrWhiteSpace(orgIdHeader))
        {
            httpContext.Request.Headers["OrganizationID"] = orgIdHeader;
        }
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }

    private static IFormFile CreatePngFormFile(string fileName = "logo.png")
    {
        var stream = new MemoryStream(ValidPngBytes);
        return new FormFile(stream, 0, ValidPngBytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/png"
        };
    }

    [TestMethod]
    public async Task Get_ValidOrgId_ReturnsBrandingInfo()
    {
        var controller = CreateController(null);
        var result = await controller.Get(_testData.Org1Id);
        Assert.IsNotNull(result.Value);
    }

    [TestMethod]
    public async Task Post_And_Delete_AsOrgAdminForOwnOrg_UpdatesProductIconAndCustomColors()
    {
        var controller = CreateController(_testData.Org1Admin2);
        var pngFile = CreatePngFormFile();

        var postResult = await controller.Post(
            _testData.Org1Id,
            "Acme Custom RMM",
            pngFile,
            "#112233",
            "#445566");
        Assert.IsInstanceOfType(postResult, typeof(OkResult));

        var brandingResult = await _dataService.GetBrandingInfo(_testData.Org1Id);
        Assert.IsTrue(brandingResult.IsSuccess);
        var branding = brandingResult.Value!;
        Assert.AreEqual("Acme Custom RMM", branding.Product);
        Assert.AreEqual("#112233", branding.PrimaryColor);
        Assert.AreEqual("#445566", branding.SecondaryColor);
        Assert.IsTrue(branding.Icon.Length > 0);

        // Reset via Delete
        var deleteResult = await controller.Delete(_testData.Org1Id);
        Assert.IsInstanceOfType(deleteResult, typeof(OkResult));

        var resetBrandingResult = await _dataService.GetBrandingInfo(_testData.Org1Id);
        var resetBranding = resetBrandingResult.Value!;
        Assert.AreEqual("Zepwire", resetBranding.Product);
        Assert.AreEqual(0, resetBranding.Icon.Length);
        Assert.AreEqual("#2a80b9", resetBranding.PrimaryColor);
        Assert.AreEqual("#34495e", resetBranding.SecondaryColor);
    }

    [TestMethod]
    public async Task Post_AsNonAdminTechnician_ReturnsForbid()
    {
        var controller = CreateController(_testData.Org1User1);
        var postResult = await controller.Post(_testData.Org1Id, "Technician Brand", null);
        Assert.IsInstanceOfType(postResult, typeof(ForbidResult));

        var deleteResult = await controller.Delete(_testData.Org1Id);
        Assert.IsInstanceOfType(deleteResult, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task Post_AsOrgAdminForUnrelatedOrg_ReturnsForbid()
    {
        // Org1Admin2 is a non-ServerAdmin tenant admin for Org1 attempting to modify Org2
        var controller = CreateController(_testData.Org1Admin2);
        var postResult = await controller.Post(_testData.Org2Id, "Cross Tenant Brand", null);
        Assert.IsInstanceOfType(postResult, typeof(ForbidResult));

        var deleteResult = await controller.Delete(_testData.Org2Id);
        Assert.IsInstanceOfType(deleteResult, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task Post_AsMspAdminForChildOrg_Succeeds()
    {
        var childOrgResult = await _dataService.CreateOrganization("MSP Managed Client", _testData.Org1Id);
        Assert.IsTrue(childOrgResult.IsSuccess);
        var childOrgId = childOrgResult.Value!.ID;

        var controller = CreateController(_testData.Org1Admin2);
        var postResult = await controller.Post(childOrgId, "Managed Client Brand", null, "#123456", "#654321");
        Assert.IsInstanceOfType(postResult, typeof(OkResult));

        var brandingResult = await _dataService.GetBrandingInfo(childOrgId);
        Assert.AreEqual("Managed Client Brand", brandingResult.Value!.Product);
        Assert.AreEqual("#123456", brandingResult.Value!.PrimaryColor);
        Assert.AreEqual("#654321", brandingResult.Value!.SecondaryColor);
    }

    [TestMethod]
    public async Task Post_AsServerAdminForAnyOrg_Succeeds()
    {
        // Org1Admin1 has IsServerAdmin = true
        var controller = CreateController(_testData.Org1Admin1);
        var postResult = await controller.Post(_testData.Org2Id, "ServerAdmin Override", null);
        Assert.IsInstanceOfType(postResult, typeof(OkResult));

        var brandingResult = await _dataService.GetBrandingInfo(_testData.Org2Id);
        Assert.AreEqual("ServerAdmin Override", brandingResult.Value!.Product);
    }
}

