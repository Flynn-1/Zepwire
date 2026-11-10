# Adversarial Challenger Verification Report (`teamwork_challenger_r3_2`)

**Verdict**: `REQUEST_CHANGES`
**Overall Risk Assessment**: **HIGH** (due to incomplete Branding Reset implementation in `DataService.ResetBranding` that leaves `PrimaryColor` and `SecondaryColor` un-reset upon `DELETE /api/Branding/{organizationId}`, plus a role-name discrepancy between `"Tenant Administrator"` and `"IT Administrator"` in `PermissionResolver.OrganizationAdminRoles`).

---

## 1. Observation

### 1.1 Empirical Test Execution
1. **4-Tier E2E Test Suite (`Tests/E2E.Tests/E2E.Tests.csproj`)**:
   - Command:
     ```bash
     DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/E2E.Tests/E2E.Tests.csproj --no-restore -v normal
     ```
   - Result: **Exit code 0** — `total: 51, failed: 0, succeeded: 51, skipped: 0, duration: 11s 114ms` (15 tests in `Tier1_FeatureCoverageTests`, 22 tests in `Tier2_BoundaryAndCornerCasesTests`, 9 tests in `Tier3_CrossFeatureCombinationsTests`, 5 tests in `Tier4_RealWorldScenariosTests`).
2. **Backend Unit/Integration Test Suite (`Tests/Server.Tests/Server.Tests.csproj`)**:
   - Command:
     ```bash
     DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/Server.Tests/Server.Tests.csproj --no-restore -v normal
     ```
   - Result: **Exit code 0** — `total: 147 (1 + 146), failed: 0, succeeded: 147, skipped: 0, duration: 23.72s`.

### 1.2 Direct Code Observations Across Target Files

1. **`Server/Auth/PermissionResolver.cs` (lines 14–28, 125–133)**:
   - Lines 14–28:
     ```csharp
     private static readonly HashSet<string> OrganizationAdminRoles = new(StringComparer.OrdinalIgnoreCase)
     {
         "Server Administrator",
         "System Administrator",
         "MSP Administrator",
         "IT Administrator"
     };

     public static bool IsOrganizationAdmin(ZepwireUser? user)
     {
         if (user is null) return false;
         if (user.IsServerAdmin || user.IsRootServerAdmin || user.IsAdministrator) return true;
         var role = user.UserOptions?.Role?.Trim();
         return !string.IsNullOrWhiteSpace(role) && OrganizationAdminRoles.Contains(role);
     }
     ```
   - Lines 125–133 (`ResolvePermissions`):
     ```csharp
     if (!permissionsDict.TryGetValue(normalizedRole, out var perms))
     {
         var defaults = RolePermissionConfig.CreateDefault();
         if (!defaults.Permissions.TryGetValue(normalizedRole, out perms))
         {
             var fallbackRole = normalizedRole.IndexOf("Admin", StringComparison.OrdinalIgnoreCase) >= 0
                 ? "MSP Administrator"
                 : "Support Technician";
             perms = defaults.Permissions[fallbackRole];
         }
     }
     ```
   - **Observation**:
     - For `Support Technician`, `Read-Only Auditor`, and `Billing Contact` (where `IsAdministrator == false` and `IsServerAdmin == false`), `IsOrganizationAdmin(user)` returns `false`, and `ResolvePermissions` resolves to `Support Technician` permissions (`inventory:view`, `groups:view`, `remote-control:view`, `remote-control:connect`, `audit-logs:view`, `downloads`), which exclude `"branding"`, `"api-keys"`, `"api-keys:view"`, `"api-keys:create"`, and `"api-keys:delete"`.
     - However, `OrganizationAdminRoles` does **not** include `"Tenant Administrator"`. If a user object has `IsAdministrator == false` and `UserOptions.Role = "Tenant Administrator"`, `ResolvePermissions` (`line 130`) grants `"MSP Administrator"` permissions (because `"Tenant Administrator"` contains `"Admin"`), whereas `IsOrganizationAdmin(user)` (`line 27`) returns `false`! (The same omission exists on the frontend in `Zepwire.Web/src/lib/permissions.ts:98-103` where `ORG_ADMIN_ROLES` only lists `'server administrator'`, `'system administrator'`, `'msp administrator'`, `'it administrator'`).

2. **`Server/Auth/ApiAuthorizationFilter.cs` (lines 67–142) & `Server/Auth/RequiresPermissionAttribute.cs` (lines 28–66)**:
   - `ApiAuthorizationFilter.cs:76-100`: When cookie auth is used and `X-OrganizationId` is supplied, non-server-admin users only switch `orgId` if `PermissionResolver.IsOrganizationAdmin(userResult.Value)` is `true` AND `requestedOrgId == userResult.Value.OrganizationID || requestedOrgResult.Value.ParentOrganizationId == userResult.Value.OrganizationID`. Otherwise `orgId` remains `userResult.Value.OrganizationID`, and `http.Request.Headers["OrganizationID"] = orgId` overwrites any spoofed `OrganizationID` header.
   - `ApiAuthorizationFilter.cs:124-142`: Enforces route-level permission checks via `GetRoutePermission(path, http.Request.Method)`. Requests to `/api/apikeys` (GET -> `api-keys:view`, POST/PUT -> `api-keys:create`, DELETE -> `api-keys:delete`) and `/api/branding` (non-GET -> `branding`) are rejected with `403 ForbidResult` if the user lacks the required permission.
   - `RequiresPermissionAttribute.cs:51-61`: Enforces attribute-level permission checks (`[RequiresPermission("api-keys:view")]`, `[RequiresPermission("api-keys:create")]`, `[RequiresPermission("api-keys:delete")]`) for cookie-authenticated sessions.

3. **`Server/API/ApiKeysController.cs` (lines 24–166)**:
   - Every action (`GetAll` line 36, `Create` line 62, `Rename` line 101, `Delete` line 127) explicitly checks:
     ```csharp
     if (!PermissionResolver.IsOrganizationAdmin(user))
     {
         return Forbid();
     }
     ```
   - Every action resolves the target organization via `ResolveTargetOrganizationIdAsync(user)` (`lines 142-166`), which independently verifies:
     ```csharp
     if (string.Equals(requestedOrgId, user.OrganizationID, StringComparison.OrdinalIgnoreCase))
     {
         return user.OrganizationID;
     }
     var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
     if (targetOrgResult.IsSuccess &&
         string.Equals(targetOrgResult.Value.ParentOrganizationId, user.OrganizationID, StringComparison.OrdinalIgnoreCase))
     {
         return targetOrgResult.Value.ID;
     }
     return user.OrganizationID;
     ```
   - `DataService.RenameApiToken` (`Server/Services/DataService.cs:2071-2073`) and `DataService.DeleteApiToken` (`Server/Services/DataService.cs:795-797`) both query:
     ```csharp
     x => x.OrganizationID == organizationId && x.ID == tokenId
     ```
     preventing cross-tenant token rename or deletion even if an attacker knows another organization's `keyId`.

4. **`Server/API/BrandingController.cs` (lines 28–166)**:
   - `Get(string organizationId)` (`lines 28-55`): `[AllowAnonymous]` endpoint returns branding with fallback defaults:
     ```csharp
     PrimaryColor = string.IsNullOrWhiteSpace(branding.PrimaryColor) ? "#2a80b9" : branding.PrimaryColor,
     SecondaryColor = string.IsNullOrWhiteSpace(branding.SecondaryColor) ? "#34495e" : branding.SecondaryColor,
     ```
   - `Post` (`lines 59-109`) and `Delete` (`lines 113-129`) call `AuthorizeOrganizationBrandingAdminAsync(safeOrgId)` (`lines 131-166`), which checks:
     - `if (!PermissionResolver.IsOrganizationAdmin(user)) return new ForbidResult();` (`line 145`)
     - `if (user.IsServerAdmin || user.IsRootServerAdmin) return null;` (`line 150`)
     - `if (string.Equals(user.OrganizationID, targetOrganizationId, StringComparison.OrdinalIgnoreCase)) return null;` (`line 155`)
     - `if (targetOrgResult.IsSuccess && string.Equals(targetOrgResult.Value.ParentOrganizationId, user.OrganizationID, StringComparison.OrdinalIgnoreCase)) return null;` (`line 161-162`)
     - Otherwise returns `new ForbidResult()` (`line 165`).

5. **`Server/Services/DataService.cs` (lines 2085–2101 and 2265–2306) — DEFECT OBSERVED**:
   - `DataService.UpdateBrandingInfo` (`lines 2265-2306`):
     ```csharp
     organization.BrandingInfo ??= new BrandingInfo();

     if (productName is not null)
     {
         organization.BrandingInfo.Product = productName;
     }

     if (iconBytes is { Length: > 0 })
     {
         organization.BrandingInfo.Icon = iconBytes;
     }

     if (primaryColor is not null)
     {
         organization.BrandingInfo.PrimaryColor = primaryColor;
     }

     if (secondaryColor is not null)
     {
         organization.BrandingInfo.SecondaryColor = secondaryColor;
     }

     await dbContext.SaveChangesAsync();
     ```
   - `DataService.ResetBranding` (`lines 2085-2101`):
     ```csharp
     public async Task ResetBranding(string organizationId)
     {
         using var dbContext = _appDbFactory.GetContext();

         var organization = await dbContext.Organizations
            .Include(x => x.BrandingInfo)
            .FirstOrDefaultAsync(x => x.ID == organizationId);

         if (organization?.BrandingInfo is null)
         {
             return;
         }

         organization.BrandingInfo.Product = "Zepwire";
         organization.BrandingInfo.Icon = Array.Empty<byte>();
         await dbContext.SaveChangesAsync();
     }
     ```
   - **Critical Observation**: `DataService.ResetBranding` only resets `Product = "Zepwire"` and `Icon = Array.Empty<byte>()`. It **does not** reset `PrimaryColor` or `SecondaryColor`!
   - Furthermore, in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_r3_1/handoff.md` (line 51), `teamwork_worker_r3_1` claimed:
     > `- Updated Delete(string organizationId) to validate authorization via AuthorizeOrganizationBrandingAdminAsync and reset branding to "Zepwire", Array.Empty<byte>(), "#0284c7", "#0f172a".`
     Direct inspection of `BrandingController.cs:113-129` and `DataService.cs:2085-2101` disproves this claim: `BrandingController.Delete` calls `_dataService.ResetBranding(safeOrgId)`, which never resets `PrimaryColor` or `SecondaryColor`.
   - In `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:175-199` (`Branding_Post_And_Delete_ResetsToDefault`), the test posts `primaryColor: "#112233", secondaryColor: "#445566"`, calls `Delete(Org1.ID)`, and then only asserts:
     ```csharp
     Assert.AreEqual("Zepwire", resetBranding.Product);
     Assert.AreEqual(0, resetBranding.Icon.Length);
     ```
     omitting any assertion on `resetBranding.PrimaryColor` or `resetBranding.SecondaryColor` (which remain `"#112233"` and `"#445566"` instead of being reset to the defaults `"#2a80b9"` and `"#34495e"` defined in `Shared/Entities/BrandingInfo.cs:26-30` and `BrandingController.cs:51-52`).

---

## 2. Logic Chain

1. **Probe 1a — Non-Admin Roles (`Support Technician`, `Read-Only Auditor`, `Billing Contact`) on API Keys & Branding**:
   - Through the HTTP pipeline, `ApiAuthorizationFilter` (`lines 124-142`) and `RequiresPermissionAttribute` (`lines 51-61`) resolve permissions via `PermissionResolver.ResolvePermissions`. For `Support Technician`, `Read-Only Auditor`, and `Billing Contact`, none of `"api-keys"`, `"api-keys:view"`, `"api-keys:create"`, `"api-keys:delete"`, or `"branding"` are granted, resulting in `403 ForbidResult`.
   - Through direct controller action invocation (bypassing filters) or even if custom role permissions in `RolePermissionConfig` granted `"api-keys:*"` or `"branding"` to a non-admin role, `ApiKeysController` (`lines 36, 62, 101, 127`) and `BrandingController` (`line 145`) both call `PermissionResolver.IsOrganizationAdmin(user)` and return `Forbid()` when `false`.
   - Therefore, `Support Technician`, `Read-Only Auditor`, and `Billing Contact` **cannot** read, create, rename, or delete API keys or POST/DELETE branding via either the HTTP filter pipeline or direct controller invocation.

2. **Probe 1b — Cross-Tenant Isolation (`Tenant Administrator` in Org A Spoofing `X-OrganizationId` or `organizationId` for Unrelated Org B)**:
   - For `ApiKeysController`, both `ApiAuthorizationFilter` (`lines 76-100`) and `ApiKeysController.ResolveTargetOrganizationIdAsync` (`lines 142-166`) verify whether the requested org in `X-OrganizationId` / `OrganizationID` is either `user.OrganizationID` or a child org where `ParentOrganizationId == user.OrganizationID`. When Org A's admin passes unrelated Org B's ID, `ResolveTargetOrganizationIdAsync` falls back to `user.OrganizationID` (Org A).
   - Thus, `GetAll()` returns only Org A's keys, `Create()` creates the key in Org A, and `Rename(orgBKeyId)` / `Delete(orgBKeyId)` query `DataService` with `OrganizationID == OrgA.ID && ID == orgBKeyId` (`DataService.cs:795-797, 2071-2073`), returning `BadRequest("Token not found.")` / `BadRequest("API token not found.")` without touching Org B's keys.
   - For `BrandingController`, `Post` and `Delete` pass the route `{organizationId}` (`OrgB.ID`) to `AuthorizeOrganizationBrandingAdminAsync(safeOrgId)` (`lines 131-166`), which verifies `user.OrganizationID == targetOrganizationId || targetOrg.ParentOrganizationId == user.OrganizationID` and returns `ForbidResult` (`403`) for unrelated Org B.

3. **Probe 1c — `MSP Administrator` in Parent Org Managing Child Org vs Blocked from Unrelated Org**:
   - Both `ApiAuthorizationFilter.cs:83`, `ApiKeysController.cs:155-158`, and `BrandingController.cs:156-162` allow target org selection when `targetOrg.ParentOrganizationId == user.OrganizationID`.
   - Consequently, an `MSP Administrator` in parent `Org1` can manage API keys and branding for child `Org3Child` (`ParentOrganizationId == Org1.ID`), while attempts to target unrelated `Org2` or `Org4External` are blocked (`ForbidResult` on `BrandingController`, fallback to `Org1.ID` on `ApiKeysController`).

4. **Probe 1d — `primaryColor` and `secondaryColor` Persistence and Reset**:
   - Persistence works: `BrandingController.Post` (`lines 59-64, 106`) forwards `primaryColor` and `secondaryColor` to `DataService.UpdateBrandingInfo` (`DataService.cs:2265-2306`), which saves them to `organization.BrandingInfo.PrimaryColor` and `SecondaryColor`.
   - **Reset is broken**: `BrandingController.Delete` (`line 127`) calls `_dataService.ResetBranding(safeOrgId)` (`DataService.cs:2085-2101`), which resets `Product = "Zepwire"` and `Icon = Array.Empty<byte>()` **but leaves `PrimaryColor` and `SecondaryColor` untouched**. Calling `GET /api/Branding/{organizationId}` after `DELETE /api/Branding/{organizationId}` returns the stale custom colors instead of resetting to default colors (`"#2a80b9"` and `"#34495e"`).

---

## 3. Challenge Summary & Specific Defects

**Overall risk assessment**: **HIGH**

### Challenges

#### [High] Challenge 1: `DataService.ResetBranding` Does Not Reset `PrimaryColor` or `SecondaryColor`
- **Assumption challenged**: `DELETE /api/Branding/{organizationId}` resets all customizable branding properties (`Product`, `Icon`, `PrimaryColor`, `SecondaryColor`) back to defaults, as required by Objective 1d (*"Are `primaryColor` and `secondaryColor` properly persisted and reset?"*) and claimed in `teamwork_worker_r3_1/handoff.md:51`.
- **Attack / Failure scenario**:
  1. An administrator calls `POST /api/Branding/{orgId}` with `productName = "Custom"`, `primaryColor = "#112233"`, `secondaryColor = "#445566"`.
  2. Later, the administrator calls `DELETE /api/Branding/{orgId}` to reset branding to defaults.
  3. `DataService.ResetBranding` (`Server/Services/DataService.cs:2097-2098`) executes:
     ```csharp
     organization.BrandingInfo.Product = "Zepwire";
     organization.BrandingInfo.Icon = Array.Empty<byte>();
     ```
     and saves changes without resetting `PrimaryColor` or `SecondaryColor`.
  4. Subsequent `GET /api/Branding/{orgId}` calls continue to return `PrimaryColor = "#112233"` and `SecondaryColor = "#445566"` forever.
- **Blast radius**: Branding color reset is completely non-functional on the backend; E2E test `Tier1_FeatureCoverageTests.Branding_Post_And_Delete_ResetsToDefault` (`Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:175-199`) masks this bug by only asserting `Product` and `Icon`.
- **Mitigation**:
  - In `Server/Services/DataService.cs:2097-2099` (`ResetBranding`), also reset `PrimaryColor` and `SecondaryColor` to the defaults defined in `Shared/Entities/BrandingInfo.cs:26-30` (`"#2a80b9"` and `"#34495e"`):
    ```csharp
    organization.BrandingInfo.Product = "Zepwire";
    organization.BrandingInfo.Icon = Array.Empty<byte>();
    organization.BrandingInfo.PrimaryColor = "#2a80b9";
    organization.BrandingInfo.SecondaryColor = "#34495e";
    ```
  - Update `Tier1_FeatureCoverageTests.Branding_Post_And_Delete_ResetsToDefault` (`Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:195-199`) and `BrandingControllerTests.cs` to assert `Assert.AreEqual("#2a80b9", resetBranding.PrimaryColor)` and `Assert.AreEqual("#34495e", resetBranding.SecondaryColor)` after `Delete`.

#### [Medium] Challenge 2: Role Name Discrepancy for `"Tenant Administrator"` in `PermissionResolver.OrganizationAdminRoles`
- **Assumption challenged**: A user with role `"Tenant Administrator"` (when `IsAdministrator == false`) is treated consistently by `PermissionResolver.ResolvePermissions` and `PermissionResolver.IsOrganizationAdmin`.
- **Attack / Failure scenario**:
  - In `Server/Auth/PermissionResolver.cs:14-20`, `OrganizationAdminRoles` contains `"Server Administrator"`, `"System Administrator"`, `"MSP Administrator"`, and `"IT Administrator"`, but **not** `"Tenant Administrator"`.
  - Meanwhile, `PermissionResolver.ResolvePermissions` (`line 130`) checks `normalizedRole.IndexOf("Admin", StringComparison.OrdinalIgnoreCase) >= 0` and falls back to `"MSP Administrator"` permissions.
  - If a user is provisioned with `UserOptions.Role = "Tenant Administrator"` and `IsAdministrator = false`, `/api/Login/session` returns full admin permissions (`api-keys:*`, `branding`), passing `ApiAuthorizationFilter`, but `PermissionResolver.IsOrganizationAdmin(user)` returns `false`, causing `ApiKeysController` and `BrandingController` to return `403 Forbid`!
- **Blast radius**: Split-brain authorization state between `ResolvePermissions` (and `/api/Login/session`) vs `IsOrganizationAdmin` if `"Tenant Administrator"` is used as a role string without `IsAdministrator = true`.
- **Mitigation**:
  - Add `"Tenant Administrator"` to `OrganizationAdminRoles` in `Server/Auth/PermissionResolver.cs:14-20` (and `'tenant administrator'` to `ORG_ADMIN_ROLES` in `Zepwire.Web/src/lib/permissions.ts:98-103`).

#### [Low] Challenge 3: Missing Input Truncation & `OrganizationId` Initialization in `DataService.UpdateBrandingInfo`
- **Assumption challenged**: `DataService.UpdateBrandingInfo` (`Server/Services/DataService.cs:2265-2306`) enforces the entity constraints on `BrandingInfo` (`[StringLength(25)]` on `Product`, `[StringLength(7)]` on `PrimaryColor` and `SecondaryColor` in `Shared/Entities/BrandingInfo.cs:19-30`) as specified in `implementation_plan.md` (`lines 1302-1329`).
- **Attack / Failure scenario**:
  - `DataService.UpdateBrandingInfo` assigns `organization.BrandingInfo ??= new BrandingInfo();` without setting `OrganizationId = organizationId`, and assigns `productName`, `primaryColor`, and `secondaryColor` directly without trimming or truncating (`Product` <= 25 chars, `PrimaryColor`/`SecondaryColor` <= 7 chars) or ignoring whitespace-only strings (`!string.IsNullOrWhiteSpace`).
- **Blast radius**: Overlong strings or whitespace-only strings sent via `POST /api/Branding/{organizationId}` bypass the `[StringLength]` constraints when using SQLite/EF Core (which does not enforce max length unless configured or truncated in code).
- **Mitigation**:
  - In `DataService.UpdateBrandingInfo` (`Server/Services/DataService.cs:2283-2303`), initialize `new BrandingInfo { OrganizationId = organizationId }`, check `!string.IsNullOrWhiteSpace(...)`, and trim/truncate `Product` to 25 chars and `PrimaryColor`/`SecondaryColor` to 7 chars.

---

## 4. Stress Test Results

| Scenario | Expected Behavior | Actual Behavior | Status |
|---|---|---|---|
| `Support Technician`, `Read-Only Auditor`, `Billing Contact` calling `ApiKeysController` (GET/POST/PUT/DELETE) or `BrandingController` (POST/DELETE) via HTTP filter or direct action call | `403 Forbid` | `403 Forbid` (enforced by both `ApiAuthorizationFilter`/`RequiresPermissionAttribute` and `PermissionResolver.IsOrganizationAdmin`) | **PASS** |
| Non-admin role granted custom `"api-keys:*"` or `"branding"` permission in `RolePermissionConfig` calling `ApiKeysController` or `BrandingController` | `403 Forbid` (only org admins can manage API keys/branding) | `403 Forbid` (`IsOrganizationAdmin` check in controller actions blocks non-admin role) | **PASS** |
| `Tenant Administrator` (`IT Administrator`) in Org A spoofing `X-OrganizationId: OrgB` on `ApiKeysController` (GET/POST/PUT/DELETE) | Scoped to Org A; Org B keys untouched/unreadable (`BadRequest` on Org B `keyId`) | `ResolveTargetOrganizationIdAsync` falls back to Org A; Org B keys isolated | **PASS** |
| `Tenant Administrator` (`IT Administrator`) in Org A calling `POST` or `DELETE /api/Branding/{OrgB}` | `403 Forbid` | `AuthorizeOrganizationBrandingAdminAsync` returns `ForbidResult` | **PASS** |
| `MSP Administrator` in Parent Org (`Org1`) managing branding & API keys for Child Org (`Org3Child`) vs Unrelated Org (`Org2`, `Org4External`) | Allowed (`200 OK`) for `Org3Child`; Blocked (`403` / fallback to `Org1`) for `Org2`/`Org4External` | Allowed for `Org3Child`; blocked for `Org2` and `Org4External` | **PASS** |
| `POST /api/Branding/{orgId}` persists `primaryColor` & `secondaryColor`, and `DELETE /api/Branding/{orgId}` resets them to defaults (`#2a80b9`, `#34495e`) | `POST` persists custom colors; `DELETE` resets `Product`, `Icon`, `PrimaryColor`, and `SecondaryColor` | `POST` persists custom colors, **but `DELETE` (`DataService.ResetBranding`) leaves `PrimaryColor` and `SecondaryColor` un-reset** | **FAIL** |
| Execute 4-Tier E2E Test Suite (`Tests/E2E.Tests/E2E.Tests.csproj`) | All 4 tiers compile and pass | 51/51 tests passed (`11s 114ms`) | **PASS** |

---

## 5. Caveats

- Frontend UI components (`Zepwire.Web/src/components/BrandingView.tsx`) were only spot-checked for context, as our primary dispatch scope is Backend (`Server`) RBAC, multi-tenant isolation, MSP hierarchy checks, and the 4-Tier E2E test suite (`Tests/E2E.Tests/`). (Note: `BrandingView.tsx` also does not currently expose UI inputs for `primaryColor`/`secondaryColor`, which may be relevant to the frontend challenger).
- As required by our constraints, zero implementation or test files were modified in the workspace.

---

## 6. Conclusion

**Verdict: `REQUEST_CHANGES`**

While the Backend RBAC enforcement (`PermissionResolver`, `ApiAuthorizationFilter`, `RequiresPermissionAttribute`), multi-tenant isolation (`X-OrganizationId` / `OrganizationID`), and MSP parent-to-child hierarchy checks in `ApiKeysController` and `BrandingController` are solid and resist both HTTP-pipeline and direct-controller bypass attempts, **Objective 1d fails**:
1. **`DataService.ResetBranding` (`Server/Services/DataService.cs:2085-2101`) fails to reset `PrimaryColor` and `SecondaryColor`** when `DELETE /api/Branding/{organizationId}` is called (contrary to the worker's claim in `teamwork_worker_r3_1/handoff.md:51`), and `Tier1_FeatureCoverageTests.Branding_Post_And_Delete_ResetsToDefault` (`Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs:175-199`) fails to assert color reset.
2. **`PermissionResolver.OrganizationAdminRoles` (`Server/Auth/PermissionResolver.cs:14-20`)** should include `"Tenant Administrator"` alongside `"IT Administrator"` so `IsOrganizationAdmin` is consistent with `ResolvePermissions` (`line 130`).
3. **`DataService.UpdateBrandingInfo` (`Server/Services/DataService.cs:2283-2303`)** should initialize `OrganizationId = organizationId` on `new BrandingInfo()` and enforce trimming/truncation (`Product` <= 25 chars, `PrimaryColor`/`SecondaryColor` <= 7 chars).

---

## 7. Verification Method

To independently verify these findings:
1. Inspect `Server/Services/DataService.cs` lines 2085–2101 (`ResetBranding`) and lines 2265–2306 (`UpdateBrandingInfo`). Confirm that `ResetBranding` only resets `Product` and `Icon`, omitting `PrimaryColor` and `SecondaryColor`.
2. Inspect `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` lines 175–199 (`Branding_Post_And_Delete_ResetsToDefault`). Confirm that `PrimaryColor` and `SecondaryColor` are set in `Post` (`"#112233"`, `"#445566"`) but never asserted after `Delete`.
3. Inspect `Server/Auth/PermissionResolver.cs` lines 14–28 (`OrganizationAdminRoles` / `IsOrganizationAdmin`) vs lines 125–133 (`ResolvePermissions`).
4. Run the E2E test suite:
   ```bash
   DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/E2E.Tests/E2E.Tests.csproj --no-restore -v normal
   ```
