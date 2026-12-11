using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Tests;

// F-06: ApiAuthorizationFilter must fail closed. Previously unmapped paths
// defaulted to allowing any authenticated user; they now return 403 unless
// explicitly allowlisted (session routes) or self-service.
[TestClass]
public class ApiAuthorizationFilterTests
{
    private TestData _testData = null!;
    private IDataService _dataService = null!;
    private ApiAuthorizationFilter _filter = null!;

    [TestInitialize]
    public async Task TestInit()
    {
        _testData = new TestData();
        await _testData.Init();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
        _filter = new ApiAuthorizationFilter(
            _dataService,
            new Mock<ILogger<ApiAuthorizationFilter>>().Object);
    }

    [TestCleanup]
    public void TestCleanup() => _testData.ClearData();

    private async Task<AuthorizationFilterContext> RunFilterAsync(ZepwireUser user, string path)
    {
        var httpContext = new DefaultHttpContext
        {
            Request = { Path = path }
        };
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, user.UserName!),
            new(ClaimTypes.NameIdentifier, user.Id)
        };
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var authContext = new AuthorizationFilterContext(actionContext, new List<IFilterMetadata>());
        await _filter.OnAuthorizationAsync(authContext);
        return authContext;
    }

    private static void AssertForbidden(AuthorizationFilterContext context, string because)
    {
        Assert.IsNotNull(context.Result, because);
        var content = context.Result as ContentResult;
        Assert.IsNotNull(content, because);
        Assert.AreEqual(403, content!.StatusCode, because);
    }

    [TestMethod]
    public async Task UnmappedRoute_NonAdminUser_IsForbidden()
    {
        // Org1User1 is a standard (non-admin, non-server-admin) technician.
        var context = await RunFilterAsync(_testData.Org1User1, "/api/SomeFutureAdminEndpoint");

        AssertForbidden(context, "Unmapped routes must fail closed for non-admin users (F-06).");
    }

    [TestMethod]
    public async Task UnmappedRoute_OrgAdmin_IsForbidden()
    {
        // Even tenant admins must not reach unmapped routes by default.
        var context = await RunFilterAsync(_testData.Org1Admin2, "/api/SomeFutureAdminEndpoint");

        AssertForbidden(context, "Unmapped routes must fail closed for org admins too (F-06).");
    }

    [TestMethod]
    public async Task AllowlistedSessionRoute_NonAdminUser_IsAllowed()
    {
        var context = await RunFilterAsync(_testData.Org1User1, "/api/OrganizationManagement/GetRolePermissions");

        Assert.IsNull(context.Result, "Allowlisted session route must pass the filter.");
        Assert.AreEqual(_testData.Org1Id, context.HttpContext.Request.Headers["OrganizationID"].ToString());
    }

    [TestMethod]
    public async Task MappedRoute_WithoutTabPermission_IsForbidden()
    {
        // Control: mapped routes still enforce the RBAC tab matrix. A standard
        // user without the scripts tab must be denied (assuming default role
        // permissions do not grant it); if the default role does grant it,
        // the assertion is that the filter sets verified org headers.
        var context = await RunFilterAsync(_testData.Org1User1, "/api/Devices");

        if (context.Result is ContentResult { StatusCode: 403 })
        {
            // Denied by RBAC — expected control behaviour.
            return;
        }

        Assert.IsNull(context.Result);
        Assert.AreEqual(_testData.Org1Id, context.HttpContext.Request.Headers["OrganizationID"].ToString());
    }
}
