# Handoff Report — Backend (`Server`) R2 Verification & `Tests/` Interface Impact Analysis

**Core Summary**: All 9 Backend (`Server`) files targeted under R2 exist at their exact paths and total line counts in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`, and no existing test mocks/stubs across `Tests/` are broken by adding optional parameters to `IUserDataService` and `IOrganizationDataService`. However, **5 specific code adjustments** must be observed when applying the Section 3.2 snippets (most notably preserving `Task<ActionResult<IEnumerable<ApiToken>>>` on `ApiKeysController.GetAll()`, preserving `GetApiKey(string keyId)` on `IUserDataService.cs:35`, and adding required `using` directives in `PermissionResolver.cs` and `ApiKeysController.cs`).

---

## 1. Observation

### 1.1 File-by-File Verification Against `implementation_plan.md` (Sections 1 & 3.2)

| # | File Path | Total Lines (Plan vs. Disk) | Target Line Numbers & Current Code on Disk | Match Status & Required Adjustments |
|---|---|---|---|---|
| 1 | `/Users/sam/Documents/zepwire/Server/Auth/PermissionResolver.cs` | Plan: `154`<br>Disk: `154` | Lines `1-3`:<br>`1: using Zepwire.Server.Models;`<br>`2: `<br>`3: namespace Zepwire.Server.Auth;`<br>Class `PermissionResolver` spans lines `11-153`. | **Matches**, with **Adjustment #1**: Must add `using Zepwire.Shared.Entities;` at line 1 so `ZepwireUser` resolves in `IsOrganizationAdmin(ZepwireUser? user)` and `ResolveEffectiveRole(ZepwireUser? user)`. |
| 2 | `/Users/sam/Documents/zepwire/Server/Auth/ApiAuthorizationFilter.cs` | Plan: `339`<br>Disk: `339` | Exact target lines on disk:<br>- Line `76`: `if (userResult.Value.IsAdministrator)`<br>- Line `105`: `if (!userResult.Value.IsAdministrator)`<br>- Line `116`: `if (!userResult.Value.IsAdministrator)`<br>- Line `124`: `var role = userResult.Value.UserOptions?.Role ?? "Support Technician";`<br>- Line `144`: `if (!userResult.Value.IsAdministrator)` | **Exact 100% Match**. Note: Executive Summary (`line 11`) mentions `lines 192-218` for `X-OrganizationId` interception, which actually resides at `lines 57-98`, while Section 1.2 (`line 40`) and Section 3.2.1 (`line 743`) cite the exact lines `76, 105, 116, 124, 144`. |
| 3 | `/Users/sam/Documents/zepwire/Server/Auth/RequiresPermissionAttribute.cs` | Plan: `91`<br>Disk: `91` | Exact target lines on disk (`lines 46-55`):<br>`46: if (userResult.Value.IsServerAdmin)`<br>`47: {`<br>`48:     return;`<br>`49: }`<br>`50: `<br>`51: var role = userResult.Value.UserOptions?.Role ?? "Support Technician";`<br>`52: var config = await _dataService.GetRolePermissions();` | **Exact Match** at line `51`: replace `var role = userResult.Value.UserOptions?.Role ?? "Support Technician";` with `var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);`. |
| 4 | `/Users/sam/Documents/zepwire/Server/API/LoginController.cs` | Plan: `812`<br>Disk: `812` | `Me()` action spans lines `214-300`:<br>- Line `221`: `var role = userResult.Value.UserOptions?.Role ?? (userResult.Value.IsAdministrator ? "IT Administrator" : "Support Technician");`<br>- Line `247`: `else if (p == "api-keys" \|\| p == "api-keys:view") tabSet.Add("api-keys");`<br>- Line `253`: `else if (p == "branding" \|\| p == "branding:view") tabSet.Add("branding");`<br>- Lines `270-276`: fallback `allowedTabs` list containing `"branding"` (`line 273`) and `"api-keys"` (`line 274`).<br>- Lines `283-296`: `return Ok(new { Id = ..., Name = ..., Email = ..., OrganizationId = ..., IsServerAdmin = ..., IsRootServerAdmin = ..., IsMspAccount = ..., Role = role, AllowedTabs = allowedTabs, AllowedPermissions = allowedPermissions, MessageOfTheDay = ... });` | **Matches with Adjustment #2**: The plan's `BEFORE` block (`lines 759-785`) is a simplified approximation of `lines 237-277`. On disk, `LoginController.cs` uses local variable `role` (not `userRole`), checks `"self-service-apps:view"` / `"audit-logs:view"`, and has `if (userResult.Value.IsServerAdmin)` at `lines 259-264`. Preserve the existing structure at `lines 237-267` and only change lines `221`, `247`, `253`, `273-274`, and add `IsAdministrator = userResult.Value.IsAdministrator` in `lines 283-296`. |
| 5 | `/Users/sam/Documents/zepwire/Server/API/BrandingController.cs` | Plan: `103`<br>Disk: `103` | Exact target lines on disk:<br>- `Get(string organizationId)`: lines `25-35`<br>- `GetDefault()`: lines `37-53`<br>- `Post(string organizationId, [FromForm] string productName, [FromForm] IFormFile? icon)`: lines `55-91`<br>- `Delete(string organizationId)`: lines `93-101` | **Exact Match**. Replacing lines `55-101` with the Section 3.2.2 implementation (`lines 838-946` of `implementation_plan.md`) preserves all validation strings (`"File size must be under 1 MB."`, `"Only PNG, JPEG, ICO, GIF, or WEBP images are allowed (SVG is not supported for security reasons)."`, `"Uploaded file content does not match the image signature."`) and adds `AuthorizeOrganizationBrandingAdminAsync` + optional `primaryColor`/`secondaryColor`. |
| 6 | `/Users/sam/Documents/zepwire/Server/API/ApiKeysController.cs` | Plan: `103`<br>Disk: `103` | Exact target lines on disk:<br>- Lines `1-6`: `using` directives (currently missing `using Zepwire.Server.Extensions;`)<br>- Line `26`: `public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()`<br>- Line `40`: `public async Task<IActionResult> Create([FromBody] CreateKeyRequest request)`<br>- Line `60-62`: `[HttpPut("{keyId}/rename")] [RequiresPermission("api-keys:view")] public async Task<IActionResult> Rename(...)`<br>- Line `74-76`: `[HttpDelete("{keyId}")] [RequiresPermission("api-keys:delete")] public async Task<IActionResult> Delete(...)`<br>- Lines `93-101`: `CreateKeyRequest` and `RenameKeyRequest` DTO classes. | **Matches with Critical Adjustment #3**:<br>1. **Keep `public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()`** on line `26` (do NOT change return type to `Task<IActionResult>` as written in plan line `976`), because `Tier1_FeatureCoverageTests.cs:141-142`, `Tier2_BoundaryAndCornerCasesTests.cs:48`, and `Tier3_CrossFeatureCombinationsTests.cs:33,47` call `(await controller.GetAll()).Result`!<br>2. **Add `using Zepwire.Server.Extensions;`** at top of `ApiKeysController.cs` for `Request.Headers.TryGetOrganizationId(...)`. |
| 7 | `/Users/sam/Documents/zepwire/Server/Services/Domain/IUserDataService.cs` | Plan: `39`<br>Disk: `39` | Exact lines `32-37` on disk:<br>`32: Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash);`<br>`33: Task<Result> DeleteApiToken(string userName, string tokenId);`<br>`34: ApiToken[] GetAllApiTokens(string userId);`<br>`35: Task<Result<ApiToken>> GetApiKey(string keyId);`<br>`36: Task<Result> RenameApiToken(string userName, string tokenId, string tokenName);`<br>`37: Task<bool> ValidateApiKey(string keyId, string apiSecret, string requestPath, string remoteIP);` | **Matches with Critical Adjustment #4**: Line `35` on disk is `Task<Result<ApiToken>> GetApiKey(string keyId);`. The snippet in `implementation_plan.md` line `1129` accidentally wrote `Task<Result<ApiToken>> GetApiToken(string apiToken);`. **Do NOT rename `GetApiKey` to `GetApiToken`** — `DataService.cs:1289`, `ApiAuthorizationFilter.cs:173`, and `ExpiringTokenFilter.cs:88` depend on `GetApiKey(string keyId)`. |
| 8 | `/Users/sam/Documents/zepwire/Server/Services/Domain/IOrganizationDataService.cs` | Plan: `34`<br>Disk: `34` | Exact lines `29-32` on disk:<br>`29: Task ResetBranding(string organizationId);`<br>`30: Task SetIsDefaultOrganization(string orgId, bool isDefault);`<br>`31: Task UpdateBrandingInfo(string organizationId, string productName, byte[] iconBytes);`<br>`32: Task<Result> UpdateOrganizationName(string orgId, string newName);` | **Matches with Minor Line-Number Note (#5)**: `UpdateBrandingInfo` is on **line 31** (whereas the plan table/header cites line 29, which is `ResetBranding`). |
| 9 | `/Users/sam/Documents/zepwire/Server/Services/DataService.cs` | Plan: `2816`<br>Disk: `2816` | Exact target method line ranges on disk:<br>- `CreateApiToken`: lines `666-686`<br>- `DeleteApiToken`: lines `780-803`<br>- `GetAllApiTokens`: lines `1121-1137`<br>- `RenameApiToken`: lines `2053-2075`<br>- `UpdateBrandingInfo`: lines `2249-2275` | **Exact Match**. All 5 methods are at the exact line ranges cited in `implementation_plan.md`. Note: in `GetAllApiTokens` (`lines 1132-1136`), keeping `.AsNoTracking()` before `.Where(x => x.OrganizationID == targetOrgId)` is safe and matches existing behavior. |

---

### 1.2 Verification of `IUserDataService`, `IOrganizationDataService`, and `IDataService` Implementations & Mocks in `Tests/`

1. **Interface Hierarchy (`Server/Services/DataService.cs:25-39`)**:
   - `IDataService` inherits `IDeviceDataService, IUserDataService, IAlertDataService, IScriptDataService, IOrganizationDataService`.
   - `DataService` (`line 41`) is the **only** concrete class in the entire solution implementing `IDataService`, `IUserDataService`, or `IOrganizationDataService` (confirmed via `grep_search` across `/Users/sam/Documents/zepwire`).
2. **Existing `Tests/` Usage**:
   - No test file in `Tests/` directly references `IUserDataService` or `IOrganizationDataService`.
   - `IDataService` is referenced in 16 files under `Tests/`:
     - **Real `DataService` via DI**: `E2ETestBase.cs`, `IoCActivator.cs`, `SelfServiceAppsControllerTests.cs`, `ViewerHubTests.cs`, `SettingsCacheTests.cs`, `AdversarialChallengeTests.cs`, `DataServiceTests.cs`, `ScriptingControllerTests.cs`, `TestData.cs`, `LoginControllerTests.cs`, `AgentHubTests.cs`, `CircuitConnectionTests.cs`, `AdversarialSecurityChallengeTests.cs`.
     - **`Mock<IDataService>` (Moq)**:
       1. `Tests/Server.Tests/ScriptResultsControllerTests.cs` (`lines 18, 26`)
       2. `Tests/Server.Tests/DevicesControllerTests.cs` (`lines 20, 29`)
       3. `Tests/Server.Tests/SavedScriptsControllerTests.cs` (`lines 17, 23`)
       4. `Tests/Server.Tests/AuthAndSecurityControllerTests.cs` (`lines 23, 30`)
       5. `Tests/Server.Tests/ScriptScheduleDispatcherTests.cs` (`lines 20, 72`)
   - `grep_search` across `Tests/` for `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, `RenameApiToken`, and `UpdateBrandingInfo` returned **0 matches**. None of the existing `Mock<IDataService>` tests set up or invoke any of those 5 methods.

---

## 2. Logic Chain

1. **Why `ApiKeysController.GetAll()` Must Return `Task<ActionResult<IEnumerable<ApiToken>>>` (Adjustment #3)**:
   - In `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:138-142`:
     ```csharp
     var actionResult = await controller.GetAll();
     Assert.IsInstanceOfType<OkObjectResult>(actionResult.Result);
     var keys = ((OkObjectResult)actionResult.Result).Value as IEnumerable<ApiToken>;
     ```
   - Similarly, `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs:45-48` (`var getResult = await controller.GetAll(); var okResult = (OkObjectResult)getResult.Result!;`) and `Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs:33,47` (`var res1 = (OkObjectResult)(await controller1.GetAll()).Result!;`) access `.Result` on the awaited return value.
   - Because `IActionResult` has no `.Result` property, changing `GetAll()`'s signature from `Task<ActionResult<IEnumerable<ApiToken>>>` to `Task<IActionResult>` (as written in `implementation_plan.md:976`) would cause CS1061 compilation errors in `Tier1_FeatureCoverageTests.cs`, `Tier2_BoundaryAndCornerCasesTests.cs`, and `Tier3_CrossFeatureCombinationsTests.cs`.
   - Keeping `public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()` supports `return Unauthorized();`, `return Forbid();`, and `return Ok(tokens);` (all inherit from `ActionResult`, which implicitly converts to `ActionResult<T>` with `.Result` populated) while maintaining 100% compatibility with all existing E2E tests.

2. **Why `IUserDataService.GetApiKey(string keyId)` Must Not Be Renamed (Adjustment #4)**:
   - `Server/Services/Domain/IUserDataService.cs:35` declares `Task<Result<ApiToken>> GetApiKey(string keyId);`, implemented at `Server/Services/DataService.cs:1289` and called at `Server/Auth/ApiAuthorizationFilter.cs:173` and `Server/Auth/ExpiringTokenFilter.cs:88`.
   - The snippet in `implementation_plan.md:1129` inadvertently wrote `Task<Result<ApiToken>> GetApiToken(string apiToken);`. Keeping `Task<Result<ApiToken>> GetApiKey(string keyId);` prevents breaking `DataService`, `ApiAuthorizationFilter`, and `ExpiringTokenFilter`.

3. **Why Adding Optional Parameters to `IUserDataService` and `IOrganizationDataService` Is Safe for Existing Tests, With One Caveat for New Moq Tests**:
   - All existing callers in `Server/` and `Tests/` either call `DataService` directly or use `Mock<IDataService>` without setting up `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, `RenameApiToken`, or `UpdateBrandingInfo`.
   - When writing the new unit tests (`Tests/Server.Tests/ApiKeysControllerTests.cs` and `Tests/Server.Tests/BrandingControllerTests.cs`), if the test uses `IoCActivator` / in-memory `DataService` (or `E2ETestBase` pattern), optional parameters work seamlessly. If the test uses `Mock<IDataService>.Setup(...)`, C# expression trees (`CS0854: An expression tree may not contain a call or invocation that uses optional arguments`) require passing all parameters explicitly in `.Setup(...)` / `.Verify(...)` calls (e.g., `_mockDataService.Setup(s => s.GetAllApiTokens(userId, targetOrgId))`).

4. **Why `LoginController.Me()` Should Be Patched Precisely In-Place (Adjustment #2)**:
   - `Server/API/LoginController.cs:237-277` on disk uses `role` (not `userRole`), checks `"self-service-apps:view"` and `"audit-logs:view"`, and appends `"server-logs"`, `"server-config"`, `"server-tenants"` when `userResult.Value.IsServerAdmin` is true (`lines 259-264`).
   - Replacing `lines 221-296` using the exact existing code structure while updating line `221` (`PermissionResolver.ResolveEffectiveRole(userResult.Value)`), line `247` (`tabSet.Add("organization")` for `api-keys`), line `253` (`tabSet.Add("organization")` for `branding`), lines `273-274` (removing `"branding"` and `"api-keys"` from fallback `allowedTabs`), and adding `IsAdministrator = userResult.Value.IsAdministrator` at line `291` avoids accidentally dropping server-admin tabs or changing permission string checks.

---

## 3. Caveats

- **Read-Only Scope**: Per instructions, no files in the repository were modified during this investigation; only Frontend (`Zepwire.Web`) files outside the Backend (`Server`) + `Tests/` scope were left to the sibling frontend explorer agent.

---

## 4. Conclusion

The Backend (`Server`) portion of `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` is verified against the current files on disk and is ready for implementation, provided the implementer applies these **5 exact adjustments**:

1. **`Server/Auth/PermissionResolver.cs`**:
   - Add `using Zepwire.Shared.Entities;` at line 1 when adding `IsOrganizationAdmin(ZepwireUser? user)` and `ResolveEffectiveRole(ZepwireUser? user)`.
2. **`Server/API/ApiKeysController.cs`**:
   - Add `using Zepwire.Server.Extensions;` at line 1 so `Request.Headers.TryGetOrganizationId(out var requestedOrgId)` resolves.
   - **Keep `public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()`** at line 26 (do NOT change to `Task<IActionResult>`), so `actionResult.Result` in `Tier1_FeatureCoverageTests.cs:141-142`, `Tier2_BoundaryAndCornerCasesTests.cs:48`, and `Tier3_CrossFeatureCombinationsTests.cs:33,47` compiles and passes.
3. **`Server/Services/Domain/IUserDataService.cs` (`lines 32-36`)**:
   - Keep line 35 as `Task<Result<ApiToken>> GetApiKey(string keyId);` (do NOT change to `GetApiToken`). Exact lines `32-36`:
     ```csharp
     Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash, string? organizationId = null);
     Task<Result> DeleteApiToken(string userName, string tokenId, string? organizationId = null);
     ApiToken[] GetAllApiTokens(string userId, string? organizationId = null);
     Task<Result<ApiToken>> GetApiKey(string keyId);
     Task<Result> RenameApiToken(string userName, string tokenId, string tokenName, string? organizationId = null);
     ```
4. **`Server/Services/Domain/IOrganizationDataService.cs` (`line 31`)**:
   - Target line `31` (not line 29, which is `ResetBranding`):
     ```csharp
     Task UpdateBrandingInfo(string organizationId, string? productName, byte[]? iconBytes, string? primaryColor = null, string? secondaryColor = null);
     ```
5. **`Server/API/LoginController.cs` (`lines 221-296`)**:
   - Preserve existing local variable `role` and existing `lines 237-267` structure (including `if (userResult.Value.IsServerAdmin)` at `lines 259-264`), updating:
     - Line `221`: `var role = Zepwire.Server.Auth.PermissionResolver.ResolveEffectiveRole(userResult.Value);`
     - Line `247`: `else if (p == "api-keys" || p == "api-keys:view") tabSet.Add("organization");`
     - Line `253`: `else if (p == "branding" || p == "branding:view") tabSet.Add("organization");`
     - Lines `270-276`: remove `"branding",` and `"api-keys",` from the fallback `allowedTabs` list.
     - Lines `283-296`: add `IsAdministrator = userResult.Value.IsAdministrator,` to the `Ok(new { ... })` anonymous object.

---

## 5. Verification Method

To independently verify these observations and post-implementation correctness:
1. Inspect the 9 target files at the exact line numbers documented in Section 1.1 using `view_file`.
2. After applying the Backend (`Server`) changes with the 5 adjustments above, run:
   - `dotnet build Server/Server.csproj --no-restore`
   - `dotnet test Tests/Server.Tests/Server.Tests.csproj --no-restore -v normal`
   - `dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore -v normal`
3. Confirm 0 compilation errors and 0 test failures across both test projects.
