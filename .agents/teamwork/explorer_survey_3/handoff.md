# Handoff Report: Permissions and Test Architecture Survey

**Author**: explorer_survey_3  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_3`  
**Date**: 2026-11-01T22:54:00Z  
**Recipient**: Parent Orchestrator (`71c6605c-eba7-4a8a-b606-383c41e1ce29`)

---

## 1. Observation

1. **Identity & User Scoping**:
   - `Shared/Entities/ZepwireUser.cs#L12-19`:
     ```csharp
     public bool IsAdministrator { get; set; }
     public bool IsServerAdmin { get; set; }
     public bool IsL1Technician { get; set; }
     public Organization? Organization { get; set; }
     public string OrganizationID { get; set; } = null!;
     ```
   - `Shared/Entities/Organization.cs#L10-13`:
     ```csharp
     public ICollection<ApiToken> ApiTokens { get; set; } = [];
     public BrandingInfo? BrandingInfo { get; set; }
     public string? BrandingInfoId { get; set; }
     ```

2. **Authorization Enforcement Logic**:
   - `Server/Auth/ApiAuthorizationFilter.cs#L75-87`:
     ```csharp
     // 2b. IT Administrators / MSP Admins
     if (userResult.Value.IsAdministrator)
     {
         string? orgId = null;
         if (http.Request.Headers.TryGetValue("X-OrganizationId", out var customOrg) && !string.IsNullOrWhiteSpace(customOrg))
         {
             var requestedOrgId = customOrg.ToString();
             var requestedOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
             if (requestedOrgResult.IsSuccess && (requestedOrgId == userResult.Value.OrganizationID || requestedOrgResult.Value.ParentOrganizationId == userResult.Value.OrganizationID))
             {
                 orgId = requestedOrgId;
             }
         }
     ...
     ```
   - `Server/Auth/OrganizationAdminRequirementHandler.cs#L33-36`:
     ```csharp
     bool isAdmin = user.IsAdministrator || 
                    user.IsServerAdmin || 
                    role.Equals("System Administrator", StringComparison.OrdinalIgnoreCase) || 
                    role.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase);
     ```

3. **Branding & API Key Controller Deficiencies**:
   - `Server/API/BrandingController.cs#L25-35`:
     ```csharp
     [HttpGet("{organizationId}")]
     public async Task<ActionResult<BrandingInfo>> Get(string organizationId)
     ```
     Lacks `[ServiceFilter(typeof(ApiAuthorizationFilter))]` or any authorization attribute.
   - `Server/API/BrandingController.cs#L55-58`:
     ```csharp
     [HttpPost("{organizationId}")]
     [ServiceFilter(typeof(Zepwire.Server.Auth.ApiAuthorizationFilter))]
     [RequiresPermission("branding")]
     public async Task<IActionResult> Post(string organizationId, [FromForm] string productName, [FromForm] IFormFile? icon)
     ```
     Accepts route `organizationId` directly into `_dataService.UpdateBrandingInfo(safeOrgId, productName, iconBytes)` at line 89 without verifying if the caller has administrative rights over `organizationId`.
   - `Server/API/ApiKeysController.cs#L26-36`:
     ```csharp
     [HttpGet]
     [RequiresPermission("api-keys:view")]
     public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()
     {
         var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
         ...
         var apiTokens = _dataService.GetAllApiTokens(userResult.Value.Id);
     ```
     `GetAllApiTokens` calls `dbContext.ApiTokens.Where(x => x.OrganizationID == user.OrganizationID)` in `DataService.cs#L1134`, ignoring `X-OrganizationId` workspace switching context and lacking organization-level administrative authorization checks.

4. **Frontend Navigation**:
   - `Zepwire.Web/src/components/Sidebar.tsx#L112-114`:
     ```typescript
     { id: 'organization', label: 'Organization', icon: Briefcase },
     { id: 'branding', label: 'Branding', icon: Paintbrush },
     { id: 'api-keys', label: 'API Keys', icon: Key },
     ```
     Branding and API Keys are currently exposed as top-level navigation entries in the main sidebar.

5. **Test Execution Baselines**:
   - `npm --prefix Zepwire.Web test`:
     ```
     Test Files  2 passed (2)
     Tests       7 passed (7)
     Duration    1.41s
     ```
   - `npm --prefix Zepwire.Web run build`:
     ```
     ✓ 2029 modules transformed.
     ✓ built in 2.12s
     ```
     Zero TypeScript compilation or typecheck errors.
   - `DOTNET_CLI_HOME=/tmp dotnet restore Server/Server.csproj --source /Users/sam/Documents/zepwire/.nuget/packages && DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore`:
     ```
     Build succeeded.
         0 Warning(s)
         0 Error(s)
     Time Elapsed 00:00:54.50
     ```
   - `DOTNET_CLI_HOME=/tmp dotnet build Tests/Shared.Tests/Shared.Tests.csproj --no-restore`:
     ```
     Build succeeded.
         0 Warning(s)
         0 Error(s)
     Time Elapsed 00:00:08.61
     ```

---

## 2. Logic Chain

1. **Premise 1 (R1 UI Centralization)**: `Sidebar.tsx#L113-114` lists `branding` and `api-keys` as distinct navigation items. Removing them from `Sidebar.tsx` and embedding the controls into `OrganizationView.tsx` will fulfill R1 and acceptance criteria.
2. **Premise 2 (R2 Data Isolation & Scoping)**: Currently, `BrandingController.cs#L55-101` allows cross-tenant updates because the endpoint does not validate whether `{organizationId}` matches the authenticated user's organization (or child organization for MSP admins). Similarly, `ApiKeysController.cs` hardcodes `user.OrganizationID` from the user table, preventing MSP administrators from managing keys for client organizations and failing to isolate key management by active organization. Enforcing `Request.Headers.TryGetOrganizationId(out var orgId)` and checking organization boundaries in `DataService` resolves the data leakage and cross-tenant IDOR.
3. **Premise 3 (R3 Access Control)**: `OrganizationAdminRequirementHandler.cs#L33-36` provides the canonical standard for organization administration (`user.IsAdministrator || user.IsServerAdmin || role.Equals("System Administrator") || role.Equals("IT Administrator")`). Non-admin roles (`Support Technician`, `Network Engineer`, `IT Security Specialist`) do not satisfy this check. By gating both Branding and API Key management endpoints with `ApiAuthorizationFilter` and organization-admin checks, non-administrative users are prevented from viewing or modifying branding settings and API keys.
4. **Premise 4 (Baseline & Regression Guard)**: Existing frontend tests (`permissions.test.ts`, `security.test.ts`) currently pass 7/7, and both Web and Server build cleanly with zero errors. All subsequent changes must preserve this baseline.

---

## 3. Caveats

1. **Mac Sandbox Network & IPC Restrictions**: Running `dotnet test` directly in the macOS seatbelt sandbox results in a 90-second connection timeout because `vstest.console` communicates with `testhost` over a local loopback TCP socket, which the sandbox restricts. Compilation/build verification via `dotnet build` succeeds 100%. If full interactive test runner execution is required, elevated/sandbox-bypass permissions are needed.
2. **Offline Package Restoration**: .NET package restoration requires pointing to the pre-existing offline cache at `/Users/sam/Documents/zepwire/.nuget/packages` because the environment has no internet access to `api.nuget.org:443`.
3. **Read-Only Investigation**: No source code or test files outside `.agents/teamwork/explorer_survey_3` have been modified during this survey.

---

## 4. Conclusion

1. **Access Control**: Administrative authorization is centrally grounded on `user.IsAdministrator`, `user.IsServerAdmin`, and role matching against "System Administrator" / "IT Administrator". Non-administrative roles (`Support Technician`, etc.) are denied access to both `organization`, `branding`, and `api-keys` by default in the RBAC matrix.
2. **Security Vulnerabilities Identified**:
   - `BrandingController.cs` has unauthenticated GET and cross-tenant IDOR on POST/DELETE.
   - `ApiKeysController.cs` lacks organization workspace switching support and organization admin authorization.
3. **Remediation Strategy**:
   - In UI: Centralize Branding and API Key management into `OrganizationView.tsx`; remove `branding` and `api-keys` from `Sidebar.tsx`.
   - In Backend: Update `BrandingController` and `ApiKeysController` (or centralize their actions into `OrganizationManagementController`) to enforce `Request.Headers.TryGetOrganizationId` and verify caller administration permissions over the target organization.
4. **Testing Architecture**: Vitest on frontend and MSTest/Moq/EF Core InMemory on backend are well positioned to support R1, R2, and R3 test verification as specified in the test plan recommendations.

---

## 5. Verification Method

To independently verify all findings and baselines documented in this report:

1. **Verify Frontend Test Baseline**:
   ```bash
   npm --prefix Zepwire.Web test
   ```
   *Expected*: 2 test files passed, 7 tests passed (0 failures).
2. **Verify Frontend Build**:
   ```bash
   npm --prefix Zepwire.Web run build
   ```
   *Expected*: Zero TypeScript compilation errors, zero warnings.
3. **Verify Backend Build**:
   ```bash
   DOTNET_CLI_HOME=/tmp dotnet restore Server/Server.csproj --source /Users/sam/Documents/zepwire/.nuget/packages
   DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj --no-restore
   ```
   *Expected*: 0 Warning(s), 0 Error(s).
4. **Inspect Reported Code Locations**:
   - `Server/Auth/ApiAuthorizationFilter.cs` lines 75–100 and lines 212–227.
   - `Server/Auth/OrganizationAdminRequirementHandler.cs` lines 30–44.
   - `Server/API/BrandingController.cs` lines 25–35 and 55–101.
   - `Server/API/ApiKeysController.cs` lines 24–91.
   - `Zepwire.Web/src/components/Sidebar.tsx` lines 112–114.
   - `Zepwire.Web/src/components/OrganizationView.tsx` lines 12–100.
