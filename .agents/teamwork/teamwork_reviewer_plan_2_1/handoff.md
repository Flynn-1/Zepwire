# Gate 2 Quality & Adversarial Review Report (`implementation_plan.md` — Iteration 2)

## Review Summary

**Verdict**: `REQUEST_CHANGES`

Iteration 2 of `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` successfully resolved **4 of the 7** Gate 1 issues (`IsChildOrganizationAsync` removal, `SanitizeString` removal + `<= 7` hex length enforcement, `AllowedBrandingIconExtensions` removal, and `usePermission`/`usePermissionProps` hook signatures). Furthermore, **Requirement R3 (Zero Codebase Modifications)** is strictly satisfied (`0` application codebase files modified).

However, direct line-by-line verification against the repository codebase and existing E2E test suites uncovered **2 Critical defects** and **1 Major defect** (comprising unaddressed Gate 1 items and newly introduced regressions in Iteration 2) that will cause **immediate E2E test failures, broken `X-OrganizationId` MSP tenant switching at the authorization filter layer, and TypeScript/C# compilation or runtime failures** if executed verbatim.

---

## Gate 1 Remediation Verification Matrix

| # | Gate 1 Issue | Status in Iteration 2 | Evidence & Verification |
|---|---|---|---|
| 1 | Replace non-existent `_dataService.IsChildOrganizationAsync` with `_dataService.GetOrganizationById(targetOrgId)` | **PASS** | `implementation_plan.md:987-991` (`BrandingController.cs`) and `1161-1165` (`ApiKeysController.cs`) now use `var targetOrg = await _dataService.GetOrganizationById(targetOrgId); if (targetOrg != null && targetOrg.ParentOrganizationID == user.OrganizationID)`. Verified against `Server/Services/Domain/IOrganizationDataService.cs:20`. |
| 2 | Remove non-existent `InputValidation.SanitizeString` and enforce `<= 7` hex color length in `DataService.cs` | **PASS** | `implementation_plan.md:1373-1387` removes `InputValidation.SanitizeString` and checks `primaryColor.Length <= 7` and `secondaryColor.Length <= 7` before `Regex.IsMatch(..., @"^#[0-9A-Fa-f]{6}$")`. |
| 3 | Replace non-existent `FileUploadSecurity.AllowedBrandingIconExtensions` | **PASS** | `implementation_plan.md:922` uses `var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };` before calling `FileUploadSecurity.ValidateUpload(file, allowedImageExts, 2 * 1024 * 1024, validateImageMagicBytes: true)`. |
| 4 | Fix `usePermission` and `usePermissionProps` hook signatures in `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx` | **PASS** | `implementation_plan.md:321-325, 435-436, 495-497` now pass single string constants (`usePermission(PERMISSIONS.BRANDING_VIEW)`) and destructure `{ allowed, disabledProps }` matching `Zepwire.Web/src/hooks/usePermission.ts:11-46`. |
| 5 | Unify `UserOptions.Role` and `IsAdministrator` across `PermissionResolver`, `RequiresPermissionAttribute`, `ApiAuthorizationFilter`, `LoginController`, `BrandingController`, `ApiKeysController` | **PARTIAL FAIL (Critical)** | `PermissionResolver.IsOrganizationAdmin` and `ResolveEffectiveRole` were added (`implementation_plan.md:783-808`), and `LoginController.cs` was added to the plan (`lines 820-867`). **However**, `ApiAuthorizationFilter.cs` (`lines 76, 105, 116, 144` in actual codebase) still checks raw `userResult.Value.IsAdministrator`, which blocks `X-OrganizationId` header switching for MSP Admins when `IsAdministrator == false`! (See **Critical Finding 2**). |
| 6 | Fix fabricated `BEFORE` context snippets and mismatched line numbers | **FAIL (Major)** | Fabricated `BEFORE` and `AFTER` code blocks remain in `Sidebar.tsx` (`lines 97-138`), `App.tsx` (`lines 147-282`), `LoginController.cs` (`lines 820-867`), `permissions.ts` (`lines 717-757`), `BrandingView.tsx` (`lines 449-469`), and `ApiKeysView.tsx` (`lines 506-524`), referencing non-existent tab IDs, props, and state variables. (See **Major Finding 3**). |
| 7 | Clean up `Zepwire.Web/src/lib/api.ts` | **FAIL (Major)** | `implementation_plan.md:638` still references undefined return type `Promise<ApiKeyToken[]>`. Additionally, `getMe()` (`lines 567-601`) strips `allowedPermissions` and `messageOfTheDay`, and changing `ApiKeysController.Rename`/`Delete` to `return Ok();` (`lines 1120, 1146`) breaks `res.json()` in `api.ts:1174, 1179`. (See **Critical Finding 1** and **Major Finding 3**). |

---

## Findings

### [Critical] Finding 1: `ApiKeysController` Return Type Changes in `GetAll`, `Rename`, and `Delete` Break Existing Tier 1, Tier 2, and Tier 3 E2E Tests and `api.ts` JSON Parsing

- **What**:
  1. **`GetAll()` return type broken (`implementation_plan.md:1044-1050`)**: The plan replaces `return Ok(apiTokens);` (`ApiToken[]`) with an anonymous object projection:
     ```csharp
     return Ok(tokens.Select(t => new
     {
         t.ID,
         t.Name,
         t.LastUsed,
         t.OrganizationID
     }));
     ```
     In `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:141-143` (`R2_ApiKey_GetAll_ReturnsOnlyCallerOrganizationKeys`), `Tier2_BoundaryAndCornerCasesTests.cs:45`, and `Tier3_CrossFeatureCombinationsTests.cs:46`, the existing E2E tests cast the `OkObjectResult.Value` directly to `IEnumerable<ApiToken>`:
     ```csharp
     Assert.IsInstanceOfType<OkObjectResult>(actionResult.Result);
     var keys = ((OkObjectResult)actionResult.Result).Value as IEnumerable<ApiToken>;
     Assert.IsNotNull(keys);
     ```
     Because `IEnumerable<<>f__AnonymousType...>` is **not** assignable to `IEnumerable<ApiToken>`, `keys` evaluates to `null` and `Assert.IsNotNull(keys)` **fails across Tier 1, Tier 2, and Tier 3 E2E tests**!
  2. **`Rename()` and `Delete()` return types broken (`implementation_plan.md:1120, 1146`)**:
     Existing `Server/API/ApiKeysController.cs:71` returns `Ok(new { Message = "Key renamed successfully." })` (`OkObjectResult`) and line `90` returns `Ok(new { Message = "Key deleted successfully." })` (`OkObjectResult`). The plan (`lines 1120, 1146`) changes both to `return Ok();` (`OkResult`).
     - In `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:170` (`R2_ApiKey_Rename_UpdatesKeyNameWithinOrganization`) and `line 198` (`R2_ApiKey_Delete_RevokesKeyWithinOrganization`), the tests assert:
       ```csharp
       Assert.IsInstanceOfType<OkObjectResult>(result);
       ```
       Returning `Ok()` (`OkResult`) instead of `Ok(new { Message = ... })` (`OkObjectResult`) **breaks both Tier 1 E2E tests**!
     - Furthermore, in `Zepwire.Web/src/lib/api.ts:1174` (`renameApiKey`) and `line 1179` (`deleteApiKey`), the frontend calls `return await res.json();`, which throws `SyntaxError: Unexpected end of JSON input` when the server returns an empty `200 OK` body.
  3. **`PasswordHasher<ZepwireUser>` vs `PasswordHasher<string>` mismatch (`implementation_plan.md:1076`)**:
     Existing `Server/API/ApiKeysController.cs:49` hashes secrets with `new PasswordHasher<string>().HashPassword(string.Empty, secret);` matching `Server/Services/DataService.cs:2376-2381` (`ValidateApiKey`), which verifies secrets using `new PasswordHasher<string>().VerifyHashedPassword(string.Empty, token.Secret, apiSecret)`. The plan (`line 1076`) changes `Create` to `new PasswordHasher<ZepwireUser>().HashPassword(user, rawSecret)`.
- **Where**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` lines 1044–1050, 1076, 1120, 1146; verified against `/Users/sam/Documents/zepwire/Server/API/ApiKeysController.cs:35, 49, 71, 90`, `/Users/sam/Documents/zepwire/Server/Services/DataService.cs:2376-2381`, and `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:141-200`.
- **Why**: Breaks existing Tier 1, Tier 2, and Tier 3 E2E tests (`R2_ApiKey_GetAll_ReturnsOnlyCallerOrganizationKeys`, `R2_ApiKey_Rename_UpdatesKeyNameWithinOrganization`, `R2_ApiKey_Delete_RevokesKeyWithinOrganization`) and causes frontend JSON parse errors on key rename/delete.
- **Suggestion**:
  - In `ApiKeysController.GetAll()`, keep the return type `ActionResult<IEnumerable<ApiToken>>` and return `Ok(tokens)` (an `IEnumerable<ApiToken>` / `ApiToken[]`), exactly as `Server/API/ApiKeysController.cs:35` currently does (`return Ok(apiTokens);`).
  - In `ApiKeysController.Rename()`, keep `return Ok(new { Message = "Key renamed successfully." });`.
  - In `ApiKeysController.Delete()`, keep `return Ok(new { Message = "Key deleted successfully." });`.
  - In `ApiKeysController.Create()`, keep `var hashedSecret = new PasswordHasher<string>().HashPassword(string.Empty, rawSecret);` to match `DataService.ValidateApiKey`.

---

### [Critical] Finding 2: `ApiAuthorizationFilter.cs` Still Uses `userResult.Value.IsAdministrator` Instead of `PermissionResolver.IsOrganizationAdmin(userResult.Value)` for `X-OrganizationId` Resolution

- **What**: In `implementation_plan.md` lines 40 and 809–815, the plan only instructs updating `ApiAuthorizationFilter.cs` to call `PermissionResolver.ResolveEffectiveRole(user)` (and cites inaccurate line numbers `91-97, 178-190`; actual role resolution is at `Server/Auth/ApiAuthorizationFilter.cs:124`).
  However, in actual `Server/Auth/ApiAuthorizationFilter.cs`, lines 76, 105, 116, and 144 gate `X-OrganizationId` header tenant switching on `userResult.Value.IsAdministrator`:
  ```csharp
  // Line 76:
  if (userResult.Value.IsAdministrator)
  {
      if (http.Request.Headers.TryGetValue("X-OrganizationId", out var targetOrgHeader) && ...
  ...
  // Line 105:
  if (!userResult.Value.IsAdministrator)
  {
      http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;
  ...
  // Line 116:
  if (!userResult.Value.IsAdministrator)
  {
      if (!PermissionResolver.HasPermission(role, _requiredPermission)) ...
  ...
  // Line 144:
  if (!userResult.Value.IsAdministrator)
  {
      http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;
  }
  ```
- **Where**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` lines 40, 809–815; verified against `/Users/sam/Documents/zepwire/Server/Auth/ApiAuthorizationFilter.cs:76-148`.
- **Why**: When a user is an MSP Administrator via `user.UserOptions.Role = "MSP Administrator"` with `user.IsAdministrator == false` (such as users registered via `LoginController.Register` at `Server/API/LoginController.cs:155`), `ApiAuthorizationFilter` skips line 76 (`if (userResult.Value.IsAdministrator)`) and overwrites `http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID` at line 146 — completely breaking `X-OrganizationId` multi-tenant switching for MSP Administrators on all filter-protected endpoints!
- **Suggestion**: Specify the exact `BEFORE` and `AFTER` for `Server/Auth/ApiAuthorizationFilter.cs` lines 76–148:
  1. Replace `userResult.Value.IsAdministrator` at lines 76, 105, 116, and 144 with `PermissionResolver.IsOrganizationAdmin(userResult.Value)`.
  2. Replace `var role = userResult.Value.UserOptions?.Role ?? "Support Technician";` at line 124 with `var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);`.

---

### [Major] Finding 3: Fabricated `BEFORE`/`AFTER` Code Blocks and Non-Existent Identifiers Across 7 Files (`Sidebar.tsx`, `App.tsx`, `LoginController.cs`, `permissions.ts`, `api.ts`, `BrandingView.tsx`, `ApiKeysView.tsx`)

- **What**: Despite Gate 1 flagging fabricated `BEFORE` blocks, Iteration 2 still contains inaccurate `BEFORE` and `AFTER` blocks that do not match the actual repository files and will break compilation or existing functionality if applied literally:
  1. **`Zepwire.Web/src/components/Sidebar.tsx` (`implementation_plan.md:97-138`)**:
     - The plan's `BEFORE` and `AFTER` blocks replace `navItems` with fabricated tab IDs (`device-groups`, `patch-management`, `scheduled-jobs`, `alerts`, `remote-logs`, `self-service`, `deployments`, `device-map`, `about`).
     - Actual `Sidebar.tsx:103-123` has: `dashboard`, `devices`, `groups`, `scripts`, `remote-control`, `deploy`, `downloads`, `user-management`, `organization`, `branding`, `api-keys`, `webhooks`, `remediation`, `patching`, `self-service-apps`, `audit-logs`, `server-tenants`, `server-logs`, `server-config`, `account`.
     - Replacing `navItems` with the plan's `AFTER` block breaks 9 existing sidebar navigation tabs! Only lines 113–114 (`{ id: 'branding', label: 'Branding', icon: Palette },` and `{ id: 'api-keys', label: 'API Keys', icon: Key },`) should be removed from `navItems`, plus removing unused `Palette` and `Key` imports if unused elsewhere.
  2. **`Zepwire.Web/src/App.tsx` (`implementation_plan.md:147-282`)**:
     - Plan lines 171 and 183 use `'zepwire_active_tab'`, whereas actual `App.tsx:129, 135` uses `'zepwire_current_tab'`.
     - Plan lines 216 and 246–259 reference non-existent variables/props in `App.tsx`: `isAuthenticated`, `adminUser`, `setAdminUser`, `devices`, `groups`, `fetchNotificationStats`, and `<SettingsView>` (`case 'settings':`).
     - Actual `App.tsx:616-623` and `879-899` uses `loggedInUser`, `isPermissionsLoaded`, `const alwaysAllowed = ['dashboard', 'account', 'about'];`, `<ForbiddenView onReturnToDashboard={() => setCurrentTab('dashboard')} />`, and `case 'organization': return <OrganizationView adminUser={loggedInUser} />;`!
  3. **`Server/API/LoginController.cs` (`implementation_plan.md:820-867`)**:
     - The plan's `BEFORE` and `AFTER` blocks for `LoginController.Me()` (`lines 820-867`) use fabricated tab IDs (`device-groups`, `patch-management`, `scheduled-jobs`, `alerts`, `remote-logs`, `self-service`, `deployments`, `device-map`) and variable `perm`.
     - Actual `Server/API/LoginController.cs:240-277` uses `var p = new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);` and tab IDs `groups`, `patching`, `remediation`, `deploy`, `self-service-apps`, `audit-logs`, `server-logs`, `server-config`, `server-tenants`!
     - Applying the plan's `AFTER` block verbatim breaks backend `allowedTabs` calculation for 9 existing tabs! Instead, keep all existing lines in `Server/API/LoginController.cs:234-277` and only change:
       - Line 234: `var effectiveRole = PermissionResolver.ResolveEffectiveRole(user);`
       - Line 236: `if (PermissionResolver.IsOrganizationAdmin(user))`
       - Line 258: `if (p.Contains(PermissionResolver.OrganizationView) || p.Contains(PermissionResolver.BrandingView) || p.Contains(PermissionResolver.ApiKeysView)) tabs.Add("organization");`
       - Delete lines 259–260 (`if (p.Contains(PermissionResolver.BrandingView)) tabs.Add("branding");` and `if (p.Contains(PermissionResolver.ApiKeysView)) tabs.Add("api-keys");`).
  4. **`Zepwire.Web/src/lib/permissions.ts` (`implementation_plan.md:717-757`)**:
     - The plan's `BEFORE` and `AFTER` blocks use `has(...)` and `PERMISSIONS.SELF_SERVICE_VIEW` (`'self-service'`), which **does not exist** in `permissions.ts`!
     - Actual `Zepwire.Web/src/lib/permissions.ts:342-359` uses `permissionSet.has(...)` and `PERMISSIONS.APPS_VIEW` (`'self-service-apps'`). Only line 350 needs to be updated to check `ORG_VIEW || BRANDING_VIEW || API_KEYS_VIEW`, and lines 351–352 (`if (permissionSet.has(PERMISSIONS.BRANDING_VIEW)) tabs.push('branding');` and `if (permissionSet.has(PERMISSIONS.API_KEYS_VIEW)) tabs.push('api-keys');`) removed.
  5. **`Zepwire.Web/src/lib/api.ts` (`implementation_plan.md:567-601, 638`)**:
     - Line 638 declares `export async function getApiKeys(organizationId?: string): Promise<ApiKeyToken[]>`, where `ApiKeyToken` is still an undefined type (`TS2304: Cannot find name 'ApiKeyToken'`). Actual `api.ts:1165` does not annotate `Promise<ApiKeyToken[]>`.
     - Lines 567–601 (`getMe()`) replace `allowedPermissions: data.allowedPermissions || []` and `messageOfTheDay: data.messageOfTheDay || null` (`api.ts:303-316`) with `resolvedPermissions` and `twoFactorEnabled`. However, `App.tsx:86` reads `user.allowedPermissions`! In fact, `api.ts:303-316` (`getMe()`) already maps `role: data.role || (data.isAdministrator ? 'MSP Administrator' : 'Support Technician')`, `allowedPermissions: data.allowedPermissions || []`, and `allowedTabs: data.allowedTabs || []` — so `getMe()` in `api.ts` does not need to be broken!
  6. **`Zepwire.Web/src/components/BrandingView.tsx` (`implementation_plan.md:449-469`) & `ApiKeysView.tsx` (`lines 506-524`)**:
     - Actual `BrandingView.tsx:16-50` uses state variables `currentIcon`, `newIconFile`, `loading`, `saving`, `loadBranding`, and `handleSubmit`. The plan (`lines 451-466`) references non-existent identifiers `setIsLoading`, `setIconBase64`, `setIconFile`, `setError`, `isSaving`.
     - Actual `ApiKeysView.tsx:25` uses `[createdSecret, setCreatedSecret] = useState<string | null>(null);`. The plan (`lines 511, 518`) calls `setCreatedKey(null)` (`TS2304: Cannot find name 'setCreatedKey'`).
- **Where**: `implementation_plan.md` lines 97–138, 147–282, 449–469, 506–524, 567–601, 638, 717–757, 820–867.
- **Why**: Causes TypeScript compile errors (`TS2304`, `TS2339`) and breaks 9 sidebar tabs in both frontend (`Sidebar.tsx`, `permissions.ts`) and backend (`LoginController.cs`).
- **Suggestion**: Replace all fabricated `BEFORE`/`AFTER` snippets in `Sidebar.tsx`, `App.tsx`, `LoginController.cs`, `permissions.ts`, `api.ts`, `BrandingView.tsx`, and `ApiKeysView.tsx` with exact verbatim lines from the repository.

---

## Verified Claims

- `ORIGINAL_REQUEST.md` requirements R1, R2, R3 → verified via `view_file` → **pass**
- Gate 1 Item 1 (`_dataService.GetOrganizationById(targetOrgId)` parent-child check) → verified via `view_file` on `Server/Services/Domain/IOrganizationDataService.cs:20` and `implementation_plan.md:987-991, 1161-1165` → **pass**
- Gate 1 Item 2 (`SanitizeString` removal + `<= 7` hex color length in `DataService.cs`) → verified via `view_file` on `implementation_plan.md:1373-1387` → **pass**
- Gate 1 Item 3 (`allowedImageExts` array in `BrandingController.cs`) → verified via `view_file` on `implementation_plan.md:922` → **pass**
- Gate 1 Item 4 (`usePermission` / `usePermissionProps` hook signatures) → verified via `view_file` on `Zepwire.Web/src/hooks/usePermission.ts:11-46` and `implementation_plan.md:321-325, 435-436, 495-497` → **pass**
- Gate 1 Item 5 (`UserOptions.Role` vs `IsAdministrator` unification) → verified via `view_file` on `Server/Auth/ApiAuthorizationFilter.cs:76-148` → **fail** (`ApiAuthorizationFilter.cs` lines 76, 105, 116, 144 still check `userResult.Value.IsAdministrator`)
- Gate 1 Item 6 (`BEFORE`/`AFTER` snippets match actual codebase) → verified via `view_file` on `Sidebar.tsx`, `App.tsx`, `LoginController.cs`, `permissions.ts`, `BrandingView.tsx`, `ApiKeysView.tsx` → **fail**
- Gate 1 Item 7 (`api.ts` cleanup) → verified via `view_file` on `Zepwire.Web/src/lib/api.ts:303-316, 1165-1180` and `implementation_plan.md:567-601, 638` → **fail**
- Compatibility with existing E2E tests in `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:141-200` → verified via `view_file` → **fail** (`ApiKeysController` `GetAll`, `Rename`, `Delete` return types break existing assertions)
- R3 (Zero Codebase Modifications) → verified via `find /Users/sam/Documents/zepwire -maxdepth 4 -not -path '*/.agents/teamwork/*' -not -path '*/node_modules/*' -not -path '*/bin/*' -not -path '*/obj/*' -mmin -90` → **pass** (`0` files modified)

## Coverage Gaps

- None — all 19 target frontend, backend, and test files referenced in the plan were directly inspected.

## Unverified Items

- None.

---

## Challenge Summary

**Overall risk assessment**: `CRITICAL` (until the 2 Critical findings and 1 Major finding are fixed in `implementation_plan.md`)

## Challenges

### [Critical] Challenge 1: E2E Test Suite Breakage on `ApiKeysController` Return Types

- **Assumption challenged**: Changing `ApiKeysController.GetAll()` to return an anonymous projection (`tokens.Select(t => new { ... })`) and changing `Rename`/`Delete` to `return Ok();` (`OkResult`) is backward-compatible with the existing test suite.
- **Attack scenario**: Running `dotnet test Tests/E2E.Tests/E2E.Tests.csproj` executes `R2_ApiKey_GetAll_ReturnsOnlyCallerOrganizationKeys`, `R2_ApiKey_Rename_UpdatesKeyNameWithinOrganization`, and `R2_ApiKey_Delete_RevokesKeyWithinOrganization` in `Tier1_FeatureCoverageTests.cs:141-200` (plus Tier 2 and Tier 3 tests).
- **Blast radius**: Immediate failure of multiple Tier 1, Tier 2, and Tier 3 E2E tests and frontend `SyntaxError` in `renameApiKey`/`deleteApiKey`.
- **Mitigation**: Preserve `return Ok(tokens);` (`ApiToken[]`) in `GetAll()`, `return Ok(new { Message = "Key renamed successfully." });` in `Rename()`, and `return Ok(new { Message = "Key deleted successfully." });` in `Delete()`.

### [Critical] Challenge 2: Filter-Layer Tenant Lockout for MSP Administrators with `IsAdministrator == false`

- **Assumption challenged**: Updating `PermissionResolver.ResolveEffectiveRole` in `ApiAuthorizationFilter.cs` is sufficient to allow MSP Administrators (`UserOptions.Role = "MSP Administrator"`, `IsAdministrator = false`) to manage child organizations via `X-OrganizationId`.
- **Attack scenario**: An MSP Administrator created via `LoginController.Register` (`IsAdministrator == false`, `UserOptions.Role == "MSP Administrator"`) sends `GET /api/Branding` or `GET /api/ApiKeys` with `X-OrganizationId: <childOrgId>`. `ApiAuthorizationFilter.OnAuthorizationAsync` checks `if (userResult.Value.IsAdministrator)` at line 76 (false!) and `if (!userResult.Value.IsAdministrator)` at line 144 (true!), overwriting `http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID`.
- **Blast radius**: All filter-protected API calls ignore `X-OrganizationId` for role-based MSP Administrators.
- **Mitigation**: Replace `userResult.Value.IsAdministrator` at `Server/Auth/ApiAuthorizationFilter.cs` lines 76, 105, 116, and 144 with `PermissionResolver.IsOrganizationAdmin(userResult.Value)`.

### [High] Challenge 3: Verbatim Copy-Paste of `BEFORE`/`AFTER` Snippets Breaks 9 Sidebar Tabs and Frontend Build

- **Assumption challenged**: An executor agent can apply the `BEFORE`/`AFTER` blocks in `Sidebar.tsx`, `App.tsx`, `LoginController.cs`, `permissions.ts`, `api.ts`, `BrandingView.tsx`, and `ApiKeysView.tsx` verbatim.
- **Attack scenario**: Applying the `AFTER` blocks verbatim replaces valid tab IDs (`groups`, `patching`, `remediation`, `deploy`, `self-service-apps`, `audit-logs`, `server-logs`, `server-config`, `server-tenants`) with non-existent IDs and introduces undefined TypeScript identifiers (`ApiKeyToken`, `PERMISSIONS.SELF_SERVICE_VIEW`, `setCreatedKey`, `setIsLoading`, `isAuthenticated`).
- **Blast radius**: Frontend `npm run build` fails with multiple TypeScript errors and 9 navigation tabs disappear.
- **Mitigation**: Ground all `BEFORE`/`AFTER` blocks in the exact lines of the repository files.

## Stress Test Results

- `ApiKeysController.GetAll()` anonymous projection vs `Tier1_FeatureCoverageTests.cs:142` (`Value as IEnumerable<ApiToken>`) → Expected: non-null `IEnumerable<ApiToken>` → Actual: `null` (`Assert.IsNotNull(keys)` fails) → **FAIL**
- `ApiKeysController.Rename()` / `Delete()` returning `Ok()` (`OkResult`) vs `Tier1_FeatureCoverageTests.cs:170, 198` (`Assert.IsInstanceOfType<OkObjectResult>(result)`) → Expected: `OkObjectResult` → Actual: `OkResult` (assertion fails) → **FAIL**
- `ApiAuthorizationFilter.cs:76, 144` with `user.IsAdministrator = false, user.UserOptions.Role = "MSP Administrator"` → Expected: `X-OrganizationId` honoured for child org → Actual: `OrganizationID` overwritten with caller's own org → **FAIL**
- Cross-org IDOR attack (`Support Technician` or unrelated org `MSP Administrator` passing `X-OrganizationId: <otherOrgId>` to `BrandingController` / `ApiKeysController`) → Expected: `403 Forbid` → Actual: `ResolveTargetOrganizationAsync` checks `targetOrg.ParentOrganizationID == user.OrganizationID` and returns `(null, Forbid())` → **PASS**
- Malicious SVG upload (`logo.svg`) to `POST /api/Branding/icon` → Expected: `400 BadRequest` → Actual: Rejected by `allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" }` and `validateImageMagicBytes: true` → **PASS**

## Unchallenged Areas

- None — all files in scope were challenged and verified against the codebase.

---

# 5-Component Handoff Report

## 1. Observation

Direct inspection of `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` (1,473 lines) against the repository codebase revealed:

1. **Gate 1 Fixes Verified Present in `implementation_plan.md`**:
   - `implementation_plan.md:987-991` (`BrandingController.cs`) and `1161-1165` (`ApiKeysController.cs`) use `var targetOrg = await _dataService.GetOrganizationById(targetOrgId); if (targetOrg != null && targetOrg.ParentOrganizationID == user.OrganizationID)` matching `Server/Services/Domain/IOrganizationDataService.cs:20`.
   - `implementation_plan.md:1373-1387` (`DataService.cs`) removes `InputValidation.SanitizeString` and checks `primaryColor.Length <= 7` and `secondaryColor.Length <= 7`.
   - `implementation_plan.md:922` (`BrandingController.cs`) uses `var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };`.
   - `implementation_plan.md:321-325, 435-436, 495-497` (`OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`) use `usePermission(PERMISSIONS.BRANDING_VIEW)` and `const { allowed: canEditBranding, disabledProps: editBrandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_EDIT);`, matching `Zepwire.Web/src/hooks/usePermission.ts:11-46`.
2. **`Server/API/ApiKeysController.cs` vs `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs`**:
   - `Server/API/ApiKeysController.cs:35` currently has `return Ok(apiTokens);` (`ApiToken[]`), line 49 has `var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, secret);`, line 71 has `return Ok(new { Message = "Key renamed successfully." });`, and line 90 has `return Ok(new { Message = "Key deleted successfully." });`.
   - `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:141-143` asserts `var keys = ((OkObjectResult)actionResult.Result).Value as IEnumerable<ApiToken>; Assert.IsNotNull(keys);`. Lines 170 and 198 assert `Assert.IsInstanceOfType<OkObjectResult>(result);`.
   - `implementation_plan.md:1044-1050` changes `GetAll()` to return an anonymous projection (`tokens.Select(t => new { t.ID, t.Name, t.LastUsed, t.OrganizationID })`), and `lines 1120, 1146` change `Rename` and `Delete` to `return Ok();` (`OkResult`).
3. **`Server/Auth/ApiAuthorizationFilter.cs`**:
   - `Server/Auth/ApiAuthorizationFilter.cs:76, 105, 116, 144` check `userResult.Value.IsAdministrator`, and line 124 has `var role = userResult.Value.UserOptions?.Role ?? "Support Technician";`.
   - `implementation_plan.md:40, 809-815` only mentions replacing `ResolveEffectiveRole` at lines `91-97, 178-190` and does not update lines 76, 105, 116, and 144 to call `PermissionResolver.IsOrganizationAdmin(userResult.Value)`.
4. **Mismatched `BEFORE`/`AFTER` Snippets & Undefined Identifiers**:
   - `Sidebar.tsx` (`implementation_plan.md:97-138` vs `Zepwire.Web/src/components/Sidebar.tsx:103-123`): plan uses non-existent tab IDs (`device-groups`, `patch-management`, `scheduled-jobs`, `alerts`, `remote-logs`, `self-service`, `deployments`, `device-map`, `about`).
   - `App.tsx` (`implementation_plan.md:147-282` vs `Zepwire.Web/src/App.tsx:129-180, 616-623, 879-899`): plan uses `'zepwire_active_tab'` instead of `'zepwire_current_tab'`, and references non-existent variables `isAuthenticated`, `adminUser`, `setAdminUser`, `devices`, `groups`, `fetchNotificationStats`.
   - `LoginController.cs` (`implementation_plan.md:820-867` vs `Server/API/LoginController.cs:234-277`): plan uses non-existent tab IDs in `Me()`.
   - `permissions.ts` (`implementation_plan.md:717-757` vs `Zepwire.Web/src/lib/permissions.ts:342-359`): plan references non-existent `PERMISSIONS.SELF_SERVICE_VIEW` and `has(...)` instead of `PERMISSIONS.APPS_VIEW` and `permissionSet.has(...)`.
   - `api.ts` (`implementation_plan.md:567-601, 638` vs `Zepwire.Web/src/lib/api.ts:303-316, 1165`): plan references undefined `ApiKeyToken[]` at line 638 and removes `allowedPermissions` from `getMe()`.
   - `BrandingView.tsx` (`implementation_plan.md:449-469` vs `Zepwire.Web/src/components/BrandingView.tsx:16-50`) and `ApiKeysView.tsx` (`implementation_plan.md:506-524` vs `Zepwire.Web/src/components/ApiKeysView.tsx:25`): plan references non-existent state setters `setIsLoading`, `setIconBase64`, `setIconFile`, `setError`, `isSaving`, and `setCreatedKey`.
5. **Requirement R3 Verification**:
   - Command: `find /Users/sam/Documents/zepwire -maxdepth 4 -not -path '*/.agents/teamwork/*' -not -path '*/node_modules/*' -not -path '*/bin/*' -not -path '*/obj/*' -mmin -90` returned empty output (`0` files modified outside `.agents/teamwork/`).

## 2. Logic Chain

1. Because `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:142` casts `GetAll()`'s `OkObjectResult.Value` using `as IEnumerable<ApiToken>` and asserts `Assert.IsNotNull(keys)`, changing `ApiKeysController.GetAll()` to return an anonymous type projection (`implementation_plan.md:1044-1050`) guarantees that `Value as IEnumerable<ApiToken>` returns `null`, breaking Tier 1, Tier 2, and Tier 3 E2E tests.
2. Because `Tier1_FeatureCoverageTests.cs:170, 198` asserts `Assert.IsInstanceOfType<OkObjectResult>(result)` on `Rename` and `Delete`, and `Zepwire.Web/src/lib/api.ts:1174, 1179` calls `await res.json()`, changing `Rename` and `Delete` to `return Ok();` (`OkResult`) (`implementation_plan.md:1120, 1146`) breaks both E2E tests and frontend JSON parsing.
3. Because `Server/Auth/ApiAuthorizationFilter.cs:76, 105, 116, 144` checks `userResult.Value.IsAdministrator`, leaving those 4 checks untouched (`implementation_plan.md:809-815`) means any MSP Administrator with `IsAdministrator == false` and `UserOptions.Role == "MSP Administrator"` has their `X-OrganizationId` header ignored and overwritten with their own `OrganizationID` at line 146.
4. Because `implementation_plan.md` still contains fabricated `BEFORE`/`AFTER` blocks with non-existent tab IDs and undefined TypeScript identifiers in `Sidebar.tsx`, `App.tsx`, `LoginController.cs`, `permissions.ts`, `api.ts`, `BrandingView.tsx`, and `ApiKeysView.tsx`, an executor following the plan verbatim will break 9 sidebar tabs and fail `npm run build`.
5. Therefore, the verdict must be `REQUEST_CHANGES`.

## 3. Caveats

No caveats. Every target file in `Zepwire.Web/src/`, `Server/`, `Shared/`, and `Tests/E2E.Tests/` referenced by `implementation_plan.md` was directly inspected and verified.

## 4. Conclusion

**Verdict: `REQUEST_CHANGES`**

Before `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` can be approved, the plan author must make the following targeted corrections:
1. **`Server/API/ApiKeysController.cs` (`lines 1044-1050, 1076, 1120, 1146`)**:
   - Return `Ok(tokens)` (`IEnumerable<ApiToken>` / `ApiToken[]`) in `GetAll()` instead of an anonymous object projection.
   - Return `Ok(new { Message = "Key renamed successfully." })` in `Rename()` and `Ok(new { Message = "Key deleted successfully." })` in `Delete()` instead of `Ok()`.
   - Keep `new PasswordHasher<string>().HashPassword(string.Empty, rawSecret)` in `Create()` to match `DataService.ValidateApiKey`.
2. **`Server/Auth/ApiAuthorizationFilter.cs` (`lines 40, 809-815`)**:
   - Provide exact `BEFORE`/`AFTER` for `Server/Auth/ApiAuthorizationFilter.cs:76-148`, replacing `userResult.Value.IsAdministrator` at lines 76, 105, 116, and 144 with `PermissionResolver.IsOrganizationAdmin(userResult.Value)` and replacing line 124 with `var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);`.
3. **Verbatim `BEFORE`/`AFTER` Alignment in `Sidebar.tsx`, `App.tsx`, `LoginController.cs`, `permissions.ts`, `api.ts`, `BrandingView.tsx`, and `ApiKeysView.tsx`**:
   - Preserve the actual tab IDs in `Sidebar.tsx:103-123`, `LoginController.cs:240-277`, and `permissions.ts:342-359` (only removing `branding` and `api-keys` and updating the `organization` tab check).
   - Use actual state/prop names in `App.tsx` (`loggedInUser`, `'zepwire_current_tab'`, `<OrganizationView adminUser={loggedInUser} />`), `BrandingView.tsx` (`currentIcon`, `newIconFile`, `loading`, `saving`, `loadBranding`), `ApiKeysView.tsx` (`createdSecret`, `setCreatedSecret`), and `api.ts` (remove undefined `ApiKeyToken[]` return type annotation and preserve `allowedPermissions` in `getMe()`).

## 5. Verification Method

To independently verify these findings:
1. Inspect `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` lines 141–200 and compare with `implementation_plan.md` lines 1044–1050, 1120, and 1146.
2. Inspect `Server/Auth/ApiAuthorizationFilter.cs` lines 76–148 and compare with `implementation_plan.md` lines 809–815.
3. Inspect `Zepwire.Web/src/components/Sidebar.tsx:103-123`, `Zepwire.Web/src/App.tsx:129-180, 616-623, 879-899`, `Server/API/LoginController.cs:234-277`, `Zepwire.Web/src/lib/permissions.ts:342-359`, `Zepwire.Web/src/lib/api.ts:303-316, 1165-1180`, `Zepwire.Web/src/components/BrandingView.tsx:16-50`, and `Zepwire.Web/src/components/ApiKeysView.tsx:20-55` and compare against the corresponding sections in `implementation_plan.md`.
4. Verify zero codebase modifications via:
   ```bash
   find /Users/sam/Documents/zepwire -maxdepth 4 -not -path '*/.agents/teamwork/*' -not -path '*/node_modules/*' -not -path '*/bin/*' -not -path '*/obj/*' -mmin -90
   ```
