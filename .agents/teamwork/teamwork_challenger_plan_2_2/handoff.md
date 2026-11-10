# Gate 2 Empirical RBAC & E2E Challenger Report (`teamwork_challenger_plan_2_2`)

- **Target Deliverable**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`
- **Prior Gate Report**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_challenger_plan_2/handoff.md`
- **Reviewer**: `teamwork_challenger_plan_2_2` (Gate 2 Empirical RBAC & E2E Challenger)
- **Date**: 2026-11-02T19:01:00Z
- **Verdict**: **`FAIL`**

---

## Challenge Summary

**Overall risk assessment**: **HIGH / CRITICAL**  
**Verdict**: **`FAIL`**

Iteration 2 of `implementation_plan.md` successfully resolved most of the Gate 1 Challenger 2 issues (`IsChildOrganizationAsync`, `SanitizeString`, `AllowedBrandingIconExtensions`, `saveLocalApiKeys`, `getLocalApiKeys`, `hasPermission`, and `PermProps.disabled` all have **0 occurrences**, and `usePermission`/`usePermissionProps` now use the exact signatures from `Zepwire.Web/src/hooks/usePermission.ts`).

However, empirical verification of the revised code blocks in `implementation_plan.md` against `Tests/E2E.Tests/*.cs`, `Server/API/*.cs`, `Server/Auth/*.cs`, and `Zepwire.Web/src/**` uncovered **3 CRITICAL E2E & TypeScript compilation regressions** and **2 HIGH-severity source-context mismatches** that will cause **5 existing E2E tests in `Tier1`/`Tier2`/`Tier3` to fail at runtime** and **`npm run build` (`tsc`) to fail at compile time** if executed as written.

---

## 1. Observation

### 1.1 Verification of Gate 1 Challenger 2 Remediations
1. **Eliminated Hallucinated Symbols (Objective 1)**:
   - Executed `grep_search` with regex `IsChildOrganizationAsync|SanitizeString|AllowedBrandingIconExtensions|saveLocalApiKeys|getLocalApiKeys|hasPermission|PermProps\.disabled` against `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`.
   - **Result**: `No results found` (0 occurrences).
2. **`usePermission` & `usePermissionProps` Hook Signatures (Objective 3)**:
   - Verified against `/Users/sam/Documents/zepwire/Zepwire.Web/src/hooks/usePermission.ts` (`lines 12-46`):
     - `usePermission(permissionId: string): boolean`
     - `usePermissionProps(permissionId: string): { allowed: boolean; disabledProps: ... }`
   - In `implementation_plan.md`:
     - `OrganizationView.tsx` (`lines 321-325`): `const hasBrandingPerm = usePermission(PERMISSIONS.BRANDING_VIEW);` and `const hasApiKeysPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);` — **matches signature**.
     - `BrandingView.tsx` (`lines 435-437`): `const { allowed: hasBrandingView, disabledProps: brandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_VIEW);` — **matches signature**.
     - `ApiKeysView.tsx` (`lines 495-497`): `const { allowed: canCreateKeys, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);` — **matches signature**.
3. **Requirement R3 Compliance (Objective 4)**:
   - Executed `find /Users/sam/Documents/zepwire -maxdepth 4 -not -path '*/.agents/teamwork*' -not -path '*/node_modules*' -not -path '*/bin*' -not -path '*/obj*' -mmin -120`.
   - **Result**: Empty output — zero codebase files outside `.agents/teamwork/` have been modified.

---

### 1.2 Newly Observed Blockers in Revised `implementation_plan.md`

#### Observation A — `ApiKeysController.GetAll()` Anonymous Type Projection Breaks 3 Existing E2E Tests (`implementation_plan.md` lines 1044–1050)
- In `implementation_plan.md` lines 1043–1050:
  ```csharp
  var tokens = _dataService.GetAllApiTokens(user.Id, targetOrgId);
  return Ok(tokens.Select(t => new
  {
      t.ID,
      t.Name,
      t.LastUsed,
      t.OrganizationID
  }));
  ```
- In the actual codebase (`Server/API/ApiKeysController.cs` lines 34–35):
  ```csharp
  var apiTokens = _dataService.GetAllApiTokens(userResult.Value.Id);
  return Ok(apiTokens);
  ```
- In the existing E2E test suite (`Tests/E2E.Tests/`):
  1. `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` (`lines 141-143`, `R2_ApiKey_GetAll_ReturnsOnlyCallerOrganizationKeys`):
     ```csharp
     Assert.IsInstanceOfType<OkObjectResult>(actionResult.Result);
     var keys = ((OkObjectResult)actionResult.Result).Value as IEnumerable<ApiToken>;
     Assert.IsNotNull(keys);
     ```
  2. `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs` (`lines 48-49`, `T2_Boundary_Org1AdminCannotViewOrg2ApiKeysViaHeader`):
     ```csharp
     var okResult = (OkObjectResult)getResult.Result!;
     var tokens = ((IEnumerable<ApiToken>)okResult.Value!).ToList();
     ```
  3. `Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs` (`lines 33-34, 47-48`, `T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately`):
     ```csharp
     var res1 = (OkObjectResult)(await controller1.GetAll()).Result!;
     var tokensOrg1 = ((IEnumerable<ApiToken>)res1.Value!).ToList();
     ...
     var res3 = (OkObjectResult)(await controller3.GetAll()).Result!;
     var tokensOrg3 = ((IEnumerable<ApiToken>)res3.Value!).ToList();
     ```
- Because `tokens.Select(t => new { ... })` returns `IEnumerable<<>f__AnonymousType>` instead of `IEnumerable<ApiToken>`, `as IEnumerable<ApiToken>` evaluates to `null` (failing `Tier1`) and `(IEnumerable<ApiToken>)` throws `System.InvalidCastException` (failing `Tier2` and `Tier3`).

#### Observation B — `ApiKeysController.Rename` and `ApiKeysController.Delete` Return `Ok()` (`OkResult`) Instead of `Ok(new { Message = "..." })` (`OkObjectResult`), Breaking 2 Existing Tier 1 E2E Tests (`implementation_plan.md` lines 1092–1147)
- In `implementation_plan.md`:
  - Line 1094 & 1120: `public async Task<IActionResult> Rename(string id, [FromBody] RenameKeyRequest request)` returns `return Ok();`.
  - Line 1125 & 1146: `public async Task<IActionResult> Delete(string id)` returns `return Ok();`.
- In actual `Server/API/ApiKeysController.cs`:
  - Lines 60–72: `[HttpPut("{keyId}/rename")] public async Task<IActionResult> Rename(string keyId, ...)` returns `return Ok(new { Message = "Key renamed successfully." });` (`OkObjectResult`).
  - Lines 74–91: `[HttpDelete("{keyId}")] public async Task<IActionResult> Delete(string keyId)` returns `return Ok(new { Message = "Key deleted successfully." });` (`OkObjectResult`).
- In `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs`:
  - Line 170 (`R2_ApiKey_Rename_UpdatesKeyNameWithinOrganization`):
    ```csharp
    var result = await controller.Rename(keyId, new RenameKeyRequest { NewName = "Renamed-Key" });
    Assert.IsInstanceOfType<OkObjectResult>(result);
    ```
  - Line 201 (`R2_ApiKey_Delete_RevokesKeyWithinOrganization`):
    ```csharp
    var result = await controller.Delete(keyId);
    Assert.IsInstanceOfType<OkObjectResult>(result);
    ```
- In ASP.NET Core MVC, `Ok()` returns `OkResult`, which does **not** inherit from `OkObjectResult`. Returning `Ok()` causes both `R2_ApiKey_Rename_UpdatesKeyNameWithinOrganization` and `R2_ApiKey_Delete_RevokesKeyWithinOrganization` to fail `Assert.IsInstanceOfType<OkObjectResult>(result)`.
- Additionally, in `ApiKeysController.Create` (`implementation_plan.md` lines 1075–1076), the plan changes `var secret = RandomGenerator.GenerateString(48); var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, secret);` (`Server/API/ApiKeysController.cs:48-49`) to `new PasswordHasher<ZepwireUser>().HashPassword(user, rawSecret)`, whereas `DataService.ValidateApiKey` (`Server/Services/DataService.cs:2376-2381`) verifies with `new PasswordHasher<string>().VerifyHashedPassword(string.Empty, token.Secret, apiSecret)`.

#### Observation C — Non-Existent `ApiKeyToken` Type and PascalCase Return Type in `Zepwire.Web/src/lib/api.ts` (`implementation_plan.md` lines 638, 652)
- In `implementation_plan.md` line 638:
  ```ts
  async getApiKeys(orgId?: string): Promise<ApiKeyToken[]> {
  ```
  `grep_search` for `ApiKeyToken` across the entire repository returns **0 matches** (still left over from Gate 1 Challenge 6).
- In `implementation_plan.md` line 652:
  ```ts
  async createApiKey(name: string, orgId?: string): Promise<{ Secret: string; Message: string } | null> {
  ```
  In `Zepwire.Web/src/components/ApiKeysView.tsx` line 79:
  ```tsx
  const result = await api.createApiKey(newKeyName.trim());
  ...
  setCreatedSecret(result.secret);
  ```
  Typing `createApiKey` with PascalCase `{ Secret: string; Message: string } | null` breaks `ApiKeysView.tsx:79` under `tsc -b` (`TS18047: 'result' is possibly 'null'` and `TS2551: Property 'secret' does not exist on type '{ Secret: string; Message: string }'`).

#### Observation D — Incomplete `PermissionResolver.IsOrganizationAdmin` Unification in `ApiAuthorizationFilter.cs` and Fabricated Tab List in `LoginController.cs` (`implementation_plan.md` lines 40, 809–866)
1. **`Server/Auth/ApiAuthorizationFilter.cs`**:
   - `implementation_plan.md` (`lines 40, 809-815`) cites lines `91-97, 178-190` (total `297` lines) and `192-218`.
   - Actual `Server/Auth/ApiAuthorizationFilter.cs` has `339` lines:
     - Line `76`: `if (userResult.Value.IsAdministrator)` gates whether `X-OrganizationId` is evaluated for child organization switching (`lines 79-87`).
     - Lines `105`, `116`, `144`: `if (!userResult.Value.IsAdministrator) { http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID; }` overwrites `OrganizationID` back to the user's home organization if `IsAdministrator` is `false`.
     - Line `124`: `var role = userResult.Value.UserOptions?.Role ?? "Support Technician";` resolves the RBAC role.
   - Because `implementation_plan.md` only replaces `var role = ...` (`line 124`) with `PermissionResolver.ResolveEffectiveRole(userResult.Value)` and does **not** replace `userResult.Value.IsAdministrator` at lines `76`, `105`, `116`, and `144` with `PermissionResolver.IsOrganizationAdmin(userResult.Value)`, an admin whose role is assigned via `UserOptions.Role = "MSP Administrator"` or `"IT Administrator"` with `IsAdministrator == false` will still have their `X-OrganizationId` header ignored at line 76 and overwritten at line 144!
2. **`Server/API/LoginController.cs` (`lines 240-277` vs plan `lines 820-866`)**:
   - Actual `Server/API/LoginController.cs` (`lines 240-277`) iterates `foreach (var p in resolvedPermissions)` and maps `"groups"`, `"patching"`, `"remediation"`, `"deploy"`, `"self-service-apps"`, `"audit-logs"`, `"server-logs"`, `"server-config"`, `"server-tenants"`.
   - The `BEFORE`/`AFTER` block in `implementation_plan.md` (`lines 820-866`) uses a fabricated loop (`if (perm == ...)`) with non-existent tab names (`"device-groups"`, `"patch-management"`, `"scheduled-jobs"`, `"alerts"`, `"remote-logs"`, `"self-service"`, `"deployments"`, `"device-map"`, `"about"`), which would delete 9 valid backend tab IDs if pasted into `LoginController.cs`.

#### Observation E — Mismatched State Variable Names in `BrandingView.tsx` and `ApiKeysView.tsx` Code Blocks (`implementation_plan.md` lines 449–479, 507–523, 765)
- **In `Zepwire.Web/src/components/BrandingView.tsx` (`lines 15-50`)**:
  - Actual state variables are `[activeOrgId, setActiveOrgId]`, `[productName, setProductName]`, `[currentIcon, setCurrentIcon]`, `[newIconFile, setNewIconFile]`, `[loading, setLoading]`, `[saving, setSaving]`, `[message, setMessage]`, and `loadBranding()`.
  - `implementation_plan.md` (`lines 450-466, 765`) references non-existent identifiers `setIsLoading`, `setIconBase64`, `setIconFile`, `setError`, and `isSaving`.
- **In `Zepwire.Web/src/components/ApiKeysView.tsx` (`lines 22-42`)**:
  - Actual state variables are `[createdSecret, setCreatedSecret]`, `[renamingKeyId, setRenamingKeyId]`, `[renameValue, setRenameValue]`, `[deleteTargetId, setDeleteTargetId]`.
  - `implementation_plan.md` (`lines 507-518`) references non-existent identifiers `setCreatedKey(null)`, `editName`, and `keyToRevoke`.

---

## 2. Logic Chain

1. **Challenge 1 (CRITICAL — Breaks 5 Existing E2E Tests in `Tier1`/`Tier2`/`Tier3`)**:
   - From **Observation A**, `ApiKeysController.GetAll()` in `implementation_plan.md:1044-1050` returns `Ok(tokens.Select(t => new { ... }))` instead of `Ok(tokens)`. Because `Tier1:142`, `Tier2:49`, and `Tier3:34,48` cast `OkObjectResult.Value` to `IEnumerable<ApiToken>`, all 3 tests fail (`Assert.IsNotNull` or `InvalidCastException`).
   - From **Observation B**, `ApiKeysController.Rename` (`line 1120`) and `Delete` (`line 1146`) return `Ok()` (`OkResult`) instead of `Ok(new { Message = "..." })` (`OkObjectResult`). Because `Tier1:170` and `Tier1:201` assert `Assert.IsInstanceOfType<OkObjectResult>(result)`, both tests fail.
   - **Required Fix in `implementation_plan.md` Section 3.2.3 (`ApiKeysController.cs`)**:
     - In `GetAll()`: return `return Ok(tokens);`.
     - In `Create()`: keep `var rawSecret = RandomGenerator.GenerateString(48); var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, rawSecret);`.
     - In `Rename(string keyId, [FromBody] RenameKeyRequest request)` (`[HttpPut("{keyId}/rename")]`): return `return Ok(new { Message = "Key renamed successfully." });`.
     - In `Delete(string keyId)` (`[HttpDelete("{keyId}")]`): return `return Ok(new { Message = "Key deleted successfully." });`.

2. **Challenge 2 (CRITICAL — Breaks Frontend TypeScript Build in `api.ts` and `ApiKeysView.tsx`)**:
   - From **Observation C**, `implementation_plan.md:638` uses unimported/non-existent `Promise<ApiKeyToken[]>` (`TS2304`), and `implementation_plan.md:652` types `createApiKey` as `Promise<{ Secret: string; Message: string } | null>`, breaking `ApiKeysView.tsx:79` (`result.secret`).
   - **Required Fix in `implementation_plan.md` Section 2.6 (`Zepwire.Web/src/lib/api.ts`)**:
     - Remove `: Promise<ApiKeyToken[]>` (or type as `Promise<any[]>`), and keep `createApiKey`, `renameApiKey`, and `deleteApiKey` return types untyped/inferred (matching existing `api.ts:1156-1180`) while adding the optional `orgId?: string` header override.

3. **Challenge 3 (HIGH — Incomplete `PermissionResolver.IsOrganizationAdmin` Unification in `ApiAuthorizationFilter.cs` & Wrong Snippet in `LoginController.cs`)**:
   - From **Observation D**:
     - In `Server/Auth/ApiAuthorizationFilter.cs` (`total 339 lines`), update the plan to cite the real line numbers (`lines 76, 105, 116, 124, 144`): replace `userResult.Value.IsAdministrator` at lines `76, 105, 116, 144` with `PermissionResolver.IsOrganizationAdmin(userResult.Value)` and replace `var role = userResult.Value.UserOptions?.Role ?? "Support Technician";` at line `124` with `var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);`.
     - In `Server/API/LoginController.cs` (`lines 221-296`, total `812` lines), replace the fabricated snippet at plan lines `820-866` with the exact lines from `Server/API/LoginController.cs:221-296`:
       - Line `221`: `var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);`
       - Line `247`: `else if (p == "api-keys" || p == "api-keys:view") tabSet.Add("organization");`
       - Line `253`: `else if (p == "branding" || p == "branding:view") tabSet.Add("organization");`
       - Lines `270-276`: remove `"branding"` and `"api-keys"` from the `else` list while keeping all other existing tab names intact.
       - Line `291`: add `IsAdministrator = userResult.Value.IsAdministrator,`.

4. **Challenge 4 (HIGH — Mismatched State Variable Identifiers in `BrandingView.tsx` and `ApiKeysView.tsx`)**:
   - From **Observation E**, update Section 2.4 (`BrandingView.tsx`) and Section 2.5 (`ApiKeysView.tsx`) in `implementation_plan.md` to use the actual state variables in those files:
     - `BrandingView.tsx`: `activeOrgId`, `setActiveOrgId`, `loadBranding`, `loading`, `saving`, `currentIcon`, `newIconFile`, `message`.
     - `ApiKeysView.tsx`: `createdSecret`, `setCreatedSecret`, `renameValue`, `deleteTargetId`, `fetchKeys`.

---

## 3. Caveats

- Per Requirement R3, no application codebase files were modified during this verification.

---

## 4. Conclusion

**Verdict: `FAIL`**

Gate 1 Challenger 2's 6 original symbol issues were resolved, and R3 (no codebase changes) is verified clean, **but Iteration 2 of `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` cannot be approved until the 4 challenges in Section 2 above are fixed**:
1. Fix `ApiKeysController.GetAll()` (`return Ok(tokens);`), `Rename` (`return Ok(new { Message = "Key renamed successfully." });`), `Delete` (`return Ok(new { Message = "Key deleted successfully." });`), `Create` (`PasswordHasher<string>`), and `{keyId}` route parameters so all existing `Tier1`/`Tier2`/`Tier3` E2E tests pass.
2. Remove non-existent `ApiKeyToken` (`line 638`) and PascalCase `Promise<{ Secret: string; Message: string } | null>` (`line 652`) in `Zepwire.Web/src/lib/api.ts`.
3. Update `ApiAuthorizationFilter.cs` references (`lines 76, 105, 116, 124, 144` of `339`) to use `PermissionResolver.IsOrganizationAdmin(userResult.Value)` alongside `PermissionResolver.ResolveEffectiveRole(userResult.Value)`, and match the actual `LoginController.cs` (`lines 221-296` of `812`) `foreach (var p in resolvedPermissions)` code.
4. Match the actual state variable names in `BrandingView.tsx` (`loading`, `saving`, `currentIcon`, `newIconFile`, `loadBranding`) and `ApiKeysView.tsx` (`setCreatedSecret`, `renameValue`, `deleteTargetId`).

---

## 5. Verification Method

1. **Confirm 0 occurrences of Gate 1 banned symbols**:
   - `rg "IsChildOrganizationAsync|SanitizeString|AllowedBrandingIconExtensions|saveLocalApiKeys|getLocalApiKeys|hasPermission|PermProps\.disabled" /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`
2. **Verify remaining blockers in `implementation_plan.md`**:
   - Inspect `implementation_plan.md` lines `638` (`ApiKeyToken`), `652` (`{ Secret: string; Message: string }`), `820-866` (`LoginController.cs`), and `1044-1146` (`ApiKeysController.cs`) against `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` (`lines 142, 170, 201`), `/Users/sam/Documents/zepwire/Server/API/ApiKeysController.cs` (`lines 35, 48-49, 71, 90`), `/Users/sam/Documents/zepwire/Server/API/LoginController.cs` (`lines 221-296`), and `/Users/sam/Documents/zepwire/Server/Auth/ApiAuthorizationFilter.cs` (`lines 76-148`).
3. **Verify R3 Compliance**:
   - `find /Users/sam/Documents/zepwire -maxdepth 4 -not -path '*/.agents/teamwork*' -not -path '*/node_modules*' -not -path '*/bin*' -not -path '*/obj*' -mmin -120` (returns 0 modified codebase files).
