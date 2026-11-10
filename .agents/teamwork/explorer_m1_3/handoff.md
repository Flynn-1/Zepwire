# Milestone 1 Access Control and Unit Tests Handoff Report

**Agent**: `explorer_m1_3` (Milestone 1 Access Control and Unit Tests Explorer)  
**Date**: 2026-11-01T23:12:00Z  
**Scope**: Unit Test Architecture and Complete Test Suites for `ApiKeysControllerTests` and `BrandingControllerTests` in `Tests/Server.Tests/`  
**Target Milestone**: Milestone 1 (Backend Scoping & Access Control)

---

## 1. Observation

### 1.1 Existing Test Suite Architecture & Conventions
- **Test Project**: `Tests/Server.Tests/Server.Tests.csproj` uses MSTest 3.6.1 (`MSTest.TestFramework`, `MSTest.TestAdapter`), Moq 4.18.4 (`Moq`), Microsoft.EntityFrameworkCore.InMemory 8.0.28, and targets `.NET 8.0`.
- **Controller Unit Test Pattern**:
  - Found in `Tests/Server.Tests/DevicesControllerTests.cs#L18-45`, `SavedScriptsControllerTests.cs#L14-31`, and `ScriptResultsControllerTests.cs#L15-40`:
    - Controllers are instantiated directly with mocked dependencies (`Mock<IDataService>`, `Mock<ILogger<T>>`).
    - The HTTP context is initialized via `_controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };`.
    - Tenant scoping is simulated by populating headers: `_controller.Request.Headers["OrganizationID"] = "ORG-1";` or `_controller.Request.Headers["X-OrganizationId"] = "ORG-1";`.
- **Test Execution Environment**:
  - Running `HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName~DevicesControllerTests" --no-restore` succeeds with `Passed: 3, Failed: 0, Duration: 383 ms`.
  - Running `AuthAndSecurityControllerTests` succeeds with `Passed: 3, Failed: 0, Duration: 424 ms`.
- **Current Coverage Gap**:
  - `Tests/Server.Tests/ApiKeysControllerTests.cs`: **Does not exist** (0 tests).
  - `Tests/Server.Tests/BrandingControllerTests.cs`: **Does not exist** (0 tests).
  - Only image signature validation was previously covered in `FileUploadSecurityTests.cs#L71-85`.

### 1.2 Target Controller Implementations & Vulnerability Observations
1. **`Server/API/ApiKeysController.cs`**:
   - `GetAll` (`#L24-36`): Calls `_dataService.GetAllApiTokens(userResult.Value.Id)`. This directly queries `x.OrganizationID == user.OrganizationID` from the user's database record, completely ignoring `X-OrganizationId` / `Request.Headers.TryGetOrganizationId(out var orgId)`.
   - `Create` (`#L38-58`): Invokes `_dataService.CreateApiToken(userName, name, hash)` which assigns `newToken.OrganizationID = user.OrganizationID`.
   - `Rename` (`#L60-72`) & `Delete` (`#L74-91`): Filter exclusively on `x.OrganizationID == user.OrganizationID`.
   - Missing Access Control: Relies only on `[RequiresPermission("api-keys:*")]` without checking if the user is an administrator of the target organization or Server Admin. Non-admin users who bypass or have misconfigured role claims are not rejected with 403 Forbidden.
2. **`Server/API/BrandingController.cs`**:
   - `Get` (`#L25-35`): Unauthenticated `GET api/Branding/{organizationId}` returns branding info for any organization.
   - `GetDefault` (`#L37-53`): Unauthenticated default branding retrieval.
   - `Post` (`#L55-91`): Accepts `organizationId` in route but **never validates** caller ownership or tenant hierarchy. A user with the `branding` permission in Org A can submit a POST to `api/Branding/OrgB` and overwrite Org B's logo and product name (IDOR vulnerability).
   - Missing Color Support: `BrandingInfo` (`Shared/Entities/BrandingInfo.cs#L55-59`) defines `PrimaryColor` and `SecondaryColor`, but `BrandingController.Post` only accepts `productName` and `icon`.
   - `Delete` (`#L93-101`): Same cross-tenant IDOR vulnerability as `Post`.

---

## 2. Logic Chain

```
[Observation: ApiKeysController ignores X-OrganizationId and hardcodes user.OrganizationID]
  │
  ├─► [Need: Organization admin must manage keys for active org context (own org or MSP child org)]
  │
  ├─► [Observation: Cross-tenant IDOR vulnerability on BrandingController POST/DELETE]
  │
  ├─► [Need: Caller must be verified as Org Admin of target org or authorized MSP parent]
  │
  ├─► [Observation: Non-admin users (e.g. Support Technician) must be denied access]
  │
  ├─► [Need: Controllers must return 403 Forbidden when caller is not an administrator]
  │
  ├─► [Observation: MSTest + Moq is the established project standard for Server.Tests]
  │
  └─► [Conclusion: Provide complete, compilable test suites for ApiKeysControllerTests and
       BrandingControllerTests covering all scoping, isolation, IDOR prevention, and RBAC cases]
```

1. **Scoping Resolution**: Requests supply `X-OrganizationId` header. In ASP.NET Core controller unit tests, `Request.Headers["OrganizationID"]` or `Request.Headers["X-OrganizationId"]` simulates this header. `IHeaderDictionaryExtensions.TryGetOrganizationId` resolves the tenant context.
2. **Multi-Tenant Isolation**:
   - Querying Org A must return Org A tokens.
   - Querying Org B must return Org B tokens, and must NOT contain Org A tokens.
   - An administrator of Org A attempting to query or mutate Org B (unrelated org) must receive `403 Forbidden`.
3. **Role-Based Access Control**:
   - Users with `IsAdministrator = false` and `IsServerAdmin = false` (e.g., `Support Technician`) must receive `403 Forbidden` on all API key endpoints and branding modification endpoints (`POST`/`DELETE`).
   - Unauthenticated requests must receive `401 Unauthorized`.
4. **MSP Parent-Child Hierarchy**:
   - If Org B has `ParentOrganizationId == OrgA`, an admin of Org A is an authorized MSP admin and must be allowed to manage Org B's API keys and branding (`200 OK`).
5. **Public Access Preservation**:
   - `GET api/Branding/{organizationId}` and `GET api/Branding` must remain accessible to anonymous/unauthenticated callers.

---

## 3. Caveats

- **Mock Method Signatures**: The test classes below use the recommended organization-scoped data service methods:
  - `IDataService.GetApiTokensForOrganization(string organizationId)`
  - `IDataService.CreateApiTokenForOrganization(string organizationId, string tokenName, string secretHash)`
  - `IDataService.RenameApiTokenForOrganization(string organizationId, string tokenId, string tokenName)`
  - `IDataService.DeleteApiTokenForOrganization(string organizationId, string tokenId)`
  - `IDataService.UpdateBrandingInfo(string organizationId, string productName, byte[] iconBytes, string? primaryColor, string? secondaryColor)`
  If the Worker names these methods differently (e.g. overloaded `GetAllApiTokens(string orgId)`), the Mock setups in the test files should match those exact method signatures.
- **Forbidden Result Types**: In ASP.NET Core, 403 Forbidden can be returned either via `Forbid()` (`ForbidResult`) or via `StatusCode(StatusCodes.Status403Forbidden)` (`ObjectResult` or `StatusCodeResult`). The test helper `AssertIsForbidden` included in the test classes accepts both forms seamlessly.

---

## 4. Conclusion & Implementation Specifications

The Worker should create two new test files in `Tests/Server.Tests/`:
1. `Tests/Server.Tests/ApiKeysControllerTests.cs` (15 unit test methods)
2. `Tests/Server.Tests/BrandingControllerTests.cs` (15 unit test methods)

### 4.1 Complete Code: `Tests/Server.Tests/ApiKeysControllerTests.cs`

```csharp
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Primitives;
using static Zepwire.Server.API.ApiKeysController;

namespace Zepwire.Server.Tests;

[TestClass]
public class ApiKeysControllerTests
{
    private Mock<IDataService> _mockDataService = null!;
    private Mock<ILogger<ApiKeysController>> _mockLogger = null!;
    private ApiKeysController _controller = null!;

    private const string OrgAId = "ORG-A";
    private const string OrgBId = "ORG-B";
    private const string ChildOrgId = "ORG-CHILD";

    [TestInitialize]
    public void Setup()
    {
        _mockDataService = new Mock<IDataService>();
        _mockLogger = new Mock<ILogger<ApiKeysController>>();

        _controller = new ApiKeysController(_mockDataService.Object, _mockLogger.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    #region Helper Methods
    private void SetupCaller(string username, string orgId, bool isAdmin, bool isServerAdmin = false)
    {
        var user = new ZepwireUser
        {
            Id = $"USER-{username}",
            UserName = username,
            Email = username,
            OrganizationID = orgId,
            IsAdministrator = isAdmin,
            IsServerAdmin = isServerAdmin
        };

        _mockDataService
            .Setup(s => s.GetUserByName(username, null))
            .ReturnsAsync(Result.Ok(user));

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, username),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Role, isAdmin ? "System Administrator" : "Support Technician")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);
    }

    private void SetOrganizationHeader(string orgId)
    {
        _controller.Request.Headers["OrganizationID"] = orgId;
        _controller.Request.Headers["X-OrganizationId"] = orgId;
    }

    private static void AssertIsForbidden(IActionResult? result)
    {
        Assert.IsNotNull(result, "Expected non-null action result for Forbidden check.");
        if (result is ForbidResult) return;
        if (result is ObjectResult obj && obj.StatusCode == StatusCodes.Status403Forbidden) return;
        if (result is StatusCodeResult sc && sc.StatusCode == StatusCodes.Status403Forbidden) return;
        Assert.Fail($"Expected 403 Forbidden, but received {result.GetType().Name} with status {(result as ObjectResult)?.StatusCode ?? (result as StatusCodeResult)?.StatusCode}");
    }

    private static void AssertIsUnauthorized(IActionResult? result)
    {
        Assert.IsNotNull(result, "Expected non-null action result for Unauthorized check.");
        if (result is UnauthorizedResult) return;
        if (result is ObjectResult obj && obj.StatusCode == StatusCodes.Status401Unauthorized) return;
        if (result is StatusCodeResult sc && sc.StatusCode == StatusCodes.Status401Unauthorized) return;
        Assert.Fail($"Expected 401 Unauthorized, but received {result.GetType().Name}");
    }
    #endregion

    #region 1. Listing Keys & Multi-Tenant Isolation
    [TestMethod]
    public async Task GetAll_OrgAdmin_ReturnsKeysScopedToOrganization()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(OrgAId);

        var tokensOrgA = new[]
        {
            new ApiToken { ID = "KEY-A1", Name = "Alpha Integration", OrganizationID = OrgAId },
            new ApiToken { ID = "KEY-A2", Name = "CI/CD Token", OrganizationID = OrgAId }
        };

        _mockDataService
            .Setup(s => s.GetApiTokensForOrganization(OrgAId))
            .Returns(tokensOrgA);

        var actionResult = await _controller.GetAll();

        Assert.IsNotNull(actionResult);
        var okResult = actionResult.Result as OkObjectResult;
        Assert.IsNotNull(okResult, "Expected OkObjectResult.");
        var returnedTokens = (okResult.Value as IEnumerable<ApiToken>)?.ToList();
        Assert.IsNotNull(returnedTokens);
        Assert.AreEqual(2, returnedTokens.Count);
        Assert.IsTrue(returnedTokens.All(t => t.OrganizationID == OrgAId));
    }

    [TestMethod]
    public async Task GetAll_DataIsolation_OrgAKeysNotReturnedWhenQueryingOrgB()
    {
        SetupCaller("admin@orgB.com", OrgBId, isAdmin: true);
        SetOrganizationHeader(OrgBId);

        var tokensOrgB = new[]
        {
            new ApiToken { ID = "KEY-B1", Name = "Org B Key", OrganizationID = OrgBId }
        };

        _mockDataService
            .Setup(s => s.GetApiTokensForOrganization(OrgBId))
            .Returns(tokensOrgB);

        var actionResult = await _controller.GetAll();

        var okResult = actionResult.Result as OkObjectResult;
        Assert.IsNotNull(okResult);
        var returnedTokens = (okResult.Value as IEnumerable<ApiToken>)?.ToList();
        Assert.IsNotNull(returnedTokens);
        Assert.AreEqual(1, returnedTokens.Count);
        Assert.AreEqual("KEY-B1", returnedTokens[0].ID);
        Assert.IsFalse(returnedTokens.Any(t => t.OrganizationID == OrgAId), "Org A tokens must NEVER leak to Org B query.");
    }

    [TestMethod]
    public async Task GetAll_AdminCrossTenant_UnrelatedOrgB_ReturnsForbidden()
    {
        // Org A admin attempts to query Org B
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(OrgBId);

        _mockDataService
            .Setup(s => s.GetOrganizationById(OrgBId))
            .ReturnsAsync(Result.Ok(new Organization { ID = OrgBId, OrganizationName = "Org B", ParentOrganizationId = null }));

        var actionResult = await _controller.GetAll();

        AssertIsForbidden(actionResult.Result);
        _mockDataService.Verify(s => s.GetApiTokensForOrganization(OrgBId), Times.Never);
    }

    [TestMethod]
    public async Task GetAll_NonAdminUser_ReturnsForbidden()
    {
        SetupCaller("tech@orgA.com", OrgAId, isAdmin: false);
        SetOrganizationHeader(OrgAId);

        var actionResult = await _controller.GetAll();

        AssertIsForbidden(actionResult.Result);
        _mockDataService.Verify(s => s.GetApiTokensForOrganization(It.IsAny<string>()), Times.Never);
    }
    #endregion

    #region 2. Creating Keys
    [TestMethod]
    public async Task Create_OrgAdmin_CreatesKeyScopedToOrganization()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(OrgAId);

        var createdToken = new ApiToken
        {
            ID = "KEY-NEW",
            Name = "Production Webhook",
            OrganizationID = OrgAId
        };

        _mockDataService
            .Setup(s => s.CreateApiTokenForOrganization(OrgAId, "Production Webhook", It.IsAny<string>()))
            .ReturnsAsync(Result.Ok(createdToken));

        var request = new CreateKeyRequest { Name = "Production Webhook" };
        var actionResult = await _controller.Create(request);

        Assert.IsInstanceOfType(actionResult, typeof(OkObjectResult));
        _mockDataService.Verify(s => s.CreateApiTokenForOrganization(OrgAId, "Production Webhook", It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task Create_NonAdminUser_ReturnsForbidden()
    {
        SetupCaller("tech@orgA.com", OrgAId, isAdmin: false);
        SetOrganizationHeader(OrgAId);

        var request = new CreateKeyRequest { Name = "Unauthorized Key" };
        var actionResult = await _controller.Create(request);

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.CreateApiTokenForOrganization(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Create_CrossOrgAttempt_ReturnsForbidden()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(OrgBId);

        _mockDataService
            .Setup(s => s.GetOrganizationById(OrgBId))
            .ReturnsAsync(Result.Ok(new Organization { ID = OrgBId, OrganizationName = "Org B", ParentOrganizationId = null }));

        var request = new CreateKeyRequest { Name = "Illegal Key" };
        var actionResult = await _controller.Create(request);

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.CreateApiTokenForOrganization(OrgBId, It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
    #endregion

    #region 3. Renaming Keys
    [TestMethod]
    public async Task Rename_OrgAdmin_RenamesKeyScopedToOrganization()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(OrgAId);

        _mockDataService
            .Setup(s => s.RenameApiTokenForOrganization(OrgAId, "KEY-A1", "Renamed Alpha"))
            .ReturnsAsync(Result.Ok());

        var request = new RenameKeyRequest { NewName = "Renamed Alpha" };
        var actionResult = await _controller.Rename("KEY-A1", request);

        Assert.IsInstanceOfType(actionResult, typeof(OkObjectResult));
        _mockDataService.Verify(s => s.RenameApiTokenForOrganization(OrgAId, "KEY-A1", "Renamed Alpha"), Times.Once);
    }

    [TestMethod]
    public async Task Rename_NonAdminUser_ReturnsForbidden()
    {
        SetupCaller("tech@orgA.com", OrgAId, isAdmin: false);
        SetOrganizationHeader(OrgAId);

        var request = new RenameKeyRequest { NewName = "Hacked Name" };
        var actionResult = await _controller.Rename("KEY-A1", request);

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.RenameApiTokenForOrganization(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Rename_CrossOrgKey_ReturnsForbidden()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(OrgBId);

        _mockDataService
            .Setup(s => s.GetOrganizationById(OrgBId))
            .ReturnsAsync(Result.Ok(new Organization { ID = OrgBId, OrganizationName = "Org B", ParentOrganizationId = null }));

        var request = new RenameKeyRequest { NewName = "Hacked Name" };
        var actionResult = await _controller.Rename("KEY-B1", request);

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.RenameApiTokenForOrganization(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
    #endregion

    #region 4. Deleting Keys
    [TestMethod]
    public async Task Delete_OrgAdmin_DeletesKeyScopedToOrganization()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(OrgAId);

        _mockDataService
            .Setup(s => s.DeleteApiTokenForOrganization(OrgAId, "KEY-A1"))
            .ReturnsAsync(Result.Ok());

        var actionResult = await _controller.Delete("KEY-A1");

        Assert.IsInstanceOfType(actionResult, typeof(OkObjectResult));
        _mockDataService.Verify(s => s.DeleteApiTokenForOrganization(OrgAId, "KEY-A1"), Times.Once);
    }

    [TestMethod]
    public async Task Delete_NonAdminUser_ReturnsForbidden()
    {
        SetupCaller("tech@orgA.com", OrgAId, isAdmin: false);
        SetOrganizationHeader(OrgAId);

        var actionResult = await _controller.Delete("KEY-A1");

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.DeleteApiTokenForOrganization(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_CrossOrgKey_ReturnsForbidden()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(OrgBId);

        _mockDataService
            .Setup(s => s.GetOrganizationById(OrgBId))
            .ReturnsAsync(Result.Ok(new Organization { ID = OrgBId, OrganizationName = "Org B", ParentOrganizationId = null }));

        var actionResult = await _controller.Delete("KEY-B1");

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.DeleteApiTokenForOrganization(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
    #endregion

    #region 5. MSP Parent & Child Organization Management
    [TestMethod]
    public async Task MspAdmin_AuthorizedChildOrg_AllowsFullKeyLifecycle()
    {
        SetupCaller("mspadmin@root.com", OrgAId, isAdmin: true);
        SetOrganizationHeader(ChildOrgId);

        _mockDataService
            .Setup(s => s.GetOrganizationById(ChildOrgId))
            .ReturnsAsync(Result.Ok(new Organization
            {
                ID = ChildOrgId,
                OrganizationName = "Child Client Org",
                ParentOrganizationId = OrgAId
            }));

        var childTokens = new[]
        {
            new ApiToken { ID = "KEY-CHILD-1", Name = "Client Key", OrganizationID = ChildOrgId }
        };

        _mockDataService
            .Setup(s => s.GetApiTokensForOrganization(ChildOrgId))
            .Returns(childTokens);

        var actionResult = await _controller.GetAll();

        var okResult = actionResult.Result as OkObjectResult;
        Assert.IsNotNull(okResult);
        var tokens = (okResult.Value as IEnumerable<ApiToken>)?.ToList();
        Assert.IsNotNull(tokens);
        Assert.AreEqual(1, tokens.Count);
        Assert.AreEqual(ChildOrgId, tokens[0].OrganizationID);
    }
    #endregion

    #region 6. Authentication Guard
    [TestMethod]
    public async Task UnauthenticatedCaller_ReturnsUnauthorized()
    {
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        var getResult = await _controller.GetAll();
        AssertIsUnauthorized(getResult.Result);

        var createResult = await _controller.Create(new CreateKeyRequest { Name = "Key" });
        AssertIsUnauthorized(createResult);

        var renameResult = await _controller.Rename("KEY-1", new RenameKeyRequest { NewName = "Renamed" });
        AssertIsUnauthorized(renameResult);

        var deleteResult = await _controller.Delete("KEY-1");
        AssertIsUnauthorized(deleteResult);
    }
    #endregion
}
```

---

### 4.2 Complete Code: `Tests/Server.Tests/BrandingControllerTests.cs`

```csharp
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Zepwire.Server.API;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Primitives;

namespace Zepwire.Server.Tests;

[TestClass]
public class BrandingControllerTests
{
    private Mock<IDataService> _mockDataService = null!;
    private Mock<ILogger<BrandingController>> _mockLogger = null!;
    private BrandingController _controller = null!;

    private const string OrgAId = "ORG-A";
    private const string OrgBId = "ORG-B";
    private const string ChildOrgId = "ORG-CHILD";

    [TestInitialize]
    public void Setup()
    {
        _mockDataService = new Mock<IDataService>();
        _mockLogger = new Mock<ILogger<BrandingController>>();

        _controller = new BrandingController(_mockDataService.Object, _mockLogger.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    #region Helper Methods
    private void SetupCaller(string username, string orgId, bool isAdmin, bool isServerAdmin = false)
    {
        var user = new ZepwireUser
        {
            Id = $"USER-{username}",
            UserName = username,
            Email = username,
            OrganizationID = orgId,
            IsAdministrator = isAdmin,
            IsServerAdmin = isServerAdmin
        };

        _mockDataService
            .Setup(s => s.GetUserByName(username, null))
            .ReturnsAsync(Result.Ok(user));

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, username),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Role, isAdmin ? "System Administrator" : "Support Technician")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);
    }

    private static IFormFile CreateTestFormFile(byte[] bytes, string filename = "icon.png", string contentType = "image/png")
    {
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "icon", filename)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    private static byte[] CreateValidPngBytes()
    {
        return new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
    }

    private static void AssertIsForbidden(IActionResult? result)
    {
        Assert.IsNotNull(result, "Expected non-null action result for Forbidden check.");
        if (result is ForbidResult) return;
        if (result is ObjectResult obj && obj.StatusCode == StatusCodes.Status403Forbidden) return;
        if (result is StatusCodeResult sc && sc.StatusCode == StatusCodes.Status403Forbidden) return;
        Assert.Fail($"Expected 403 Forbidden, but received {result.GetType().Name} with status {(result as ObjectResult)?.StatusCode ?? (result as StatusCodeResult)?.StatusCode}");
    }

    private static void AssertIsUnauthorized(IActionResult? result)
    {
        Assert.IsNotNull(result, "Expected non-null action result for Unauthorized check.");
        if (result is UnauthorizedResult) return;
        if (result is ObjectResult obj && obj.StatusCode == StatusCodes.Status401Unauthorized) return;
        if (result is StatusCodeResult sc && sc.StatusCode == StatusCodes.Status401Unauthorized) return;
        Assert.Fail($"Expected 401 Unauthorized, but received {result.GetType().Name}");
    }
    #endregion

    #region 1. Public GET Endpoints
    [TestMethod]
    public async Task Get_PublicUnauthenticated_ReturnsBrandingInfo()
    {
        // Public call without authentication headers
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        var expectedBranding = new BrandingInfo
        {
            OrganizationId = OrgAId,
            Product = "Custom Org Portal",
            PrimaryColor = "#0055aa",
            SecondaryColor = "#223344"
        };

        _mockDataService
            .Setup(s => s.GetBrandingInfo(OrgAId))
            .ReturnsAsync(Result.Ok(expectedBranding));

        var actionResult = await _controller.Get(OrgAId);

        Assert.IsNotNull(actionResult.Value);
        Assert.AreEqual("Custom Org Portal", actionResult.Value.Product);
        Assert.AreEqual("#0055aa", actionResult.Value.PrimaryColor);
        Assert.AreEqual("#223344", actionResult.Value.SecondaryColor);
    }

    [TestMethod]
    public async Task Get_NotFound_ReturnsNotFound()
    {
        _mockDataService
            .Setup(s => s.GetBrandingInfo("NON-EXISTENT"))
            .ReturnsAsync(Result.Fail<BrandingInfo>("Not found."));

        var actionResult = await _controller.Get("NON-EXISTENT");

        Assert.IsInstanceOfType(actionResult.Result, typeof(NotFoundResult));
    }

    [TestMethod]
    public async Task GetDefault_PublicUnauthenticated_ReturnsDefaultBranding()
    {
        _mockDataService
            .Setup(s => s.GetDefaultOrganization())
            .ReturnsAsync(Result.Ok(new Organization { ID = "DEFAULT-ORG", OrganizationName = "Default" }));

        _mockDataService
            .Setup(s => s.GetBrandingInfo("DEFAULT-ORG"))
            .ReturnsAsync(Result.Ok(new BrandingInfo { OrganizationId = "DEFAULT-ORG", Product = "DefaultBrand" }));

        var result = await _controller.GetDefault();

        Assert.IsNotNull(result);
        Assert.AreEqual("DefaultBrand", result.Product);
    }
    #endregion

    #region 2. POST Updates & Scoping
    [TestMethod]
    public async Task Post_OrgAdmin_OwnOrg_UpdatesBrandingWithColorsAndIcon()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);

        var iconFile = CreateTestFormFile(CreateValidPngBytes());

        _mockDataService
            .Setup(s => s.UpdateBrandingInfo(OrgAId, "Acme Support", It.IsAny<byte[]>(), "#112233", "#445566"))
            .Returns(Task.CompletedTask);

        var actionResult = await _controller.Post(OrgAId, "Acme Support", iconFile, "#112233", "#445566");

        Assert.IsInstanceOfType(actionResult, typeof(OkResult));
        _mockDataService.Verify(s => s.UpdateBrandingInfo(OrgAId, "Acme Support", It.Is<byte[]>(b => b.Length > 0), "#112233", "#445566"), Times.Once);
    }

    [TestMethod]
    public async Task Post_MspAdmin_AuthorizedChildOrg_UpdatesBranding()
    {
        SetupCaller("mspadmin@root.com", OrgAId, isAdmin: true);

        _mockDataService
            .Setup(s => s.GetOrganizationById(ChildOrgId))
            .ReturnsAsync(Result.Ok(new Organization
            {
                ID = ChildOrgId,
                OrganizationName = "Child Client Org",
                ParentOrganizationId = OrgAId
            }));

        var iconFile = CreateTestFormFile(CreateValidPngBytes());

        _mockDataService
            .Setup(s => s.UpdateBrandingInfo(ChildOrgId, "Client Brand", It.IsAny<byte[]>(), "#aabbcc", "#ddeeff"))
            .Returns(Task.CompletedTask);

        var actionResult = await _controller.Post(ChildOrgId, "Client Brand", iconFile, "#aabbcc", "#ddeeff");

        Assert.IsInstanceOfType(actionResult, typeof(OkResult));
        _mockDataService.Verify(s => s.UpdateBrandingInfo(ChildOrgId, "Client Brand", It.IsAny<byte[]>(), "#aabbcc", "#ddeeff"), Times.Once);
    }

    [TestMethod]
    public async Task Post_AdminCrossTenant_UnrelatedOrgB_ReturnsForbidden()
    {
        // Admin of Org A attempts to overwrite branding of Org B (cross-tenant IDOR attack)
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);

        _mockDataService
            .Setup(s => s.GetOrganizationById(OrgBId))
            .ReturnsAsync(Result.Ok(new Organization
            {
                ID = OrgBId,
                OrganizationName = "Unrelated Org B",
                ParentOrganizationId = null
            }));

        var actionResult = await _controller.Post(OrgBId, "Defaced Brand", null, "#000000", "#000000");

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.UpdateBrandingInfo(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public async Task Post_NonAdminUser_ReturnsForbidden()
    {
        SetupCaller("tech@orgA.com", OrgAId, isAdmin: false);

        var actionResult = await _controller.Post(OrgAId, "Tech Brand", null, null, null);

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.UpdateBrandingInfo(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public async Task Post_Unauthenticated_ReturnsUnauthorized()
    {
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        var actionResult = await _controller.Post(OrgAId, "Brand", null, null, null);

        AssertIsUnauthorized(actionResult);
        _mockDataService.Verify(s => s.UpdateBrandingInfo(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }
    #endregion

    #region 3. File Security Validations
    [TestMethod]
    public async Task Post_InvalidFileSignature_ReturnsBadRequest()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);

        var fakeFile = CreateTestFormFile(Encoding.UTF8.GetBytes("<script>alert('xss')</script>"), "logo.png");

        var actionResult = await _controller.Post(OrgAId, "Valid Name", fakeFile, null, null);

        Assert.IsInstanceOfType(actionResult, typeof(BadRequestObjectResult));
        var badRequest = (BadRequestObjectResult)actionResult;
        Assert.IsTrue(badRequest.Value?.ToString()?.Contains("signature") == true);
    }

    [TestMethod]
    public async Task Post_OversizedFile_ReturnsBadRequest()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);

        var oversizedBytes = new byte[1_024_001];
        var oversizedFile = CreateTestFormFile(oversizedBytes, "large.png");

        var actionResult = await _controller.Post(OrgAId, "Valid Name", oversizedFile, null, null);

        Assert.IsInstanceOfType(actionResult, typeof(BadRequestObjectResult));
        var badRequest = (BadRequestObjectResult)actionResult;
        Assert.IsTrue(badRequest.Value?.ToString()?.Contains("1 MB") == true);
    }
    #endregion

    #region 4. DELETE Endpoints & Scoping
    [TestMethod]
    public async Task Delete_OrgAdmin_OwnOrg_ResetsBranding()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);

        _mockDataService
            .Setup(s => s.ResetBranding(OrgAId))
            .Returns(Task.CompletedTask);

        var actionResult = await _controller.Delete(OrgAId);

        Assert.IsInstanceOfType(actionResult, typeof(OkResult));
        _mockDataService.Verify(s => s.ResetBranding(OrgAId), Times.Once);
    }

    [TestMethod]
    public async Task Delete_MspAdmin_AuthorizedChildOrg_ResetsBranding()
    {
        SetupCaller("mspadmin@root.com", OrgAId, isAdmin: true);

        _mockDataService
            .Setup(s => s.GetOrganizationById(ChildOrgId))
            .ReturnsAsync(Result.Ok(new Organization
            {
                ID = ChildOrgId,
                OrganizationName = "Child Client Org",
                ParentOrganizationId = OrgAId
            }));

        _mockDataService
            .Setup(s => s.ResetBranding(ChildOrgId))
            .Returns(Task.CompletedTask);

        var actionResult = await _controller.Delete(ChildOrgId);

        Assert.IsInstanceOfType(actionResult, typeof(OkResult));
        _mockDataService.Verify(s => s.ResetBranding(ChildOrgId), Times.Once);
    }

    [TestMethod]
    public async Task Delete_AdminCrossTenant_UnrelatedOrgB_ReturnsForbidden()
    {
        SetupCaller("admin@orgA.com", OrgAId, isAdmin: true);

        _mockDataService
            .Setup(s => s.GetOrganizationById(OrgBId))
            .ReturnsAsync(Result.Ok(new Organization
            {
                ID = OrgBId,
                OrganizationName = "Unrelated Org B",
                ParentOrganizationId = null
            }));

        var actionResult = await _controller.Delete(OrgBId);

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.ResetBranding(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_NonAdminUser_ReturnsForbidden()
    {
        SetupCaller("tech@orgA.com", OrgAId, isAdmin: false);

        var actionResult = await _controller.Delete(OrgAId);

        AssertIsForbidden(actionResult);
        _mockDataService.Verify(s => s.ResetBranding(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_Unauthenticated_ReturnsUnauthorized()
    {
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        var actionResult = await _controller.Delete(OrgAId);

        AssertIsUnauthorized(actionResult);
        _mockDataService.Verify(s => s.ResetBranding(It.IsAny<string>()), Times.Never);
    }
    #endregion
}
```

---

### 4.3 DataService Multi-Tenant Isolation Tests Recommendation (`Tests/Server.Tests/DataServiceTests.cs`)

In addition to controller-level mocking, the Worker should append the following test method to `Tests/Server.Tests/DataServiceTests.cs` to verify real database isolation using EF Core InMemory:

```csharp
[TestMethod]
public async Task ApiTokens_And_Branding_StrictOrganizationIsolation()
{
    var orgA = _testData.Org1Id;
    var orgB = _testData.Org2Id;

    // 1. Create API key in Org A
    var createA = await _dataService.CreateApiTokenForOrganization(orgA, "Org A Secret Token", "hashed_secret_a");
    Assert.IsTrue(createA.IsSuccess);

    // 2. Query Org B tokens - must NOT contain Org A token
    var tokensOrgB = _dataService.GetApiTokensForOrganization(orgB);
    Assert.IsFalse(tokensOrgB.Any(t => t.ID == createA.Value.ID), "Org B token query must not return Org A tokens.");

    // 3. Update Org A Branding with colors
    await _dataService.UpdateBrandingInfo(orgA, "Org A Custom Brand", Array.Empty<byte>(), "#112233", "#445566");
    var brandingA = (await _dataService.GetBrandingInfo(orgA)).Value!;
    Assert.AreEqual("Org A Custom Brand", brandingA.Product);
    Assert.AreEqual("#112233", brandingA.PrimaryColor);

    // 4. Verify Org B branding is unaffected
    var brandingB = (await _dataService.GetBrandingInfo(orgB)).Value!;
    Assert.AreNotEqual("Org A Custom Brand", brandingB.Product);
}
```

---

## 5. Verification Method

To verify the test suites independently once written by the Worker:

1. **Verify Backend Build**:
   ```bash
   HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore
   ```
   **Expected**: Exit code 0, 0 warnings, 0 errors.

2. **Verify Server.Tests Build**:
   ```bash
   HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Tests/Server.Tests/Server.Tests.csproj --no-restore
   ```
   **Expected**: Exit code 0, 0 warnings, 0 errors.

3. **Execute ApiKeysControllerTests**:
   ```bash
   HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName~ApiKeysControllerTests" --no-restore
   ```
   **Expected**: Passed: 15, Failed: 0, 100% pass rate.

4. **Execute BrandingControllerTests**:
   ```bash
   HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName~BrandingControllerTests" --no-restore
   ```
   **Expected**: Passed: 15, Failed: 0, 100% pass rate.

5. **Execute Full Suite Regression**:
   ```bash
   HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName!~AgentHubTests" --no-restore
   ```
   **Expected**: 77+ passed tests, 0 failures.

6. **Invalidation Conditions**:
   - Any test returning 200 OK when a cross-tenant request is made by an unauthorized admin.
   - Any test returning 200 OK when a non-admin user requests API keys or modifies branding.
   - Any test failing to retrieve public branding anonymously.
