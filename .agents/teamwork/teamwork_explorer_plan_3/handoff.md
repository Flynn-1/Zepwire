# Handoff Report — `teamwork_explorer_plan_3` (Git State, Test Suites, Prior Teamwork Artifacts & Verification Strategy)

**Summary**: `/Users/sam/Documents/zepwire` is an extracted workspace without a `.git` directory (`fatal: not a git repository`), where Phase 1 Critical Security Hotfixes (Findings 1–3) are already implemented and tested (`Tests/Server.Tests/` — 16 test classes, 136 tests), while the Branding & API Key centralization into the Organization tab is **not yet implemented** in application code (`Server/API/ApiKeysController.cs`, `Server/API/BrandingController.cs`, `Zepwire.Web/src/`). Extensive prior exploration/design blueprints exist in `.agents/teamwork/explorer_survey_1..3` and `.agents/teamwork/explorer_m1_1..3`, alongside a partially built E2E test project in `Tests/E2E.Tests/` (`Tier1`, `Tier2`, `Tier3` created; `Tier4` and `Zepwire.sln` integration pending).

---

## 1. Observation

### 1.1 Repository & Git State
- **Command Executed**:
  ```zsh
  git status && git diff --stat && git log -n 10 --stat
  ```
  - **Exit Code**: `128`
  - **Verbatim Output**:
    ```text
    fatal: not a git repository (or any of the parent directories): .git
    ```
- **Workspace Root Inspection (`ls -la /Users/sam/Documents/zepwire`)**:
  - Contains `.gitattributes`, `.github/`, `.gitignore`, and `.gitmodules`, but **no `.git` directory** exists in `/Users/sam/Documents/zepwire` or any parent directory.
  - Root-level documentation/report artifacts from prior runs exist at:
    - `/Users/sam/Documents/zepwire/PROJECT.md` (created `2026-04-17`, 160 lines — architecture and layout spec for Branding & API Key Centralization)
    - `/Users/sam/Documents/zepwire/TEST_INFRA.md` (created `2026-04-17`, 163 lines — 4-tier E2E test specification)
    - `/Users/sam/Documents/zepwire/REMEDIATION_IMPLEMENTATION_PLAN.md` (created `2026-04-16`, 43,893 bytes — security audit remediation plan)
    - `/Users/sam/Documents/zepwire/SECURITY_VERIFICATION_REPORT.md` (created `2026-04-16`, 49,957 bytes — security audit report)
  - `/Users/sam/Documents/zepwire/TEST_READY.md` does **not** exist (`view_file` returned `no such file or directory`).
- **Current State of Application Files**:
  1. **Phase 1 Critical Security Hotfixes (Already Implemented in Codebase)**:
     - `Server/API/LoginController.cs`, `Server/API/SelfServiceAppsController.cs`, and `Server/Hubs/ViewerHub.cs` contain the Phase 1 security hotfixes (verified in `.agents/teamwork/handoff.md:1-147` and `.agents/teamwork/orchestrator_3/handoff.md:1-147`).
  2. **Branding & API Key Centralization into Organization (NOT Yet Implemented in Application Code)**:
     - `Server/API/ApiKeysController.cs:1-103`:
       - Line 14: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` — class-level only; no `[Authorize(Policy = OrganizationAdminRequirement.PolicyName)]`, and `ValidateToken` at lines 92–101 still sits behind class-level `ApiAuthorizationFilter`.
       - Lines 28–56 (`Create`): Reads `Request.Headers.TryGetOrganizationId(out var headerOrgId)` (`lines 36-39`), does **not** verify `CanAccessOrganization(effectiveUser, headerOrgId)`, and returns 401 when `effectiveUser` is null (API key callers).
       - Lines 58–70 (`GetAll`): Calls `_dataService.GetAllApiTokens(effectiveUser.Id)` (`line 67`), completely ignoring the `OrganizationID` header and returning 0 tokens for API-key-authenticated callers (`effectiveUser == null`).
       - Lines 72–90 (`Delete`, `Rename`): Do not pass `orgId` (`TryGetOrganizationId` with fallback) to `_dataService.DeleteApiToken` / `_dataService.RenameApiToken`.
     - `Server/API/BrandingController.cs:1-103`:
       - No `[ServiceFilter(typeof(ApiAuthorizationFilter))]` on class or write actions (`Post` line 55, `Delete` line 77, `UpdateBrandingInfo` line 86).
       - No `[Authorize(Policy = OrganizationAdminRequirement.PolicyName)]` on write actions (`Post`, `Delete`, `UpdateBrandingInfo`).
       - No cross-tenant `CanAccessOrganization` check on `Post("{organizationId}")` (`line 55`) or `Delete("{organizationId}")` (`line 77`) when `organizationId` differs from the caller's own organization.
     - `Zepwire.Web/src/lib/permissions.ts:346-355`:
       - `deriveAllowedTabs` still pushes top-level `'api-keys'` (`line 347`) and `'branding'` (`line 354`) tabs to the sidebar tab list.

---

### 1.2 Existing Test Suites Inventory

#### A. `Tests/Server.Tests/` (`/Users/sam/Documents/zepwire/Tests/Server.Tests/Server.Tests.csproj`)
- **Framework & Configuration (`Server.Tests.csproj:1-51`)**:
  - TargetFramework: `net8.0`, `<EnableMSTestRunner>true</EnableMSTestRunner>`, `<OutputType>Exe</OutputType>`
  - Packages: `MSTest` `3.6.1`, `Moq` `4.18.4`, `Microsoft.EntityFrameworkCore.InMemory` `8.0.28`
  - **Custom MSBuild Test Runner Target (`Server.Tests.csproj:27-30`)**:
    ```xml
    <Target Name="RunMSTestOnVSTest" AfterTargets="VSTest">
      <Exec Command="&quot;$(TargetDir)$(TargetName)&quot; --filter FullyQualifiedName~DeviceCameOnline_MismatchedVerificationToken_RejectsRegistration" IgnoreStandardErrorWarningFormat="true" />
      <Exec Command="&quot;$(TargetDir)$(TargetName)&quot; --filter FullyQualifiedName!~DeviceCameOnline_MismatchedVerificationToken_RejectsRegistration" IgnoreStandardErrorWarningFormat="true" />
    </Target>
    ```
    Running `dotnet test Tests/Server.Tests/Server.Tests.csproj --no-restore` executes the compiled test binary in two isolated passes (1 test + 135 tests = 136 tests total).
- **Test Files in `Tests/Server.Tests/` (17 `.cs` test files + 3 support files)**:

| File Path | Lines | Scope / Coverage |
|---|---|---|
| `Tests/Server.Tests/AdversarialChallengeTests.cs` | 757 | Adversarial challenge tests for Phase 1 security hotfixes (Findings 1, 2, 3) |
| `Tests/Server.Tests/AdversarialSecurityChallengeTests.cs` | 514 | Additional adversarial security tests for `LoginController`, `SelfServiceAppsController`, `ViewerHub` |
| `Tests/Server.Tests/AgentHubTests.cs` | ~220 | SignalR `AgentHub` device registration & verification token tests |
| `Tests/Server.Tests/AlertMonitoringServiceTests.cs` | ~120 | Alert threshold & monitoring background service tests |
| `Tests/Server.Tests/AuthAndSecurityControllerTests.cs` | 98 | `LoginController.Register` (`OrganizationCount > 0` returns 403 `ForbidResult`) & `ExpiringTokenService` |
| `Tests/Server.Tests/CircuitConnectionTests.cs` | ~380 | Remote control / circuit connection tests |
| `Tests/Server.Tests/DataServiceTests.cs` | 288 | `DataService` device registration, device group permissions, alert creation, pending script runs |
| `Tests/Server.Tests/DevicesControllerTests.cs` | 96 | `DevicesController` with `OrganizationID` header scoping via mocked `IDataService` |
| `Tests/Server.Tests/FileUploadSecurityTests.cs` | 87 | `FileUploadSecurity.SanitizePathSegment`, `ValidateInstallerSignature`, `ValidateImageSignature` (PNG, JPEG, fake script rejection) |
| `Tests/Server.Tests/LoginControllerTests.cs` | 238 | `LoginController` initial setup token validation (`SetupTokenService`) & password reset |
| `Tests/Server.Tests/SavedScriptsControllerTests.cs` | ~100 | `SavedScriptsController` CRUD tests |
| `Tests/Server.Tests/ScriptResultsControllerTests.cs` | ~115 | `ScriptResultsController` export/fetch tests |
| `Tests/Server.Tests/ScriptScheduleDispatcherTests.cs` | ~125 | Scheduled script execution tests |
| `Tests/Server.Tests/ScriptingControllerTests.cs` | ~170 | `ScriptingController` execution tests |
| `Tests/Server.Tests/SelfServiceAppsControllerTests.cs` | 584 | `SelfServiceAppsController` dual-identity auth, cross-tenant 403, catalog lockdown |
| `Tests/Server.Tests/SettingsCacheTests.cs` | ~75 | `SettingsCache` tests |
| `Tests/Server.Tests/ViewerHubTests.cs` | 480 | `ViewerHub` SignalR authentication & cross-tenant device authorization |
| `Tests/Server.Tests/IoCActivator.cs`, `TestData.cs`, `Mocks/HubContextFixture.cs` | — | Shared test harness helpers (`TestData` spins up `WebApplication` with `TestingDbContext` InMemory and seeds `Org1`/`Org2`, `Org1Admin`, `Org1User`, `Org2Admin`, `Org2User`) |

- **Key Gap in `Tests/Server.Tests/`**:
  - `Tests/Server.Tests/ApiKeysControllerTests.cs` does **not** exist yet.
  - `Tests/Server.Tests/BrandingControllerTests.cs` does **not** exist yet.

#### B. `Tests/E2E.Tests/` (`/Users/sam/Documents/zepwire/Tests/E2E.Tests/E2E.Tests.csproj`)
- **Framework & Configuration (`E2E.Tests.csproj:1-38`)**:
  - TargetFramework: `net8.0`, `<EnableMSTestRunner>true</EnableMSTestRunner>`, `<OutputType>Exe</OutputType>`
  - References `../../Server/Server.csproj` and `../../Shared/Shared.csproj`
  - **Note**: `Tests/E2E.Tests/E2E.Tests.csproj` is **not** currently listed in `Zepwire.sln`, so it must be built/tested by passing its `.csproj` path directly (`dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore`).
- **Files in `Tests/E2E.Tests/`**:
  1. `Tests/E2E.Tests/E2ETestBase.cs` (291 lines):
     - Sets up in-memory `TestingDbContext` with 4 organizations (`Org1`, `Org2`, `Org3Child` with `ParentOrganizationId = Org1.ID`, `Org4External`) and 5 users (`Org1Admin` with `IsAdministrator=true, Role="MSP Administrator"`, `Org1User` with `IsAdministrator=false, Role="Support Technician"`, `Org2Admin` with `IsAdministrator=true, Role="IT Administrator"`, `Org2User` with `IsAdministrator=false, Role="Support Technician"`, `ServerAdmin` with `IsAdministrator=true, IsServerAdmin=true, Role="Server Administrator"`).
     - Provides `CreateHttpContext`, `RunAuthorizationFilterAsync`, `CreateApiKeysController`, `CreateBrandingController`, `CreateMockFormFile`, and `ValidPngBytes`.
  2. `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` (339 lines — 15 `[TestMethod]`s with `[TestCategory("Tier1")]`):
     - R1 Organization Context Resolution (5 tests: `T1_R1_GetOrganizationContext_ReturnsDefaultOrgForAdmin`, `T1_R1_GetOrganizationContext_WithValidChildHeader_ResolvesChildOrg`, `T1_R1_GetOrganizationContext_ServerAdminCanAccessAnyOrg`, `T1_R1_OrganizationEntity_PersistsCorrectMetadata`, `T1_R1_ChildOrganization_LinksToParentOrg1`).
     - R2 API Key Management (5 tests: `T1_R2_CreateApiKey_UnderDefaultOrg_PersistsWithCorrectOrgId`, `T1_R2_GetAllApiKeys_ReturnsKeysForCurrentOrg`, `T1_R2_RenameApiKey_UpdatesFriendlyName`, `T1_R2_DeleteApiKey_RemovesKeyFromDatabase`, `T1_R2_ValidateApiKey_ReturnsTrueForValidKeyAndUpdatesLastUsed`).
     - R3 Branding Management (5 tests: `T1_R3_GetBranding_WhenNoneExists_InitializesDefaultBrandingForOrg`, `T1_R3_PostBranding_WithValidPngIcon_UpdatesBrandingForOrg`, `T1_R3_DeleteBranding_RemovesCustomBrandingRecord`, `T1_R3_GetDefaultBranding_ReturnsFallbackBranding`, `T1_R3_UpdateBrandingInfo_UpdatesDefaultOrgBranding`).
  3. `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs` (377 lines — 17 `[TestMethod]`s with `[TestCategory("Tier2")]`):
     - Cross-tenant API key boundary tests (4 tests: `T2_Boundary_Org1AdminCannotReadOrg2ApiKeys_WithSpoofedHeader`, `T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2_WithSpoofedHeader`, `T2_Boundary_Org1AdminCannotRenameOrg2ApiKey`, `T2_Boundary_Org1AdminCannotDeleteOrg2ApiKey`).
     - Cross-tenant Branding isolation test (1 test: `T2_Boundary_Org1AdminCannotAffectOrg2BrandingIsolation`).
     - Non-admin RBAC enforcement via `ApiAuthorizationFilter` (7 tests: `T2_RBAC_NonAdminUser_DeniedOnGetApiKeys`, `T2_RBAC_NonAdminUser_DeniedOnCreateApiKey`, `T2_RBAC_NonAdminUser_DeniedOnDeleteApiKey`, `T2_RBAC_NonAdminUser_DeniedOnPostBranding`, `T2_RBAC_NonAdminUser_DeniedOnDeleteBranding`, `T2_RBAC_NonAdminUser_AllowedOnGetBrandingReadOnly`, `T2_RBAC_UnauthenticatedRequest_DeniedOnProtectedEndpoints`).
     - Invalid input & file upload security (5 tests: `T2_InvalidInput_BrandingUploadOversizedIcon_ReturnsBadRequest`, `T2_InvalidInput_BrandingUploadSvgFile_RejectedByExtensionCheck`, `T2_InvalidInput_BrandingUploadFakePngWithScriptBytes_RejectedBySignatureCheck`, `T2_InvalidInput_PathTraversalSegment_SanitizedOrRejected`, `T2_InvalidInput_ValidateMalformedOrNonExistentApiKey_ReturnsFalse`).
     - **Important Discrepancies in `Tier2` vs `TEST_INFRA.md:75-86`**:
       - `TEST_INFRA.md:75-76` specifies `T2_Boundary_Org1AdminCannotUpdateOrg2Branding` (`POST /api/Branding/{Org2.ID}` returning `403 Forbid`) and `T2_Boundary_Org1AdminCannotDeleteOrg2Branding` (`DELETE /api/Branding/{Org2.ID}` returning `403 Forbid`), plus `T2_InvalidInput_CreateApiKeyWithEmptyName_HandledGracefully` (`line 86`). Those 3 tests were omitted or softened in `Tier2_BoundaryAndCornerCasesTests.cs` because `BrandingController` has not yet been updated with the cross-tenant `CanAccessOrganization` check.
  4. `Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs` (202 lines — 6 `[TestMethod]`s with `[TestCategory("Tier3")]`):
     - `T3_TenantSwitch_ApiKeysScopedToActiveHeaderOrg_IsolatedBetweenOrg1AndOrg3Child` (Note: at lines 48–52, it only asserts `!tokensOrg3.Any(t => t.Name == "Org1-Key")` instead of `tokensOrg3.Any(t => t.Name == "ChildOrg3-Key")` because `ApiKeysController.GetAll` currently ignores `OrganizationID` header and returns `Org1` keys!).
     - `T3_TenantSwitch_BrandingScopedToRouteOrg_UpdatingChildDoesNotMutateParent`
     - `T3_MSP_ParentOrgAdminCanManageChildOrgApiKeysAndBranding`
     - `T3_MSP_ParentOrgAdminBlockedFromUnrelatedOrg4`
     - `T3_AuthMode_ApiKeyHeaderBlockedFromBrandingEndpoint`
     - `T3_RoleDemotion_RevokingAdminFlagImmediatelyBlocksApiAndBrandingMutations`
  5. **Missing in `Tests/E2E.Tests/`**:
     - `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs` (specified in `TEST_INFRA.md:103-108` with 3 end-to-end lifecycle tests) has **not** been created yet.

#### C. `Tests/Shared.Tests/` (`/Users/sam/Documents/zepwire/Tests/Shared.Tests/Shared.Tests.csproj`)
- Contains 4 unit test files (8 tests total):
  - `ChannelJobQueueTests.cs`, `LocalObjectStorageServiceTests.cs`, `RandomGeneratorTests.cs`, `StreamExtensionsTests.cs`.

#### D. Frontend Tests in `Zepwire.Web/` (`/Users/sam/Documents/zepwire/Zepwire.Web/package.json`)
- **Test Runner & Packages (`Zepwire.Web/package.json:11-50`)**:
  - `"scripts"`: `"dev": "vite"`, `"build": "vite build"`, `"test": "vitest run"`
  - Dependencies/DevDependencies: `vitest` `^4.1.10`, `@testing-library/react` `^16.3.2`, `@testing-library/jest-dom` `^7.0.0`, `jsdom` `^30.0.1`, `typescript` `~5.8.2`
  - Setup file: `Zepwire.Web/src/test/setup.ts` (`Zepwire.Web/vite.config.ts:15-19` configures `test: { globals: true, environment: 'jsdom', setupFiles: './src/test/setup.ts' }`).
- **Existing Frontend Test Files (2 files, 7 tests total)**:
  1. `Zepwire.Web/src/lib/permissions.test.ts` (27 lines — 3 tests):
     - Tests `resolvePermissions` and `deriveAllowedTabs` for Host Super Admin (`expect(tabs).toContain('organization')`), Tenant System Admin (`expect(tabs).not.toContain('host-admin')`), and Support Technician (`expect(tabs).not.toContain('users')`).
  2. `Zepwire.Web/src/lib/security.test.ts` (33 lines — 4 tests):
     - Tests `resolvePermissions` and `deriveAllowedTabs` for Host Super Admin, Tenant System Admin, Support Technician (`expect(tabs).not.toContain('organization')`), and L1 Technician (`expect(tabs).toEqual(['devices', 'Connect', 'remote-execution', 'scripts', 'device-map', 'alerts'])`).
- **Frontend Test Gap**:
  - Neither `permissions.test.ts` nor `security.test.ts` currently asserts that `'branding'` and `'api-keys'` are excluded from `deriveAllowedTabs` top-level sidebar tabs or that Organization sub-tab visibility is gated by admin permissions.
  - No component tests exist yet for `Sidebar.tsx` or `OrganizationView.tsx`.

---

### 1.3 Prior Teamwork Artifacts Catalog (`.agents/teamwork/`)

All prior agent folders in `/Users/sam/Documents/zepwire/.agents/teamwork/` were inspected. They fall into three distinct historical runs:

| Run / Folder Group | Purpose & Status | Relevance to Current Planning Task |
|---|---|---|
| **Run 2 Survey & Milestone 1 Design** (`explorer_survey_1..3`, `explorer_m1_1..3`, `test_writer_e2e`, `orchestrator`) | Deep-dive survey and exact code/test designs for **Branding & API Key Centralization into Organization + RBAC** | **DIRECTLY RELEVANT** — Contains complete line-by-line analysis and proposed code/tests for the exact user request in `ORIGINAL_REQUEST.md`. |
| **Run 1 Security Audit** (`orchestrator_1`, `explorer_1..3`, `worker_1..3`, `reviewer_1..3`, `challenger_1..3`, `auditor_1..2`, `victory_auditor_1`) | Verification of 11 security vulnerabilities & creation of `SECURITY_VERIFICATION_REPORT.md` + `REMEDIATION_IMPLEMENTATION_PLAN.md` | Background context on security posture (`ApiAuthorizationFilter`, `OrganizationAdminRequirement`). |
| **Run 3 Phase 1 Hotfixes** (`orchestrator_2`, `orchestrator_3`, `explorer_survey_hotfix_1..3`, `worker_m1`, `worker_verify_1..2`, `reviewer_m1_1..3`, `challenger_m1_1..2`, `auditor_m1_1`, `victory_auditor`, `.agents/teamwork/handoff.md`) | Implemented & verified Phase 1 Security Hotfixes (Findings 1, 2, 3 in `LoginController`, `SelfServiceAppsController`, `ViewerHub`) | Explains why `Tests/Server.Tests/` has 136 passing tests and why `explorer_m1_1..3` designs were never applied to the codebase (Run 2 was preempted by Run 3). |

#### Key Artifacts Directly Reusable for the Implementation Plan:
1. **Frontend Survey (`explorer_survey_1`)**:
   - `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_1/handoff.md` (255 lines) & `survey_report.md`:
   - Maps `Zepwire.Web/src/components/Sidebar.tsx` (lines 110–111 `branding` and `api-keys` items in `managementItems`), `Zepwire.Web/src/App.tsx` (lines 625–628 standalone tab branches, lines 441–444 header titles), `Zepwire.Web/src/components/OrganizationView.tsx` (lines 207–685, current single-view layout and how to add sub-tab navigation `General / Overview | Branding | API Keys` while embedding `<BrandingView />` and `<ApiKeysView />` without double padding/titles), `Zepwire.Web/src/components/BrandingView.tsx`, and `Zepwire.Web/src/components/ApiKeysView.tsx`.
2. **Backend Multi-Tenant Scoping Survey & Blueprints (`explorer_survey_2`, `explorer_m1_1`, `explorer_m1_2`)**:
   - `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/handoff.md` (297 lines): Detailed analysis of `ApiToken.OrganizationID`, `BrandingInfo.OrganizationId`, `OrganizationID` request header resolution via `Request.Headers.TryGetOrganizationId`, and `DataService.CanAccessOrganization`.
   - `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_1/handoff.md` (1,041 lines): Complete before/after implementation blueprint for `Server/API/ApiKeysController.cs`, `Server/Services/DataService.cs`, and `Server/Services/Domain/IUserDataService.cs`:
     - Moves `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and adds `[Authorize(Policy = OrganizationAdminRequirement.PolicyName)]` to `Create`, `GetAll`, `Delete`, and `Rename` (leaving `ValidateToken` accessible without admin policy or with `[AllowAnonymous]`/`ApiAuthorizationFilter` as appropriate).
     - Adds `ResolveAccessibleOrgId(out string orgId)` helper in `ApiKeysController` that reads `Request.Headers.TryGetOrganizationId(out var headerOrgId)`, validates `_dataService.CanAccessOrganization(effectiveUser.OrganizationID, headerOrgId)` (returning `403 Forbid` on cross-tenant access), and falls back to `effectiveUser.OrganizationID`.
     - Updates `DataService.GetAllApiTokens(string userId, string? organizationId = null)` to scope by `targetOrgId` rather than ignoring the `OrganizationID` header.
   - `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_2/handoff.md` (845 lines): Complete before/after implementation blueprint for `Server/API/BrandingController.cs`, `Server/Services/DataService.cs`, and `Server/Services/Domain/IOrganizationDataService.cs`:
     - Adds `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[Authorize(Policy = OrganizationAdminRequirement.PolicyName)]` to write endpoints (`Post`, `Delete`, `UpdateBrandingInfo`), keeping read endpoints (`Get`, `GetDefault`) accessible to authenticated users/agents.
     - Enforces cross-tenant authorization on `Post("{organizationId}")`, `Delete("{organizationId}")`, and `UpdateBrandingInfo`: resolves `effectiveUser`, rejects API-key-only callers (`effectiveUser == null`), checks `effectiveUser.IsAdministrator`, and verifies `effectiveUser.IsServerAdmin || _dataService.CanAccessOrganization(effectiveUser.OrganizationID, organizationId)` (returning `Forbid()` on cross-tenant attempts).
3. **RBAC & Unit Test Designs (`explorer_survey_3`, `explorer_m1_3`)**:
   - `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_3/handoff.md` (308 lines): Complete trace of backend `ApiAuthorizationFilter` (`Server/Auth/ApiAuthorizationFilter.cs:27-166`), `OrganizationAdminRequirementHandler` (`Server/Auth/OrganizationAdminRequirementHandler.cs:16-39`), `TwoFactorRequirementHandler`, and frontend `Zepwire.Web/src/lib/permissions.ts`.
   - `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_3/handoff.md` (933 lines): Ready-to-use MSTest unit test suites for:
     - `Tests/Server.Tests/ApiKeysControllerTests.cs` (15 unit tests covering org scoping, MSP child org switching, cross-tenant 403, non-admin rejection, API key caller rejection, and `ValidateToken`).
     - `Tests/Server.Tests/BrandingControllerTests.cs` (15 unit tests covering anonymous/non-admin GET allowed, non-admin write blocked, cross-tenant `Post`/`Delete` 403 blocked, MSP child org allowed, and `UpdateBrandingInfo` header scoping).

---

## 2. Logic Chain

1. **Why `git status` fails with exit code 128**:
   - Direct inspection via `ls -la /Users/sam/Documents/zepwire` and `git status` confirms the workspace was provisioned without a `.git` metadata directory. Consequently, the implementation plan's verification section and our own read-only audit must note that `git status` outputs `fatal: not a git repository` and supplement it with a filesystem modification-time (`mtime`) check to prove zero tracked files were touched during planning.
2. **Why `Tests/E2E.Tests/` exists on disk while Branding/API changes do not**:
   - Inspection of `.agents/teamwork/orchestrator/BRIEFING.md` and `.agents/teamwork/test_writer_e2e/BRIEFING.md` shows an earlier run created `PROJECT.md`, `TEST_INFRA.md`, and `Tests/E2E.Tests/{E2ETestBase,Tier1,Tier2,Tier3}.cs` and ran `explorer_m1_1..3`, but stopped before executing the M1/M2 implementation workers or creating `Tier4_RealWorldScenariosTests.cs`.
3. **Why the implementation plan needs both Backend Unit Tests (`Tests/Server.Tests`) and E2E/Frontend Tests**:
   - In `Tests/Server.Tests/`, controllers are tested via direct instantiation + `ApiAuthorizationFilter` invocation against `TestData` (InMemory EF Core `TestingDbContext`). Currently, there are **zero** unit tests for `ApiKeysController` or `BrandingController` in `Tests/Server.Tests/`.
   - In `Tests/E2E.Tests/`, `Tier2_BoundaryAndCornerCasesTests.cs` is missing the two explicit cross-tenant Branding IDOR tests (`T2_Boundary_Org1AdminCannotUpdateOrg2Branding` and `T2_Boundary_Org1AdminCannotDeleteOrg2Branding`) and `Tier3_CrossFeatureCombinationsTests.cs:48-52` has a weakened assertion on `GetAll` with `OrganizationID` header because the backend controllers were not yet updated when `test_writer_e2e` wrote those tests. Furthermore, `Tier4_RealWorldScenariosTests.cs` is still missing.
   - In `Zepwire.Web/`, Vitest is configured and runs in ~1.2s (`npm test`), making it straightforward to update `src/lib/permissions.test.ts` / `src/lib/security.test.ts` and add component/tab visibility tests for `Sidebar` and `OrganizationView`.

---

## 3. Caveats

- **No `.git` Directory**: Because `/Users/sam/Documents/zepwire/.git` is absent, git history (`git log`) and working tree diffs (`git diff`) are unavailable. Prior commit context was reconstructed from `.agents/teamwork/` handoff reports (`victory_auditor_1/handoff.md`, `orchestrator_3/handoff.md`, `explorer_m1_1..3/handoff.md`).
- **Controller Instantiation vs Pipeline Attributes in MSTest**: In both `Tests/Server.Tests/` and `Tests/E2E.Tests/`, controller actions are invoked directly in C# rather than through Kestrel HTTP middleware. While `ApiAuthorizationFilter` can be invoked directly via `OnAuthorizationAsync(filterContext)`, `[Authorize(Policy = OrganizationAdminRequirement.PolicyName)]` is evaluated by ASP.NET Core's authorization middleware unless tested via `IAuthorizationService` / `OrganizationAdminRequirementHandler` OR enforced both declaratively (via `[Authorize(Policy = OrganizationAdminRequirement.PolicyName)]` + `[ServiceFilter(typeof(ApiAuthorizationFilter))]`) and programmatically (checking `effectiveUser != null && effectiveUser.IsAdministrator` inside controller helpers). Enforcing both attribute-level policy and defense-in-depth checks inside the controller helper ensures both HTTP pipeline requests and direct controller unit/E2E tests enforce 403/401 consistently.

---

## 4. Conclusion

### Synthesized Verification Strategy for the Implementation Plan

The implementation plan (`implementation_plan.md`) should include the following four-part verification strategy:

#### 1. Backend Build & Unit Test Verification (`Server`, `Shared`, `Tests/Server.Tests`)
- **Build Command**:
  ```zsh
  dotnet build Server/Server.csproj --no-restore -v minimal
  dotnet build Tests/Server.Tests/Server.Tests.csproj --no-restore -v minimal
  ```
- **Unit Test Command**:
  ```zsh
  dotnet test Tests/Server.Tests/Server.Tests.csproj --no-restore
  ```
- **New Unit Tests to Add in `Tests/Server.Tests/`**:
  - `Tests/Server.Tests/ApiKeysControllerTests.cs` (ref: `.agents/teamwork/explorer_m1_3/handoff.md:62-475`):
    - Attribute verification (`[ServiceFilter(typeof(ApiAuthorizationFilter))]` + `[Authorize(Policy = OrganizationAdminRequirement.PolicyName)]` on `Create`, `GetAll`, `Delete`, `Rename`; `ValidateToken` exempt from `OrganizationAdminRequirement`).
    - Multi-tenant scoping via `OrganizationID` header (`GetAll`, `Create`, `Rename`, `Delete`) for own org, valid MSP child org (`Org3Child`), and cross-tenant org (`Org2` → `403 ForbidResult`).
    - Non-admin user (`IsAdministrator = false`) and API-key-only caller (`effectiveUser == null`) rejection on management actions (`401`/`403`).
  - `Tests/Server.Tests/BrandingControllerTests.cs` (ref: `.agents/teamwork/explorer_m1_3/handoff.md:480-865`):
    - Attribute verification (`[ServiceFilter(typeof(ApiAuthorizationFilter))]` + `[Authorize(Policy = OrganizationAdminRequirement.PolicyName)]` on `Post`, `Delete`, `UpdateBrandingInfo`; `Get` and `GetDefault` remain readable by non-admin/agent callers).
    - Cross-tenant IDOR protection: `Org1Admin` calling `Post(Org2.ID)` or `Delete(Org2.ID)` returns `ForbidResult`.
    - MSP parent admin (`Org1Admin`) calling `Post(Org3Child.ID)` or `Delete(Org3Child.ID)` succeeds (`OkObjectResult` / `OkResult`).
    - `UpdateBrandingInfo` respects `OrganizationID` header when accessible and returns `ForbidResult` for cross-tenant headers.

#### 2. Backend 4-Tier End-to-End Verification (`Tests/E2E.Tests`)
- **Build & Run All E2E Tiers Command**:
  ```zsh
  dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore
  ```
- **Tier-Specific Filter Commands**:
  ```zsh
  dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore --filter "TestCategory=Tier1"
  dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore --filter "TestCategory=Tier2"
  dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore --filter "TestCategory=Tier3"
  dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore --filter "TestCategory=Tier4"
  ```
- **E2E Test Updates Needed During Implementation**:
  - Update `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs` to add `T2_Boundary_Org1AdminCannotUpdateOrg2Branding` (`POST /api/Branding/{Org2.ID}` → `ForbidResult`) and `T2_Boundary_Org1AdminCannotDeleteOrg2Branding` (`DELETE /api/Branding/{Org2.ID}` → `ForbidResult`).
  - Tighten `Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs:48-52` (`T3_TenantSwitch_ApiKeysScopedToActiveHeaderOrg_IsolatedBetweenOrg1AndOrg3Child`) to assert `Assert.AreEqual(1, tokensOrg3.Count)` and `Assert.IsTrue(tokensOrg3.Any(t => t.Name == "ChildOrg3-Key"))`.
  - Create `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs` implementing the 3 lifecycle workflows from `TEST_INFRA.md:103-108` (`T4_Scenario_MspOnboardingChildTenant_ConfigureBrandingAndApiKeys_ThenSwitchContext`, `T4_Scenario_SecurityIncidentResponse_RotateCompromisedApiKeyAndVerifyRevocation`, `T4_Scenario_MultiUserOrgWorkflow_AdminConfiguresOrgBrandingAndKeys_TechReadsBrandingButCannotMutate`).

#### 3. Frontend Build & Test Verification (`Zepwire.Web`)
- **TypeScript + Vite Production Build Command**:
  ```zsh
  cd /Users/sam/Documents/zepwire/Zepwire.Web && npm run build
  ```
- **Vitest Unit/Component Test Command**:
  ```zsh
  cd /Users/sam/Documents/zepwire/Zepwire.Web && npm test
  ```
- **Frontend Test Updates Needed During Implementation**:
  - Update `Zepwire.Web/src/lib/permissions.test.ts` and `Zepwire.Web/src/lib/security.test.ts` to verify:
    - `deriveAllowedTabs` no longer returns `'branding'` or `'api-keys'` as top-level sidebar tabs for any role.
    - Admin roles (`Server Administrator`, `System Administrator`, `MSP Administrator`, `IT Administrator`) receive `'organization'` tab access, `PERMISSIONS.BRANDING_VIEW`, and `PERMISSIONS.API_KEYS_VIEW`/`CREATE`/`DELETE`.
    - Non-admin roles (`Support Technician`, `Network Engineer`, `IT Security Specialist`, `L1 Technician`) do **not** receive `'organization'`, `PERMISSIONS.BRANDING_VIEW`, or `PERMISSIONS.API_KEYS_*`.
  - Add component tests (e.g., `Zepwire.Web/src/components/OrganizationView.test.tsx` or `Sidebar.test.tsx`) verifying:
    - Top-level `Sidebar` does not render standalone `Branding` or `API` menu items.
    - `OrganizationView` renders the `General` (or `Overview`), `Branding`, and `API Keys` sub-tabs for Organization Admins, switches between sub-tabs cleanly, and passes organization scoping props (`selectedOrgId`) / headers (`OrganizationID`) to `BrandingView` and `ApiKeysView`.

---

## 5. Verification Method

To independently verify the findings in this handoff report:

1. **Verify Git State & Zero Codebase Modifications**:
   ```zsh
   git status
   ```
   *(Expected: `fatal: not a git repository (or any of the parent directories): .git`)*
   And verify no codebase files outside `.agents/teamwork/` were modified during this investigation:
   ```zsh
   python3 -c '
   import os, time
   root = "/Users/sam/Documents/zepwire"
   cutoff = time.time() - 3600
   modified = []
   for dirpath, dirnames, filenames in os.walk(root):
       dirnames[:] = [d for d in dirnames if d not in (".agents", "node_modules", "bin", "obj", ".git")]
       for f in filenames:
           p = os.path.join(dirpath, f)
           if os.path.getmtime(p) > cutoff:
               modified.append(p)
   print("Modified codebase files in last hour:", modified)
   '
   ```
2. **Verify Existing Test Suites & Prior Blueprints**:
   - Inspect `/Users/sam/Documents/zepwire/Tests/Server.Tests/Server.Tests.csproj` and `/Users/sam/Documents/zepwire/Tests/E2E.Tests/E2E.Tests.csproj`.
   - Inspect `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_1/handoff.md`, `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_2/handoff.md`, and `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_3/handoff.md`.
   - Inspect `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.test.ts` and `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/security.test.ts`.
