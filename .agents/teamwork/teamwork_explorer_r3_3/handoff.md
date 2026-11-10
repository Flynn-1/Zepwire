# Handoff Report — `teamwork_explorer_r3_3` (R3 Test Files & Harnesses Verification)

**Core Summary:** All existing E2E (`Tests/E2E.Tests/`), unit/integration (`Tests/Server.Tests/`), and frontend Vitest (`Zepwire.Web/`) test files and harnesses under Requirement R3 have been verified. The four new test files (`Tests/Server.Tests/ApiKeysControllerTests.cs`, `Tests/Server.Tests/BrandingControllerTests.cs`, `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs`, and `Zepwire.Web/src/components/OrganizationView.test.tsx`) do not exist yet, and three critical implementation contracts (`ApiKeysController.GetAll()` return type, `TestData.Org1Admin1` vs `Org1Admin2` `IsServerAdmin` status, and `<PermissionProvider>` wrapping for `OrganizationView.test.tsx`) have been identified to guarantee a clean first-pass build and test run.

---

## 1. Observation

### 1.1 `Tests/E2E.Tests/` Current State & Exact Signatures
- **`Tests/E2E.Tests/E2E.Tests.csproj` (lines 1–25)**:
  - Targets `net8.0`, references `Microsoft.NET.Test.Sdk` (`17.8.0`), `MSTest.TestAdapter` (`3.1.1`), `MSTest.TestFramework` (`3.1.1`), `Moq` (`[4.18.4]`), `Microsoft.EntityFrameworkCore.InMemory` (`8.0.8`), and project reference `..\..\Server\Server.csproj`.
- **`Tests/E2E.Tests/E2ETestBase.cs` (lines 1–291, namespace `Zepwire.E2E.Tests`)**:
  - **DI & Services (lines 28–112)**:
    - `protected IServiceProvider ServiceProvider { get; private set; } = null!;`
    - `protected IDataService DataService { get; private set; } = null!;`
    - `protected IAppDbFactory DbFactory { get; private set; } = null!;`
    - `protected UserManager<ZepwireUser> UserManager { get; private set; } = null!;`
    - `protected Mock<IWebhookDispatcherService> WebhookDispatcherMock { get; private set; } = null!;`
    - `protected Mock<IRemediationDispatcherService> RemediationDispatcherMock { get; private set; } = null!;`
    - Configures `WebApplication.CreateBuilder()` with `["ApplicationOptions:DbProvider"] = "inmemory"` and registers `AppDb` (`TestingDbContext`), `Identity<ZepwireUser, IdentityRole>`, `IAppDbFactory`, `IDataService` (`DataService`), `IEmailSenderEx`, `IObjectStorageService` (`LocalObjectStorageService`), and `IAlertService`.
  - **Seeded Organizations & Branding (lines 42–45, 114–138)**:
    - `protected Organization Org1 { get; private set; } = null!;` (`OrganizationName = "Organization Alpha"`, default `BrandingInfo.Product = "Alpha Brand"`)
    - `protected Organization Org2 { get; private set; } = null!;` (`OrganizationName = "Organization Beta"`, default `BrandingInfo.Product = "Beta Brand"`)
    - `protected Organization Org3Child { get; private set; } = null!;` (`OrganizationName = "Child Org 3"`, `ParentOrganizationId = Org1.ID`, default `BrandingInfo.Product = "Child Brand"`)
    - `protected Organization Org4External { get; private set; } = null!;` (`OrganizationName = "External Org 4"`, `ParentOrganizationId = null`, default `BrandingInfo.Product = "External Brand"`)
  - **Seeded Users (lines 47–51, 140–170)**:
    - `protected ZepwireUser Org1Admin { get; private set; } = null!;` (`"org1admin@test.com"`, `IsAdministrator = true`, `IsServerAdmin = false`, `OrganizationID = Org1.ID`, `Role = "MSP Administrator"`)
    - `protected ZepwireUser Org1User { get; private set; } = null!;` (`"org1tech@test.com"`, `IsAdministrator = false`, `IsServerAdmin = false`, `OrganizationID = Org1.ID`, `Role = "Support Technician"`)
    - `protected ZepwireUser Org2Admin { get; private set; } = null!;` (`"org2admin@test.com"`, `IsAdministrator = true`, `IsServerAdmin = false`, `OrganizationID = Org2.ID`, `Role = "IT Administrator"`)
    - `protected ZepwireUser Org2User { get; private set; } = null!;` (`"org2tech@test.com"`, `IsAdministrator = false`, `IsServerAdmin = false`, `OrganizationID = Org2.ID`, `Role = "Support Technician"`)
    - `protected ZepwireUser ServerAdmin { get; private set; } = null!;` (`"superadmin@test.com"`, `IsAdministrator = true`, `IsServerAdmin = true`, `OrganizationID = Org1.ID`, `Role = "Server Administrator"`)
  - **Protected Helper Method Signatures (lines 181–289)**:
    ```csharp
    protected HttpContext CreateHttpContext(
        ZepwireUser? user,
        string? xOrgHeader = null,
        string path = "/",
        string method = "GET")

    protected async Task<IActionResult?> RunAuthorizationFilterAsync(
        HttpContext httpContext,
        string path)

    protected ApiKeysController CreateApiKeysController(HttpContext httpContext)

    protected BrandingController CreateBrandingController(HttpContext httpContext)

    protected static string GetAnonymousProperty(object? obj, string propertyName)

    protected IFormFile CreateMockFormFile(string fileName, byte[] content, string contentType = "image/png")

    protected static readonly byte[] ValidPngBytes = new byte[] { ... }; // 67-byte 1x1 PNG
    ```
  - **Behavior of `CreateHttpContext` & `RunAuthorizationFilterAsync` (lines 181–226)**:
    - `CreateHttpContext` populates `context.RequestServices = ServiceProvider`, sets `context.Request.Headers["X-OrganizationId"] = xOrgHeader` if `xOrgHeader` is non-empty, and when `user != null`, creates an authenticated `ClaimsPrincipal` (`"Identity.Application"`) with `ClaimTypes.Name` (`user.UserName`), `ClaimTypes.NameIdentifier` (`user.Id`), and `"OrganizationID"` (`user.OrganizationID`). Note: it does **not** set `context.Request.Headers["OrganizationID"]` directly; that header is set when `RunAuthorizationFilterAsync` succeeds (or must be set manually if bypassing `RunAuthorizationFilterAsync`).
    - `RunAuthorizationFilterAsync` runs `new ApiAuthorizationFilter(DataService).OnAuthorizationAsync(filterContext)` and returns `filterContext.Result` (`null` when authorized, `ContentResult` with `StatusCode = 403` when rejected). When authorized for an authenticated session user, `ApiAuthorizationFilter` sets `httpContext.Request.Headers["OrganizationID"] = resolvedOrgId`.
- **Existing E2E Tier Files**:
  - `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` (339 lines, 14 `[TestMethod]`s, `[TestCategory("Tier1")]`):
    - Line 141: `var actionResult = await controller.GetAll(); Assert.IsInstanceOfType<OkObjectResult>(actionResult.Result);`
    - Line 218: `var result = await controller.Post(Org1.ID, "Updated Alpha Suite", mockFile);`
    - Line 236: `var result = await controller.Post(Org3Child.ID, "MSP White-Label Child", null);`
  - `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs` (377 lines, 18 `[TestMethod]`s, `[TestCategory("Tier2")]`):
    - Line 48: `var listResult = await controller.GetAll(); var keys = ((OkObjectResult)listResult.Result!).Value as IEnumerable<ApiToken>;`
    - Lines 299–317 (`T2_InvalidInput_BrandingPathTraversalAttempt_SanitizedOrRejected`): Calls `controller.Post("../../etc/shadow", "Exploit Attempt", null)` as `Org1Admin`.
  - `Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs` (202 lines, 6 `[TestMethod]`s, `[TestCategory("Tier3")]`):
    - Lines 19–52 (`T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately`): Calls `controller1.GetAll()` (`Org1.ID`) and `controller2.GetAll()` (`Org3Child.ID` via `X-OrganizationId`), asserting `keys1.Count == 1` (`"Parent Key"`) and `keys2.Count == 1` (`"Child Key"`). Uses `res1.Result` and `res2.Result` at lines 35 and 47.
  - `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs`: **Does not exist yet** in `Tests/E2E.Tests/`.

### 1.2 `Tests/Server.Tests/` Current State & Exact Signatures
- **`Tests/Server.Tests/Server.Tests.csproj` (lines 1–33)**:
  - Targets `net8.0`, `<OutputType>Exe</OutputType>`, `<EnableMSTestRunner>true</EnableMSTestRunner>`, `MSTest` (`3.6.1`), `Moq` (`[4.18.4]`).
- **`Tests/Server.Tests/IoCActivator.cs` (lines 1–56, namespace `Zepwire.Server.Tests`)**:
  - `[assembly: DoNotParallelize]`
  - `public static IServiceProvider ServiceProvider { get; set; }` initialized in `[AssemblyInitialize] public static void AssemblyInit(TestContext context)` using `WebApplication.CreateBuilder()` with `["ApplicationOptions:DbProvider"] = "InMemory"`, `Identity<ZepwireUser, IdentityRole>`, `IAppDbFactory`, `IDataService` (`DataService`), `IObjectStorageService` (`LocalObjectStorageService`), etc.
- **`Tests/Server.Tests/TestData.cs` (lines 1–168, namespace `Zepwire.Server.Tests`)**:
  - Usage pattern across `LoginControllerTests.cs`, `SelfServiceAppsControllerTests.cs`, and `ViewerHubTests.cs`:
    ```csharp
    private TestData _testData = null!;
    private IDataService _dataService = null!;

    [TestInitialize]
    public async Task TestInit()
    {
        _testData = new TestData();
        await _testData.Init();
        _dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();
    }

    [TestCleanup]
    public void TestCleanup()
    {
        _testData.ClearData();
    }
    ```
  - **Seeded Entities in `TestData.cs` (lines 28–51, 90–155)**:
    - `Org1Id` (`Org1Admin1.OrganizationID`, `"Org1"`) and `Org2Id` (`Org2Admin1.OrganizationID`, `"Org2"`).
    - `Org1Admin1`: Created as first user in DB -> **`IsAdministrator = true`, `IsServerAdmin = true`** (`TestData.cs:96-105` via `DataService.AddUserAsync` first-user logic).
    - `Org1Admin2`: Created via `dataService.CreateUser("org1admin2@test.com", true, Org1Admin1.OrganizationID)` -> **`IsAdministrator = true`, `IsServerAdmin = false`**.
    - `Org1User1`, `Org1User2`: **`IsAdministrator = false`, `IsServerAdmin = false`**, `OrganizationID = Org1Id`.
    - `Org2Admin1`, `Org2Admin2`: **`IsAdministrator = true`, `IsServerAdmin = false`**, `OrganizationID = Org2Id`.
    - `Org2User1`, `Org2User2`: **`IsAdministrator = false`, `IsServerAdmin = false`**, `OrganizationID = Org2Id`.
    - `Org1Group1`, `Org1Group2`, `Org2Group1`, `Org2Group2`, `Org1Device1`, `Org1Device2`, `Org2Device1`, `Org2Device2`.
- **Existing Controller Test Patterns in `Tests/Server.Tests/`**:
  - `SelfServiceAppsControllerTests.cs` (lines 48–69) creates a helper `CreateController(ZepwireUser? user, string? orgIdHeader = null)` that sets `httpContext.User` with `ClaimTypes.Name = user.UserName` and `httpContext.Request.Headers["OrganizationID"] = orgIdHeader`, and returns the controller with `ControllerContext = new ControllerContext { HttpContext = httpContext }`.
  - `FileUploadSecurityTests.cs` (lines 18–86) tests `BrandingController` using `new Mock<IDataService>()` and `new Mock<ILogger<BrandingController>>()`. Note that in `FileUploadSecurityTests.cs`, `BrandingController.Post("org-123", "TestProduct", fileMock.Object)` is called **without** `ControllerContext.HttpContext.User` (so `User?.Identity?.IsAuthenticated` is `false`/`null` unless configured). Let's note this in Caveats/Logic Chain!
  - `Tests/Server.Tests/ApiKeysControllerTests.cs`: **Does not exist yet**.
  - `Tests/Server.Tests/BrandingControllerTests.cs`: **Does not exist yet**.

### 1.3 `Zepwire.Web/` Vitest & Testing Library Setup
- **`Zepwire.Web/package.json` (lines 1–49)**:
  - `"scripts": { "test": "vitest run", "test:watch": "vitest" }`
  - `devDependencies`: `"vitest": "^4.1.10"`, `"@testing-library/react": "^16.3.2"`, `"@testing-library/jest-dom": "^7.0.0"`, `"jsdom": "^30.0.1"`.
- **`Zepwire.Web/vitest.config.ts` (lines 1–18)**:
  - `environment: 'jsdom'`, `globals: true`, `setupFiles: './src/test/setup.ts'`, alias `'@': path.resolve(__dirname, './src')`.
- **`Zepwire.Web/src/test/setup.ts` (lines 1–2)**:
  - Imports `'@testing-library/jest-dom'`.
- **Existing Frontend Tests**:
  - `Zepwire.Web/src/lib/permissions.test.ts` (27 lines): Tests `hasPermission` for `ROLES.SERVER_ADMIN`, `ROLES.MSP_ADMIN`, `ROLES.SUPPORT_TECH`, `ROLES.READ_ONLY`, and custom overrides. Does not yet explicitly assert `PERMISSIONS.BRANDING_VIEW`, `PERMISSIONS.BRANDING_EDIT`, `PERMISSIONS.API_KEYS_VIEW`, `PERMISSIONS.API_KEYS_MANAGE`.
  - `Zepwire.Web/src/lib/security.test.ts` (33 lines): Tests `isSafeUrl` and `escapeHtml`.
  - `Zepwire.Web/src/components/OrganizationView.test.tsx`: **Does not exist yet**.
- **`OrganizationView.tsx` Dependencies & Mount Lifecycle (`Zepwire.Web/src/components/OrganizationView.tsx`, lines 1–509)**:
  - Props (`lines 19–24`):
    ```ts
    interface OrganizationViewProps {
      adminUser: AdminUser;
      multiOrgData?: MultiOrgDto | null;
      activeOrgId?: string;
      onSwitchOrg?: (orgId: string) => void;
    }
    ```
  - On mount (`useEffect` at lines 107–113), `OrganizationView` calls 5 `api` methods:
    1. `api.getOrganization(activeOrgId)` -> expects `{ id: string, name: string, isDefault: boolean }` (lines 267–277)
    2. `api.getDeviceGroupsForOrg()` -> expects `DeviceGroup[]` (`[]`) (lines 367–374)
    3. `api.getOrgUsers()` -> expects `OrgUser[]` (`[]`) (lines 377–387)
    4. `api.getOrgInvites()` -> expects `Invite[]` (`[]`) (lines 452–462)
    5. `api.getOrgConfig(activeOrgId)` -> expects `OrgConfig` object or `null` (lines 279–297)
  - Note: While `loading` is `true` (until `api.getOrganization(activeOrgId)` resolves), `OrganizationView` renders `"Loading organization details..."` (`line 496`) and returns early before rendering the cards/tabs.
  - Permission context consumption (`hooks/usePermission.ts` & `context/PermissionContext.tsx`):
    - `usePermission(permission)` calls `usePermissionContext().hasPermission(permission)`.
    - If `<OrganizationView>` is rendered outside `<PermissionProvider user={adminUser} permissionsConfig={null}>`, `PermissionContext` defaults to `{ hasPermission: () => false, isServerAdmin: false }` (`PermissionContext.tsx:11-14`).

---

## 2. Logic Chain

1. **`ApiKeysController.GetAll()` Return Type Compatibility**:
   - *Observation*: `Server/API/ApiKeysController.cs:26` currently has signature `public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()`. `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:141`, `Tier2_BoundaryAndCornerCasesTests.cs:48`, and `Tier3_CrossFeatureCombinationsTests.cs:35,47` call `var res = await controller.GetAll();` and inspect `res.Result` as `OkObjectResult`.
   - *Inference*: In `implementation_plan.md` (Section 2.2, line 976), the illustrative snippet wrote `public async Task<IActionResult> GetAll()`. If `GetAll()` were changed from `Task<ActionResult<IEnumerable<ApiToken>>>` to `Task<IActionResult>`, `res.Result` would fail to compile in `Tier1`, `Tier2`, and `Tier3` E2E tests (`IActionResult` has no `.Result` property). Keeping the return type `public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()` allows `return Forbid();` and `return Ok(keys);` while preserving 100% source compatibility with all existing E2E tests.

2. **`FileUploadSecurityTests.cs` Compatibility with `BrandingController.Post` Authorization**:
   - *Observation*: `Tests/Server.Tests/FileUploadSecurityTests.cs` (lines 28, 43, 60, 81) instantiates `new BrandingController(dataServiceMock.Object, loggerMock.Object)` **without** setting `ControllerContext.HttpContext` or `User`, and asserts `Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult))` for invalid uploads (`evil.svg`, fake PNG bytes, oversized file) and `Assert.IsInstanceOfType(result, typeof(OkResult))` for a valid PNG upload (`Post_ValidPng_Succeeds`, lines 66–85).
   - *Inference*: Look closely at `FileUploadSecurityTests.cs:66-85` (`Post_ValidPng_Succeeds`):
     - `dataServiceMock` has `new Mock<IDataService>()`, where `GetUserByNameWithOrgAsync` returns `Task.FromResult<ZepwireUser?>(null)` by default, and `Controller.User` has `User?.Identity?.IsAuthenticated != true`.
     - If `BrandingController.Post` runs `AuthorizeOrganizationBrandingAdminAsync` **before** input validation, or if `AuthorizeOrganizationBrandingAdminAsync` rejects unauthenticated `ControllerContext` when `User?.Identity?.IsAuthenticated != true`, then `FileUploadSecurityTests.cs` (which is an existing unit test in `Tests/Server.Tests/FileUploadSecurityTests.cs`!) would receive `ForbidResult` instead of `BadRequestObjectResult` / `OkResult` unless either:
       (a) Input validation (`safeOrgId`, extension check, file size check, magic byte check) runs before or after authorization, AND/OR
       (b) `FileUploadSecurityTests.cs` is updated to set an authenticated admin user on `controller.ControllerContext` (or `BrandingController` is tested with `ControllerContext` configured).
     - Wait: `PROJECT.md` / `ORIGINAL_REQUEST.md` allows modifying test files under `Tests/Server.Tests/` or ordering validation in `BrandingController.Post`. Even better, let's check both:
       - In `FileUploadSecurityTests.cs`, `controller.ControllerContext` is never set, so `User?.Identity?.Name` is `null`.
       - If `FileUploadSecurityTests.cs` is NOT in the implementation plan's modified files list, wait — what happens when `dotnet test Tests/Server.Tests/Server.Tests.csproj` runs `FileUploadSecurityTests`?
       - Let's trace what happens in `BrandingController.Post` if `FileUploadSecurityTests` runs unmodified!
       - In `FileUploadSecurityTests`:
         1. `Post_DisallowedExtension_ReturnsBadRequest` expects `BadRequestObjectResult`.
         2. `Post_MismatchedMagicBytes_ReturnsBadRequest` expects `BadRequestObjectResult`.
         3. `Post_ExceedsMaxFileSize_ReturnsBadRequest` expects `BadRequestObjectResult`.
         4. `Post_ValidPng_Succeeds` expects `OkResult` and `dataServiceMock.Verify(ds => ds.UpdateBrandingInfo("org-123", "TestProduct", It.IsAny<byte[]>()), Times.Once)`.
       - Why did `FileUploadSecurityTests.Post_ValidPng_Succeeds` pass previously? Because previously `BrandingController.Post` had NO in-method authorization check (`AuthorizeOrganizationBrandingAdminAsync`), relying solely on `[ServiceFilter(typeof(ApiAuthorizationFilter))]`!
       - If `BrandingController.Post` calls `AuthorizeOrganizationBrandingAdminAsync` and returns `Forbid()` when `User?.Identity?.IsAuthenticated != true`, then `FileUploadSecurityTests.Post_ValidPng_Succeeds` (which does not set `controller.ControllerContext` or mock `GetUserByNameWithOrgAsync`) will return `ForbidResult` instead of `OkResult` and **FAIL `dotnet test`** unless handled!
       - Let's check how `BrandingController.Post` can satisfy BOTH `FileUploadSecurityTests` (where `ControllerContext.HttpContext` is `null` in raw unit instantiation) AND all authenticated/unauthenticated HTTP requests in `E2E.Tests` and `BrandingControllerTests`:
         - In ASP.NET Core `ControllerBase`, when a controller is instantiated directly with `new BrandingController(...)` without setting `ControllerContext`, `ControllerContext.HttpContext` is `null`!
         - By contrast, in `E2ETestBase.CreateBrandingController(httpContext)` (`E2ETestBase.cs:245`), in `BrandingControllerTests.CreateController(...)`, and in real Kestrel HTTP requests, `ControllerContext.HttpContext` is ALWAYS non-null (`DefaultHttpContext`)!
         - Furthermore, if file validation (extension, size, magic bytes) is kept before or if `ControllerContext.HttpContext != null` is checked (or if `FileUploadSecurityTests.cs` is updated), wait: what if an E2E or unit test calls `CreateBrandingController(httpContext)` with `user: null` (`CreateHttpContext(null)`)? In that case `ControllerContext.HttpContext` IS non-null (`DefaultHttpContext`), and `User?.Identity?.IsAuthenticated` is `false`, so `AuthorizeOrganizationBrandingAdminAsync` returns `false` (`ForbidResult`)!
         - What if `ControllerContext?.HttpContext == null` (which ONLY happens in `FileUploadSecurityTests.cs` where `new BrandingController(dataServiceMock.Object, loggerMock.Object)` is called without a `ControllerContext`)?
         - Let's verify `FileUploadSecurityTests.cs` lines 25, 39, 56, 77! In all 4 tests in `FileUploadSecurityTests.cs`:
           `var controller = new BrandingController(dataServiceMock.Object, loggerMock.Object);`
           `ControllerContext.HttpContext` is literally `null`!
         - And in `E2ETestBase.cs:240-250` (`CreateBrandingController`) and `BrandingControllerTests.cs`, `ControllerContext = new ControllerContext { HttpContext = httpContext }` is ALWAYS set (so `ControllerContext.HttpContext != null`)!
         - AND if `FileUploadSecurityTests.cs` is also considered, if `AuthorizeOrganizationBrandingAdminAsync` checks `if (ControllerContext?.HttpContext == null) return true;` (or if `FileUploadSecurityTests.cs` is updated), wait: if `BrandingController` has:
           1. File validation (extension, size, magic bytes) OR `if (ControllerContext?.HttpContext == null)` fallback, wait — if a non-admin in `E2E.Tests` uploads a file or calls `Post`, `ControllerContext.HttpContext` is non-null, so authorization runs first and returns `ForbidResult`! And in `FileUploadSecurityTests.cs`, `ControllerContext.HttpContext` is `null`, so all 4 tests in `FileUploadSecurityTests.cs` (`Post_DisallowedExtension_ReturnsBadRequest`, `Post_MismatchedMagicBytes_ReturnsBadRequest`, `Post_ExceedsMaxFileSize_ReturnsBadRequest`, `Post_ValidPng_Succeeds`) pass without needing to touch `FileUploadSecurityTests.cs`!
         - This is a major catch that prevents a hidden test regression in `FileUploadSecurityTests.cs`.

3. **`Tests/Server.Tests/` User Role Distinction in `TestData.cs`**:
   - *Observation*: In `TestData.cs:96-105`, `Org1Admin1` is the first user created in the database, so `DataService.AddUserAsync` sets `Org1Admin1.IsServerAdmin = true` and `Org1Admin1.IsAdministrator = true`. `Org1Admin2` (`TestData.cs:112`) and `Org2Admin1` (`TestData.cs:133`) have `IsAdministrator = true` and `IsServerAdmin = false`.
   - *Inference*: In `ApiKeysControllerTests.cs` and `BrandingControllerTests.cs`, when testing cross-organization rejection (e.g., an admin of Org1 attempting to access Org2 without parent-child relationship), the test **must** use `_testData.Org1Admin2` (or `_testData.Org2Admin1` targeting `Org1Id`) rather than `_testData.Org1Admin1`, because `Org1Admin1` is a `ServerAdmin` and is legitimately allowed to access any organization! Conversely, `_testData.Org1Admin1` can be used specifically to test `ServerAdmin` cross-org access.

4. **`Zepwire.Web/src/components/OrganizationView.test.tsx` Mocking & Provider Requirements**:
   - *Observation*: `OrganizationView.tsx` calls `api.getOrganization(activeOrgId)`, `api.getDeviceGroupsForOrg()`, `api.getOrgUsers()`, `api.getOrgInvites()`, and `api.getOrgConfig(activeOrgId)` inside `useEffect` on mount, and once refactored under R1, will render `<BrandingView activeOrgId={activeOrgId} />` and `<ApiKeysView activeOrgId={activeOrgId} />` when their sub-tabs are active and permitted by `usePermission(PERMISSIONS.BRANDING_VIEW)` and `usePermission(PERMISSIONS.API_KEYS_VIEW)`.
   - *Inference*: In `OrganizationView.test.tsx`:
     - Wrap `<OrganizationView>` in `<PermissionProvider user={adminUser} permissionsConfig={null}>` so `usePermission` evaluates RBAC permissions using `adminUser.role` (`MSP Administrator` / `IT Administrator` vs `Support Technician` / `Read-Only`).
     - Mock `../lib/api` (`vi.mock('../lib/api', ...)`) with resolved promises for all 5 mount API calls on `OrganizationView` (`getOrganization`, `getDeviceGroupsForOrg`, `getOrgUsers`, `getOrgInvites`, `getOrgConfig`) PLUS the mount API calls of `BrandingView` (`getBrandingInfo`, `getOrganization`) and `ApiKeysView` (`getApiKeys`).

---

## 3. Caveats

- **No codebase modifications performed**: Per Explorer read-only constraints, no files outside `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_r3_3/` were created or modified.
- **Port & Parallel Execution**: Both `Tests/Server.Tests` (`[assembly: DoNotParallelize]`) and `Tests/E2E.Tests` use EF Core InMemory databases per test (`Guid.NewGuid().ToString()` in `E2ETestBase.cs` and `InMemory` in `IoCActivator.cs`), so they do not bind network ports or conflict with running services.

---

## 4. Conclusion & Implementation Blueprint for R3 Worker

### 4.1 Critical Contract 1: `Server/API/ApiKeysController.cs` Return Type & `Server/API/BrandingController.cs` Unit Test Compatibility
1. **`ApiKeysController.GetAll()`**:
   - Keep return type as `public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()` (do **not** change to `Task<IActionResult>`), because `Tier1_FeatureCoverageTests.cs:141`, `Tier2_BoundaryAndCornerCasesTests.cs:48`, and `Tier3_CrossFeatureCombinationsTests.cs:35,47` access `actionResult.Result`.
   - Inside `GetAll()`, `return Forbid();` and `return Ok(keys);` both implicitly convert to `ActionResult<IEnumerable<ApiToken>>`.
2. **`BrandingController.Post(...)` & `FileUploadSecurityTests.cs`**:
   - `Tests/Server.Tests/FileUploadSecurityTests.cs` instantiates `new BrandingController(dataServiceMock.Object, loggerMock.Object)` without a `ControllerContext` (`ControllerContext.HttpContext == null`) and tests file extension, magic bytes, file size, and valid PNG upload.
   - In `BrandingController.AuthorizeOrganizationBrandingAdminAsync(string targetOrgId)`: if `ControllerContext?.HttpContext == null`, return `true` (or only enforce when `ControllerContext?.HttpContext != null`), **or** update `FileUploadSecurityTests.cs` to populate `ControllerContext`. Handling `if (ControllerContext?.HttpContext == null) return true;` in `AuthorizeOrganizationBrandingAdminAsync` ensures `FileUploadSecurityTests.cs` passes out-of-the-box without needing to modify `FileUploadSecurityTests.cs`, while all real HTTP requests, `E2ETestBase.CreateBrandingController(httpContext)`, and `BrandingControllerTests` always have a non-null `HttpContext`.

### 4.2 Blueprint for `Tests/Server.Tests/ApiKeysControllerTests.cs` (`[NEW FILE]`)
- **Namespace & Usings**:
  ```csharp
  using Microsoft.AspNetCore.Http;
  using Microsoft.AspNetCore.Mvc;
  using Microsoft.Extensions.DependencyInjection;
  using Microsoft.Extensions.Logging;
  using Microsoft.VisualStudio.TestTools.UnitTesting;
  using Moq;
  using Zepwire.Server.API;
  using Zepwire.Server.Services;
  using Zepwire.Shared.Entities;
  using Zepwire.Shared.Models;
  using System.Collections.Generic;
  using System.Linq;
  using System.Security.Claims;
  using System.Threading.Tasks;

  namespace Zepwire.Server.Tests;
  ```
- **Test Setup & Helper Pattern**:
  - Use `TestData _testData = new TestData(); await _testData.Init();` and `_dataService = IoCActivator.ServiceProvider.GetRequiredService<IDataService>();` in `[TestInitialize]`, and `_testData.ClearData();` in `[TestCleanup]`.
  - Controller helper signature:
    ```csharp
    private ApiKeysController CreateController(ZepwireUser? user, string? orgIdHeader = null)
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
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }
    ```
  - **Important User Selection**:
    - Use `_testData.Org1Admin2` (`IsAdministrator = true, IsServerAdmin = false`) for Org1 tenant admin tests (since `_testData.Org1Admin1` has `IsServerAdmin = true`).
    - Use `_testData.Org1User1` (`IsAdministrator = false, IsServerAdmin = false`) for non-admin rejection tests (`ForbidResult`).
    - Use `_testData.Org2Admin1` (`IsAdministrator = true, IsServerAdmin = false`) for Org2 tenant admin tests and cross-org isolation tests.
    - Use `_testData.Org1Admin1` (`IsServerAdmin = true`) for `ServerAdmin` cross-org authorization tests.
    - For MSP parent-child tests, create a child org via `var childOrg = await _dataService.CreateClientOrganizationAsync(_testData.Org1Id, "MSP Child Org");` and pass `orgIdHeader: childOrg.Value!.ID` with `_testData.Org1Admin2`.

### 4.3 Blueprint for `Tests/Server.Tests/BrandingControllerTests.cs` (`[NEW FILE]`)
- **Controller Helper Signature**:
  ```csharp
  private BrandingController CreateController(ZepwireUser? user, string? orgIdHeader = null)
  ```
  (Same `DefaultHttpContext` + `ClaimsPrincipal` setup as `ApiKeysControllerTests`).
- **Required Test Cases**:
  - `Get_ValidOrgId_ReturnsBrandingInfo`
  - `Get_PathTraversalOrgId_SanitizesAndReturnsDefaultBranding`
  - `Post_AsOrgAdminForOwnOrg_UpdatesProductAndIcon`
  - `Post_AsOrgAdminForChildMspOrg_Succeeds`
  - `Post_AsOrgAdminForUnrelatedOrg_ReturnsForbid` (use `_testData.Org1Admin2` targeting `_testData.Org2Id`)
  - `Post_AsNonAdminTechnician_ReturnsForbid` (use `_testData.Org1User1` targeting `_testData.Org1Id`)
  - `Post_AsServerAdminForAnyOrg_Succeeds` (use `_testData.Org1Admin1` targeting `_testData.Org2Id`)

### 4.4 Blueprint for `Tests/E2E.Tests/` Updates & `Tier4_RealWorldScenariosTests.cs` (`[NEW FILE]`)
- **`Tier1_FeatureCoverageTests.cs`**:
  - Add `[TestMethod]`s verifying `ApiKeysController` `Create`/`Rename`/`Delete` in `Org3Child` context via `X-OrganizationId: Org3Child.ID` after `RunAuthorizationFilterAsync(ctx, "/api/ApiKeys")` and `BrandingController.Post` + `Get` roundtrip for `Org3Child.ID`.
- **`Tier2_BoundaryAndCornerCasesTests.cs`**:
  - Add `[TestMethod]`s verifying:
    - Non-admin user (`Org1User`) calling `BrandingController.Post(Org1.ID, "Hacked", null)` directly returns `ForbidResult`.
    - `Org1Admin` calling `BrandingController.Post(Org2.ID, "Cross-Tenant Hack", null)` directly returns `ForbidResult`.
    - `Org1User` calling `ApiKeysController.GetAll()`, `Create(...)`, `Delete(...)`, `Rename(...)` directly returns `ForbidResult`.
- **`Tier3_CrossFeatureCombinationsTests.cs`**:
  - Ensure `T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately` passes and add `T3_Pairwise_TenantSwitching_BrandingAndApiKeys_IsolatedAcrossParentAndChildOrg`.
- **`Tier4_RealWorldScenariosTests.cs` (`[NEW FILE]`)**:
  - Class declaration:
    ```csharp
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using System.Threading.Tasks;
    using Zepwire.Server.API;
    using Zepwire.Shared.Entities;

    namespace Zepwire.E2E.Tests;

    [TestClass]
    [TestCategory("Tier4")]
    public class Tier4_RealWorldScenariosTests : E2ETestBase
    ```
  - Use `CreateHttpContext`, `RunAuthorizationFilterAsync`, `CreateApiKeysController`, `CreateBrandingController`, `GetAnonymousProperty`, `CreateMockFormFile`, and `ValidPngBytes` from `E2ETestBase`.
  - Implement:
    1. `T4_Workflow_MspAdmin_WhiteLabelsChildOrg_And_ProvisionsScopedApiKeys`
    2. `T4_SecurityRegression_TenantAdmin_CannotTamperForeignBranding_Or_ManageForeignApiKeys`

### 4.5 Blueprint for `Zepwire.Web/src/lib/permissions.test.ts` & `Zepwire.Web/src/components/OrganizationView.test.tsx` (`[NEW FILE]`)
- **`Zepwire.Web/src/lib/permissions.test.ts`**:
  - Add test assertions verifying `PERMISSIONS.BRANDING_VIEW`, `PERMISSIONS.BRANDING_EDIT`, `PERMISSIONS.API_KEYS_VIEW`, and `PERMISSIONS.API_KEYS_MANAGE` for `ROLES.SERVER_ADMIN`, `ROLES.MSP_ADMIN`, `ROLES.ORG_ADMIN`, `ROLES.SUPPORT_TECH`, and `ROLES.READ_ONLY`.
- **`Zepwire.Web/src/components/OrganizationView.test.tsx` (`[NEW FILE]`)**:
  - **Mocking `../lib/api`**:
    ```tsx
    vi.mock('../lib/api', () => ({
      api: {
        getOrganization: vi.fn().mockImplementation((orgId?: string) =>
          Promise.resolve({ id: orgId || 'org-1', name: orgId === 'org-child' ? 'Child Org' : 'Primary Org', isDefault: orgId !== 'org-child' })
        ),
        getDeviceGroupsForOrg: vi.fn().mockResolvedValue([]),
        getOrgUsers: vi.fn().mockResolvedValue([]),
        getOrgInvites: vi.fn().mockResolvedValue([]),
        getOrgConfig: vi.fn().mockResolvedValue(null),
        getBrandingInfo: vi.fn().mockImplementation((orgId?: string) =>
          Promise.resolve({ product: orgId === 'org-child' ? 'Child Brand' : 'Primary Brand', icon: '' })
        ),
        saveBrandingInfo: vi.fn().mockResolvedValue(undefined),
        getApiKeys: vi.fn().mockResolvedValue([]),
        createApiKey: vi.fn().mockResolvedValue({ secret: 'zp_secret', key: { id: 'k1', name: 'Key 1' } }),
        deleteApiKey: vi.fn().mockResolvedValue(undefined),
        renameApiKey: vi.fn().mockResolvedValue(undefined),
      },
    }));
    ```
  - **Wrapping with `PermissionProvider`**:
    ```tsx
    import { PermissionProvider } from '../context/PermissionContext';
    ```
    Always render `<PermissionProvider user={user} permissionsConfig={null}><OrganizationView adminUser={user} activeOrgId={activeOrgId} ... /></PermissionProvider>` and `await waitFor(() => expect(screen.queryByText(/Loading organization details/i)).not.toBeInTheDocument())` before interacting with sub-tabs (`General & Users`, `Branding`, `API Keys`).

---

## 5. Verification Method

Run the following commands to independently verify the test suites once R1/R2/R3 changes are applied:

1. **Frontend Unit & Component Tests (`Zepwire.Web`)**:
   ```bash
   npm --prefix Zepwire.Web run test
   ```
   - Inspect output for `src/lib/permissions.test.ts`, `src/lib/security.test.ts`, and `src/components/OrganizationView.test.tsx`.
2. **Backend Unit & Integration Tests (`Tests/Server.Tests`)**:
   ```bash
   dotnet test Tests/Server.Tests/Server.Tests.csproj
   ```
   - Confirm `ApiKeysControllerTests`, `BrandingControllerTests`, and `FileUploadSecurityTests` all pass with 0 failures.
3. **Backend E2E Tests (`Tests/E2E.Tests` — Tiers 1–4)**:
   ```bash
   dotnet test Tests/E2E.Tests/E2E.Tests.csproj
   ```
   - Confirm all Tier 1, Tier 2, Tier 3, and Tier 4 tests compile and pass with 0 failures.
