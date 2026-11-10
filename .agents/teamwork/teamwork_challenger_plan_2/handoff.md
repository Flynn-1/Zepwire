# Empirical Security & Test Challenger Report (`teamwork_challenger_plan_2`)

- **Target Deliverable**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`
- **Reviewer**: `teamwork_challenger_plan_2` (Empirical Security & Test Challenger)
- **Date**: 2026-11-02T17:58:00Z
- **Verdict**: **`FAIL`**

---

## Challenge Summary

**Overall risk assessment**: **CRITICAL**  
**Verdict**: **`FAIL`**

While the high-level architectural design of `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` (consolidating Branding and API Keys into Organization Management tabs, enforcing organization-admin RBAC on Branding mutations, and scoping API Keys to the active tenant context) is sound and aligns with the existing E2E test suite expectations, **the concrete code blocks and file diffs in `implementation_plan.md` contain 6 CRITICAL compilation/runtime blockers and 4 HIGH/MEDIUM contract discrepancies** caused by hallucinated methods, wrong hook return types, and fabricated file snippets. If an executor implements `implementation_plan.md` as written, **both `dotnet build` and `npm run build` (`tsc`) will fail immediately**, and the frontend permission check on Branding and API Keys will evaluate `!undefined === true`, **bypassing RBAC permission enforcement at runtime**.

---

## 1. Observation

### 1.1 Backend Codebase vs. `implementation_plan.md` Observations

1. **Non-existent `_dataService.IsChildOrganizationAsync(...)` (`implementation_plan.md` lines 11, 612, 716, 740, 863)**:
   - In `implementation_plan.md`:
     - Line 716 (`BrandingController.AuthorizeOrganizationBrandingAdminAsync`):
       ```csharp
       var isChild = await _dataService.IsChildOrganizationAsync(user.OrganizationID, targetOrganizationId);
       ```
     - Line 863 (`ApiKeysController.ResolveTargetOrganizationIdAsync`):
       ```csharp
       var isChild = await _dataService.IsChildOrganizationAsync(user.OrganizationID, requestedOrgId);
       ```
   - In the actual codebase:
     - `Server/Services/Domain/IOrganizationDataService.cs` (lines 1–34) defines only: `CreateOrganization`, `DeleteOrganization`, `GetAllOrganizations`, `GetDefaultOrganization`, `GetMspTenants`, `GetOrganizationById`, `GetOrganizationNameById`, `GetOrganizationNameByUserName`, `UpdateOrganization`, `UpdateOrganizationName`, `GetBrandingInfo`, `UpdateBrandingInfo`, `SetServerDefaultBranding`, `ResetBranding`.
     - `grep_search` for `IsChildOrganization` across `/Users/sam/Documents/zepwire` returns **0 matches**.
     - Section 3.2.4 of `implementation_plan.md` (lines 891–1081) does **not** add `IsChildOrganizationAsync` to `IOrganizationDataService.cs` or `DataService.cs`.
     - Instead, `Server/Auth/ApiAuthorizationFilter.cs` (lines 82–86) performs parent-child verification via:
       ```csharp
       var requestedOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
       if (requestedOrgResult.IsSuccess && (requestedOrgId == userResult.Value.OrganizationID || requestedOrgResult.Value.ParentOrganizationId == userResult.Value.OrganizationID))
       ```

2. **Non-existent `InputValidation.SanitizeString(...)` (`implementation_plan.md` lines 916, 990, 1045, 1055, 1060)**:
   - In `implementation_plan.md` Section 3.2.4 (`Server/Services/DataService.cs`):
     - Line 916: `createRequest.Name = InputValidation.SanitizeString(createRequest.Name, 100);`
     - Line 990: `var sanitizedName = InputValidation.SanitizeString(tokenName, 100);`
     - Lines 1045, 1055, 1060: `InputValidation.SanitizeString(productName, 100)`, `InputValidation.SanitizeString(primaryColor, 20)`, `InputValidation.SanitizeString(secondaryColor, 20)`.
   - In the actual codebase:
     - `grep_search` for `InputValidation` across `/Users/sam/Documents/zepwire` returns **0 matches**.
     - `Server/Services/DataService.cs` (lines 674, 2065, 2266) uses standard string operations (`createRequest.Name?.Trim()`, `tokenName?.Trim()`, `productName.Trim()`).
     - Furthermore, `Shared/Entities/BrandingInfo.cs` (lines 26–30) constrains `PrimaryColor` and `SecondaryColor` with `[StringLength(7)]`, not 20.

3. **Non-existent `FileUploadSecurity.AllowedBrandingIconExtensions` (`implementation_plan.md` line 651)**:
   - In `implementation_plan.md` line 651 (`BrandingController.Post`):
     ```csharp
     if (string.IsNullOrEmpty(ext) || !FileUploadSecurity.AllowedBrandingIconExtensions.Contains(ext))
     ```
   - In the actual codebase:
     - `Server/Services/FileUploadSecurity.cs` (lines 1–232) contains `DangerousExtensions`, `AllowedScriptExtensions`, `AllowedPayloadExtensions`, and `ValidateImageSignature(Stream, string)`, but **no** `AllowedBrandingIconExtensions` field or property.
     - Actual `Server/API/BrandingController.cs` (line 70) defines a local array:
       ```csharp
       var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };
       ```

4. **Inaccurate `DataService.cs` & `IUserDataService.cs` Signatures, Parameter Names, and Line Numbers (`implementation_plan.md` lines 21, 41, 804–832, 879–1081)**:
   - `implementation_plan.md` (lines 21, 41, 880) claims `RenameApiToken` currently returns `Task` and needs to be changed to `Task<Result>`. In reality, `Server/Services/Domain/IUserDataService.cs` (line 36) and `Server/Services/DataService.cs` (line 2053) **already** define:
     ```csharp
     Task<Result> RenameApiToken(string userName, string tokenId, string tokenName);
     ```
   - `implementation_plan.md` cites wrong line numbers in `Server/Services/DataService.cs`:
     - Plan cites `DeleteApiToken` at lines `750–776`; actual lines are `780–803`.
     - Plan cites `RenameApiToken` at lines `795–805`; actual lines are `2053–2075`.
     - Plan cites `UpdateBrandingInfo` at lines `2092–2126`; actual lines are `2249–2275` (lines `2077–2093` are `ResetBranding`).
   - In `Server/Services/DataService.cs`, `GetAllApiTokens(string userId)` (line 1125) queries `dbContext.Users.FirstOrDefaultAsync(x => x.Id == userId)`, whereas `CreateApiToken(string userName, ...)` (line 670), `DeleteApiToken(string userName, ...)` (line 784), and `RenameApiToken(string userName, ...)` (line 2057) query `dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName)`. The plan changes `CreateApiToken`, `DeleteApiToken`, and `RenameApiToken` to query `x.Id == userId` (`lines 912, 956, 986`), which would break any caller passing `UserName` unless `x.Id == userIdOrName || x.UserName == userIdOrName` is used.
   - In `Server/API/ApiKeysController.cs` (lines 60–86), the existing route template is `[HttpPut("{keyId}/rename")]` and `[HttpDelete("{keyId}")]`, and `Rename` has `[RequiresPermission("api-keys:view")]` (line 61). The plan (`lines 804–832`) renames `{keyId}` to `{id}` and changes `[RequiresPermission("api-keys:view")]` on `Rename` to `[RequiresPermission("api-keys:create")]`. Note that in `RolePermissionConfig.cs`, `MSP Administrator` and `IT Administrator` have both `api-keys:view` and `api-keys:create`, and `Tier1`/`Tier2`/`Tier3` E2E tests call `controller.Rename(keyId, req)` directly in C# (bypassing attribute filters).

5. **`LoginController.Me()` Does Not Return `IsAdministrator` (`Server/API/LoginController.cs` lines 283–296)**:
   - `implementation_plan.md` (lines 433, 444) updates `Zepwire.Web/src/types.ts` and `Zepwire.Web/src/lib/api.ts` (`api.getMe()`) to map `isAdministrator: !!data.isAdministrator`.
   - However, inspecting `Server/API/LoginController.cs` (lines 283–296) shows `Me()` returns:
     ```csharp
     return Ok(new
     {
         Id = userResult.Value.Id,
         Name = userResult.Value.UserName,
         Email = userResult.Value.Email,
         OrganizationId = userResult.Value.OrganizationID,
         IsServerAdmin = userResult.Value.IsServerAdmin,
         IsRootServerAdmin = userResult.Value.IsRootServerAdmin,
         IsMspAccount = isMspAccount,
         Role = role,
         AllowedTabs = allowedTabs,
         AllowedPermissions = allowedPermissions,
         MessageOfTheDay = settings.MessageOfTheDay ?? string.Empty
     });
     ```
   - Because `IsAdministrator` is omitted from `LoginController.Me()`, `data.isAdministrator` on the frontend is **always `undefined`** (`!!data.isAdministrator === false`)! Furthermore, in `LoginController.cs` line 155 (`Register`), newly registered tenant workspace admins have `IsAdministrator = isFirstUser` (`false` for non-first users) and `UserOptions.Role = "IT Administrator"` or `"MSP Administrator"`. While `isOrganizationAdmin()` in `permissions.ts` falls back to checking `user.role`, any user whose admin status is stored on `ZepwireUser.IsAdministrator` with a custom role name will fail `isOrganizationAdmin(adminUser)` on the frontend unless `IsAdministrator = userResult.Value.IsAdministrator` is included in `LoginController.Me()`.

---

### 1.2 Frontend Codebase vs. `implementation_plan.md` Observations

6. **Broken `usePermission()` Hook Call in `OrganizationView.tsx` (`implementation_plan.md` line 194)**:
   - In `implementation_plan.md` line 194:
     ```tsx
     const { hasPermission } = usePermission();
     const canAccessBranding = isOrgAdmin && hasPermission(PERMISSIONS.BRANDING_VIEW);
     ```
   - In the actual codebase (`Zepwire.Web/src/hooks/usePermission.ts` lines 12–15):
     ```ts
     export function usePermission(permissionId: string): boolean {
       const { hasPermission } = usePermissionContext();
       return hasPermission(permissionId);
     }
     ```
   - `usePermission` requires 1 parameter (`permissionId: string`) and returns a `boolean`, **not** `{ hasPermission }`! Calling `const { hasPermission } = usePermission()` causes TypeScript compiler errors `TS2554: Expected 1 arguments, but got 0` and `TS2339: Property 'hasPermission' does not exist on type 'boolean'`, and throws `TypeError: hasPermission is not a function` at runtime.

7. **Broken `usePermissionProps()` Property Access & Runtime RBAC Bypass in `BrandingView.tsx` and `ApiKeysView.tsx` (`implementation_plan.md` lines 576, 581–584)**:
   - In `implementation_plan.md` lines 576 and 581–584:
     ```tsx
     const brandingPermProps = usePermissionProps(PERMISSIONS.BRANDING_VIEW);
     const canManageBranding = isOrganizationAdmin(adminUser) && !brandingPermProps.disabled;
     ```
     and:
     ```tsx
     const createPermProps = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
     const revokePermProps = usePermissionProps(PERMISSIONS.API_KEYS_REVOKE);
     // Create / Rename button: disabled={!isOrgAdmin || createPermProps.disabled}
     // Revoke button: disabled={!isOrgAdmin || revokePermProps.disabled}
     ```
   - In the actual codebase (`Zepwire.Web/src/hooks/usePermission.ts` lines 25–46):
     ```ts
     export function usePermissionProps(
       permissionId: string,
       customReason?: string,
     ): {
       allowed: boolean;
       disabledProps: {
         disabled?: boolean;
         title?: string;
         'aria-disabled'?: boolean;
       };
     }
     ```
   - The returned object has `{ allowed, disabledProps }` — there is **no** top-level `.disabled` property!
   - In TypeScript (`tsc`), `.disabled` fails with `TS2339: Property 'disabled' does not exist on type '{ allowed: boolean; disabledProps: ... }'`.
   - At runtime in JS, `brandingPermProps.disabled`, `createPermProps.disabled`, and `revokePermProps.disabled` evaluate to `undefined`. Consequently:
     - `!brandingPermProps.disabled` evaluates to `!undefined === true` (so `branding:view` permission is **completely ignored/bypassed**!).
     - `disabled={!isOrgAdmin || createPermProps.disabled}` evaluates to `false` whenever `isOrgAdmin` is `true`, **completely bypassing `api-keys:create` and `api-keys:revoke` permissions**!
   - Note also that existing `Zepwire.Web/src/components/ApiKeysView.tsx` (lines 23–24) **already** uses `usePermissionProps` correctly:
     ```tsx
     const { allowed: canCreate, disabledProps: createDisabledProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
     const { allowed: canRevoke, disabledProps: revokeDisabledProps } = usePermissionProps(PERMISSIONS.API_KEYS_REVOKE);
     ```

8. **Default Export vs. Named Export Mismatch Across `OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx` (`implementation_plan.md` lines 130, 178, 306, 362)**:
   - Actual `OrganizationView.tsx` (line 12), `BrandingView.tsx` (line 15), and `ApiKeysView.tsx` (line 22) all use `export default function ...`, and `App.tsx` (lines 49, 57, 60) lazy-loads them via `lazy(() => import('./components/OrganizationView'))`, which **requires** a `default` export.
   - `implementation_plan.md` (lines 130, 178, 306, 362) changes `BrandingView` and `ApiKeysView` to named exports (`export function BrandingView`, `export function ApiKeysView`) and imports them via `import { BrandingView } from './BrandingView'`.

9. **Fabricated Code Context in `Sidebar.tsx`, `App.tsx`, `OrganizationView.tsx`, and `api.ts`**:
   - **`Sidebar.tsx` (`implementation_plan.md` lines 95–123)**: The plan shows a fabricated `navItems` array with 10 items using icons (`LayoutGrid`, `Box`, `MapPin`, `DownloadCloud`, `ScrollText`, `Terminal`, `Building`, `Shield`, `Webhook`, `AppWindow`) that do not exist in `Zepwire.Web/src/components/Sidebar.tsx`. Actual `Sidebar.tsx` (lines 103–123) has 19 items where Branding and API Keys are at lines 113–114:
     ```tsx
     { id: 'organization', label: 'Organization', icon: Briefcase },
     { id: 'branding', label: 'Branding', icon: Paintbrush },
     { id: 'api-keys', label: 'API Keys', icon: Key },
     ```
   - **`App.tsx` (`implementation_plan.md` lines 136–170)**:
     - The plan shows a fabricated `if/else` ternary chain `) : currentTab === 'organization' ? (` at lines 153–169. Actual `App.tsx` (lines 623–920) uses a `switch (currentTab)` inside `renderTabContent()` with `case 'organization':` (lines 803–811), `case 'branding':` (lines 830–834), and `case 'api-keys':` (lines 836–840).
     - Furthermore, in `App.tsx` lines 617–621:
       ```tsx
       const renderTabContent = () => {
         if (!allowedTabs.includes(currentTab)) {
           return <ForbiddenView onNavigateDashboard={() => setCurrentTab('dashboard')} />;
         }
         switch (currentTab) {
       ```
       If `'branding'` and `'api-keys'` are removed from `allowedTabs` (`App.tsx` line 151) while `currentTab` is initialized from `localStorage.getItem('zepwire_current_tab')` (`App.tsx` line 79) as `'branding'` or `'api-keys'`, `renderTabContent()` will render `<ForbiddenView />` on the initial render frame before the `useEffect` hook runs. Redirecting `'branding'` and `'api-keys'` in both the `currentTab` state initializer (or `case 'branding': case 'api-keys':` in `renderTabContent()`) and `useEffect` prevents any `<ForbiddenView />` flash.
   - **`api.ts` (`implementation_plan.md` lines 454–491)**:
     - The plan (lines 454–468) writes `async getApiKeys(): Promise<ApiKeyToken[]>` calling `saveLocalApiKeys(data)` and `getLocalApiKeys()`. Neither `ApiKeyToken`, `saveLocalApiKeys`, nor `getLocalApiKeys` exists anywhere in `Zepwire.Web/src`!
     - Actual `Zepwire.Web/src/lib/api.ts` (lines 10–20) **already** attaches `headers['X-OrganizationId'] = activeOrgId` inside `getFetchOptions()` for every `api.get/post/put/delete` call!
     - Actual `Zepwire.Web/src/lib/api.ts` (lines 1156–1180) already defines `getApiKeys()`, `createApiKey(name: string)`, `renameApiKey(id: string, newName: string)`, and `revokeApiKey(id: string)`.
     - **Critical JSON payload mismatch in `ApiKeysController.Create` vs `api.createApiKey`**:
       - Existing `ApiKeysController.Create` (`Server/API/ApiKeysController.cs:57`) returns `Ok(new { Secret = secret, Message = "Key created successfully." })`.
       - Existing `api.createApiKey` (`Zepwire.Web/src/lib/api.ts:1165–1171`) returns `res.json()` typed as `Promise<{ secret: string; message: string }>`, and `ApiKeysView.tsx:79` reads `setCreatedSecret(result.secret)`.
       - Note that ASP.NET Core serializes anonymous object properties (`Secret`, `Token`, `Message`) as camelCase (`secret`, `token`, `message`) by default over HTTP, whereas C# E2E tests (`Tier1_FeatureCoverageTests.cs:110, 218`, `Tier3_CrossFeatureCombinationsTests.cs:129`) inspect `okResult.Value` directly in memory via reflection: `GetAnonymousProperty(okResult.Value, "Secret")` (which requires the C# anonymous property name to be PascalCase `Secret`!). The plan's `ApiKeysController.Create` (`line 797`) returns `Ok(new { Token = createResult.Value, Secret = secret })`, which preserves PascalCase `Secret` for C# E2E reflection and serializes to camelCase `secret` over HTTP.
   - **`BrandingView.tsx` (`implementation_plan.md` lines 298–354)**:
     - The plan claims `BrandingView.tsx` currently calls `api.getBranding(adminUser.organizationId)` without `activeOrgId` state and proposes rewriting it.
     - In reality, `Zepwire.Web/src/components/BrandingView.tsx` (lines 16–47) **already** implements `activeOrgId` state initialized from `localStorage.getItem('activeOrgId') || adminUser.organizationId`, listens to `window.addEventListener('zepwire_org_switched', ...)`, and calls `api.getBranding(activeOrgId)` and `api.saveBranding(activeOrgId, ...)`! What `BrandingView.tsx` actually lacks is the RBAC read-only/guard check (`isOrganizationAdmin(adminUser)` + `usePermission(PERMISSIONS.BRANDING_VIEW)`).

---

### 1.3 Complete E2E Test Compatibility Trace (`Tests/E2E.Tests`)

I inspected all 38 E2E tests across `Tier1_FeatureCoverageTests.cs` (14 tests), `Tier2_BoundaryAndCornerCasesTests.cs` (18 tests), and `Tier3_CrossFeatureCombinationsTests.cs` (6 tests), plus `E2ETestBase.cs`:

| Test Name | File & Lines | How Test Invokes System | Interaction with Planned Backend Changes | Status (Once Compilation Blockers Fixed) |
|---|---|---|---|---|
| `T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately` | `Tier3:19–52` | Creates `"Org1-Key"` in `Org1` (`xOrgHeader: Org1.ID`) and `"Org3Child-Key"` in `Org3Child` (`xOrgHeader: Org3Child.ID`), then calls `controllerOrg3.GetAll()` with `xOrgHeader: Org3Child.ID` and asserts `tokensOrg3.Any(t => t.Name == "Org3Child-Key")` is `true` and `tokensOrg3.Any(t => t.Name == "Org1-Key")` is `false`. | In `E2ETestBase.SetupControllerContext` (`lines 195–201`), `ApiAuthorizationFilter` runs first and sets `Request.Headers["OrganizationID"] = Org3Child.ID`. Currently, `ApiKeysController.GetAll()` ignores headers and passes `user.Id` to `GetAllApiTokens(user.Id)`, which filters by `user.OrganizationID` (`Org1.ID`), causing this test to **FAIL** on the unmodified repo. With the planned `ResolveTargetOrganizationIdAsync` + `GetAllApiTokens(user.Id, targetOrgId)` (using `_dataService.GetOrganizationById` instead of non-existent `IsChildOrganizationAsync`), `GetAll()` queries `Org3Child.ID` and **PASSES**. | **PASS (Fixes failing test)** |
| `T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2` | `Tier2:54–73` | `Org1Admin` calls `controller.Create(new CreateApiKeyRequest { Name = "Spoofed-Org2-Key" })` with `xOrgHeader: Org2.ID`. Asserts `result` is `OkObjectResult`, key is NOT in `Org2.ID`, and key IS created in `Org1.ID` (`Assert.IsNotNull(org1Key)`). | `ApiAuthorizationFilter` (`lines 82–100`) sees `Org2.ID` is not a child of `Org1.ID` and rewrites `Request.Headers["OrganizationID"] = Org1.ID`. `ResolveTargetOrganizationIdAsync` prioritizes `Request.Headers["OrganizationID"]` (`Org1.ID`) — and even if `X-OrganizationId` were checked, `Org2` is not a child of `Org1`, so it falls back to `Org1.ID`. Key is created in `Org1.ID` and returns `OkObjectResult`. | **PASS** |
| `T2_Boundary_Org1AdminCannotRenameOrg2ApiKey` | `Tier2:76–100` | Seeds `"Org2-Immutable-Key"` in `Org2.ID`. `Org1Admin` calls `controller.Rename(org2KeyId, new RenameApiKeyRequest { NewName = "Hacked-By-Org1" })`. Does not assert return type of `Rename`; asserts `keyInDb.Name == "Org2-Immutable-Key"`. | `ResolveTargetOrganizationIdAsync` resolves `Org1.ID`. `RenameApiToken` filters by `x.Id == tokenId && x.OrganizationID == targetOrgId` (`Org1.ID`), fails to find `org2KeyId`, and returns `Result.Fail("API token not found.")`. Controller returns `BadRequest(...)` and DB record remains `"Org2-Immutable-Key"`. | **PASS** |
| `R1_BrandingEndpoint_AnonymousPublicAccessAllowedForGet` | `Tier1:63–75` | Creates `BrandingController` with empty `DefaultHttpContext` (`user: null`, unauthenticated) and calls `controller.Get(Org1.ID)`. Asserts `OkObjectResult` returning `BrandingInfo`. | `BrandingController.Get` remains unauthenticated (`[AllowAnonymous]` / no auth check inside `Get`). Only `Post` and `Reset` call `AuthorizeOrganizationBrandingAdminAsync`. | **PASS** |
| `T3_Pairwise_MspAdmin_BlockedFromUnauthorizedUnrelatedTenant` | `Tier3:99–120` | `Org1Admin` calls `ApiKeysController.Create` with `xOrgHeader: Org4External.ID`, then `UsersController.GetUsers` with `xOrgHeader: Org4External.ID`. Asserts key is not in `Org4External.ID` and `Org4Admin` is not in returned users. | `ApiAuthorizationFilter` rewrites `OrganizationID` header to `Org1.ID`. `ResolveTargetOrganizationIdAsync` resolves `Org1.ID`, so `"Cross-MSP-Attack-Key"` is scoped to `Org1.ID`, not `Org4External.ID`. | **PASS** |
| `T2_InvalidInput_RenameNonExistentApiKey_ReturnsFailure` | `Tier2:269–280` | `Org1Admin` calls `controller.Rename("non-existent-key-id-99999", ...)`. Asserts `Assert.IsNotNull(result)` and `db.ApiTokens.Any(t => t.Name == "Ghost-Key")` is `false`. | Changing `ApiKeysController.Rename` from returning `Ok()` to returning `BadRequest(renameResult.Reason)` when `!renameResult.IsSuccess` still returns a non-null `BadRequestObjectResult`, so `Assert.IsNotNull(result)` passes. | **PASS** |
| `T2_InvalidInput_BrandingPathTraversalAttempt_SanitizedOrRejected` | `Tier2:299–317` | `Org1Admin` calls `controller.Post("../../etc/shadow", "Exploit Attempt", null)`. Asserts `Assert.IsNotNull(result)` and `Assert.IsTrue(branding == null \|\| branding.Product == "Exploit Attempt")`. | `Path.GetFileName("../../etc/shadow")` produces `safeOrgId = "shadow"`. `AuthorizeOrganizationBrandingAdminAsync("shadow")` sees `"shadow" != Org1.ID` and not a child org of `Org1.ID`, returning `Forbid()`. `result` is non-null (`ForbidResult`) and `branding` in DB for `"shadow"` is `null`, satisfying both assertions. | **PASS** |
| All other Branding & API Key tests in Tier 1, Tier 2, Tier 3 (`T1_Branding_*`, `T1_ApiKeys_*`, `T2_Boundary_Org1AdminCannotDeleteOrg2ApiKey`, `T2_Boundary_Org1AdminCanManageMspChildOrg3Branding`, `T2_Boundary_Org1AdminCannotUpdateOrg2Branding`, `T2_Security_BrandingUpload_*`, `T3_Pairwise_ServerAdmin_*`, `T3_Pairwise_MspChildIsolation_*`) | `Tier1`, `Tier2`, `Tier3` | Seeded `Org1Admin`, `Org2Admin`, `Org3Admin`, `Org4Admin` in `E2ETestBase.cs:111–169` all have `IsAdministrator = true`. `ServerAdmin` has `IsServerAdmin = true, IsAdministrator = true`. | In `AuthorizeOrganizationBrandingAdminAsync`, all seeded test admins satisfy `user.IsAdministrator == true`. For `T2_Boundary_Org1AdminCanManageMspChildOrg3Branding`, `Org3Child.ParentOrganizationId == Org1.ID`, so parent-child check succeeds. For `T2_Boundary_Org1AdminCannotUpdateOrg2Branding`, `AuthorizeOrganizationBrandingAdminAsync(Org2.ID)` returns `Forbid()`, matching the test's expectation (`ForbidResult` or `UnauthorizedResult`). | **PASS** |

---

### 1.4 R3 Compliance Verification

- Executed `find /Users/sam/Documents/zepwire -maxdepth 4 -not -path '*/.agents/teamwork/*' -not -path '*/node_modules/*' -not -path '*/bin/*' -not -path '*/obj/*' -mmin -60`.
- Output: `/Users/sam/Documents/zepwire/.agents/teamwork` only.
- Zero application codebase files outside `.agents/teamwork/` have been modified. **Requirement R3 is satisfied.**

---

## 2. Logic Chain

### Challenge 1 — [CRITICAL] Non-Existent `_dataService.IsChildOrganizationAsync` Breaks Backend Compilation
- **Assumption challenged**: `IDataService` / `IOrganizationDataService` provides `IsChildOrganizationAsync(string parentOrgId, string childOrgId)`.
- **Evidence**: `BrandingController.cs` (plan line 716) and `ApiKeysController.cs` (plan line 863) call `await _dataService.IsChildOrganizationAsync(...)`, which does not exist anywhere in the codebase (`Server/Services/Domain/IOrganizationDataService.cs`) and is not added in Section 3.2.4 of the plan.
- **Blast radius**: `dotnet build` fails with `CS1061: 'IDataService' does not contain a definition for 'IsChildOrganizationAsync'`.
- **Mitigation / Exact Fix**: Either:
  1. Use the existing `_dataService.GetOrganizationById(targetOrgId)` pattern from `Server/Auth/ApiAuthorizationFilter.cs:82–86`:
     ```csharp
     var targetOrgResult = await _dataService.GetOrganizationById(targetOrganizationId);
     var isChild = targetOrgResult.IsSuccess &&
                   !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) &&
                   targetOrgResult.Value.ParentOrganizationId == user.OrganizationID;
     ```
  2. Or explicitly add `Task<bool> IsChildOrganizationAsync(string parentOrgId, string childOrgId);` to `Server/Services/Domain/IOrganizationDataService.cs` and implement it in `Server/Services/DataService.cs`.

### Challenge 2 — [CRITICAL] Non-Existent `InputValidation.SanitizeString` Breaks Backend Compilation
- **Assumption challenged**: A static helper `InputValidation.SanitizeString(string, int)` exists in `Server`.
- **Evidence**: Plan Section 3.2.4 (`DataService.cs`, lines 916, 990, 1045, 1055, 1060) calls `InputValidation.SanitizeString(...)` 5 times, and passes max length `20` for `PrimaryColor`/`SecondaryColor` despite `[StringLength(7)]` in `Shared/Entities/BrandingInfo.cs:26–30`.
- **Blast radius**: `dotnet build` fails with `CS0103: The name 'InputValidation' does not exist in the current context`.
- **Mitigation / Exact Fix**: Remove all calls to `InputValidation.SanitizeString(...)` in `DataService.cs` and preserve the existing trimming/truncation logic in `DataService.cs` (`createRequest.Name?.Trim()`, `tokenName?.Trim()`, `productName.Trim()`, `primaryColor?.Trim()`, `secondaryColor?.Trim()`).

### Challenge 3 — [CRITICAL] Non-Existent `FileUploadSecurity.AllowedBrandingIconExtensions` Breaks Backend Compilation
- **Assumption challenged**: `FileUploadSecurity` exposes `AllowedBrandingIconExtensions`.
- **Evidence**: Plan line 651 calls `FileUploadSecurity.AllowedBrandingIconExtensions.Contains(ext)`, which does not exist in `Server/Services/FileUploadSecurity.cs` (lines 1–232).
- **Blast radius**: `dotnet build` fails with `CS0117: 'FileUploadSecurity' does not contain a definition for 'AllowedBrandingIconExtensions'`.
- **Mitigation / Exact Fix**: Preserve the existing local array in `Server/API/BrandingController.cs:70`:
  ```csharp
  var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };
  if (string.IsNullOrEmpty(ext) || !allowedImageExts.Contains(ext))
  ```

### Challenge 4 — [CRITICAL] Misuse of `usePermission()` in `OrganizationView.tsx` Breaks TypeScript Compilation & Runtime Rendering
- **Assumption challenged**: `usePermission()` takes 0 arguments and returns `{ hasPermission }`.
- **Evidence**: Plan line 194 writes `const { hasPermission } = usePermission();`. In `Zepwire.Web/src/hooks/usePermission.ts:12–15`, `usePermission(permissionId: string): boolean` takes a `string` and returns a `boolean`.
- **Blast radius**: `npm run build` (`tsc`) fails with `TS2554` and `TS2339`, and rendering `OrganizationView` crashes at runtime with `TypeError: hasPermission is not a function`.
- **Mitigation / Exact Fix**: Call `usePermission` directly with each permission ID:
  ```tsx
  const hasBrandingViewPerm = usePermission(PERMISSIONS.BRANDING_VIEW);
  const hasApiKeysViewPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);
  const canAccessBranding = isOrgAdmin && hasBrandingViewPerm;
  const canAccessApiKeys = isOrgAdmin && hasApiKeysViewPerm;
  ```

### Challenge 5 — [CRITICAL] Misuse of `usePermissionProps()` in `BrandingView.tsx` and `ApiKeysView.tsx` Causes Compilation Error AND Runtime RBAC Bypass
- **Assumption challenged**: `usePermissionProps(permissionId)` returns an object with a top-level `.disabled` boolean property.
- **Evidence**: Plan lines 576 and 581–584 access `brandingPermProps.disabled`, `createPermProps.disabled`, and `revokePermProps.disabled`. In `Zepwire.Web/src/hooks/usePermission.ts:25–46`, `usePermissionProps` returns `{ allowed: boolean, disabledProps: { disabled?: boolean, title?: string, 'aria-disabled'?: boolean } }`.
- **Blast radius**: Fails TypeScript compilation (`TS2339: Property 'disabled' does not exist`), and at runtime `*.disabled` is `undefined`, so `!brandingPermProps.disabled` is **always `true`** and `!isOrgAdmin || createPermProps.disabled` ignores `createPermProps` whenever `isOrgAdmin` is `true` — **completely bypassing fine-grained RBAC permissions on the frontend**.
- **Mitigation / Exact Fix**: Destructure `{ allowed, disabledProps }` from `usePermissionProps(...)` (exactly as existing `ApiKeysView.tsx:23–24` already does):
  ```tsx
  const { allowed: hasBrandingPerm, disabledProps: brandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_VIEW);
  const canManageBranding = isOrganizationAdmin(adminUser) && hasBrandingPerm;
  ```
  and in `ApiKeysView.tsx`:
  ```tsx
  const { allowed: canCreatePerm, disabledProps: createDisabledProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
  const { allowed: canRevokePerm, disabledProps: revokeDisabledProps } = usePermissionProps(PERMISSIONS.API_KEYS_REVOKE);
  const canCreate = isOrgAdmin && canCreatePerm;
  const canRevoke = isOrgAdmin && canRevokePerm;
  ```

### Challenge 6 — [CRITICAL] Hallucinated `api.ts` Functions (`saveLocalApiKeys`, `getLocalApiKeys`, `ApiKeyToken`) and Default-vs-Named Export Mismatches
- **Assumption challenged**: `Zepwire.Web/src/lib/api.ts` defines `saveLocalApiKeys`, `getLocalApiKeys`, and `ApiKeyToken`, and `BrandingView`/`ApiKeysView` use named exports.
- **Evidence**:
  - Plan lines 454–468 inject calls to `saveLocalApiKeys(data)` and `getLocalApiKeys()` and return type `ApiKeyToken[]`, none of which exist in `Zepwire.Web/src/lib/api.ts` (`lines 1156–1180`).
  - Furthermore, `getFetchOptions()` in `Zepwire.Web/src/lib/api.ts:17–20` **already** injects `headers['X-OrganizationId'] = activeOrgId` on every request when `localStorage.getItem('activeOrgId')` is set, so `api.getApiKeys()`, `api.createApiKey()`, `api.renameApiKey()`, and `api.revokeApiKey()` at `api.ts:1156–1180` do **not** need custom header rewrites or nonexistent local storage helpers!
  - `BrandingView.tsx:15` and `ApiKeysView.tsx:22` use `export default function ...`; changing them to named exports without `export default` breaks any default import.
- **Blast radius**: `npm run build` fails with unresolved symbol and import/export errors.
- **Mitigation / Exact Fix**:
  - Keep `export default function BrandingView` and `export default function ApiKeysView` (or export both named and default), and import them via default imports in `OrganizationView.tsx`:
    ```tsx
    import BrandingView from './BrandingView';
    import ApiKeysView from './ApiKeysView';
    ```
  - Remove the hallucinated `getApiKeys`/`createApiKey`/`renameApiKey`/`revokeApiKey` replacement block from Section 3.1.8 (`api.ts`), since `api.ts:10–20` and `1156–1180` already send `X-OrganizationId` via `getFetchOptions()`.

### Challenge 7 — [HIGH] Fabricated Source Context in `Sidebar.tsx`, `App.tsx`, `BrandingView.tsx`, and `DataService.cs`
- **Assumption challenged**: The "Current code" / "Replace with" blocks in Sections 3.1.1 (`Sidebar.tsx`), 3.1.2 (`App.tsx`), 3.1.4 (`BrandingView.tsx`), and 3.2.4 (`DataService.cs`) match the actual files in the repository.
- **Evidence**:
  - `Sidebar.tsx` (`lines 103–123`) has 19 items (using `Briefcase`, `Paintbrush`, `Key`), not the 10 fabricated items in plan lines 95–123.
  - `App.tsx` (`lines 617–920`) uses `switch (currentTab)` inside `renderTabContent()` with `if (!allowedTabs.includes(currentTab)) return <ForbiddenView ... />`, not the ternary chain in plan lines 153–169. Removing `'branding'` and `'api-keys'` from `allowedTabs` without handling `currentTab === 'branding' || currentTab === 'api-keys'` before the `allowedTabs.includes(currentTab)` guard causes a transient `<ForbiddenView />` flash before `useEffect` fires.
  - `BrandingView.tsx` (`lines 16–47`) **already** has `activeOrgId` state and the `zepwire_org_switched` event listener; it only needs the RBAC guard added.
  - `DataService.cs` has `DeleteApiToken` at lines `780–803`, `RenameApiToken` at lines `2053–2075` (already returning `Task<Result>`), and `UpdateBrandingInfo` at lines `2249–2275`. Also, `CreateApiToken`, `DeleteApiToken`, and `RenameApiToken` should look up the user via `x.Id == userId || x.UserName == userId` so neither ID-based nor UserName-based callers break.
  - `Server/API/ApiKeysController.cs` uses `{keyId}` (`[HttpPut("{keyId}/rename")]` and `[HttpDelete("{keyId}")]`), which should be preserved rather than renamed to `{id}`.
  - `Server/API/LoginController.cs` (`Me()`, lines 283–296) should include `IsAdministrator = userResult.Value.IsAdministrator` in its anonymous response object so `api.getMe()` (`isAdministrator: !!data.isAdministrator`) receives the actual DB flag instead of `undefined`.

---

## 3. Caveats

- Per Requirement R3 and challenger constraints, I did not modify any application source files or run destructive mutations against the repository. All findings were verified directly against the exact source files and line numbers in `/Users/sam/Documents/zepwire`.

---

## 4. Conclusion

**Verdict: `FAIL`**

`/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` must be revised before gate approval to fix the 6 critical compilation/RBAC-bypass bugs and 4 high-severity file-context mismatches documented above:
1. Replace `await _dataService.IsChildOrganizationAsync(user.OrganizationID, ...)` in `BrandingController.cs` and `ApiKeysController.cs` with `_dataService.GetOrganizationById(...)` checking `ParentOrganizationId == user.OrganizationID` (matching `ApiAuthorizationFilter.cs:82–86`), or define `IsChildOrganizationAsync` on `IOrganizationDataService` and `DataService`.
2. Remove all 5 calls to non-existent `InputValidation.SanitizeString(...)` in `DataService.cs`.
3. Replace non-existent `FileUploadSecurity.AllowedBrandingIconExtensions` in `BrandingController.cs` with `var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };` (matching `BrandingController.cs:70`).
4. Fix `usePermission()` usage in `OrganizationView.tsx` (`usePermission(PERMISSIONS.BRANDING_VIEW)` returns `boolean`, not `{ hasPermission }`).
5. Fix `usePermissionProps()` usage in `BrandingView.tsx` and `ApiKeysView.tsx` (use `.allowed` and `.disabledProps`, not non-existent top-level `.disabled` which evaluates to `undefined` and bypasses RBAC).
6. Fix `Sidebar.tsx`, `App.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`, `api.ts`, `DataService.cs`, and `LoginController.cs` (`Me()`) code snippets and line numbers to match the actual codebase (`export default`, `switch (currentTab)` in `App.tsx`, removing hallucinated `saveLocalApiKeys`/`getLocalApiKeys` in `api.ts`, preserving `{keyId}` route parameters in `ApiKeysController.cs`, and supporting `x.Id == userId || x.UserName == userId` in `DataService.cs`).

---

## 5. Verification Method

To independently verify every finding in this report:
1. **Verify non-existent backend symbols**:
   - Run `rg "IsChildOrganization" /Users/sam/Documents/zepwire/Server /Users/sam/Documents/zepwire/Shared` (0 matches).
   - Run `rg "InputValidation" /Users/sam/Documents/zepwire/Server /Users/sam/Documents/zepwire/Shared` (0 matches).
   - Run `rg "AllowedBrandingIconExtensions" /Users/sam/Documents/zepwire/Server` (0 matches).
2. **Verify frontend hook signatures and exports**:
   - Inspect `/Users/sam/Documents/zepwire/Zepwire.Web/src/hooks/usePermission.ts` lines 12–46 to confirm `usePermission(permissionId: string): boolean` and `usePermissionProps(permissionId: string): { allowed: boolean; disabledProps: ... }`.
   - Run `rg "saveLocalApiKeys|getLocalApiKeys|ApiKeyToken" /Users/sam/Documents/zepwire/Zepwire.Web/src` (0 matches).
   - Inspect `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/Sidebar.tsx` lines 103–123 and `/Users/sam/Documents/zepwire/Zepwire.Web/src/App.tsx` lines 617–845.
3. **Verify R3 Compliance**:
   - Run `find /Users/sam/Documents/zepwire -maxdepth 4 -not -path '*/.agents/teamwork/*' -not -path '*/node_modules/*' -not -path '*/bin/*' -not -path '*/obj/*' -mmin -60` to confirm zero files outside `.agents/teamwork/` were modified.
