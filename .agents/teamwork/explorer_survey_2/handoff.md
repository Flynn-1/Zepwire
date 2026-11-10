# Handoff Report: Backend Scoping Survey for Branding & API Keys Centralization

**Author**: explorer_survey_2 (Backend Scoping Explorer)  
**Date**: 2026-11-01T22:53:00Z  
**Type**: Hard Handoff (Investigation & Scoping Complete)  
**Detailed Findings Document**: `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/survey_report.md`

---

## 1. Observation

### 1.1 Data Models and Database Schema
- **`Shared/Entities/BrandingInfo.cs` (lines 8-31)**:
  Contains entity `BrandingInfo` with fields `Id`, `Icon` (`byte[]`), `OrganizationId` (`string`), `Product` (`string`, max length 25), `PrimaryColor` (`string`, max length 7), and `SecondaryColor` (`string`, max length 7). Contains navigation `[JsonIgnore] public Organization? Organization { get; set; }`.
- **`Shared/Entities/ApiToken.cs` (lines 9-36)**:
  Contains entity `ApiToken` with fields `ID`, `Name` (max length 200), `OrganizationID` (`string`), `Secret` (`string?`), `Scope` (`ApiTokenScope`), `ExpiresAt` (`DateTimeOffset?`), and `LastUsed` (`DateTimeOffset?`). Contains navigation `[JsonIgnore] public Organization? Organization { get; set; }`.
- **`Shared/Entities/Organization.cs` (lines 10-14)**:
  Defines `public ICollection<ApiToken> ApiTokens { get; set; } = [];`, `public BrandingInfo? BrandingInfo { get; set; }`, and `public string? BrandingInfoId { get; set; }`.
- **`Server/Data/AppDb.cs`**:
  - Line 31-32: `public DbSet<ApiToken> ApiTokens { get; set; }` and `public DbSet<BrandingInfo> BrandingInfos { get; set; }`.
  - Line 96-97: `builder.Entity<Organization>().HasMany(x => x.ApiTokens).WithOne(x => x.Organization);`.
  - Lines 127-131:
    ```csharp
    builder.Entity<Organization>()
        .HasOne(x => x.BrandingInfo)
        .WithOne(x => x.Organization)
        .HasForeignKey<BrandingInfo>(x => x.OrganizationId)
        .IsRequired(false)
        .OnDelete(DeleteBehavior.ClientSetNull);
    ```

### 1.2 Controllers and Services
- **`Server/API/BrandingController.cs`**:
  - `GET api/Branding/{organizationId}` (line 26): Anonymous, returns `_dataService.GetBrandingInfo(organizationId)`.
  - `GET api/Branding` (line 38): Anonymous, returns default org branding.
  - `POST api/Branding/{organizationId}` (line 55): Decorated with `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[RequiresPermission("branding")]`. Accepts `[FromForm] string productName, [FromForm] IFormFile? icon`. Line 89: `await _dataService.UpdateBrandingInfo(safeOrgId, productName, iconBytes);`. Does not check caller organization boundary against `organizationId`. Does not accept or update `PrimaryColor` or `SecondaryColor`.
  - `DELETE api/Branding/{organizationId}` (line 93): Decorated with `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[RequiresPermission("branding")]`. Line 99: `await _dataService.ResetBranding(safeOrgId);`. Does not check caller organization boundary.
- **`Server/API/ApiKeysController.cs`**:
  - Decorated with `[ServiceFilter(typeof(ApiAuthorizationFilter))]`, `[ApiController]`, `[Route("api/[controller]")]`.
  - `GET api/ApiKeys` (line 24): Line 34 calls `_dataService.GetAllApiTokens(userResult.Value.Id)`.
  - `POST api/ApiKeys` (line 38): Line 51 calls `_dataService.CreateApiToken(userResult.Value.UserName ?? "", request.Name, secretHash)`.
  - `PUT api/ApiKeys/{keyId}/rename` (line 60): Line 70 calls `_dataService.RenameApiToken(userResult.Value.UserName ?? "", keyId, request.NewName)`.
  - `DELETE api/ApiKeys/{keyId}` (line 74): Line 84 calls `_dataService.DeleteApiToken(userResult.Value.UserName ?? "", keyId)`.
- **`Server/Services/DataService.cs`**:
  - Lines 1121-1137: `GetAllApiTokens(string userId)` queries `dbContext.ApiTokens.Where(x => x.OrganizationID == user.OrganizationID)`.
  - Lines 666-686: `CreateApiToken` creates token with `newToken.OrganizationID = user.OrganizationID;`.
  - Lines 780-803: `DeleteApiToken` removes token where `x.OrganizationID == user.OrganizationID && x.ID == tokenId`.
  - Lines 2053-2075: `RenameApiToken` updates token where `x.OrganizationID == user.OrganizationID && x.ID == tokenId`.
  - Lines 2372-2397: `ValidateApiKey` validates `keyId` against `dbContext.ApiTokens.FirstOrDefaultAsync(x => x.ID == keyId)`.

### 1.3 Organization Scoping Resolution Pipeline
- **`Server/Auth/ApiAuthorizationFilter.cs`**:
  - Line 54-72: For `userResult.Value.IsServerAdmin`, if `http.Request.Headers.TryGetValue("X-OrganizationId", out var customOrg)`, sets `http.Request.Headers["OrganizationID"] = orgId;` and `http.Request.Headers["OrganizationId"] = orgId;`.
  - Lines 76-98: For `userResult.Value.IsAdministrator`, checks if `requestedOrgId == userResult.Value.OrganizationID || requestedOrgResult.Value.ParentOrganizationId == userResult.Value.OrganizationID`. If authorized, sets `http.Request.Headers["OrganizationID"] = requestedOrgId;` and `http.Request.Headers["OrganizationId"] = requestedOrgId;`.
  - Lines 144-147: For non-administrators, sets `http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;`.
- **`Server/Extensions/IHeaderDictionaryExtensions.cs` (lines 15-40)**:
  `TryGetOrganizationId(this IHeaderDictionary headers, out string? organizationId)` inspects `OrganizationId`, `OrganizationID`, and `X-OrganizationId`.

### 1.4 Build & Test Empirical Output
- **Build**:
  Command: `HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore`
  Output: `Build succeeded. 0 Warning(s), 0 Error(s). Time Elapsed 00:00:06.49`.
- **Shared Tests**:
  Command: `HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Shared.Tests/Shared.Tests.csproj --no-restore` (ran with `BypassSandbox: true`).
  Output: `Passed! - Failed: 0, Passed: 8, Skipped: 0, Total: 8, Duration: 80 ms`.
- **Server Tests**:
  Command: `HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName!~AgentHubTests" --no-restore` (ran with `BypassSandbox: true`).
  Output: `Passed! - Failed: 0, Passed: 47, Skipped: 0, Total: 47, Duration: 13 s`.
  (1 test failed in `AgentHubTests.DeviceCameOnline_MismatchedVerificationToken_RejectsRegistration` due to an existing pre-existing assertion mismatch between `"Device is banned."` vs `"Invalid device verification token."`).

---

## 2. Logic Chain

1. **Database Schema is Already Sufficiently Scoped**:
   - Observations 1.1 show `BrandingInfo` has `OrganizationId` and `ApiToken` has `OrganizationID`, both mapped via EF Core to `Organization.ID`.
   - Therefore, no database migration or schema modification is required to establish organization ownership; the database already supports per-tenant data partitioning.
2. **Current API Keys Logic Breaks Multi-Org Management**:
   - Observation 1.2 shows `ApiKeysController` methods resolve the tenant strictly from `user.OrganizationID` from the database `ZepwireUser`.
   - Observation 1.3 shows the frontend sends `X-OrganizationId`, and `ApiAuthorizationFilter` validates and writes it to `Request.Headers["OrganizationID"]`.
   - Because `ApiKeysController` ignores `Request.Headers.TryGetOrganizationId`, an MSP admin or Super Admin managing a child organization cannot view or create API keys for that child organization; actions are mistakenly applied to the admin's home organization.
3. **Current Branding Logic Permits Cross-Tenant Tampering**:
   - Observation 1.2 shows `BrandingController.Post` and `BrandingController.Delete` accept `organizationId` directly from the route parameter without checking if `organizationId` matches the caller's organization or authorized child organization.
   - Any authenticated user possessing the `branding` permission in Org A could invoke `POST api/Branding/{OrgB_ID}` and overwrite Org B's branding.
4. **Scoping Fix Strategy**:
   - By updating `ApiKeysController` to resolve `orgId` via `Request.Headers.TryGetOrganizationId(out var orgId)` and providing `DataService` methods that operate by `organizationId`, API keys become properly scoped per organization.
   - By enforcing tenant boundary validation (`user.IsServerAdmin || user.OrganizationID == targetOrgId || isChildOrg`) in `BrandingController` and `ApiKeysController`, cross-tenant tampering is prevented.
   - By adding optional color parameters (`primaryColor`, `secondaryColor`) to `BrandingController.Post` and `DataService.UpdateBrandingInfo`, the existing model fields in `BrandingInfo` are fully utilized.

---

## 3. Caveats

- **Anonymous `GET api/Branding/{organizationId}`**: This endpoint is unauthenticated, allowing client apps, login pages, and agent downloads to render custom organization branding before authentication. This design is expected for white-labeling, but writing (`POST`/`DELETE`) must remain strictly authenticated and scoped.
- **Pre-existing test failure**: In `Tests/Server.Tests`, `AgentHubTests.DeviceCameOnline_MismatchedVerificationToken_RejectsRegistration` fails due to a pre-existing test assertion mismatch. All other 47 tests in `Server.Tests` and all 8 tests in `Shared.Tests` pass.
- **Sandbox environment**: On macOS, running `dotnet test` requires `BypassSandbox: true` because `vstest.console` and `testhost` communicate over internal IPC/loopback sockets.

---

## 4. Conclusion

The backend database schema already supports per-organization scoping for both Branding and API Keys with zero required schema migrations. The scoping gaps exist exclusively at the service and controller layer:
1. `ApiKeysController` must be updated to resolve `organizationId` from `Request.Headers.TryGetOrganizationId` rather than hardcoding `user.OrganizationID`.
2. `BrandingController` must enforce tenant boundary authorization on `POST` and `DELETE` to prevent cross-organization configuration tampering, and expose `primaryColor` and `secondaryColor`.
3. `DataService` should provide overloaded methods taking `organizationId` directly (`GetApiTokensForOrganization`, `CreateApiTokenForOrganization`, `RenameApiTokenForOrganization`, `DeleteApiTokenForOrganization`).

---

## 5. Verification Method

1. **Verify Backend Build**:
   ```bash
   HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore
   ```
   *Expected*: Build succeeded with 0 warnings, 0 errors.
2. **Verify Shared Unit Tests**:
   ```bash
   HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Shared.Tests/Shared.Tests.csproj --no-restore
   ```
   *Expected*: All 8 tests pass.
3. **Verify Server Unit Tests**:
   ```bash
   HOME=/Users/sam NUGET_PACKAGES=/Users/sam/Documents/zepwire/.nuget/packages DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName!~AgentHubTests" --no-restore
   ```
   *Expected*: All 47 tests pass.
4. **Inspect Survey Report**:
   Review `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/survey_report.md` for complete code references, line numbers, and architectural diagrams.
