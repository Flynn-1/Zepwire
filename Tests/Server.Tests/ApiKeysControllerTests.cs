using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Tests;

[TestClass]
public class ApiKeysControllerTests
{
    private TestData _testData = null!;
    private IDataService _dataService = null!;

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

    private ApiKeysController CreateController(ZepwireUser? user, string? orgIdHeader = null, string? xOrgIdHeader = null)
    {
        var logger = new Mock<ILogger<ApiKeysController>>();
        var controller = new ApiKeysController(_dataService, logger.Object);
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
        if (!string.IsNullOrWhiteSpace(xOrgIdHeader))
        {
            httpContext.Request.Headers["X-OrganizationId"] = xOrgIdHeader;
            httpContext.Request.Path = "/api/ApiKeys";
            var filter = new Zepwire.Server.Auth.ApiAuthorizationFilter(
                _dataService,
                new Mock<ILogger<Zepwire.Server.Auth.ApiAuthorizationFilter>>().Object);
            var actionContext = new ActionContext(httpContext, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
            var authContext = new Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext(actionContext, new List<Microsoft.AspNetCore.Mvc.Filters.IFilterMetadata>());
            filter.OnAuthorizationAsync(authContext).GetAwaiter().GetResult();
        }
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }

    [TestMethod]
    public async Task OrgAdmin_CanCreateListRenameAndDeleteApiKeys_WithinOwnOrganization()
    {
        // Org1Admin2 is a non-ServerAdmin tenant administrator for Org1
        var controller = CreateController(_testData.Org1Admin2);

        // 1. Create
        var createResult = await controller.Create(new ApiKeysController.CreateKeyRequest { Name = "CI Pipeline Key" });
        Assert.IsInstanceOfType(createResult, typeof(OkObjectResult));
        var okCreate = (OkObjectResult)createResult;
        var secretProp = okCreate.Value?.GetType().GetProperty("Secret")?.GetValue(okCreate.Value) as string;
        Assert.IsFalse(string.IsNullOrWhiteSpace(secretProp));
        Assert.IsTrue(secretProp!.Length >= 32);

        // 2. GetAll
        var getAllResult = await controller.GetAll();
        Assert.IsInstanceOfType(getAllResult.Result, typeof(OkObjectResult));
        var keys = (((OkObjectResult)getAllResult.Result!).Value as IEnumerable<ApiToken>)!.ToList();
        Assert.AreEqual(1, keys.Count);
        Assert.AreEqual("CI Pipeline Key", keys[0].Name);
        Assert.AreEqual(_testData.Org1Id, keys[0].OrganizationID);

        // 3. Rename
        var keyId = keys[0].ID;
        var renameResult = await controller.Rename(keyId, new ApiKeysController.RenameKeyRequest { NewName = "Renamed Pipeline Key" });
        Assert.IsInstanceOfType(renameResult, typeof(OkObjectResult));

        var afterRenameResult = await controller.GetAll();
        var renamedKeys = (((OkObjectResult)afterRenameResult.Result!).Value as IEnumerable<ApiToken>)!.ToList();
        Assert.AreEqual("Renamed Pipeline Key", renamedKeys[0].Name);

        // 4. Delete
        var deleteResult = await controller.Delete(keyId);
        Assert.IsInstanceOfType(deleteResult, typeof(OkObjectResult));

        var afterDeleteResult = await controller.GetAll();
        var remainingKeys = (((OkObjectResult)afterDeleteResult.Result!).Value as IEnumerable<ApiToken>)!.ToList();
        Assert.AreEqual(0, remainingKeys.Count);
    }

    [TestMethod]
    public async Task NonAdminTechnician_CannotAccessOrMutateApiKeys_ReturnsForbid()
    {
        // Org1User1 is a non-admin technician
        var controller = CreateController(_testData.Org1User1);

        var getAllResult = await controller.GetAll();
        Assert.IsInstanceOfType(getAllResult.Result, typeof(ForbidResult));

        var createResult = await controller.Create(new ApiKeysController.CreateKeyRequest { Name = "Unauthorized Key" });
        Assert.IsInstanceOfType(createResult, typeof(ForbidResult));

        var renameResult = await controller.Rename("any-id", new ApiKeysController.RenameKeyRequest { NewName = "New" });
        Assert.IsInstanceOfType(renameResult, typeof(ForbidResult));

        var deleteResult = await controller.Delete("any-id");
        Assert.IsInstanceOfType(deleteResult, typeof(ForbidResult));
    }

    [TestMethod]
    public async Task TenantAdmin_CannotAccessOrMutateUnrelatedOrganizationViaSpoofedHeader()
    {
        // Seed an API key in Org2 via Org2Admin1
        var org2Controller = CreateController(_testData.Org2Admin1);
        await org2Controller.Create(new ApiKeysController.CreateKeyRequest { Name = "Org2 Protected Key" });
        var org2Keys = (((OkObjectResult)(await org2Controller.GetAll()).Result!).Value as IEnumerable<ApiToken>)!.ToList();
        Assert.AreEqual(1, org2Keys.Count);
        var org2KeyId = org2Keys[0].ID;

        // Org1Admin2 (non-ServerAdmin) attempts to spoof X-OrganizationId: Org2Id
        var spoofedController = CreateController(_testData.Org1Admin2, xOrgIdHeader: _testData.Org2Id);

        // GetAll ignores the unauthorized Org2Id header and returns only Org1 keys (0 keys)
        var getAllResult = await spoofedController.GetAll();
        var keysVisibleToAttacker = (((OkObjectResult)getAllResult.Result!).Value as IEnumerable<ApiToken>)!.ToList();
        Assert.AreEqual(0, keysVisibleToAttacker.Count);

        // Rename and Delete against Org2's key fail with BadRequest ("Token not found.")
        var renameResult = await spoofedController.Rename(org2KeyId, new ApiKeysController.RenameKeyRequest { NewName = "Hijacked" });
        Assert.IsInstanceOfType(renameResult, typeof(BadRequestObjectResult));

        var deleteResult = await spoofedController.Delete(org2KeyId);
        Assert.IsInstanceOfType(deleteResult, typeof(BadRequestObjectResult));

        // Verify Org2's key remains intact
        var org2KeysAfter = (((OkObjectResult)(await org2Controller.GetAll()).Result!).Value as IEnumerable<ApiToken>)!.ToList();
        Assert.AreEqual(1, org2KeysAfter.Count);
        Assert.AreEqual("Org2 Protected Key", org2KeysAfter[0].Name);
    }

    [TestMethod]
    public async Task MspParentAdmin_CanManageApiKeysForChildOrganization_AndKeysRemainIsolated()
    {
        var childOrgResult = await _dataService.CreateOrganization("MSP Child Org", _testData.Org1Id);
        Assert.IsTrue(childOrgResult.IsSuccess);
        var childOrgId = childOrgResult.Value!.ID;

        var parentController = CreateController(_testData.Org1Admin2, xOrgIdHeader: _testData.Org1Id);
        var childController = CreateController(_testData.Org1Admin2, xOrgIdHeader: childOrgId);

        await parentController.Create(new ApiKeysController.CreateKeyRequest { Name = "Parent Org Key" });
        await childController.Create(new ApiKeysController.CreateKeyRequest { Name = "Child Org Key" });

        var parentKeys = (((OkObjectResult)(await parentController.GetAll()).Result!).Value as IEnumerable<ApiToken>)!.ToList();
        var childKeys = (((OkObjectResult)(await childController.GetAll()).Result!).Value as IEnumerable<ApiToken>)!.ToList();

        Assert.AreEqual(1, parentKeys.Count);
        Assert.AreEqual("Parent Org Key", parentKeys[0].Name);
        Assert.AreEqual(_testData.Org1Id, parentKeys[0].OrganizationID);

        Assert.AreEqual(1, childKeys.Count);
        Assert.AreEqual("Child Org Key", childKeys[0].Name);
        Assert.AreEqual(childOrgId, childKeys[0].OrganizationID);
    }

    [TestMethod]
    public async Task ServerAdmin_CanManageApiKeysAcrossAnyOrganizationViaHeader()
    {
        // Org1Admin1 is the first user created in DB -> IsServerAdmin = true
        var controller = CreateController(_testData.Org1Admin1, xOrgIdHeader: _testData.Org2Id);

        var createResult = await controller.Create(new ApiKeysController.CreateKeyRequest { Name = "ServerAdmin Org2 Key" });
        Assert.IsInstanceOfType(createResult, typeof(OkObjectResult));

        var listResult = await controller.GetAll();
        var keys = (((OkObjectResult)listResult.Result!).Value as IEnumerable<ApiToken>)!.ToList();
        Assert.AreEqual(1, keys.Count);
        Assert.AreEqual("ServerAdmin Org2 Key", keys[0].Name);
        Assert.AreEqual(_testData.Org2Id, keys[0].OrganizationID);
    }
}

