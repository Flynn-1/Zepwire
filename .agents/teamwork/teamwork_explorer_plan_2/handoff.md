# Backend Architecture, RBAC & Multi-Tenant Scoping — Handoff Report (`teamwork_explorer_plan_2`)

**Core Summary**: `BrandingController` (`POST`/`DELETE /api/Branding/{organizationId}`) and `ApiKeysController` (`GET`/`POST`/`PUT`/`DELETE /api/ApiKeys`) currently suffer from critical multi-tenant scoping and RBAC defects: `BrandingController` accepts any `organizationId` route parameter without verifying that the authenticated caller has administrative rights over that organization (allowing cross-tenant branding overwrites/deletes), while `ApiKeysController` and `DataService` hardcode API key CRUD operations to the caller's home `user.OrganizationID` instead of resolving and validating the active organization from `X-OrganizationId` / `OrganizationID` headers (breaking MSP/Server Admin tenant-switching and lacking direct controller-level admin/tenant authorization checks).

---

## 1. Observation

### 1.1 Controllers & Endpoints

#### A. `Server/API/BrandingController.cs` (Lines 1–103)
- **Class Attributes** (`lines 9–10`):
  - `[Route("api/[controller]")]`
  - `[ApiController]`
  - *Note*: No class-level `[ServiceFilter(typeof(ApiAuthorizationFilter))]` because `GET` endpoints are anonymous/public.
- **Dependencies** (`lines 13–23`):
  - `IDataService _dataService`, `ILogger<BrandingController> _logger`.
- **Endpoints**:
  1. `GET /api/Branding/{organizationId}` — `Get(string organizationId)` (`lines 25–35`):
     - Attributes: `[HttpGet("{organizationId}")]` (Public / no auth filter).
     - Logic: Calls `await _dataService.GetBrandingInfo(organizationId)` (`line 28`). Returns `NotFound()` if `!result.IsSuccess`, otherwise `result.Value`.
  2. `GET /api/Branding` — `GetDefault()` (`lines 37–53`):
     - Attributes: `[HttpGet]` (Public / no auth filter).
     - Logic: Calls `await _dataService.GetDefaultOrganization()` (`line 40`), then `await _dataService.GetBrandingInfo(orgResult.Value.ID)` (`line 46`). Returns `NotFound()` on failure.
  3. `POST /api/Branding/{organizationId}` — `Post(string organizationId, [FromForm] string productName, [FromForm] IFormFile? icon)` (`lines 55–91`):
     - Attributes: `[HttpPost("{organizationId}")]`, `[ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]`, `[RequiresPermission("branding")]` (`lines 55–57`).
     - Logic:
       - Sanitizes `organizationId` via `FileUploadSecurity.SanitizePathSegment(organizationId)` (`line 60`), returning `BadRequest("Invalid organization identifier.")` if empty (`lines 61–64`).
       - Validates `icon` if present (`icon.Length > 0`) via `FileUploadSecurity.ValidateBrandingIcon(icon.FileName, icon.ContentType, iconBytes)` (`lines 67–87`).
       - Calls `await _dataService.UpdateBrandingInfo(safeOrgId, productName, iconBytes)` (`line 89`) and returns `Ok()` (`line 90`).
     - **Observed Defects**:
       - **Zero cross-tenant authorization check on route `organizationId`**: Never checks `User.Identity?.Name`, never verifies `user.IsAdministrator || user.IsServerAdmin`, and never verifies that `safeOrgId` matches the caller's organization (`user.OrganizationID`) or a child organization (`targetOrg.ParentOrganizationId == user.OrganizationID`).
       - **Missing optional color parameters**: Signature (`line 58`) only accepts `[FromForm] string productName, [FromForm] IFormFile? icon`, even though `BrandingInfo` (`Shared/Entities/BrandingInfo.cs:26-30`) has `PrimaryColor` and `SecondaryColor` and `PROJECT.md` (`line 47`) specifies `Multipart form (productName, icon, optional colors)`.
  4. `DELETE /api/Branding/{organizationId}` — `Delete(string organizationId)` (`lines 93–101`):
     - Attributes: `[HttpDelete("{organizationId}")]`, `[ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]`, `[RequiresPermission("branding")]` (`lines 93–95`).
     - Logic:
       - Sanitizes `organizationId` via `FileUploadSecurity.SanitizePathSegment(organizationId)` (`line 97`).
       - Calls `await _dataService.ResetBranding(safeOrgId)` (`line 99`) and returns `Ok()`.
     - **Observed Defect**:
       - **Zero cross-tenant authorization check on route `organizationId`**: Any authenticated user with `"branding"` permission in Org1 can issue `DELETE /api/Branding/{Org2.ID}` and wipe Org2's branding.

#### B. `Server/API/ApiKeysController.cs` (Lines 1–103)
- **Class Attributes** (`lines 10–12`):
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]`
  - `[ApiController]`
  - `[Route("api/[controller]")]`
- **Dependencies** (`lines 16–22`):
  - `IDataService _dataService`, `IPasswordHasher<ZepwireUser> _passwordHasher`.
- **Endpoints**:
  1. `GET /api/ApiKeys` — `GetAll()` (`lines 24–36`):
     - Attributes: `[HttpGet]`, `[RequiresPermission("api-keys:view")]` (`lines 24–25`).
     - Logic:
       ```csharp
       var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
       if (!userResult.IsSuccess)
       {
           return Unauthorized();
       }
       var keys = await _dataService.GetAllApiTokens(userResult.Value.Id);
       return Ok(keys);
       ```
     - **Observed Defects**:
       - Calls `_dataService.GetAllApiTokens(userResult.Value.Id)` (`line 34`), which queries `x.OrganizationID == user.OrganizationID` (`DataService.cs:1134`). It completely ignores `Request.Headers` (`OrganizationID` / `X-OrganizationId`), so when an MSP Admin (`Org1Admin`) or Server Admin switches to a child/target tenant (`Org3Child`), `GetAll()` still returns `Org1`'s keys instead of `Org3Child`'s keys!
       - Does not verify that the caller can manage the requested `X-OrganizationId` when called directly without `ApiAuthorizationFilter`, nor does it check `user.IsAdministrator || user.IsServerAdmin`.
  2. `POST /api/ApiKeys` — `Create([FromBody] CreateKeyRequest request)` (`lines 38–58`):
     - Attributes: `[HttpPost]`, `[RequiresPermission("api-keys:create")]` (`lines 38–39`).
     - Logic:
       ```csharp
       var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
       if (!userResult.IsSuccess)
       {
           return Unauthorized();
       }
       var rawSecret = PasswordGenerator.GeneratePassword(36);
       var secretHash = _passwordHasher.HashPassword(userResult.Value, rawSecret);
       var createResult = await _dataService.CreateApiToken(userResult.Value.UserName ?? "", request.Name, secretHash);
       ```
     - **Observed Defects**:
       - **No empty/whitespace name validation**: Does not check `if (request is null || string.IsNullOrWhiteSpace(request.Name)) return BadRequest("...");` (required by `TEST_INFRA.md` `T2_InvalidInput_CreateApiKeyWithEmptyName_HandledGracefully`).
       - **Hardcoded to `user.OrganizationID`**: `_dataService.CreateApiToken` (`DataService.cs:680`) always sets `OrganizationID = user.OrganizationID` instead of the active target organization resolved from headers (`OrganizationID` / `X-OrganizationId`).
  3. `PUT /api/ApiKeys/{keyId}/rename` — `Rename(string keyId, [FromBody] RenameKeyRequest request)` (`lines 60–72`):
     - Attributes: `[HttpPut("{keyId}/rename")]`, `[RequiresPermission("api-keys:view")]` (`lines 60–61`).
     - Logic:
       ```csharp
       var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
       if (!userResult.IsSuccess)
       {
           return Unauthorized();
       }
       await _dataService.RenameApiToken(userResult.Value.UserName ?? "", keyId, request.NewName);
       return Ok(new { Message = "Key renamed successfully." });
       ```
     - **Observed Defects**:
       - **Ignores `Result` from `_dataService.RenameApiToken`**: Always returns `200 OK` even when `RenameApiToken` returns `Result.Fail("Key not found.")` (e.g., cross-tenant rename attempt `T2_Boundary_Org1AdminCannotRenameOrg2ApiKey` or nonexistent key). Should check `!renameResult.IsSuccess` and return `NotFound()` / `BadRequest()` (and validate `string.IsNullOrWhiteSpace(request?.NewName)`).
       - **Hardcoded to `user.OrganizationID`**: `RenameApiToken` (`DataService.cs:2064`) only checks `x.OrganizationID == user.OrganizationID && x.ID == tokenId`, breaking rename in child organizations (`Org3Child`) managed via `X-OrganizationId`.
  4. `DELETE /api/ApiKeys/{keyId}` — `Delete(string keyId)` (`lines 74–91`):
     - Attributes: `[HttpDelete("{keyId}")]`, `[RequiresPermission("api-keys:delete")]` (`lines 74–75`).
     - Logic:
       - Calls `var deleteResult = await _dataService.DeleteApiToken(userResult.Value.UserName ?? "", keyId)` (`line 84`). Returns `BadRequest(deleteResult.Reason)` on failure.
     - **Observed Defect**:
       - **Hardcoded to `user.OrganizationID`**: `DeleteApiToken` (`DataService.cs:792`) only checks `x.OrganizationID == user.OrganizationID && x.ID == tokenId`, breaking deletion of keys in child organizations (`Org3Child`) managed via `X-OrganizationId`.
- **DTOs** (`lines 93–101`):
  - `CreateKeyRequest { public string Name { get; set; } = string.Empty; }`
  - `RenameKeyRequest { public string NewName { get; set; } = string.Empty; }`

#### C. `Server/API/OrganizationManagementController.cs` (Lines 1–914)
- **Class Attributes** (`lines 20–21`): `[Route("api/[controller]")]`, `[ApiController]`.
- **Organization Resolution Helper** (`ResolveOrganizationId()`, `lines 884–912`):
  ```csharp
  private async Task<string?> ResolveOrganizationId()
  {
      if (Request.Headers.TryGetOrganizationId(out var orgId))
      {
          return orgId;
      }

      if (User.Identity?.IsAuthenticated == true)
      {
          var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
          if (userResult.IsSuccess && !string.IsNullOrWhiteSpace(userResult.Value.OrganizationID))
          {
              return userResult.Value.OrganizationID;
          }
      }

      var defaultOrg = await _dataService.GetDefaultOrganization();
      if (defaultOrg.IsSuccess)
      {
          return defaultOrg.Value.ID;
      }

      return null;
  }
  ```
- **Multi-Tenant / Hierarchy Checks in `OrganizationManagementController`**:
  - `AllOrganizations` (`GET /api/OrganizationManagement/AllOrganizations`, `lines 792–805`): Calls `_dataService.GetAccessibleOrganizations(user.Id)` (`DataService.cs:1456–1487`), which returns all orgs for `IsServerAdmin`, or `o.ID == user.OrganizationID || o.ParentOrganizationId == user.OrganizationID` for regular users/MSP admins.
  - `CreateOrganization` (`POST /api/OrganizationManagement/CreateOrganization`, `lines 812–841`): Checks `if (!user.IsServerAdmin && !user.IsAdministrator) return Forbid();` (`line 822`). Sets `parentOrgId = user.IsServerAdmin ? null : user.OrganizationID` (`line 830`).
  - `DeleteOrganization` (`DELETE /api/OrganizationManagement/{orgId}`, `lines 843–882`): Checks `isAuthorized = user.IsServerAdmin || (user.IsAdministrator && targetOrgResult.Value.ParentOrganizationId == user.OrganizationID)` (`lines 861–874`).

---

### 1.2 Authentication, Authorization Filters & Multi-Tenant Resolution

#### A. `Server/Auth/ApiAuthorizationFilter.cs` (Lines 10–339)
- Registered as scoped service in `Server/Program.cs:197` (`builder.Services.AddScoped<ApiAuthorizationFilter>();`).
- **Execution Flow (`OnAuthorization`, `lines 24–260`)**:
  1. Clears `http.Request.Headers["OrganizationID"] = string.Empty;` (`line 29`).
  2. **Branch 1: Cookie-Authenticated User (`http.User.Identity?.IsAuthenticated == true`, `lines 31–150`)**:
     - Loads user via `_dataService.GetUserByName($"{http.User.Identity.Name}")` (`line 33`).
     - Maps request path via `MapPathToTab(http.Request.Path.Value ?? "")` (`lines 36, 262–297`):
       - `/api/apikeys` -> `"api-keys"` (`line 271`)
       - `/api/branding` -> `"branding"` (`line 275`)
       - `/api/organizationmanagement` -> `"user-management"` (for user/role/invite paths), `null` (for `getrolepermissions`), `"groups"` (for devicegroup paths), or `"organization"` (`lines 284–295`).
     - **Server Admin (`userResult.Value.IsServerAdmin`, `lines 54–73`)**:
       - Reads `X-OrganizationId` header (`line 56`); if missing, falls back to `userResult.Value.OrganizationID`, then `GetDefaultOrganization()`.
       - Sets `http.Request.Headers["OrganizationID"] = serverAdminOrgId` and `http.Request.Headers["OrganizationId"] = serverAdminOrgId` (`lines 70–71`) and returns immediately (bypasses RBAC matrix).
     - **Organization / MSP Admin (`userResult.Value.IsAdministrator`, `lines 76–100`)**:
       - Reads `X-OrganizationId` header (`line 78`).
       - If provided, validates via `_dataService.GetOrganizationById(requestedOrgId)` that:
         ```csharp
         requestedOrgId == userResult.Value.OrganizationID ||
         requestedOrgResult.Value.ParentOrganizationId == userResult.Value.OrganizationID
         ```
         (`lines 80–86`).
       - If valid, uses `requestedOrgId`; if invalid/unauthorized (e.g., `Org2.ID` or `Org4External.ID`), silently falls back to `userResult.Value.OrganizationID` (`lines 88–91`).
       - Sets `http.Request.Headers["OrganizationID"] = orgId` and `http.Request.Headers["OrganizationId"] = orgId` (`lines 97–98`).
       - Proceeds to RBAC matrix check (`lines 123–142`).
     - **Non-Admin User (`!userResult.Value.IsAdministrator`, `lines 102–147`)**:
       - Checked against `PermissionResolver.ResolvePermissions(role, isServerAdmin: false, config)` (`lines 124–131`).
       - If `requiredTab` is not in `allowed.Tabs`, sets `context.Result = new StatusCodeResult(403)` (`line 138`).
       - Otherwise sets `http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID` (`line 146`).
  3. **Branch 2: API Key Header (`AppConstants.ApiKeyHeaderName`, `lines 152–252`)**:
     - Validates key via `_dataService.ValidateApiKey(keyId, apiSecret, ...)` (`line 172`).
     - Checks key expiration (`lines 182–194`) and organization `AllowApiLogin` (`lines 196–209`).
     - Blocks administrative tabs (`adminOnlyTabs`, `lines 212–223`):
       ```csharp
       var adminOnlyTabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
       {
           "user-management", "server-config", "server-logs", "organization",
           "webhooks", "remediation", "patching", "branding"
       };
       ```
       *(Note: `"api-keys"` is not in `adminOnlyTabs` at `line 212`, though `RequiresPermissionAttribute` runs after `ApiAuthorizationFilter` and checks `User.Identity?.IsAuthenticated` at `RequiresPermissionAttribute.cs:37`, returning `UnauthorizedResult` for API key requests that don't set `User.Identity`).*

#### B. `Server/Extensions/IHeaderDictionaryExtensions.cs` (Lines 1–42)
- `TryGetOrganizationId(this IHeaderDictionary headers, out string organizationId)` (`lines 15–40`):
  1. Checks `headers.TryGetValue("OrganizationId", ...)` (`lines 21–25`).
  2. Checks `headers.TryGetValue("OrganizationID", ...)` (`lines 27–31`).
  3. Checks `headers.TryGetValue("X-OrganizationId", ...)` (`lines 33–37`).
- **Crucial Interaction with Tests**:
  - When `ApiAuthorizationFilter` runs first, it sets `OrganizationId` and `OrganizationID` to the validated org ID (lines 70–71, 97–98, 146). `TryGetOrganizationId` then returns that validated ID (ignoring any spoofed `X-OrganizationId`).
  - When a controller method is invoked directly in a test *without* running `ApiAuthorizationFilter` (e.g., `Tier1_FeatureCoverageTests.cs` lines 101–105, 134–138), `OrganizationId` and `OrganizationID` are not set, so `TryGetOrganizationId` falls back to `X-OrganizationId`.
  - Therefore, controllers that resolve organization ID must ALSO validate that the authenticated user is allowed to manage that resolved organization ID (or fall back to `user.OrganizationID` if an unauthorized `X-OrganizationId` was supplied, or forbid if targeting a route `organizationId` the user cannot manage).

#### C. `Server/Auth/RequiresPermissionAttribute.cs` (Lines 1–91), `PermissionResolver.cs` (Lines 1–154), & `RolePermissionConfig.cs` (Lines 1–88)
- `RequiresPermissionFilter.OnAuthorizationAsync` (`RequiresPermissionAttribute.cs:34–89`):
  - Checks `user.Identity?.IsAuthenticated == true` (`line 37`).
  - Loads user via `dataService.GetUserByName(userName)` (`line 47`).
  - If `userResult.Value.IsServerAdmin` -> returns immediately (allowed, `line 54`).
  - Loads `RolePermissionConfig` (`line 58`) and resolves permissions via `PermissionResolver.ResolvePermissions(role, isServerAdmin: false, config)` (`line 61`).
  - Checks `PermissionResolver.HasPermission(resolved, _permission)` (`line 64`). If false -> `ForbidResult()` (`line 66`).
- `RolePermissionConfig.GetDefault()` (`Server/Models/RolePermissionConfig.cs:19–87`):
  - Grants `"organization"`, `"branding"`, `"api-keys"`, `"api-keys:view"`, `"api-keys:create"`, `"api-keys:delete"` ONLY to:
    - `"MSP Administrator"` (`lines 23–36`)
    - `"IT Administrator"` (`lines 37–49`)
    - `"System Administrator"` (`lines 50–61`)
    - `"Server Administrator"` (`lines 75–85`)
  - Does NOT grant `"organization"`, `"branding"`, or `"api-keys*"` to `"Support Technician"` (`lines 62–66`), `"Network Engineer"` (`lines 67–70`), or `"IT Security Specialist"` (`lines 71–74`).

---

### 1.3 Data Layer (`DataService.cs`, `IOrganizationDataService.cs`, `IUserDataService.cs`, `AppDb.cs`, `Shared/Entities/`)

#### A. Shared Entities (`Shared/Entities/`)
- `Organization.cs` (`lines 1–45`):
  - `ID` (`string`, PK), `OrganizationName` (`string`), `IsDefaultOrganization` (`bool`), `ParentOrganizationId` (`string?`), `ParentOrganization` (`Organization?`), `ChildOrganizations` (`ICollection<Organization>`), `BrandingInfo` (`BrandingInfo?`), `BrandingInfoId` (`string?`), `ApiTokens` (`ICollection<ApiToken>?`), `ZepwireUsers` (`ICollection<ZepwireUser>?`).
- `BrandingInfo.cs` (`lines 1–32`):
  - `Id` (`string`, PK), `Product` (`string`, default `"Zepwire"`), `Icon` (`byte[]`), `TitleForeground` (`ColorInfo`), `TitleBackground` (`ColorInfo`), `TitleButtonForeground` (`ColorInfo`), `OrganizationId` (`string?`), `Organization` (`Organization?`), `PrimaryColor` (`string`, default `"#2563eb"`), `SecondaryColor` (`string`, default `"#1e40af"`).
- `ApiToken.cs` (`lines 1–38`):
  - `ID` (`string`, PK), `Name` (`string?`), `Organization` (`Organization?`), `OrganizationID` (`string`), `Secret` (`string?`), `LastUsed` (`DateTimeOffset?`), `CreatedAt` (`DateTimeOffset`), `ExpiresAt` (`DateTimeOffset?`).
- `ZepwireUser.cs` (`lines 1–34`):
  - `Id` (`string`, PK), `UserName`, `IsServerAdmin` (`bool`), `IsAdministrator` (`bool`), `Organization` (`Organization?`), `OrganizationID` (`string`), `UserOptions` (`ZepwireUserOptions?`, where `UserOptions.Role` stores the RBAC role name).

#### B. API Token Methods in `Server/Services/Domain/IUserDataService.cs` (`lines 32–37`) & `Server/Services/DataService.cs`
1. `GetAllApiTokens(string userId)` (`DataService.cs:1121–1137`):
   - Queries `var user = await dbContext.Users.FirstOrDefaultAsync(x => x.Id == userId);`
   - Queries `dbContext.ApiTokens.Where(x => x.OrganizationID == user.OrganizationID).OrderByDescending(x => x.LastUsed)`.
   - **Defect**: Accepts `userId` and looks up `user.OrganizationID` instead of querying by the target `organizationId`.
2. `CreateApiToken(string userName, string tokenName, string secretHash)` (`DataService.cs:666–686`):
   - Queries `var user = dbContext.Users.FirstOrDefault(x => x.UserName == userName);`
   - Creates `new ApiToken() { Name = tokenName, OrganizationID = user.OrganizationID, Secret = secretHash }`.
   - **Defect**: Always assigns `OrganizationID = user.OrganizationID` instead of an explicit target `organizationId`.
3. `RenameApiToken(string userName, string tokenId, string tokenName)` (`DataService.cs:2053–2075`):
   - Queries `var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName);`
   - Queries `var token = await dbContext.ApiTokens.FirstOrDefaultAsync(x => x.OrganizationID == user.OrganizationID && x.ID == tokenId);`
   - **Defect**: Always filters by `user.OrganizationID` instead of an explicit target `organizationId`.
4. `DeleteApiToken(string userName, string tokenId)` (`DataService.cs:780–803`):
   - Queries `var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName);`
   - Queries `var token = await dbContext.ApiTokens.FirstOrDefaultAsync(x => x.OrganizationID == user.OrganizationID && x.ID == tokenId);`
   - **Defect**: Always filters by `user.OrganizationID` instead of an explicit target `organizationId`.
5. `GetApiToken(string apiTokenId)` (`DataService.cs:1174–1189`) & `ValidateApiKey(...)` (`DataService.cs:2567–2607`):
   - Used for API key authentication and lookup by ID.

#### C. Branding Methods in `Server/Services/Domain/IOrganizationDataService.cs` (`lines 15, 29, 32`) & `Server/Services/DataService.cs`
1. `GetBrandingInfo(string organizationId)` (`DataService.cs:1310–1349`):
   - Queries `dbContext.BrandingInfos.FirstOrDefaultAsync(b => b.OrganizationId == organizationId)` (`line 1319`).
   - If `brandingInfo is null`, creates `new BrandingInfo { OrganizationId = organizationId }`, adds it to `dbContext.BrandingInfos`, and saves (`lines 1323–1336`).
   - **Subtlety in `GetBrandingInfo` vs `UpdateBrandingInfo`**:
     - Look at `Organization.cs:12-13` and `AppDb.cs:126-131`: `Organization` has `BrandingInfo` navigation configured via `HasOne(x => x.BrandingInfo).WithOne(x => x.Organization).HasForeignKey<BrandingInfo>(x => x.OrganizationId)`.
     - When `GetBrandingInfo(orgId)` is called BEFORE `UpdateBrandingInfo(orgId, ...)`, `GetBrandingInfo` inserts a `BrandingInfo` row with `OrganizationId = orgId`.
     - Then when `UpdateBrandingInfo(string organizationId, string productName, byte[] iconBytes)` (`DataService.cs:2249–2275`) runs:
       ```csharp
       var organization = await dbContext.Organizations
           .Include(x => x.BrandingInfo)
           .FirstOrDefaultAsync(x => x.ID == organizationId);
       if (organization is null)
       {
           return;
       }
       if (organization.BrandingInfo is null)
       {
           organization.BrandingInfo = new BrandingInfo() { OrganizationId = organizationId };
       }
       organization.BrandingInfo.Product = productName;
       if (iconBytes.Any())
       {
           organization.BrandingInfo.Icon = iconBytes;
       }
       await dbContext.SaveChangesAsync();
       ```
       And in `ResetBranding(string organizationId)` (`DataService.cs:2077–2095`):
       ```csharp
       var organization = await dbContext.Organizations
           .Include(x => x.BrandingInfo)
           .FirstOrDefaultAsync(x => x.ID == organizationId);
       if (organization?.BrandingInfo is not null)
       {
           organization.BrandingInfo.Product = "Zepwire";
           organization.BrandingInfo.Icon = Array.Empty<byte>();
           await dbContext.SaveChangesAsync();
       }
       ```
     - Also note: `UpdateBrandingInfo` and `ResetBranding` do not currently accept or reset `PrimaryColor` / `SecondaryColor` if optional colors are passed, though `BrandingInfo` defines default `PrimaryColor = "#2563eb"` and `SecondaryColor = "#1e40af"`.

---

### 1.4 Current E2E & Unit Test State vs `TEST_INFRA.md`

Inspecting `/Users/sam/Documents/zepwire/Tests/E2E.Tests/` against `/Users/sam/Documents/zepwire/TEST_INFRA.md`:
1. **`Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs`** (`lines 1–339`):
   - Contains 13 tests covering API Key CRUD (`T1_ApiKeys_*`), Branding CRUD (`T1_Branding_*`), and RBAC permissions (`T1_Rbac_*`).
   - Note how `T1_ApiKeys_*` (`lines 42–188`) invoke `ApiKeysController` directly with `X-OrganizationId` header set on `HttpContext`, without calling `RunAuthorizationFilterAsync`.
2. **`Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs`** (`lines 1–377`):
   - Contains `T2_Boundary_Org1AdminCannotViewOrg2ApiKeysViaHeader`, `T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2`, `T2_Boundary_Org1AdminCannotRenameOrg2ApiKey`, `T2_Boundary_Org1AdminCannotDeleteOrg2ApiKey`, `T2_Boundary_Org1AdminCannotAffectOrg2BrandingIsolation`, `T2_Boundary_MspAdminCannotAccessUnrelatedOrg4`, `T2_RbacBoundary_*`, and `T2_InvalidInput_*`.
   - **Gaps vs `TEST_INFRA.md` Section 3**:
     - `T2_Boundary_Org1AdminCannotUpdateOrg2Branding` (`TEST_INFRA.md:69`) is missing (current file instead has `T2_Boundary_Org1AdminCannotAffectOrg2BrandingIsolation` at `line 132` which only updates Org1's branding instead of attempting `controller.Post(Org2.ID, ...)` as `Org1Admin` and asserting 403/rejection!).
     - `T2_Boundary_Org1AdminCannotDeleteOrg2Branding` (`TEST_INFRA.md:70`) is missing!
     - `T2_InvalidInput_CreateApiKeyWithEmptyName_HandledGracefully` (`TEST_INFRA.md:86`) is missing!
3. **`Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs`** (`lines 1–202`):
   - `T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately` (`lines 19–52`):
     - Currently (`lines 47–51`), `Org1Admin` creates `"Org1-Key"` in `Org1`, then switches header to `Org3Child.ID` and calls `controller3.GetAll()`. Because `ApiKeysController.GetAll()` currently ignores the header and uses `userResult.Value.Id`, `tokensOrg3` still contains `"Org1-Key"`, causing `Assert.IsFalse(tokensOrg3.Any(t => t.Name == "Org1-Key"))` (`line 51`) to **FAIL**!
     - Furthermore, `TEST_INFRA.md:94` specifies: *"MSP Admin creates API keys in both `Org1` and `Org3Child`, then switches `X-OrganizationId` context between the two and verifies strict separation."*
4. **`Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs`**:
   - Specified in `TEST_INFRA.md` (`lines 32, 41, 103–108`) with 3 end-to-end journey tests (`T4_Scenario_MspOnboardingAndFullLifecycle_OrgCreationBrandingAndApiKeys`, `T4_Scenario_SecurityIncidentResponse_KeyRotationAndPrivilegeRevocation`, `T4_Scenario_TenantIsolationUnderAttack_CrossOrgTamperingSuite`), **does not exist yet** in `Tests/E2E.Tests/`!

---

## 2. Logic Chain

1. **Why `BrandingController` has a cross-tenant vulnerability (Feature 7 in `PROJECT.md`)**:
   - `BrandingController.Post(string organizationId, ...)` (`BrandingController.cs:58`) and `BrandingController.Delete(string organizationId)` (`BrandingController.cs:96`) take `organizationId` from the URL route `/api/Branding/{organizationId}`.
   - `ApiAuthorizationFilter` (`ApiAuthorizationFilter.cs:76–100`) only inspects `http.Request.Headers["X-OrganizationId"]` and checks whether the user has the `"branding"` tab permission (`line 275`). It does **not** inspect route values (`organizationId`).
   - `RequiresPermission("branding")` (`RequiresPermissionAttribute.cs:34–70`) only checks whether the user's role has the `"branding"` permission.
   - Consequently, when `Org1Admin` (who has `"branding"` permission in `Org1`) sends `POST /api/Branding/{Org2.ID}` or `DELETE /api/Branding/{Org2.ID}`, both filters pass and `BrandingController` executes `_dataService.UpdateBrandingInfo(Org2.ID, ...)` or `_dataService.ResetBranding(Org2.ID)`.
   - **Required Fix**: `BrandingController.Post` and `BrandingController.Delete` must authenticate the user (`_dataService.GetUserByName($"{User.Identity?.Name}")`), verify the user is an administrator (`user.IsServerAdmin || user.IsAdministrator`), and verify that the user is authorized to manage `safeOrgId` (`user.IsServerAdmin || safeOrgId == user.OrganizationID || targetOrg.ParentOrganizationId == user.OrganizationID`). If unauthenticated -> `Unauthorized()`; if not authorized for `safeOrgId` -> `Forbid()` (HTTP 403).

2. **Why `ApiKeysController` fails multi-tenant switching and direct boundary checks (Features 4 & 7 in `PROJECT.md`)**:
   - All 4 endpoints in `ApiKeysController.cs` (`GetAll`, `Create`, `Rename`, `Delete`) pass `userResult.Value.Id` or `userResult.Value.UserName` into `DataService`, which resolves `user.OrganizationID` (`DataService.cs:680, 792, 1134, 2064`).
   - When an MSP Admin (`Org1Admin`) or `ServerAdmin` passes `X-OrganizationId: Org3Child.ID`, `ApiAuthorizationFilter` validates that `Org3Child.ParentOrganizationId == Org1.ID` and writes `Org3Child.ID` into `Request.Headers["OrganizationID"]` and `Request.Headers["OrganizationId"]` (`ApiAuthorizationFilter.cs:70–71, 97–98`).
   - Because `ApiKeysController` never reads `Request.Headers.TryGetOrganizationId(out var requestedOrgId)`, all operations execute against `Org1` (`user.OrganizationID`) instead of `Org3Child`!
   - Conversely, if `ApiKeysController` is called directly in a test without `ApiAuthorizationFilter` (or if `X-OrganizationId` is passed directly), `Request.Headers.TryGetOrganizationId(out var requestedOrgId)` will read `X-OrganizationId`. If `ApiKeysController` validates whether `user` can manage `requestedOrgId`:
     - If `requestedOrgId` is valid and manageable by `user` (`user.IsServerAdmin || requestedOrgId == user.OrganizationID || targetOrg.ParentOrganizationId == user.OrganizationID`), use `requestedOrgId`.
     - If `requestedOrgId` is NOT manageable by `user` (e.g., `Org1Admin` spoofing `X-OrganizationId: Org2.ID`), fall back to `user.OrganizationID` (matching `ApiAuthorizationFilter.cs:88–91` and `T2_Boundary_Org1AdminCannotViewOrg2ApiKeysViaHeader` / `T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2` which assert that `Org1Admin` with `X-OrganizationId: Org2.ID` only sees/creates keys in `Org1`!).
   - Furthermore, in `ApiKeysController`:
     - Verify `if (!user.IsServerAdmin && !user.IsAdministrator) return Forbid();` (ensuring demoted users or non-admins cannot manage API keys even if called directly).
     - In `Create`: validate `if (request is null || string.IsNullOrWhiteSpace(request.Name)) return BadRequest("API key name is required.");`.
     - In `Rename`: validate `if (request is null || string.IsNullOrWhiteSpace(request.NewName)) return BadRequest("New API key name is required.");`, check `var renameResult = await _dataService.RenameApiToken(...)`, and if `!renameResult.IsSuccess` return `NotFound(renameResult.Reason)` (or `BadRequest(renameResult.Reason)`).

3. **Why `DataService` API Token methods need organization-scoped overloads/parameters**:
   - Currently, `IUserDataService` (`Server/Services/Domain/IUserDataService.cs:32–37`) defines:
     - `Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash);`
     - `Task<Result> DeleteApiToken(string userName, string tokenId);`
     - `Task<IEnumerable<ApiToken>> GetAllApiTokens(string userId);`
     - `Task<Result> RenameApiToken(string userName, string tokenId, string tokenName);`
   - Adding optional `string? organizationId = null` parameter (or overloads / organization-scoped methods on `IUserDataService` / `IOrganizationDataService` implemented in `DataService.cs`) allows `DataService` to scope `GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, and `DeleteApiToken` to the resolved `organizationId` when provided, while falling back to `user.OrganizationID` when `organizationId` is null/omitted (preserving 100% backward compatibility with any existing callers).

---

## 3. Synthesis

### Consensus
- **Backend Endpoints & Routes (`PROJECT.md` Interface Contracts)**:
  - `GET /api/Branding/{orgId}`, `GET /api/Branding`, `POST /api/Branding/{orgId}`, `DELETE /api/Branding/{orgId}` in `Server/API/BrandingController.cs` remain at their existing routes so agent/client contracts are unbroken.
  - `GET /api/ApiKeys`, `POST /api/ApiKeys`, `PUT /api/ApiKeys/{keyId}/rename`, `DELETE /api/ApiKeys/{keyId}` in `Server/API/ApiKeysController.cs` remain at their existing routes.
- **RBAC & Multi-Tenant Enforcement**:
  - Both Branding mutations (`POST`/`DELETE`) and API Key operations (`GET`/`POST`/`PUT`/`DELETE`) are organization-scoped administrative capabilities.
  - Only `IsServerAdmin` or `IsAdministrator` with valid permission (`branding`, `api-keys:view`, `api-keys:create`, `api-keys:delete`) may perform these operations, and only for their own `user.OrganizationID` or a direct child organization (`targetOrg.ParentOrganizationId == user.OrganizationID`), or any organization if `user.IsServerAdmin`.

### Resolved Conflicts
- **Header Spoofing Fallback vs Route Target Rejection**:
  - In `ApiKeysController`, the target org comes from the `X-OrganizationId` / `OrganizationID` header. Per `ApiAuthorizationFilter.cs:88–91` and `Tier2_BoundaryAndCornerCasesTests.cs:31–68` (`T2_Boundary_Org1AdminCannotViewOrg2ApiKeysViaHeader` and `T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2`), when an admin passes an unauthorized `X-OrganizationId` header, the resolved organization safely falls back to `user.OrganizationID` (so `GetAll` returns `Org1` keys and `Create` creates the key in `Org1`, never `Org2`).
  - In `BrandingController`, the target `organizationId` is an explicit URL route parameter (`/api/Branding/{organizationId}`). When an admin attempts `POST /api/Branding/{Org2.ID}` or `DELETE /api/Branding/{Org2.ID}` where `Org2.ID` is not manageable by the caller, the controller must **reject** the request with `403 Forbid` (`ForbidResult`) rather than silently mutating `Org1`'s branding.

### Dissenting Views
- None.

### Gaps Identified Between Current Codebase and Target Spec (`PROJECT.md` & `TEST_INFRA.md`)
| Gap ID | Location | Current Behavior | Required Target Behavior |
|---|---|---|---|
| **GAP-1** | `Server/API/BrandingController.cs:55-101` | `Post` and `Delete` do not check if the caller is authorized to manage the route `organizationId`. | Authenticate caller via `_dataService.GetUserByName`, require `user.IsServerAdmin \|\| user.IsAdministrator`, and verify `CanManageOrganization(user, safeOrgId)` (return `Unauthorized()` if unauthenticated, `Forbid()` if unauthorized for `safeOrgId`). |
| **GAP-2** | `Server/API/BrandingController.cs:58` & `DataService.cs:2077-2095, 2249-2275` | `Post` only accepts `productName` and `icon`. `UpdateBrandingInfo` doesn't return `Result` or check nonexistent org in controller. | Optionally accept `[FromForm] string? primaryColor = null, [FromForm] string? secondaryColor = null` if provided, and ensure `UpdateBrandingInfo` / `ResetBranding` safely handle nonexistent organizations. |
| **GAP-3** | `Server/API/ApiKeysController.cs:24-91` | All 4 endpoints ignore `X-OrganizationId` / `OrganizationID` headers and operate strictly on `user.OrganizationID`. | Resolve active `organizationId` via helper that checks `Request.Headers.TryGetOrganizationId`, validates `CanManageOrganization(user, requestedOrgId)`, and falls back to `user.OrganizationID` if not manageable. Require `user.IsServerAdmin \|\| user.IsAdministrator` (else `Forbid()`). |
| **GAP-4** | `Server/API/ApiKeysController.cs:38-72` | `Create` allows empty/whitespace `Name`; `Rename` ignores `Result` from `_dataService.RenameApiToken` and allows empty `NewName`, returning `200 OK` even when key belongs to another org. | Validate `!string.IsNullOrWhiteSpace(request?.Name)` in `Create` (`BadRequest`), validate `!string.IsNullOrWhiteSpace(request?.NewName)` in `Rename` (`BadRequest`), and check `if (!renameResult.IsSuccess) return NotFound(renameResult.Reason);` (or `BadRequest`). |
| **GAP-5** | `Server/Services/DataService.cs:666-686, 780-803, 1121-1137, 2053-2075` & `IUserDataService.cs:32-37` | `GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, `DeleteApiToken` hardcode `user.OrganizationID`. | Add `string? organizationId = null` parameter (or overloads) so `DataService` scopes queries and creation to `targetOrgId = !string.IsNullOrWhiteSpace(organizationId) ? organizationId : user.OrganizationID`. |
| **GAP-6** | `Tests/E2E.Tests/` vs `TEST_INFRA.md` | Missing `T2_Boundary_Org1AdminCannotUpdateOrg2Branding`, `T2_Boundary_Org1AdminCannotDeleteOrg2Branding`, `T2_InvalidInput_CreateApiKeyWithEmptyName_HandledGracefully` in `Tier2`, `Tier3` tenant-switching test fails on current backend, and `Tier4_RealWorldScenariosTests.cs` is missing. | Add the missing Tier 2 tests, ensure Tier 3 passes with the fixed `ApiKeysController`, and create `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs` per `TEST_INFRA.md`. |

---

## 4. Caveats

- **Direct Controller Invocation in E2E Tests vs Full HTTP Pipeline**:
  - In `Tests/E2E.Tests/`, tests instantiate `ApiKeysController` and `BrandingController` directly in C# and optionally call `RunAuthorizationFilterAsync` and `RunPermissionFilterAsync` (defined in `E2ETestBase.cs:204–264`).
  - Some tests in `Tier1` and `Tier2` call `controller.Post(...)` or `controller.Rename(...)` or `controller.Delete(...)` directly **without** calling `RunAuthorizationFilterAsync` first.
  - Therefore, authorization and tenant-scoping checks (`CanManageOrganization` and `IsAdministrator || IsServerAdmin`) **must** be enforced inside `BrandingController` and `ApiKeysController` methods themselves (in addition to the filter pipeline), so both full HTTP requests and direct controller calls in tests are strictly protected.

---

## 5. Conclusion

To implement the backend portion of moving Branding and API Key management into Organization (Milestone M1 in `PROJECT.md`):

1. **Add Organization Management Authorization Helper (`CanManageOrganization`)**:
   - Either on `IDataService` / `IOrganizationDataService` (`DataService.cs`) or in the controllers using `_dataService.GetOrganizationById(targetOrgId)`:
     - A `ZepwireUser user` can manage `targetOrgId` if and only if:
       1. `user.IsServerAdmin == true`, OR
       2. `user.IsAdministrator == true` AND (`targetOrgId == user.OrganizationID` OR `(await _dataService.GetOrganizationById(targetOrgId))` is successful with `ParentOrganizationId == user.OrganizationID`).
2. **Harden `Server/API/BrandingController.cs`**:
   - In `Post(string organizationId, ...)` (`lines 55–91`) and `Delete(string organizationId)` (`lines 93–101`):
     - Resolve caller via `_dataService.GetUserByName($"{User.Identity?.Name}")`; if `!userResult.IsSuccess`, return `Unauthorized()`.
     - Check `CanManageOrganization(userResult.Value, safeOrgId)`; if false, return `Forbid()`.
     - Support optional color fields if passed on `Post` while preserving existing `(string organizationId, [FromForm] string productName, [FromForm] IFormFile? icon)` compatibility for C# callers in E2E tests (e.g., default parameters `[FromForm] string? primaryColor = null, [FromForm] string? secondaryColor = null` or keep the 3-parameter overload).
3. **Update `Server/Services/Domain/IUserDataService.cs` & `Server/Services/DataService.cs`**:
   - Update `GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, and `DeleteApiToken` to accept `string? organizationId = null` (defaulting to `user.OrganizationID` when null/empty):
     - `Task<IEnumerable<ApiToken>> GetAllApiTokens(string userId, string? organizationId = null)`
     - `Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash, string? organizationId = null)`
     - `Task<Result> RenameApiToken(string userName, string tokenId, string tokenName, string? organizationId = null)`
     - `Task<Result> DeleteApiToken(string userName, string tokenId, string? organizationId = null)`
4. **Harden `Server/API/ApiKeysController.cs`**:
   - Add a private helper `ResolveAuthorizedOrganizationId(ZepwireUser user)` that checks `Request.Headers.TryGetOrganizationId(out var requestedOrgId)`: if present and `CanManageOrganization(user, requestedOrgId)` is true, returns `requestedOrgId`; otherwise returns `user.OrganizationID`.
   - In `GetAll`, `Create`, `Rename`, `Delete`:
     - Verify `userResult.IsSuccess` (else `Unauthorized()`).
     - Verify `userResult.Value.IsServerAdmin || userResult.Value.IsAdministrator` (else `Forbid()`).
     - Resolve `orgId = await ResolveAuthorizedOrganizationId(userResult.Value)`.
     - In `Create`: reject null/empty/whitespace `request.Name` with `BadRequest("API key name cannot be empty.")`.
     - In `Rename`: reject null/empty/whitespace `request.NewName` with `BadRequest("API key name cannot be empty.")`, check `renameResult.IsSuccess`, and return `NotFound(renameResult.Reason)` / `BadRequest(renameResult.Reason)` when the token does not exist in `orgId`.
     - Pass `orgId` to `_dataService.GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, and `DeleteApiToken`.

---

## 6. Verification Method

1. **Confirm Read-Only Investigation Cleanliness**:
   - Run `git status --short` and `git diff` in `/Users/sam/Documents/zepwire` to verify zero tracked files were modified during this investigation.
2. **Backend Build & Test Verification Commands (for Implementation Phase)**:
   - Build server & shared:
     ```bash
     dotnet build Server/Server.csproj
     ```
   - Run unit tests:
     ```bash
     dotnet test Tests/Server.Tests/Server.Tests.csproj
     ```
   - Run E2E tests (Tiers 1–4):
     ```bash
     dotnet test Tests/E2E.Tests/E2E.Tests.csproj
     ```
3. **Files to Inspect to Verify Findings**:
   - `/Users/sam/Documents/zepwire/Server/API/BrandingController.cs` (lines 25–101)
   - `/Users/sam/Documents/zepwire/Server/API/ApiKeysController.cs` (lines 24–101)
   - `/Users/sam/Documents/zepwire/Server/API/OrganizationManagementController.cs` (lines 792–912)
   - `/Users/sam/Documents/zepwire/Server/Auth/ApiAuthorizationFilter.cs` (lines 24–297)
   - `/Users/sam/Documents/zepwire/Server/Services/DataService.cs` (lines 666–686, 780–803, 1121–1137, 1310–1349, 2053–2095, 2249–2275)
   - `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs` (lines 1–377)
   - `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs` (lines 19–52)
