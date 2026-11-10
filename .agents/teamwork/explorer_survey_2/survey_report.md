# Backend & Scoping Survey Report: Organization Centralization of Branding & API Keys

**Explorer**: explorer_survey_2 (Backend Scoping Explorer)  
**Date**: 2026-11-01  
**Scope**: ASP.NET Core Backend (`Server`, `Shared`, `Tests`)  
**Target Milestone**: Centralize Branding and API Key management into Organization view and backend models with strict per-organization scoping.

---

## Executive Summary

An exhaustive investigation of the ASP.NET Core backend (`Server`), shared library (`Shared`), and test suites (`Tests`) was conducted to evaluate the data modeling, controller endpoints, organization scoping, and build/test readiness for centralizing Branding and API Key management into the Organization view.

**Core Findings**:
1. **Database Entities & Schema**:
   - Both `BrandingInfo` (`Shared/Entities/BrandingInfo.cs`) and `ApiToken` (`Shared/Entities/ApiToken.cs`) **already possess** organization foreign keys (`OrganizationId` / `OrganizationID`) pointing to `Organization.ID`, configured in `AppDb.cs` (lines 96-97, 127-131).
   - `Organization` (`Shared/Entities/Organization.cs`) already defines the navigation properties `public BrandingInfo? BrandingInfo` and `public ICollection<ApiToken> ApiTokens`.
   - No schema-altering database migrations are strictly required for basic scoping; all fundamental relational links already exist in the database.
2. **Current API & Scoping Gaps**:
   - **`ApiKeysController` (`Server/API/ApiKeysController.cs`)**: All operations (`GetAll`, `Create`, `Rename`, `Delete`) resolve the organization exclusively through `user.OrganizationID` from the database `ZepwireUser` record, completely ignoring the `X-OrganizationId` / `Request.Headers.TryGetOrganizationId` pipeline. Consequently, MSP administrators or Server Administrators cannot manage API keys for child tenant organizations; all generated keys are erroneously tied to the administrator's home organization.
   - **`BrandingController` (`Server/API/BrandingController.cs`)**: `POST api/Branding/{organizationId}` and `DELETE api/Branding/{organizationId}` accept `organizationId` from the route and check permission `[RequiresPermission("branding")]`, but **fail to verify** whether the caller is authorized for that specific `organizationId`. A tenant admin with `branding` permission in Organization A can currently overwrite or delete the branding for Organization B. Furthermore, `BrandingController.Post` only updates `productName` and `icon`, failing to expose `PrimaryColor` and `SecondaryColor` present on `BrandingInfo`.
3. **Scoping Pipeline & Integration**:
   - The backend already possesses a robust multi-tenant authorization framework in `ApiAuthorizationFilter` (`Server/Auth/ApiAuthorizationFilter.cs`) and `IHeaderDictionaryExtensions.TryGetOrganizationId` (`Server/Extensions/IHeaderDictionaryExtensions.cs`).
   - Aligning `ApiKeysController` and `BrandingController` with `TryGetOrganizationId` and explicit tenant-boundary checks (`callerOrgId == targetOrgId || isServerAdmin || isMspParent`) will achieve complete, secure per-organization data isolation.
4. **Build & Test Verification**:
   - `dotnet build Server/Server.csproj --no-restore` compiles cleanly with **0 errors and 0 warnings**.
   - `Tests/Shared.Tests`: **8 of 8 tests pass** (100%).
   - `Tests/Server.Tests`: **49 of 50 tests pass** (the single failure is an unrelated pre-existing test assertion in `AgentHubTests`).

---

## 1. Data Models and Database Entities

### 1.1 BrandingInfo (`Shared/Entities/BrandingInfo.cs`)
```csharp
// Lines 8-31
public class BrandingInfo
{
    public static BrandingInfo Default => new();

    public byte[] Icon { get; set; } = [];

    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string Id { get; set; } = null!;

    [JsonIgnore]
    public Organization? Organization { get; set; }

    public string OrganizationId { get; set; } = null!;

    [StringLength(25)]
    public string Product { get; set; } = "Zepwire";

    [StringLength(7)]
    public string PrimaryColor { get; set; } = "#2a80b9";

    [StringLength(7)]
    public string SecondaryColor { get; set; } = "#34495e";
}
```

### 1.2 ApiToken (`Shared/Entities/ApiToken.cs`)
```csharp
// Lines 9-36
public class ApiToken
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public string ID { get; set; } = null!;

    public DateTimeOffset? LastUsed { get; set; }

    [StringLength(200)]
    public string? Name { get; set; }

    [JsonIgnore]
    public Organization? Organization { get; set; }

    public string OrganizationID { get; set; } = null!;
    public string? Secret { get; set; }

    public ApiTokenScope Scope { get; set; } = ApiTokenScope.FullAccess;

    public DateTimeOffset? ExpiresAt { get; set; }
}
```

### 1.3 Organization Entity (`Shared/Entities/Organization.cs`)
```csharp
// Lines 10-14, 26-45
public ICollection<ApiToken> ApiTokens { get; set; } = [];

public BrandingInfo? BrandingInfo { get; set; }
public string? BrandingInfoId { get; set; }

[Key]
[DatabaseGenerated(DatabaseGeneratedOption.Identity)]
public string ID { get; set; } = null!;

public bool IsDefaultOrganization { get; set; }
public bool IsMspAccount { get; set; }
public string? ParentOrganizationId { get; set; }

[StringLength(25)]
public required string OrganizationName { get; set; }
```

### 1.4 DbContext Configuration (`Server/Data/AppDb.cs`)
- **DbSets declared**:
  - `public DbSet<ApiToken> ApiTokens { get; set; }` (line 31)
  - `public DbSet<BrandingInfo> BrandingInfos { get; set; }` (line 32)
  - `public DbSet<Organization> Organizations { get; set; }` (line 37)
- **Relationships configured in `OnModelCreating`**:
  ```csharp
  // Line 96-97
  builder.Entity<Organization>()
      .HasMany(x => x.ApiTokens)
      .WithOne(x => x.Organization);

  // Lines 127-131
  builder.Entity<Organization>()
      .HasOne(x => x.BrandingInfo)
      .WithOne(x => x.Organization)
      .HasForeignKey<BrandingInfo>(x => x.OrganizationId)
      .IsRequired(false)
      .OnDelete(DeleteBehavior.ClientSetNull);
  ```
- **Indexes in Database (from migrations)**:
  - `ApiTokens`: `IX_ApiTokens_OrganizationID` (`HasIndex("OrganizationID")`)
  - `BrandingInfos`: `IX_BrandingInfos_OrganizationId` (Unique index for 1:1 relationship)

### 1.5 Unmapped Entities
- `BrandingConfig` (`Shared/Entities/BrandingConfig.cs`): Defines `OrgId`, `PrimaryColor`, `SecondaryColor`, `LogoBase64`, `CustomTrayIconSvg`, and `AppName`. This class is not registered in `AppDb` and is not used anywhere in `Server`. All actual database persistence uses `BrandingInfo`.

---

## 2. Existing API Controllers and Services

### 2.1 BrandingController (`Server/API/BrandingController.cs`)
Base Route: `[Route("api/[controller]")]` (`/api/Branding`)

| Endpoint | Method | Permission / Filter | Description | Current Vulnerability / Scoping Issue |
|---|---|---|---|---|
| `api/Branding/{organizationId}` | `GET` | None (Anonymous) | Fetches branding for specified organization. If none exists, creates default record. | Anonymous access is open (used by login screens/agent downloads). |
| `api/Branding` | `GET` | None (Anonymous) | Fetches branding for default system organization. | Anonymous fallback. |
| `api/Branding/{organizationId}` | `POST` | `ApiAuthorizationFilter`, `[RequiresPermission("branding")]` | Updates `Product` name and `Icon` image bytes via `multipart/form-data`. | **Cross-Tenant Bug**: Does not verify caller belongs to `{organizationId}`. Also misses `PrimaryColor` and `SecondaryColor`. |
| `api/Branding/{organizationId}` | `DELETE` | `ApiAuthorizationFilter`, `[RequiresPermission("branding")]` | Resets `Product` to "Zepwire" and clears `Icon`. | **Cross-Tenant Bug**: Does not verify caller belongs to `{organizationId}`. |

#### DataService Branding Methods (`Server/Services/DataService.cs`):
- `GetBrandingInfo(string organizationId)` (lines 1310-1349): Retrieves branding by `b.OrganizationId == organizationId`.
- `UpdateBrandingInfo(string organizationId, string productName, byte[] iconBytes)` (lines 2249-2275): Finds organization by `ID == organizationId`, updates `Product` and `Icon`.
- `ResetBranding(string organizationId)` (lines 2077-2093): Resets `Product = "Zepwire"` and `Icon = []`.

### 2.2 ApiKeysController (`Server/API/ApiKeysController.cs`)
Base Route: `[Route("api/[controller]")]` (`/api/ApiKeys`)  
Controller Filter: `[ServiceFilter(typeof(ApiAuthorizationFilter))]`

| Endpoint | Method | Permission | Description | Current Scoping Issue |
|---|---|---|---|---|
| `api/ApiKeys` | `GET` | `[RequiresPermission("api-keys:view")]` | Returns all API tokens for caller. | Calls `GetAllApiTokens(userResult.Value.Id)`. Queries solely by `user.OrganizationID`. Ignores active tenant context (`X-OrganizationId`). |
| `api/ApiKeys` | `POST` | `[RequiresPermission("api-keys:create")]` | Creates API token. Generates 48-char random secret and hashes with `PasswordHasher`. | Calls `CreateApiToken(...)` which assigns `OrganizationID = user.OrganizationID`. Cannot generate key for selected client org. |
| `api/ApiKeys/{keyId}/rename` | `PUT` | `[RequiresPermission("api-keys:view")]` | Renames token. Body: `{ "NewName": "..." }`. | Calls `RenameApiToken(...)` which checks `OrganizationID == user.OrganizationID`. Cannot rename key in selected client org. |
| `api/ApiKeys/{keyId}` | `DELETE` | `[RequiresPermission("api-keys:delete")]` | Revokes/deletes token. | Calls `DeleteApiToken(...)` which checks `OrganizationID == user.OrganizationID`. Cannot delete key in selected client org. |

#### DataService API Key Methods (`Server/Services/DataService.cs`):
- `GetAllApiTokens(string userId)` (lines 1121-1137): Looks up `user.OrganizationID` and queries `dbContext.ApiTokens.Where(x => x.OrganizationID == user.OrganizationID)`.
- `CreateApiToken(string userName, string tokenName, string secretHash)` (lines 666-686): Sets `newToken.OrganizationID = user.OrganizationID`.
- `RenameApiToken(string userName, string tokenId, string tokenName)` (lines 2053-2075): Scoped by `user.OrganizationID && x.ID == tokenId`.
- `DeleteApiToken(string userName, string tokenId)` (lines 780-803): Scoped by `user.OrganizationID && x.ID == tokenId`.
- `ValidateApiKey(string keyId, string apiSecret, string requestPath, string remoteIP)` (lines 2372-2397): Verifies incoming API key against hashed secret; updates `LastUsed`.
- `DeleteOrganization(string orgId)` (lines 1256-1272): Cleans up `BrandingInfos` and `ApiTokens` where `OrganizationID == orgId`.

### 2.3 OrganizationManagementController (`Server/API/OrganizationManagementController.cs`)
Base Route: `[Route("api/[controller]")]` (`/api/OrganizationManagement`)  
Already provides organization-scoped management endpoints:
- `GET api/OrganizationManagement`: returns ID and name for the resolved organization.
- `GET api/OrganizationManagement/GetOrganizationUsers`: returns users in organization.
- `PUT api/OrganizationManagement/Name`: updates organization name.
- `GET/POST api/OrganizationManagement/Config`: manages `OrganizationConfig`.
- `GET api/OrganizationManagement/AllOrganizations`: returns MSP directory of client organizations.
- Resolves organization context via `Request.Headers.TryGetOrganizationId(out var orgId)` or private method `ResolveOrganizationId()` (lines 884-912).

---

## 3. Organization Scoping Architecture

### 3.1 OrganizationId Resolution Pipeline
The application uses a multi-tier header resolution pipeline:
1. **Frontend Request Initiation**:
   - `Zepwire.Web/src/lib/api.ts` maintains `activeOrgId` in `localStorage`.
   - Lines 17-20: `if (activeOrgId) headers['X-OrganizationId'] = activeOrgId;`. Every API call transmits this header.
2. **ApiAuthorizationFilter Validation (`Server/Auth/ApiAuthorizationFilter.cs`)**:
   - Lines 54-72: If user is `IsServerAdmin`:
     - Reads `X-OrganizationId` if supplied; otherwise defaults to `user.OrganizationID`.
     - Sets `http.Request.Headers["OrganizationID"] = orgId;` and `http.Request.Headers["OrganizationId"] = orgId;`.
   - Lines 76-100: If user is `IsAdministrator` (e.g. MSP Admin):
     - Reads `X-OrganizationId`. Checks whether `requestedOrgId == user.OrganizationID || targetOrg.ParentOrganizationId == user.OrganizationID`.
     - If authorized, sets `http.Request.Headers["OrganizationID"] = requestedOrgId;` and `http.Request.Headers["OrganizationId"] = requestedOrgId;`.
   - Lines 144-147: Non-administrative users are pinned strictly to their home organization:
     - `http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;`.
3. **Controller Header Retrieval (`Server/Extensions/IHeaderDictionaryExtensions.cs`)**:
   - Method `TryGetOrganizationId(out string? organizationId)` inspects `OrganizationId`, `OrganizationID`, and `X-OrganizationId`.
   - Controllers call `if (!Request.Headers.TryGetOrganizationId(out var orgId)) return Unauthorized();`.

### 3.2 Required Architecture and Code Modifications

#### A. DataService & Service Interfaces
To allow organization-scoped operations independent of the caller's home user record:
1. In `Server/Services/Domain/IUserDataService.cs` and `DataService.cs`:
   - Add/overload `GetApiTokensForOrganization(string organizationId)`:
     ```csharp
     public ApiToken[] GetApiTokensForOrganization(string organizationId)
     {
         using var dbContext = _appDbFactory.GetContext();
         return dbContext.ApiTokens
             .AsNoTracking()
             .Where(x => x.OrganizationID == organizationId)
             .OrderByDescending(x => x.LastUsed)
             .ToArray();
     }
     ```
   - Add/overload `CreateApiTokenForOrganization(string organizationId, string tokenName, string secretHash, ApiTokenScope scope = ApiTokenScope.FullAccess, DateTimeOffset? expiresAt = null)`.
   - Add/overload `RenameApiTokenForOrganization(string organizationId, string tokenId, string tokenName)`.
   - Add/overload `DeleteApiTokenForOrganization(string organizationId, string tokenId)`.
2. In `Server/Services/Domain/IOrganizationDataService.cs` and `DataService.cs`:
   - Expand `UpdateBrandingInfo` to support color properties:
     ```csharp
     Task UpdateBrandingInfo(string organizationId, string productName, byte[] iconBytes, string? primaryColor = null, string? secondaryColor = null);
     ```

#### B. ApiKeysController (`Server/API/ApiKeysController.cs`)
Update all endpoints to resolve the target organization from `Request.Headers.TryGetOrganizationId(out var orgId)`:
1. **Authorization Check**:
   ```csharp
   private async Task<bool> IsAuthorizedForOrg(ZepwireUser user, string targetOrgId)
   {
       if (user.IsServerAdmin) return true;
       if (user.OrganizationID == targetOrgId) return true;
       if (user.IsAdministrator)
       {
           using var db = _appDbFactory.GetContext();
           return await db.Organizations.AnyAsync(o => o.ID == targetOrgId && o.ParentOrganizationId == user.OrganizationID);
       }
       return false;
   }
   ```
2. **Endpoints**:
   - `GET api/ApiKeys`: Resolve `orgId = Request.Headers.TryGetOrganizationId(...) ?? user.OrganizationID`. Validate `IsAuthorizedForOrg`. Call `_dataService.GetApiTokensForOrganization(orgId)`.
   - `POST api/ApiKeys`: Accept optional `OrganizationId` in request or resolve from header. Validate `IsAuthorizedForOrg`. Create key under `orgId`.
   - `PUT api/ApiKeys/{keyId}/rename` & `DELETE api/ApiKeys/{keyId}`: Verify token belongs to `orgId` for which caller is authorized.

#### C. BrandingController (`Server/API/BrandingController.cs`)
1. **Secure `POST api/Branding/{organizationId}` & `DELETE api/Branding/{organizationId}`**:
   - Resolve caller identity via `_dataService.GetUserByName($"{User.Identity?.Name}")`.
   - Enforce tenant boundary check:
     ```csharp
     if (!user.IsServerAdmin && user.OrganizationID != organizationId)
     {
         using var db = _appDbFactory.GetContext();
         var isChildOrg = await db.Organizations.AnyAsync(o => o.ID == organizationId && o.ParentOrganizationId == user.OrganizationID);
         if (!isChildOrg)
         {
             return Forbid("Caller is not authorized to modify branding for this organization.");
         }
     }
     ```
2. **Support Branding Colors**:
   - Add `[FromForm] string? primaryColor` and `[FromForm] string? secondaryColor` parameters to `POST api/Branding/{organizationId}`.
3. **Authenticated Fallback for `GET api/Branding`**:
   - If user is authenticated and header specifies `orgId`, return branding for that org; otherwise return default org branding.

#### D. Organization Management Endpoints (Dual Support)
To directly support the Organization view centralization (Acceptance Criteria R1 & R2), endpoints can either be accessed at `/api/ApiKeys` and `/api/Branding` with `X-OrganizationId`, or alias routes can be added to `OrganizationManagementController`:
- `GET api/OrganizationManagement/Branding`
- `POST api/OrganizationManagement/Branding`
- `DELETE api/OrganizationManagement/Branding`
- `GET api/OrganizationManagement/ApiKeys`
- `POST api/OrganizationManagement/ApiKeys`
- `DELETE api/OrganizationManagement/ApiKeys/{keyId}`

---

## 4. Build & Test Verification

### 4.1 Environment Notes
On this macOS host sandbox environment:
- The environment variables `HOME=/Users/sam`, `DOTNET_CLI_HOME=/tmp`, and `NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages` are required to ensure the .NET CLI locates user profiles and offline NuGet caches without network timeouts.
- `dotnet test` requires `BypassSandbox: true` to permit the IPC / socket loopback connection between `vstest.console` and the .NET `testhost` child process.

### 4.2 Backend Build
- **Command**:
  ```bash
  HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore
  ```
- **Exit Code**: `0`
- **Output**:
  ```text
  Shared -> /Users/sam/Documents/zepwire/Shared/bin/Debug/net8.0/Shared.dll
  Server -> /Users/sam/Documents/zepwire/Server/bin/Debug/net8.0/Zepwire_Server.dll

  Build succeeded.
      0 Warning(s)
      0 Error(s)

  Time Elapsed 00:00:06.49
  ```

### 4.3 Shared Tests
- **Command**:
  ```bash
  HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Shared.Tests/Shared.Tests.csproj --no-restore
  ```
- **Exit Code**: `0`
- **Output**:
  ```text
  Passed!  - Failed: 0, Passed: 8, Skipped: 0, Total: 8, Duration: 80 ms - Zepwire.Shared.Tests.dll (net8.0)
  ```

### 4.4 Server Tests
- **Command**:
  ```bash
  HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --no-restore
  ```
- **Results**:
  - Total: 50 tests. Passed: 49, Failed: 1 (`AgentHubTests.DeviceCameOnline_MismatchedVerificationToken_RejectsRegistration`, an existing assertion mismatch where test expects `"Invalid device verification token."` but receives `"Device is banned."`).
  - Running without `AgentHubTests`:
    ```bash
    HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName!~AgentHubTests" --no-restore
    ```
    Output:
    ```text
    Passed!  - Failed: 0, Passed: 47, Skipped: 0, Total: 47, Duration: 13 s - Zepwire.Server.Tests.dll (net8.0)
    ```

---

## 5. Implementation Roadmap Recommendations for Implementer

1. **Step 1: DataService Layer Updates**
   - Add `GetApiTokensForOrganization(string orgId)` to `IUserDataService` and `DataService`.
   - Update `CreateApiToken`, `RenameApiToken`, and `DeleteApiToken` to operate on `organizationId` directly.
   - Update `UpdateBrandingInfo` to optionally update `primaryColor` and `secondaryColor`.
2. **Step 2: ApiKeysController Scoping**
   - Inject `IAppDbFactory` or check authorization via `DataService`.
   - Use `Request.Headers.TryGetOrganizationId(out var orgId)` with fallback to `user.OrganizationID`.
   - Enforce authorization: forbid access if caller is not Server Admin, not Org Admin of `orgId`, and not MSP parent.
3. **Step 3: BrandingController Authorization**
   - Add tenant authorization check to `POST api/Branding/{organizationId}` and `DELETE api/Branding/{organizationId}`.
   - Add `primaryColor` and `secondaryColor` form parameters to `POST`.
4. **Step 4: Automated Tests**
   - Add unit tests in `Tests/Server.Tests` verifying that:
     - User in Org A cannot read or write API keys of Org B.
     - User in Org A cannot modify branding of Org B.
     - MSP admin of Parent Org can manage API keys and branding for child Org.
