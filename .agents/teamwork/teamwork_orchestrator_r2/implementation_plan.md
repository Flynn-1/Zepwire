# Implementation Plan: Centralizing Branding and API Key Management Inside Organization Tab & Hardening Multi-Tenant RBAC

## 1. Executive Summary & Architecture Overview

### 1.1 Architectural Context & Problem Statement
In Zepwire's multi-tenant domain model (`Shared/Entities/Organization.cs`), the `Organization` entity serves as the root tenant anchor:
- **1-to-1 Branding Profile**: Each `Organization` owns a single `BrandingInfo` (`Shared/Entities/BrandingInfo.cs`, keyed by `OrganizationId`, with `Product`, `Icon`, `PrimaryColor`, and `SecondaryColor`).
- **1-to-Many API Tokens**: Each `Organization` owns a collection of `ApiToken` records (`Shared/Entities/ApiToken.cs`, scoped by `OrganizationID`).
- **Parent-Child MSP Hierarchy**: An MSP parent `Organization` (`IsMspOrganization = true`) can manage child client organizations (`ChildOrganizations` where `ParentOrganizationId == mspOrg.ID`).

When an authenticated user switches between workspaces in the React portal (`OrganizationView.tsx`), the frontend stores the selected `activeOrgId` in `localStorage` (`activeOrgId`), dispatches the `zepwire_org_switched` browser event, and attaches the `X-OrganizationId` HTTP header on outgoing `fetch` calls (`Zepwire.Web/src/lib/api.ts:12-34`). On the backend, `ApiAuthorizationFilter` (`Server/Auth/ApiAuthorizationFilter.cs:192-218`) intercepts the incoming `X-OrganizationId` header, verifies whether the caller is a `ServerAdmin` or an MSP parent of the requested organization (`var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId!); var isChild = targetOrgResult.IsSuccess && !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) && targetOrgResult.Value.ParentOrganizationId == userOrgId;`), and writes the validated tenant ID into `HttpContext.Request.Headers["OrganizationID"]`, which downstream controllers read via `Request.Headers.TryGetOrganizationId(out var orgId)` (`Server/Extensions/IHeaderDictionaryExtensions.cs:21-38`).

Currently, two architectural and security issues exist:
1. **Fragmented UI Entry Points (R1)**: `Branding` (`BrandingView.tsx`) and `API Keys` (`ApiKeysView.tsx`) are rendered as standalone top-level tabs in `Sidebar.tsx` (`lines 113-114`) and `App.tsx` (`lines 879-899`), disconnected from the `Organization` workspace command center (`OrganizationView.tsx`). Because `BrandingView` binds to `adminUser.organizationId` instead of `activeOrgId` and `ApiKeysView` does not re-fetch on `activeOrgId` changes, switching MSP client workspaces in `OrganizationView` leaves Branding and API Keys out of sync with the selected tenant context.
2. **Frontend & Backend RBAC / Multi-Tenant Scoping Gaps (R2)**:
   - **Frontend**: `deriveAllowedTabs()` (`Zepwire.Web/src/lib/permissions.ts:346-355`) and backend `LoginController.Me()` (`Server/API/LoginController.cs:256-276`) expose `'api-keys'` and `'branding'` as standalone top-level tabs; `AdminUser` (`Zepwire.Web/src/types.ts:93-105`) omits `isAdministrator`; `BrandingView.tsx` has zero permission hooks (`usePermissionProps`) or admin role guards; and `OrganizationView.tsx` lacks sub-tab RBAC gating.
   - **Backend**:
     - **GAP-1 (Cross-Tenant Branding IDOR)**: `BrandingController.Post` (`Server/API/BrandingController.cs:55`) and `BrandingController.Delete` (`line 93`) accept `{organizationId}` from the URL route without verifying that the authenticated caller is an administrator authorized to manage `{organizationId}`, allowing an authenticated admin of `Org1` to overwrite or reset `Org2`'s branding via route manipulation.
     - **GAP-2 (Custom Theme Colors Persistence)**: `BrandingController.Post` (`line 55`) and `DataService.UpdateBrandingInfo` (`Server/Services/DataService.cs:2249-2275`) do not accept optional `primaryColor` and `secondaryColor` parameters, even though `BrandingInfo` (`Shared/Entities/BrandingInfo.cs:20-31`) defines both `[StringLength(7)]` columns (`PrimaryColor` and `SecondaryColor`) alongside `[StringLength(25)] Product`.
     - **GAP-3 (Active Tenant Header Propagation & Unified Admin Role Check in `ApiKeysController`)**: `ApiKeysController` (`Server/API/ApiKeysController.cs:34, 51, 70, 91`) passes only `userResult.Value.Id` to `_dataService.GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, and `DeleteApiToken` without resolving the active `OrganizationID` / `X-OrganizationId` header or enforcing controller-level `PermissionResolver.IsOrganizationAdmin(user)` checks for direct controller invocations.
     - **GAP-4 (Service-Level Tenant Scoping & Role/Flag Unification)**: `IUserDataService` (`Server/Services/Domain/IUserDataService.cs:32-36`) and `DataService` (`Server/Services/DataService.cs:666-699, 780-803, 1121-1137, 2053-2075`) hard-bind `ApiToken` operations to `user.OrganizationID` instead of an explicit validated `organizationId` (breaking MSP parent management of child org keys, e.g., `Tier3_CrossFeatureCombinationsTests.T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately`). Furthermore, `ApiAuthorizationFilter` (`lines 91-97, 178-190`), `RequiresPermissionAttribute` (`lines 43-55`), and `LoginController.Me()` (`lines 229-236`) fall back to `"Support Technician"` when `user.UserOptions?.Role` is null/empty even if `user.IsAdministrator == true`, whereas controller checks using only boolean flags miss users whose admin role is set via `user.UserOptions.Role = "IT Administrator"`. Centralizing `PermissionResolver.IsOrganizationAdmin(user)` and `PermissionResolver.ResolveEffectiveRole(user)` in `Server/Auth/PermissionResolver.cs` eliminates this split.

---

### 1.2 Complete File Inventory Table

#### A. Existing Files to Modify (17 Files — Verified on Disk)

| # | Relative Path | Absolute Path | Verified Lines | Summary of Planned Modifications |
|---|---|---|---|---|
| 1 | `Zepwire.Web/src/components/Sidebar.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/Sidebar.tsx` | `18-19, 103-123` (total `425`) | Remove top-level `branding` (`line 113`) and `api-keys` (`line 114`) items from `navItems` array and remove unused `Key`, `Paintbrush` imports. |
| 2 | `Zepwire.Web/src/App.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/App.tsx` | `49-60, 128-136, 167-180, 615-623, 879-899` (total `1174`) | Remove standalone `case 'branding':` (`lines 895-896`) and `case 'api-keys':` (`lines 897-898`) in `renderTabContent()` and unused lazy imports (`lines 57, 60`); add `orgInitialSubTab` state; normalize `'branding'` and `'api-keys'` synchronously in `useState` initializer (`lines 128-130`, reading `'zepwire_current_tab'`) and at top of `renderTabContent()` (`lines 615-621`) before `allowedTabs.includes(effectiveTab)` check so `<ForbiddenView onReturnToDashboard={() => setCurrentTab('dashboard')} />` never flashes. |
| 3 | `Zepwire.Web/src/components/OrganizationView.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/OrganizationView.tsx` | `12-19, 86-161, 499-1387` (total `1387`) | Add `export type OrgSubTab = 'general' \| 'members' \| 'branding' \| 'api-keys'`, `initialSubTab?: OrgSubTab` prop, sub-tab navigation bar below the MSP Client Workspaces Command Center, RBAC tab visibility guards via `usePermission(PERMISSIONS.*)` and `isOrganizationAdmin(adminUser)`, fix line 764 `value={activeOrgId}` (from `value={adminUser.organizationId}`), and embed `<BrandingView>` and `<ApiKeysView>`. |
| 4 | `Zepwire.Web/src/components/BrandingView.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/BrandingView.tsx` | `1-221` (total `221`) | Preserve `export default function BrandingView`; add optional `activeOrgId?: string` prop; synchronize `activeOrgId` prop and `zepwire_org_switched` event with `loadBranding(targetOrgId)`; gate form controls and buttons with `isOrganizationAdmin(adminUser)` and `usePermissionProps(PERMISSIONS.BRANDING_VIEW)`. |
| 5 | `Zepwire.Web/src/components/ApiKeysView.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx` | `1-390` (total `390`) | Preserve `export default function ApiKeysView`; add optional `adminUser?: AdminUser \| null` and `activeOrgId?: string` props; re-run `fetchKeys(effectiveOrgId)` and clear `setCreatedSecret(null)` when `activeOrgId` or `zepwire_org_switched` changes; gate Create, Rename, and Delete controls with `isOrganizationAdmin(adminUser)` and `usePermissionProps`. |
| 6 | `Zepwire.Web/src/lib/permissions.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts` | `48-60, 140-183, 316-366` (total `367`) | Remove `'api-keys'` (`line 347`) and `'branding'` (`line 354`) from `deriveAllowedTabs()`; map `BRANDING_VIEW` / `API_KEYS_VIEW` to `'organization'` tab eligibility; add `export function isOrganizationAdmin(user)`. |
| 7 | `Zepwire.Web/src/lib/api.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/api.ts` | `12-34, 295-317, 1132-1180` (total `2242`) | Map `isAdministrator: !!(data.isAdministrator ?? data.IsAdministrator)` in `getMe()` (`lines 303-316`) while preserving `allowedTabs`, `allowedPermissions`, and `messageOfTheDay`; add optional `orgId?: string` parameter to `getBranding`, `updateBranding`, `resetBranding`, `getApiKeys`, `createApiKey`, `renameApiKey`, and `deleteApiKey` to attach explicit `'X-OrganizationId': orgId` header. |
| 8 | `Zepwire.Web/src/types.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/types.ts` | `93-106` (total `225`) | Add `isAdministrator?: boolean;` to `AdminUser` interface (`lines 93-106`). |
| 9 | `Server/Auth/PermissionResolver.cs` | `/Users/sam/Documents/zepwire/Server/Auth/PermissionResolver.cs` | `1-154` (total `154`) | Add `IsOrganizationAdmin(ZepwireUser? user)` and `ResolveEffectiveRole(ZepwireUser? user)` so boolean flags (`IsServerAdmin`, `IsRootServerAdmin`, `IsAdministrator`) and role strings (`UserOptions.Role`) are evaluated consistently everywhere. |
| 10 | `Server/Auth/ApiAuthorizationFilter.cs` | `/Users/sam/Documents/zepwire/Server/Auth/ApiAuthorizationFilter.cs` | `76, 105, 116, 124, 144` (total `339`) | Replace `userResult.Value.IsAdministrator` at lines `76, 105, 116, 144` with `PermissionResolver.IsOrganizationAdmin(userResult.Value)` and replace `var role = userResult.Value.UserOptions?.Role ?? "Support Technician";` at line `124` with `var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);`. |
| 11 | `Server/Auth/RequiresPermissionAttribute.cs` | `/Users/sam/Documents/zepwire/Server/Auth/RequiresPermissionAttribute.cs` | `43-65` (total `91`) | Replace manual `user.UserOptions?.Role` fallback with `PermissionResolver.ResolveEffectiveRole(user)`. |
| 12 | `Server/API/LoginController.cs` | `/Users/sam/Documents/zepwire/Server/API/LoginController.cs` | `221-296` (total `812`) | In `Me()` (`/api/Login/Me`), use `PermissionResolver.ResolveEffectiveRole(userResult.Value)`, map `"api-keys"`/`"api-keys:view"` and `"branding"`/`"branding:view"` in `resolvedPermissions` to `tabSet.Add("organization")` instead of standalone `"api-keys"`/`"branding"`, remove `"api-keys"` and `"branding"` from fallback `allowedTabs`, and include `IsAdministrator = userResult.Value.IsAdministrator` in the response payload. |
| 13 | `Server/API/BrandingController.cs` | `/Users/sam/Documents/zepwire/Server/API/BrandingController.cs` | `1-103` (total `103`) | Enforce authenticated user resolution and `AuthorizeOrganizationBrandingAdminAsync(safeOrgId)` using `PermissionResolver.IsOrganizationAdmin(user)` and `_dataService.GetOrganizationById(safeOrgId)` in `Post` (`line 55`) and `Delete` (`line 93`); preserve existing `1_024_000` (`"File size must be under 1 MB."`), `allowedImageExts`, and `FileUploadSecurity.ValidateImageSignature` (`"Uploaded file content does not match the image signature."`) checks; add optional `[FromForm] string? primaryColor = null, [FromForm] string? secondaryColor = null` on `Post`. |
| 14 | `Server/API/ApiKeysController.cs` | `/Users/sam/Documents/zepwire/Server/API/ApiKeysController.cs` | `1-103` (total `103`) | Enforce `if (!PermissionResolver.IsOrganizationAdmin(user)) return Forbid();` across `GetAll`, `Create`, `Rename`, and `Delete`; add `ResolveTargetOrganizationIdAsync(user)` using `_dataService.GetOrganizationById(requestedOrgId)`; pass `targetOrgId` to `_dataService.*ApiToken*` methods; preserve `return Ok(apiTokens);` (`IEnumerable<ApiToken>`), `PasswordHasher<string>`, and `return Ok(new { Message = ... });` (`OkObjectResult`). |
| 15 | `Server/Services/Domain/IUserDataService.cs` | `/Users/sam/Documents/zepwire/Server/Services/Domain/IUserDataService.cs` | `32-36` (total `39`) | Add optional `string? organizationId = null` to `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, and `RenameApiToken` (`RenameApiToken` already returns `Task<Result>`). |
| 16 | `Server/Services/Domain/IOrganizationDataService.cs` | `/Users/sam/Documents/zepwire/Server/Services/Domain/IOrganizationDataService.cs` | `29` (total `34`) | Add optional `string? primaryColor = null, string? secondaryColor = null` parameters to `UpdateBrandingInfo`. |
| 17 | `Server/Services/DataService.cs` | `/Users/sam/Documents/zepwire/Server/Services/DataService.cs` | `666-699, 780-803, 1121-1137, 2053-2075, 2249-2275` (total `2816`) | Update `CreateApiToken`, `DeleteApiToken`, `RenameApiToken`, and `GetAllApiTokens` to support lookup by `x.UserName == userName \|\| x.Id == userName` and scope by validated `targetOrgId = !string.IsNullOrWhiteSpace(organizationId) ? organizationId : user.OrganizationID`; update `UpdateBrandingInfo` (`lines 2249-2275`) to persist trimmed `Product` (`<= 25` chars), `PrimaryColor` (`<= 7` chars), and `SecondaryColor` (`<= 7` chars). |

#### B. Existing Test Files to Modify / Verify (5 Files — Verified on Disk)

| # | Relative Path | Absolute Path | Verified Lines | Summary of Planned Updates |
|---|---|---|---|---|
| 1 | `Zepwire.Web/src/lib/permissions.test.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.test.ts` | `1-27` (total `27`) | Add assertions that `deriveAllowedTabs()` never contains `'branding'` or `'api-keys'` for any role or super-admin, and unit-test `isOrganizationAdmin()`. |
| 2 | `Zepwire.Web/src/lib/security.test.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/security.test.ts` | `1-33` (total `33`) | Add security gate assertions verifying standalone `'branding'` and `'api-keys'` tabs cannot be derived even with full permission sets, and non-admin roles fail `isOrganizationAdmin()`. |
| 3 | `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` | `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` | `1-339` (total `339`) | Verify all 14 existing Tier 1 tests pass unchanged; add test coverage for optional `primaryColor` and `secondaryColor` persistence on `BrandingController.Post`. |
| 4 | `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs` | `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs` | `1-377` (total `377`) | Add direct controller-level cross-tenant IDOR rejection tests (`Org1Admin` attempting `BrandingController.Post(Org2.ID)` and `BrandingController.Delete(Org2.ID)` -> `ForbidResult`) and verify `Rename` cross-tenant returns `BadRequestObjectResult`. |
| 5 | `Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs` | `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs` | `1-202` (total `202`) | Verify `T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately` (`lines 19-52`) passes with `Org3Child-Key` returned on child workspace switch, plus MSP parent-to-child key creation/deletion tests. |

#### C. Existing Reference Files (Unmodified — Verified on Disk)

| Relative Path | Absolute Path | Role in Architecture |
|---|---|---|
| `Shared/Entities/Organization.cs` | `/Users/sam/Documents/zepwire/Shared/Entities/Organization.cs` | Multi-tenant root entity (`ID`, `ParentOrganizationId`, `IsMspOrganization`, `BrandingInfo`, `ApiTokens`). |
| `Shared/Entities/BrandingInfo.cs` | `/Users/sam/Documents/zepwire/Shared/Entities/BrandingInfo.cs` | Tenant branding entity (`OrganizationId`, `[StringLength(25)] Product`, `Icon`, `[StringLength(7)] PrimaryColor`, `[StringLength(7)] SecondaryColor`). |
| `Shared/Entities/ApiToken.cs` | `/Users/sam/Documents/zepwire/Shared/Entities/ApiToken.cs` | Tenant API key entity (`ID`, `Name`, `Secret`, `OrganizationID`, `LastUsed`). |
| `Shared/Entities/ZepwireUser.cs` | `/Users/sam/Documents/zepwire/Shared/Entities/ZepwireUser.cs` | User entity (`Id`, `UserName`, `OrganizationID`, `IsAdministrator`, `IsServerAdmin`, `IsRootServerAdmin`, `UserOptions`). |
| `Server/Services/FileUploadSecurity.cs` | `/Users/sam/Documents/zepwire/Server/Services/FileUploadSecurity.cs` | `ValidateImageSignature(Stream, string)` and `SanitizePathSegment(string)` helpers used by `BrandingController`. |
| `Server/Auth/OrganizationAdminRequirement.cs` | `/Users/sam/Documents/zepwire/Server/Auth/OrganizationAdminRequirement.cs` | Policy requirement marker (`PolicyName = "OrganizationAdminPolicy"`). |
| `Server/Auth/OrganizationAdminRequirementHandler.cs` | `/Users/sam/Documents/zepwire/Server/Auth/OrganizationAdminRequirementHandler.cs` | Policy handler checking `dbUser.IsServerAdmin \|\| dbUser.IsAdministrator` or role in `Server/System/MSP/IT Administrator`. |
| `Server/Models/RolePermissionConfig.cs` | `/Users/sam/Documents/zepwire/Server/Models/RolePermissionConfig.cs` | Canonical backend role-to-permission dictionary (`GetDefault()`). |
| `Server/Extensions/IHeaderDictionaryExtensions.cs` | `/Users/sam/Documents/zepwire/Server/Extensions/IHeaderDictionaryExtensions.cs` | `TryGetOrganizationId` helper checking `OrganizationID` then `X-OrganizationId`. |
| `Zepwire.Web/src/hooks/usePermission.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/hooks/usePermission.ts` | React hooks `usePermission(permission: string): boolean` and `usePermissionProps(permission: string): { allowed: boolean; disabledProps: ... }` for UI element gating. |
| `Tests/E2E.Tests/E2ETestBase.cs` | `/Users/sam/Documents/zepwire/Tests/E2E.Tests/E2ETestBase.cs` | Base test harness seeding `Org1`, `Org2`, `Org3Child`, `Org4External` and `Org1Admin`, `Org1User`, `Org2Admin`, `Org2User`, `ServerAdmin`. |

#### D. New Files to Create During Implementation (`[NEW FILE]`)

| # | Relative Path | Absolute Path | Status | Purpose |
|---|---|---|---|---|
| 1 | `Tests/Server.Tests/ApiKeysControllerTests.cs` | `/Users/sam/Documents/zepwire/Tests/Server.Tests/ApiKeysControllerTests.cs` | `[NEW FILE]` | Dedicated MSTest unit tests for `ApiKeysController` covering admin RBAC checks, `X-OrganizationId` / `OrganizationID` scoping, MSP child org key management, cross-tenant rename/delete denial, and non-admin `ForbidResult`. |
| 2 | `Tests/Server.Tests/BrandingControllerTests.cs` | `/Users/sam/Documents/zepwire/Tests/Server.Tests/BrandingControllerTests.cs` | `[NEW FILE]` | Dedicated MSTest unit tests for `BrandingController` covering anonymous `GET`, admin RBAC checks, cross-tenant `POST`/`DELETE` `ForbidResult`, MSP child org branding updates, file signature/size validation, and optional `primaryColor`/`secondaryColor`. |
| 3 | `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs` | `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs` | `[NEW FILE]` | End-to-end multi-step lifecycle journeys (MSP workspace switching across Branding + API Keys, key lifecycle under child workspace, privilege demotion mid-workflow, and cross-tenant attack rejection). |
| 4 | `Zepwire.Web/src/components/OrganizationView.test.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/OrganizationView.test.tsx` | `[NEW FILE]` | Vitest + React Testing Library component tests verifying sub-tab navigation (`general`, `members`, `branding`, `api-keys`), `initialSubTab` deep-linking, RBAC hiding/disabling of `branding` and `api-keys` sub-tabs for non-admins, and `activeOrgId` propagation to embedded `BrandingView` and `ApiKeysView`. |
| 5 | `TEST_READY.md` | `/Users/sam/Documents/zepwire/TEST_READY.md` | `[NEW FILE]` | Test readiness attestation documenting all Tier 1–4 backend, unit, and frontend Vitest verification results. |

---

## 2. Requirement R1 Plan — Moving Branding and API Tabs Inside the Organization Tab (Frontend Centralization)

### 2.1 `Zepwire.Web/src/components/Sidebar.tsx` (`lines 18-19, 103-123`)
**Objective**: Remove `Branding` and `API Keys` from the top-level sidebar navigation so they can only be accessed inside the `Organization` tab.

1. **Lines 18–19**: Remove unused `Key` and `Paintbrush` icon imports from `'lucide-react'`.
2. **Lines 103–123**: Remove `{ id: 'branding', label: 'Branding', icon: Paintbrush },` (`line 113`) and `{ id: 'api-keys', label: 'API Keys', icon: Key },` (`line 114`) from `navItems`, keeping all other existing sidebar items untouched.

**Exact Modification (`Zepwire.Web/src/components/Sidebar.tsx:103-123`)**:
```tsx
// BEFORE (lines 103-123):
  const navItems = [
    { id: 'dashboard', label: 'Dashboard', icon: Home },
    { id: 'inventory', label: 'Devices', icon: Monitor },
    { id: 'groups', label: 'Device Groups', icon: Folder },
    { id: 'scripts', label: 'Scripts & Automation', icon: Terminal },
    { id: 'remote-control', label: 'Remote Control', icon: Share2 },
    { id: 'deploy', label: 'Deploy Agents', icon: Globe },
    { id: 'downloads', label: 'Downloads', icon: Download },
    { id: 'user-management', label: 'Users & Roles', icon: Users },
    { id: 'organization', label: 'Organization', icon: Briefcase },
    { id: 'branding', label: 'Branding', icon: Paintbrush },
    { id: 'api-keys', label: 'API Keys', icon: Key },
    { id: 'webhooks', label: 'Webhooks', icon: Webhook },
    { id: 'remediation', label: 'Remediation', icon: ShieldAlert },
    { id: 'patching', label: 'Patch Management', icon: Sparkles },
    { id: 'self-service-apps', label: 'Self-Service Apps', icon: Package },
    { id: 'audit-logs', label: 'Audit Logs', icon: FileText },
    { id: 'server-tenants', label: 'MSP Tenants', icon: Building2, adminOnly: true },
    { id: 'server-logs', label: 'Server Logs', icon: Activity, adminOnly: true },
    { id: 'server-config', label: 'Server Config', icon: Settings, adminOnly: true },
  ];

// AFTER:
  const navItems = [
    { id: 'dashboard', label: 'Dashboard', icon: Home },
    { id: 'inventory', label: 'Devices', icon: Monitor },
    { id: 'groups', label: 'Device Groups', icon: Folder },
    { id: 'scripts', label: 'Scripts & Automation', icon: Terminal },
    { id: 'remote-control', label: 'Remote Control', icon: Share2 },
    { id: 'deploy', label: 'Deploy Agents', icon: Globe },
    { id: 'downloads', label: 'Downloads', icon: Download },
    { id: 'user-management', label: 'Users & Roles', icon: Users },
    { id: 'organization', label: 'Organization', icon: Briefcase },
    { id: 'webhooks', label: 'Webhooks', icon: Webhook },
    { id: 'remediation', label: 'Remediation', icon: ShieldAlert },
    { id: 'patching', label: 'Patch Management', icon: Sparkles },
    { id: 'self-service-apps', label: 'Self-Service Apps', icon: Package },
    { id: 'audit-logs', label: 'Audit Logs', icon: FileText },
    { id: 'server-tenants', label: 'MSP Tenants', icon: Building2, adminOnly: true },
    { id: 'server-logs', label: 'Server Logs', icon: Activity, adminOnly: true },
    { id: 'server-config', label: 'Server Config', icon: Settings, adminOnly: true },
  ];
```

---

### 2.2 `Zepwire.Web/src/App.tsx` (`lines 49-60, 128-136, 167-180, 615-621, 879-898`)
**Objective**: Eliminate standalone `<BrandingView />` and `<ApiKeysView />` lazy imports and `switch (currentTab)` cases in `App.tsx`, add `orgInitialSubTab` state, and normalize any legacy `'branding'` or `'api-keys'` tab state or URL hash synchronously before the `!allowedTabs.includes(...)` check so `<ForbiddenView />` never flashes.

1. **Lines 49–60**: Remove unused lazy imports `const ApiKeysView = lazy(() => import('./components/ApiKeysView'));` (`line 57`) and `const BrandingView = lazy(() => import('./components/BrandingView'));` (`line 60`), and import `type { OrgSubTab } from './components/OrganizationView';`.
```tsx
// BEFORE (lines 49, 57, 60):
const OrganizationView = lazy(() => import('./components/OrganizationView'));
...
const ApiKeysView = lazy(() => import('./components/ApiKeysView'));
...
const BrandingView = lazy(() => import('./components/BrandingView'));

// AFTER:
import type { OrgSubTab } from './components/OrganizationView';
const OrganizationView = lazy(() => import('./components/OrganizationView'));
// (ApiKeysView and BrandingView lazy imports at lines 57 and 60 removed — now rendered inside OrganizationView)
```

2. **Lines 128–136**: Initialize `orgInitialSubTab` and normalize `'branding'` / `'api-keys'` synchronously in the `currentTab` `useState` initializer (reading `'zepwire_current_tab'`):
```tsx
// BEFORE (lines 128-136):
  const [currentTab, setCurrentTab] = useState<string>(() => {
    return localStorage.getItem('zepwire_current_tab') || 'dashboard';
  });

  useEffect(() => {
    localStorage.setItem('zepwire_current_tab', currentTab);
  }, [currentTab]);

// AFTER:
  const [orgInitialSubTab, setOrgInitialSubTab] = useState<OrgSubTab>(() => {
    const saved = localStorage.getItem('zepwire_current_tab');
    const hash = window.location.hash.replace(/^#\/?/, '').toLowerCase();
    if (saved === 'branding' || hash === 'branding') return 'branding';
    if (saved === 'api-keys' || hash === 'api-keys') return 'api-keys';
    return 'general';
  });

  const [currentTab, setCurrentTab] = useState<string>(() => {
    const saved = localStorage.getItem('zepwire_current_tab') || 'dashboard';
    if (saved === 'branding' || saved === 'api-keys') {
      localStorage.setItem('zepwire_current_tab', 'organization');
      return 'organization';
    }
    return saved;
  });

  useEffect(() => {
    localStorage.setItem('zepwire_current_tab', currentTab);
  }, [currentTab]);
```

3. **Legacy Route / Hash & Tab Redirection Effect (insert after line 179)**:
```tsx
  useEffect(() => {
    const hash = window.location.hash.replace(/^#\/?/, '').toLowerCase();
    const path = window.location.pathname.replace(/^\/+/, '').toLowerCase();
    if (currentTab === 'branding' || hash === 'branding' || path === 'branding') {
      setOrgInitialSubTab('branding');
      setCurrentTab('organization');
      localStorage.setItem('zepwire_current_tab', 'organization');
      if (window.location.hash) window.history.replaceState(null, '', '#/organization');
    } else if (currentTab === 'api-keys' || hash === 'api-keys' || path === 'api-keys') {
      setOrgInitialSubTab('api-keys');
      setCurrentTab('organization');
      localStorage.setItem('zepwire_current_tab', 'organization');
      if (window.location.hash) window.history.replaceState(null, '', '#/organization');
    }
  }, [currentTab]);
```

4. **Lines 615–621 (`renderTabContent()` Normalization Before `allowedTabs` Guard)**:
   - Normalize `effectiveTab` at the very start of `renderTabContent()` so `'branding'` and `'api-keys'` map to `'organization'` before `if (!allowedTabs.includes(effectiveTab))` runs:
```tsx
// BEFORE (lines 615-621):
    const alwaysAllowed = ['dashboard', 'downloads', 'about'];
    if (loggedInUser && isPermissionsLoaded && !alwaysAllowed.includes(currentTab)) {
      if (!allowedTabs.includes(currentTab)) {
        return <ForbiddenView onReturnToDashboard={() => setCurrentTab('dashboard')} />;
      }
    }

// AFTER:
    const effectiveTab =
      currentTab === 'branding' || currentTab === 'api-keys' ? 'organization' : currentTab;
    const alwaysAllowed = ['dashboard', 'downloads', 'about'];
    if (loggedInUser && isPermissionsLoaded && !alwaysAllowed.includes(effectiveTab)) {
      if (!allowedTabs.includes(effectiveTab)) {
        return <ForbiddenView onReturnToDashboard={() => setCurrentTab('dashboard')} />;
      }
    }
```

5. **Lines 879–898 (`switch (effectiveTab)` in `renderTabContent()`)**:
   - Pass `initialSubTab={orgInitialSubTab}` to `<OrganizationView adminUser={loggedInUser} initialSubTab={orgInitialSubTab} />` and remove `case 'branding':` (`lines 895-896`) and `case 'api-keys':` (`lines 897-898`):
```tsx
// BEFORE (lines 879-898):
      case 'organization':
        return <OrganizationView adminUser={loggedInUser} />;
      ...
      case 'branding':
        return <BrandingView adminUser={loggedInUser} />;
      case 'api-keys':
        return <ApiKeysView />;

// AFTER:
      case 'organization':
        return <OrganizationView adminUser={loggedInUser} initialSubTab={orgInitialSubTab} />;
      // (case 'branding' and case 'api-keys' removed — now rendered exclusively inside OrganizationView)
```

---

### 2.3 `Zepwire.Web/src/components/OrganizationView.tsx` (`lines 12-19, 86-161, 499-1387`)
**Objective**: Make `OrganizationView` the single command center for Organization Settings, Members & Invitations, Branding, and API Keys, keeping the MSP Client Workspaces Command Center persistently above the sub-tab bar so workspace switching immediately updates all sub-tabs.

1. **Imports & Component Signature (`lines 1-20`)**:
   - Import `Paintbrush` and `Key` along with existing Lucide icons (`Building`, `Users`, `Shield`, etc.).
   - Use **default imports** matching the default exports of `BrandingView.tsx` and `ApiKeysView.tsx`, and import `usePermission` from `../hooks/usePermission`:
     ```tsx
     import BrandingView from './BrandingView';
     import ApiKeysView from './ApiKeysView';
     import { usePermission, usePermissionProps } from '../hooks/usePermission';
     import { PERMISSIONS, isOrganizationAdmin } from '../lib/permissions';
     ```
   - Export the sub-tab union type and update `OrganizationView` signature (`line 12`):
```tsx
export type OrgSubTab = 'general' | 'members' | 'branding' | 'api-keys';

export default function OrganizationView({
  adminUser,
  initialSubTab = 'general',
}: {
  adminUser: AdminUser;
  initialSubTab?: OrgSubTab;
}) {
```
2. **State & Permission Resolution (`lines 13-30`)**:
   - Keep `const [activeOrgId, setActiveOrgId] = useState<string>(() => localStorage.getItem('activeOrgId') || adminUser.organizationId);`.
   - Add `const [activeSubTab, setActiveSubTab] = useState<OrgSubTab>(initialSubTab);`.
   - Compute sub-tab RBAC flags using `usePermission(permission: string): boolean` (`Zepwire.Web/src/hooks/usePermission.ts:11`) and `isOrganizationAdmin(adminUser)`:
```tsx
  const hasBrandingPerm = usePermission(PERMISSIONS.BRANDING_VIEW);
  const hasApiKeysPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);
  const isOrgAdmin = isOrganizationAdmin(adminUser);
  const canAccessBranding = isOrgAdmin && hasBrandingPerm;
  const canAccessApiKeys = isOrgAdmin && hasApiKeysPerm;

  useEffect(() => {
    if (initialSubTab === 'branding' && !canAccessBranding) {
      setActiveSubTab('general');
    } else if (initialSubTab === 'api-keys' && !canAccessApiKeys) {
      setActiveSubTab('general');
    } else if (initialSubTab) {
      setActiveSubTab(initialSubTab);
    }
  }, [initialSubTab, canAccessBranding, canAccessApiKeys]);
```
3. **Layout Structure (`lines 499-1386`)**:
   - **Top Header (`lines 500-519`)**: Keep as-is (`Organization Management` header + active workspace badge).
   - **MSP Client Workspaces Command Center (`lines 521-620`)**: Keep **above** the sub-tab bar so MSP admins can switch `activeOrgId` (`handleSwitchWorkspace` at `lines 157-161`) from any sub-tab (`general`, `members`, `branding`, or `api-keys`) and see the active workspace indicator at all times.
   - **Sub-Tab Navigation Bar (insert after MSP Command Center / modals, before Row 1 at line 737)**:
```tsx
      {/* Organization Sub-Tab Navigation Bar */}
      <div
        role="tablist"
        aria-label="Organization sections"
        className="flex flex-wrap items-center gap-2 border-b border-gray-200 dark:border-zinc-800 pb-3"
      >
        <button
          role="tab"
          aria-selected={activeSubTab === 'general'}
          data-testid="org-subtab-general"
          onClick={() => setActiveSubTab('general')}
          className={`flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-semibold transition-all ${
            activeSubTab === 'general'
              ? 'bg-indigo-600 text-white shadow-sm'
              : 'text-gray-600 dark:text-zinc-400 hover:bg-gray-100 dark:hover:bg-zinc-800/60'
          }`}
        >
          <Building className="w-4 h-4" />
          General & Policies
        </button>

        <button
          role="tab"
          aria-selected={activeSubTab === 'members'}
          data-testid="org-subtab-members"
          onClick={() => setActiveSubTab('members')}
          className={`flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-semibold transition-all ${
            activeSubTab === 'members'
              ? 'bg-indigo-600 text-white shadow-sm'
              : 'text-gray-600 dark:text-zinc-400 hover:bg-gray-100 dark:hover:bg-zinc-800/60'
          }`}
        >
          <Users className="w-4 h-4" />
          Members & Invitations
        </button>

        {canAccessBranding && (
          <button
            role="tab"
            aria-selected={activeSubTab === 'branding'}
            data-testid="org-subtab-branding"
            onClick={() => setActiveSubTab('branding')}
            className={`flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-semibold transition-all ${
              activeSubTab === 'branding'
                ? 'bg-indigo-600 text-white shadow-sm'
                : 'text-gray-600 dark:text-zinc-400 hover:bg-gray-100 dark:hover:bg-zinc-800/60'
            }`}
          >
            <Paintbrush className="w-4 h-4" />
            Branding
          </button>
        )}

        {canAccessApiKeys && (
          <button
            role="tab"
            aria-selected={activeSubTab === 'api-keys'}
            data-testid="org-subtab-api-keys"
            onClick={() => setActiveSubTab('api-keys')}
            className={`flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-semibold transition-all ${
              activeSubTab === 'api-keys'
                ? 'bg-indigo-600 text-white shadow-sm'
                : 'text-gray-600 dark:text-zinc-400 hover:bg-gray-100 dark:hover:bg-zinc-800/60'
            }`}
          >
            <Key className="w-4 h-4" />
            API Keys
          </button>
        )}
      </div>
```
   - **Sub-Tab Content Panels**:
     - `activeSubTab === 'general'`: Renders the Organization Details & Agent Fleet Updates card (`lines 737-885`), Org Security & Agent Config card (`lines 887-1021`), and Org Network & Policy Lists card (`lines 1160-1200`).
       - **Important Bug Fix at `line 764`**: Change `value={adminUser.organizationId}` to `value={activeOrgId}` on the read-only Organization ID input so switching MSP client workspaces displays the currently active workspace ID rather than only the parent org ID.
     - `activeSubTab === 'members'`: Renders the Users card (`lines 1024-1158`) and Invitations card (`lines 1202-1307`).
     - `activeSubTab === 'branding' && canAccessBranding`: Renders `<BrandingView adminUser={adminUser} activeOrgId={activeOrgId} />`.
     - `activeSubTab === 'api-keys' && canAccessApiKeys`: Renders `<ApiKeysView adminUser={adminUser} activeOrgId={activeOrgId} />`.

---

### 2.4 `Zepwire.Web/src/components/BrandingView.tsx` (`lines 15-111, 122-221`)
**Objective**: Preserve `export default function BrandingView` and all existing state variables (`activeOrgId`, `setActiveOrgId`, `productName`, `setProductName`, `currentIcon`, `setCurrentIcon`, `newIconFile`, `setNewIconFile`, `loading`, `setLoading`, `saving`, `setSaving`, `message`, `setMessage`, `loadBranding`), accept an optional `activeOrgId?: string` prop from `OrganizationView`, and gate form inputs and action buttons using `usePermissionProps(PERMISSIONS.BRANDING_VIEW)` and `isOrganizationAdmin(adminUser)`.

1. **Props, State Sync & Permission Hook (`lines 15-55`)**:
```tsx
interface BrandingViewProps {
  adminUser: AdminUser;
  activeOrgId?: string;
}

export default function BrandingView({ adminUser, activeOrgId: propActiveOrgId }: BrandingViewProps) {
  const [activeOrgId, setActiveOrgId] = useState<string>(
    () => propActiveOrgId || localStorage.getItem('activeOrgId') || adminUser.organizationId
  );
  const { allowed: hasBrandingView, disabledProps: brandingDisabledProps } =
    usePermissionProps(PERMISSIONS.BRANDING_VIEW);
  const canManageBranding = isOrganizationAdmin(adminUser) && hasBrandingView;

  useEffect(() => {
    if (propActiveOrgId && propActiveOrgId !== activeOrgId) {
      setActiveOrgId(propActiveOrgId);
    }
  }, [propActiveOrgId]);
```
2. **Preserve Existing `loadBranding`, `handleSubmit`, and `handleReset` (`lines 36-111`)**:
   - Keep `loadBranding()`, `handleSubmit()`, and `handleReset()` using `activeOrgId`, `loading`/`setLoading`, `saving`/`setSaving`, `currentIcon`/`setCurrentIcon`, `newIconFile`/`setNewIconFile`, and `message`/`setMessage`.
   - Gate the Product Name `<input>`, Icon file `<input>`, `Reset to Default` `<button>` (`lines 170-177`), and `Save Configuration` `<button>` (`lines 178-184`) with `disabled={!canManageBranding || saving}` and `{...brandingDisabledProps}`.

---

### 2.5 `Zepwire.Web/src/components/ApiKeysView.tsx` (`lines 22-117, 220-390`)
**Objective**: Preserve `export default function ApiKeysView` and all existing state variables (`keys`, `loading`, `newKeyName`, `creating`, `createdSecret`, `setCreatedSecret`, `copied`, `renamingKeyId`, `renameValue`, `deleteTargetId`, `fetchKeys`), accept optional `adminUser?: AdminUser | null` and `activeOrgId?: string` props from `OrganizationView`, re-fetch keys and clear `createdSecret` when `activeOrgId` changes, and gate Create, Rename, and Delete controls with `isOrganizationAdmin(adminUser)` and `usePermissionProps`.

1. **Props, Permission Hooks & Active Organization Sync (`lines 22-66`)**:
```tsx
interface ApiKeysViewProps {
  adminUser?: AdminUser | null;
  activeOrgId?: string;
}

export default function ApiKeysView({ adminUser, activeOrgId }: ApiKeysViewProps = {}) {
  const { allowed: canCreateKeys, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
  const { allowed: canDeleteKeys, disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);
  const isOrgAdmin = adminUser ? isOrganizationAdmin(adminUser) : true;

  const effectiveOrgId =
    activeOrgId ||
    localStorage.getItem('activeOrgId') ||
    adminUser?.organizationId ||
    '';

  useEffect(() => {
    setCreatedSecret(null);
    fetchKeys(effectiveOrgId);
  }, [effectiveOrgId]);

  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const switchedOrgId = e.detail?.orgId || localStorage.getItem('activeOrgId') || effectiveOrgId;
      setCreatedSecret(null);
      fetchKeys(switchedOrgId);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [effectiveOrgId]);
```
2. **Pass `effectiveOrgId` to `api.*` Calls (`lines 55-117`)**:
   - In `fetchKeys(orgId = effectiveOrgId)`: call `await api.getApiKeys(orgId)`.
   - In `handleCreateKey()`: call `const result = await api.createApiKey(newKeyName.trim(), effectiveOrgId);` and `setCreatedSecret(result.secret ?? result.Secret);`.
   - In `handleRenameKey(id: string)`: call `await api.renameApiKey(id, renameValue.trim(), effectiveOrgId);`.
   - In `handleDeleteKey()`: call `await api.deleteApiKey(deleteTargetId, effectiveOrgId);`.
   - Gate `Generate Key` button with `disabled={!isOrgAdmin || !canCreateKeys || creating}`, inline `Rename` button (`lines 299-308`) with `disabled={!isOrgAdmin || !canCreateKeys}` and `{...createProps}`, and `Delete` button with `disabled={!isOrgAdmin || !canDeleteKeys}` and `{...deleteProps}`.

---

### 2.6 `Zepwire.Web/src/lib/api.ts` (`lines 295-317, 1132-1180`) & `Zepwire.Web/src/types.ts` (`lines 93-106`)
**Objective**: Expose `isAdministrator` on `AdminUser` from `/api/Login/Me` (while preserving `allowedTabs`, `allowedPermissions`, and `messageOfTheDay`) and allow explicit `orgId?: string` override on Branding and API Key client calls while preserving the exact existing request/response shapes.

1. **`Zepwire.Web/src/types.ts` (`lines 93-106`)**:
```ts
// BEFORE (lines 93-106):
export interface AdminUser {
  id: string;
  name: string;
  email: string;
  avatar: string;
  role: 'Server Administrator' | 'System Administrator' | 'MSP Administrator' | 'IT Administrator' | 'Support Technician' | 'Network Engineer' | 'IT Security Specialist' | string;
  organizationId: string;
  isServerAdmin?: boolean;
  isRootServerAdmin?: boolean;
  isMspAccount?: boolean;
  allowedTabs?: string[];
  allowedPermissions?: string[];
  messageOfTheDay?: string;
}

// AFTER:
export interface AdminUser {
  id: string;
  name: string;
  email: string;
  avatar: string;
  role: 'Server Administrator' | 'System Administrator' | 'MSP Administrator' | 'IT Administrator' | 'Support Technician' | 'Network Engineer' | 'IT Security Specialist' | string;
  organizationId: string;
  isServerAdmin?: boolean;
  isRootServerAdmin?: boolean;
  isMspAccount?: boolean;
  isAdministrator?: boolean;
  allowedTabs?: string[];
  allowedPermissions?: string[];
  messageOfTheDay?: string;
}
```
2. **`Zepwire.Web/src/lib/api.ts` (`lines 303-316`)**:
   - In `getMe()`, preserve all existing fields (`allowedTabs`, `allowedPermissions`, `messageOfTheDay`) and add `isAdministrator: !!(data.isAdministrator ?? data.IsAdministrator)`:
```ts
// BEFORE (lines 303-316):
      return {
        id: data.id || 'admin',
        name: data.userName?.split('@')[0] || 'Administrator',
        email: data.email || data.userName || 'admin@zepwire.local',
        avatar: `https://ui-avatars.com/api/?name=${encodeURIComponent(data.userName || 'Admin')}&background=3b82f6&color=fff`,
        role: data.role || (data.isServerAdmin ? 'Server Administrator' : 'MSP Administrator'),
        organizationId: data.organizationId || 'default',
        isServerAdmin: !!data.isServerAdmin,
        isRootServerAdmin: !!data.isRootServerAdmin,
        isMspAccount: !!data.isMspAccount,
        allowedTabs: data.allowedTabs || [],
        allowedPermissions: data.allowedPermissions || [],
        messageOfTheDay: data.messageOfTheDay ?? data.MessageOfTheDay
      };

// AFTER:
      return {
        id: data.id || 'admin',
        name: data.userName?.split('@')[0] || 'Administrator',
        email: data.email || data.userName || 'admin@zepwire.local',
        avatar: `https://ui-avatars.com/api/?name=${encodeURIComponent(data.userName || 'Admin')}&background=3b82f6&color=fff`,
        role: data.role || (data.isServerAdmin ? 'Server Administrator' : 'MSP Administrator'),
        organizationId: data.organizationId || 'default',
        isServerAdmin: !!data.isServerAdmin,
        isRootServerAdmin: !!data.isRootServerAdmin,
        isMspAccount: !!data.isMspAccount,
        isAdministrator: !!(data.isAdministrator ?? data.IsAdministrator),
        allowedTabs: data.allowedTabs || [],
        allowedPermissions: data.allowedPermissions || [],
        messageOfTheDay: data.messageOfTheDay ?? data.MessageOfTheDay
      };
```
3. **`Zepwire.Web/src/lib/api.ts` (`lines 1132-1180`)**:
   - Update `getBranding`, `updateBranding`, `resetBranding` (`lines 1132-1153`) and `getApiKeys`, `createApiKey`, `renameApiKey`, `deleteApiKey` (`lines 1156-1180`) to accept an optional `orgId?: string` and merge `{ 'X-OrganizationId': orgId }` into the request headers when provided, preserving the exact existing return types and response handling:
```ts
  // Branding (lines 1132-1153)
  async getBranding(organizationId: string) {
    try {
      const opts = getFetchOptions('GET');
      if (organizationId) {
        opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': organizationId };
      }
      const res = await fetch(`${API_URL}/api/Branding/${encodeURIComponent(organizationId)}`, opts);
      if (res.ok) {
        return await res.json();
      }
    } catch { /* ignore */ }
    return { product: "Zepwire", icon: null };
  },
  async updateBranding(organizationId: string, formData: FormData) {
    const opts = getFetchOptions('POST', formData, false);
    if (organizationId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': organizationId };
    }
    const res = await fetch(`${API_URL}/api/Branding/${encodeURIComponent(organizationId)}`, opts);
    if (!res.ok) throw new Error("Failed to save branding");
  },
  async resetBranding(organizationId: string) {
    const opts = getFetchOptions('DELETE');
    if (organizationId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': organizationId };
    }
    const res = await fetch(`${API_URL}/api/Branding/${encodeURIComponent(organizationId)}`, opts);
    if (!res.ok) throw new Error("Failed to reset branding");
  },
```
```ts
  // API Keys (lines 1156-1180)
  async getApiKeys(orgId?: string) {
    try {
      const opts = getFetchOptions('GET');
      if (orgId) {
        opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': orgId };
      }
      const res = await fetch(`${API_URL}/api/ApiKeys`, opts);
      if (res.ok) {
        return await res.json();
      }
    } catch (e) { console.error("Error fetching API keys:", e); }
    return [];
  },

  async createApiKey(name: string, orgId?: string) {
    const opts = getFetchOptions('POST', { Name: name });
    if (orgId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': orgId };
    }
    const res = await fetch(`${API_URL}/api/ApiKeys`, opts);
    if (!res.ok) throw new Error("Failed to create API key");
    return await res.json();
  },

  async renameApiKey(id: string, newName: string, orgId?: string) {
    const opts = getFetchOptions('PUT', { NewName: newName });
    if (orgId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': orgId };
    }
    const res = await fetch(`${API_URL}/api/ApiKeys/${encodeURIComponent(id)}/rename`, opts);
    if (!res.ok) throw new Error("Failed to rename API key");
    return await res.json();
  },

  async deleteApiKey(id: string, orgId?: string) {
    const opts = getFetchOptions('DELETE');
    if (orgId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': orgId };
    }
    const res = await fetch(`${API_URL}/api/ApiKeys/${encodeURIComponent(id)}`, opts);
    if (!res.ok) throw new Error("Failed to delete API key");
    return await res.json();
  },
```

---

## 3. Requirement R2 Plan — Frontend and Backend RBAC & Multi-Tenant Scoping Updates

### 3.1 Frontend RBAC Updates

#### 3.1.1 `Zepwire.Web/src/lib/permissions.ts` (`lines 48-60, 140-183, 316-366`)
1. **Add `ORG_ADMIN_ROLES` and `isOrganizationAdmin(user)` Helper** (aligned with `Server/Auth/OrganizationAdminRequirementHandler.cs:33-36`, `Server/Auth/PermissionResolver.cs`, and `Server/Models/RolePermissionConfig.cs:19-87`):
```ts
export const ORG_ADMIN_ROLES: ReadonlySet<string> = new Set([
  'Server Administrator',
  'System Administrator',
  'MSP Administrator',
  'IT Administrator',
]);

export function isOrganizationAdmin(
  user?: {
    role?: string;
    isServerAdmin?: boolean;
    isRootServerAdmin?: boolean;
    isAdministrator?: boolean;
  } | null
): boolean {
  if (!user) return false;
  if (user.isServerAdmin || user.isRootServerAdmin || user.isAdministrator) return true;
  if (user.role && ORG_ADMIN_ROLES.has(user.role.trim())) return true;
  return false;
}
```
2. **Update `deriveAllowedTabs(resolvedPermissions)` (`lines 316-366`)**:
   - Remove standalone `tabs.add('api-keys')` (`line 347`) and `tabs.add('branding')` (`line 354`) so `'branding'` and `'api-keys'` are NEVER returned as top-level sidebar tabs.
   - Instead, if a user has `PERMISSIONS.ORGANIZATION_VIEW`, `PERMISSIONS.BRANDING_VIEW`, or `PERMISSIONS.API_KEYS_VIEW`, grant the `'organization'` top-level tab:
```ts
// BEFORE (lines 340-359):
  if (permissionSet.has(PERMISSIONS.ORGANIZATION_VIEW) || permissionSet.has('organization')) {
    tabs.add('organization');
  }
  if (permissionSet.has(PERMISSIONS.USERS_VIEW) || permissionSet.has('user-management')) {
    tabs.add('user-management');
  }
  if (permissionSet.has(PERMISSIONS.API_KEYS_VIEW) || permissionSet.has('api-keys')) {
    tabs.add('api-keys');
  }
  if (permissionSet.has(PERMISSIONS.WEBHOOKS_VIEW) || permissionSet.has('webhooks')) {
    tabs.add('webhooks');
  }
  if (permissionSet.has(PERMISSIONS.APPS_VIEW) || permissionSet.has('self-service-apps')) {
    tabs.add('self-service-apps');
  }
  if (permissionSet.has(PERMISSIONS.BRANDING_VIEW) || permissionSet.has('branding')) {
    tabs.add('branding');
  }

// AFTER:
  if (
    permissionSet.has(PERMISSIONS.ORGANIZATION_VIEW) ||
    permissionSet.has('organization') ||
    permissionSet.has(PERMISSIONS.BRANDING_VIEW) ||
    permissionSet.has('branding') ||
    permissionSet.has(PERMISSIONS.API_KEYS_VIEW) ||
    permissionSet.has('api-keys')
  ) {
    tabs.add('organization');
  }
  if (permissionSet.has(PERMISSIONS.USERS_VIEW) || permissionSet.has('user-management')) {
    tabs.add('user-management');
  }
  if (permissionSet.has(PERMISSIONS.WEBHOOKS_VIEW) || permissionSet.has('webhooks')) {
    tabs.add('webhooks');
  }
  if (permissionSet.has(PERMISSIONS.APPS_VIEW) || permissionSet.has('self-service-apps')) {
    tabs.add('self-service-apps');
  }
```

#### 3.1.2 UI Permission Guards in `OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx`
1. **`OrganizationView.tsx`**:
   - Sub-tab buttons for `Branding` (`data-testid="org-subtab-branding"`) and `API Keys` (`data-testid="org-subtab-api-keys"`) are rendered ONLY when `canAccessBranding` (`isOrganizationAdmin(adminUser) && hasBrandingPermission`) and `canAccessApiKeys` (`isOrganizationAdmin(adminUser) && hasApiKeysPermission`) evaluate to `true`.
   - Even if `initialSubTab="branding"` or `initialSubTab="api-keys"` is passed for a non-admin user (e.g., `Support Technician`, `L1 Technician`, `Billing / Auditor`), `OrganizationView` automatically falls back to `activeSubTab = 'general'` and does not mount `<BrandingView />` or `<ApiKeysView />`.
2. **`BrandingView.tsx`**:
   - Call `const { allowed: hasBrandingView, disabledProps: brandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_VIEW);` and `const canManageBranding = isOrganizationAdmin(adminUser) && hasBrandingView;`.
   - If `!canManageBranding`, render a clear read-only/access-denied alert banner (`data-testid="branding-rbac-denied"`) and disable the product name `<input>`, file upload `<input>`, `Reset Defaults` `<button>`, and `Save Changes` `<button>` (`disabled={!canManageBranding || saving}` and `{...brandingDisabledProps}`).
3. **`ApiKeysView.tsx`**:
   - Compute using `usePermissionProps` (`Zepwire.Web/src/hooks/usePermission.ts:29-42`):
     - `const { allowed: canViewKeys } = usePermissionProps(PERMISSIONS.API_KEYS_VIEW);`
     - `const { allowed: canCreateKeys, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);`
     - `const { allowed: canDeleteKeys, disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);`
     - `const isOrgAdmin = isOrganizationAdmin(adminUser ?? { role: 'MSP Administrator', isAdministrator: true });`
   - Gate `Generate New Key` button with `disabled={!isOrgAdmin || !canCreateKeys}` and `{...createProps}`, inline `Rename` action with `disabled={!isOrgAdmin || !canCreateKeys}`, and `Revoke` button with `disabled={!isOrgAdmin || !canDeleteKeys}` and `{...deleteProps}`.

---

### 3.2 Backend RBAC & Multi-Tenant Scoping Updates

#### 3.2.1 Unified Admin Role & Permission Resolution (`Server/Auth/PermissionResolver.cs`, `Server/Auth/ApiAuthorizationFilter.cs`, `Server/Auth/RequiresPermissionAttribute.cs`, `Server/API/LoginController.cs`)
1. **`Server/Auth/PermissionResolver.cs` (`lines 1-64`)**:
   - Currently, `ApiAuthorizationFilter` (`lines 76, 105, 116, 124, 144`), `RequiresPermissionAttribute` (`lines 43-55`), and `LoginController.Me()` (`lines 229-236`) check `user.UserOptions?.Role` and default to `"Support Technician"` when `Role` is null/empty — even if `user.IsAdministrator == true` (as in `E2ETestBase.cs` where `Org1Admin` has `IsAdministrator = true` and `UserOptions = null`), or check `userResult.Value.IsAdministrator` directly without recognizing `user.UserOptions?.Role` admin roles (`"MSP Administrator"`, `"IT Administrator"`).
   - Add `IsOrganizationAdmin(ZepwireUser? user)` and `ResolveEffectiveRole(ZepwireUser? user)` to `Server/Auth/PermissionResolver.cs`:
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
        return !string.IsNullOrEmpty(role) && OrganizationAdminRoles.Contains(role);
    }

    public static string ResolveEffectiveRole(ZepwireUser? user)
    {
        if (user is null) return "Support Technician";
        if (user.IsServerAdmin || user.IsRootServerAdmin) return "Server Administrator";
        var explicitRole = user.UserOptions?.Role?.Trim();
        if (!string.IsNullOrEmpty(explicitRole)) return explicitRole;
        if (user.IsAdministrator) return "MSP Administrator";
        return "Support Technician";
    }
```
2. **`Server/Auth/ApiAuthorizationFilter.cs` (`lines 76, 105, 116, 124, 144` of `339`) & `Server/Auth/RequiresPermissionAttribute.cs` (`lines 43-55` of `91`)**:
   - In `Server/Auth/ApiAuthorizationFilter.cs`:
     - Replace `userResult.Value.IsAdministrator` at lines `76, 105, 116, 144` with `PermissionResolver.IsOrganizationAdmin(userResult.Value)` so users with `UserOptions.Role = "MSP Administrator"` or `"IT Administrator"` (and `IsAdministrator = false`) are consistently recognized as organization administrators during cross-tenant child-organization switching and admin checks.
     - Replace `var role = userResult.Value.UserOptions?.Role ?? "Support Technician";` at line `124` with `var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);`.
   - In `Server/Auth/RequiresPermissionAttribute.cs` (`lines 43-55`):
     - Replace manual role extraction (`var role = user.UserOptions?.Role; if (string.IsNullOrWhiteSpace(role)) role = "Support Technician";`) with `var role = PermissionResolver.ResolveEffectiveRole(user);`.
   - Note how `ApiAuthorizationFilter` (`lines 76-119`) validates `X-OrganizationId` using `_dataService.GetOrganizationById(requestedOrgId)`:
     ```csharp
     var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
     var isChild = targetOrgResult.IsSuccess && !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) && targetOrgResult.Value.ParentOrganizationId == userOrgId;
     ```
3. **`Server/API/LoginController.cs` (`lines 221-296`, `GET /api/Login/Me`)**:
   - Use `var userRole = PermissionResolver.ResolveEffectiveRole(userResult.Value);` (`lines 229-236`).
   - In `Me()` tab derivation (`lines 246-277`), map `"api-keys"`/`"api-keys:view"` and `"branding"`/`"branding:view"` to `tabSet.Add("organization")` and remove `"branding"` and `"api-keys"` from the fallback list:
```csharp
// BEFORE (lines 246-277):
            var tabSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dashboard", "inventory", "about" };
            foreach (var p in resolvedPermissions)
            {
                if (p == "groups") tabSet.Add("groups");
                if (p == "remote-control" || p == "devices:remote-control") tabSet.Add("remote-control");
                if (p == "scripts" || p == "scripts:view" || p == "scripts:execute") tabSet.Add("scripts");
                if (p == "user-management" || p == "users:view") tabSet.Add("user-management");
                if (p == "organization" || p == "organization:view") tabSet.Add("organization");
                if (p == "api-keys" || p == "api-keys:view") tabSet.Add("api-keys");
                if (p == "webhooks" || p == "webhooks:view") tabSet.Add("webhooks");
                if (p == "audit-logs" || p == "audit:view") tabSet.Add("audit-logs");
                if (p == "patching" || p == "patching:view") tabSet.Add("patching");
                if (p == "remediation" || p == "remediation:view") tabSet.Add("remediation");
                if (p == "deploy" || p == "deployments:manage") tabSet.Add("deploy");
                if (p == "downloads" || p == "install-agents:view") tabSet.Add("downloads");
                if (p == "self-service-apps" || p == "apps:view") tabSet.Add("self-service-apps");
                if (p == "branding" || p == "branding:view") tabSet.Add("branding");
                if (p == "server-logs" || p == "server-logs:view") tabSet.Add("server-logs");
                if (p == "server-config" || p == "server-config:manage") tabSet.Add("server-config");
                if (p == "server-tenants" || p == "server-tenants:manage") tabSet.Add("server-tenants");
            }
            allowedTabs = tabSet.ToList();
        }
        else
        {
            allowedTabs = new List<string> { "dashboard", "inventory", "groups", "remote-control", "scripts", "user-management", "organization", "api-keys", "webhooks", "audit-logs", "patching", "remediation", "deploy", "downloads", "self-service-apps", "branding", "about" };
        }

// AFTER:
            var tabSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dashboard", "inventory", "about" };
            foreach (var p in resolvedPermissions)
            {
                if (p == "groups") tabSet.Add("groups");
                if (p == "remote-control" || p == "devices:remote-control") tabSet.Add("remote-control");
                if (p == "scripts" || p == "scripts:view" || p == "scripts:execute") tabSet.Add("scripts");
                if (p == "user-management" || p == "users:view") tabSet.Add("user-management");
                if (p == "organization" || p == "organization:view") tabSet.Add("organization");
                if (p == "api-keys" || p == "api-keys:view") tabSet.Add("organization");
                if (p == "webhooks" || p == "webhooks:view") tabSet.Add("webhooks");
                if (p == "audit-logs" || p == "audit:view") tabSet.Add("audit-logs");
                if (p == "patching" || p == "patching:view") tabSet.Add("patching");
                if (p == "remediation" || p == "remediation:view") tabSet.Add("remediation");
                if (p == "deploy" || p == "deployments:manage") tabSet.Add("deploy");
                if (p == "downloads" || p == "install-agents:view") tabSet.Add("downloads");
                if (p == "self-service-apps" || p == "apps:view") tabSet.Add("self-service-apps");
                if (p == "branding" || p == "branding:view") tabSet.Add("organization");
                if (p == "server-logs" || p == "server-logs:view") tabSet.Add("server-logs");
                if (p == "server-config" || p == "server-config:manage") tabSet.Add("server-config");
                if (p == "server-tenants" || p == "server-tenants:manage") tabSet.Add("server-tenants");
            }
            allowedTabs = tabSet.ToList();
        }
        else
        {
            allowedTabs = new List<string> { "dashboard", "inventory", "groups", "remote-control", "scripts", "user-management", "organization", "webhooks", "audit-logs", "patching", "remediation", "deploy", "downloads", "self-service-apps", "about" };
        }
```
   - In `Me()` response payload (`lines 283-296`), add `IsAdministrator = userResult.Value.IsAdministrator`.

---

#### 3.2.2 `Server/API/BrandingController.cs` (`lines 25-103`) — Addressing GAP-1 & GAP-2
1. **Preserve Anonymous Read Access**:
   - `GET /api/Branding/{organizationId}` (`line 25`) and `GET /api/Branding` (`line 37`) remain public (`[AllowAnonymous]` / no auth filter) so unauthenticated login pages and agents can fetch tenant branding (`Tier1_FeatureCoverageTests.R1_BrandingEndpoint_AnonymousPublicAccessAllowedForGet`).
2. **Add Helper `AuthorizeOrganizationBrandingAdminAsync(string targetOrgId)`**:
   - Resolves the authenticated user via `User?.Identity?.IsAuthenticated == true` and `_dataService.GetUserByName($"{User.Identity?.Name}")`.
   - Returns `Unauthorized()` (`401`) if unauthenticated or user record not found.
   - Verifies that the user is an organization administrator (`PermissionResolver.IsOrganizationAdmin(user)`) AND is authorized to manage `targetOrgId`:
     - `user.IsServerAdmin || user.IsRootServerAdmin`, OR
     - `string.Equals(user.OrganizationID, targetOrgId, StringComparison.Ordinal)`, OR
     - `_dataService.GetOrganizationById(targetOrgId)` succeeds and `targetOrgResult.Value.ParentOrganizationId == user.OrganizationID`.
   - Returns `Forbid()` (`403`) if any check fails.
3. **Preserve Existing `allowedImageExts`, File Size (`1_024_000`), and `FileUploadSecurity.ValidateImageSignature` Error Messages**:
   - Keep `if (icon.Length > 1_024_000) { return BadRequest("File size must be under 1 MB."); }` (`lines 64-67`, verified by `Tier2_BoundaryAndCornerCasesTests.cs:336` `.Contains("1 MB")`), the `var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };` extension check (`lines 69-74`), and `if (!FileUploadSecurity.ValidateImageSignature(ms, ext)) { return BadRequest("Uploaded file content does not match the image signature."); }` (`lines 77-81`, verified by `Tier2_BoundaryAndCornerCasesTests.cs:374` `.Contains("signature")`).
4. **Support Optional `primaryColor` and `secondaryColor` Form Parameters on `Post` (`GAP-2`)**:
   - Add default parameters `[FromForm] string? primaryColor = null, [FromForm] string? secondaryColor = null` to `Post` so all existing 3-argument C# callers (`await controller.Post(Org1.ID, "Alpha Super Brand", mockFile)`) compile and execute without any breaking change.

**Exact Replacement for `Server/API/BrandingController.cs` (`lines 50-102`)**:
```csharp
    [HttpPost("{organizationId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("branding")]
    [RequestSizeLimit(1_200_000)]
    public async Task<IActionResult> Post(
        string organizationId, 
        [FromForm] string? productName, 
        [FromForm] IFormFile? icon,
        [FromForm] string? primaryColor = null,
        [FromForm] string? secondaryColor = null)
    {
        var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
        if (string.IsNullOrWhiteSpace(safeOrgId))
        {
            return BadRequest("Invalid organization identifier.");
        }

        var authFailure = await AuthorizeOrganizationBrandingAdminAsync(safeOrgId);
        if (authFailure is not null)
        {
            return authFailure;
        }

        byte[]? iconBytes = null;
        if (icon != null)
        {
            if (icon.Length > 1_024_000)
            {
                return BadRequest("File size must be under 1 MB.");
            }

            var ext = Path.GetExtension(icon.FileName).ToLowerInvariant();
            var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };
            if (!allowedImageExts.Contains(ext))
            {
                return BadRequest("Only PNG, JPEG, ICO, GIF, or WEBP images are allowed (SVG is not supported for security reasons).");
            }

            using var ms = new MemoryStream();
            await icon.CopyToAsync(ms);
            ms.Position = 0;
            if (!FileUploadSecurity.ValidateImageSignature(ms, ext))
            {
                return BadRequest("Uploaded file content does not match the image signature.");
            }
            iconBytes = ms.ToArray();
        }

        await _dataService.UpdateBrandingInfo(safeOrgId, productName, iconBytes, primaryColor, secondaryColor);
        return Ok();
    }

    [HttpDelete("{organizationId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("branding")]
    public async Task<IActionResult> Delete(string organizationId)
    {
        var safeOrgId = FileUploadSecurity.SanitizePathSegment(organizationId);
        if (string.IsNullOrWhiteSpace(safeOrgId))
        {
            return BadRequest("Invalid organization identifier.");
        }

        var authFailure = await AuthorizeOrganizationBrandingAdminAsync(safeOrgId);
        if (authFailure is not null)
        {
            return authFailure;
        }

        await _dataService.ResetBranding(safeOrgId);
        return Ok();
    }

    private async Task<IActionResult?> AuthorizeOrganizationBrandingAdminAsync(string targetOrgId)
    {
        if (User?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return Unauthorized();
        }

        var userResult = await _dataService.GetUserByName(User.Identity.Name);
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        if (user.IsServerAdmin || user.IsRootServerAdmin || string.Equals(user.OrganizationID, targetOrgId, StringComparison.Ordinal))
        {
            return null;
        }

        var targetOrgResult = await _dataService.GetOrganizationById(targetOrgId);
        var isChild = targetOrgResult.IsSuccess &&
                      targetOrgResult.Value is not null &&
                      !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) &&
                      string.Equals(targetOrgResult.Value.ParentOrganizationId, user.OrganizationID, StringComparison.Ordinal);
        if (!isChild)
        {
            return Forbid();
        }

        return null;
    }
```

---

#### 3.2.3 `Server/API/ApiKeysController.cs` (`lines 10-91`) — Addressing GAP-3
1. **Controller-Level Unified Admin Gate**:
   - In `GetAll`, `Create`, `Rename`, and `Delete`, after resolving `userResult = await _dataService.GetUserByName($"{User.Identity?.Name}")`, verify:
     ```csharp
     if (!PermissionResolver.IsOrganizationAdmin(userResult.Value))
     {
         return Forbid();
     }
     ```
2. **Active Organization Resolution Helper (`ResolveTargetOrganizationIdAsync(ZepwireUser user)`)**:
   - Reads `Request.Headers.TryGetOrganizationId(out var requestedOrgId)`.
   - If `requestedOrgId` is missing or equals `user.OrganizationID`, returns `user.OrganizationID`.
   - If `user.IsServerAdmin || user.IsRootServerAdmin`, returns `requestedOrgId`.
   - Otherwise calls `var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId);` and checks `targetOrgResult.IsSuccess && !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) && targetOrgResult.Value.ParentOrganizationId == user.OrganizationID` (identical to `ApiAuthorizationFilter.cs:76-119`). If `isChild` is `true`, returns `requestedOrgId`.
   - Otherwise (e.g., an attacker spoofed `X-OrganizationId: Org2.ID` without running `ApiAuthorizationFilter`), safely falls back to `user.OrganizationID` so cross-tenant header spoofing is impossible even in direct controller calls (`Tier2_BoundaryAndCornerCasesTests.T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2` and `Tier3_CrossFeatureCombinationsTests.T3_Pairwise_MspAdmin_BlockedFromUnauthorizedUnrelatedTenant`).
3. **Pass `targetOrgId` to `_dataService` Methods, Preserve `IEnumerable<ApiToken>` / `OkObjectResult` Return Contracts & `PasswordHasher<string>`**:
   - `GetAll`: `var tokens = _dataService.GetAllApiTokens(user.Id, targetOrgId); return Ok(tokens);` (preserves `OkObjectResult.Value as IEnumerable<ApiToken>` required by `Tier1_FeatureCoverageTests.cs:142`, `Tier2_BoundaryAndCornerCasesTests.cs:49`, and `Tier3_CrossFeatureCombinationsTests.cs:34,48`; `ApiToken.Secret` is already `[JsonIgnore]` in `Shared/Entities/ApiToken.cs`).
   - `Create`: `var rawSecret = RandomGenerator.GenerateAccessKey(); var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, rawSecret);` (matching `DataService.ValidateApiKey` which uses `new PasswordHasher<string>().VerifyHashedPassword(string.Empty, ...)`), and `var createResult = await _dataService.CreateApiToken(user.UserName!, request.Name, secretHash, targetOrgId);`.
   - `Rename` (`[HttpPut("{keyId}/rename")]`): `var renameResult = await _dataService.RenameApiToken(user.UserName!, keyId, request.NewName, targetOrgId); if (!renameResult.IsSuccess) return BadRequest(renameResult.Reason); return Ok(new { Message = "Key renamed successfully." });` (preserves `OkObjectResult` required by `Tier1_FeatureCoverageTests.cs:170` and JSON body required by `api.ts:1174`).
   - `Delete` (`[HttpDelete("{keyId}")]`): `var deleteResult = await _dataService.DeleteApiToken(user.UserName!, keyId, targetOrgId); if (!deleteResult.IsSuccess) return BadRequest(deleteResult.Reason); return Ok(new { Message = "Key deleted successfully." });` (preserves `OkObjectResult` required by `Tier1_FeatureCoverageTests.cs:201` and JSON body required by `api.ts:1179`).

**Exact Replacement for `Server/API/ApiKeysController.cs` (`lines 24-91`)**:
```csharp
    [HttpGet]
    [RequiresPermission("api-keys:view")]
    public async Task<IActionResult> GetAll()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var tokens = _dataService.GetAllApiTokens(user.Id, targetOrgId);
        return Ok(tokens);
    }

    [HttpPost]
    [RequiresPermission("api-keys:create")]
    public async Task<IActionResult> Create([FromBody] CreateKeyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.Name))
        {
            return BadRequest("Key name is required.");
        }

        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var rawSecret = RandomGenerator.GenerateAccessKey();
        var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, rawSecret);

        var createResult = await _dataService.CreateApiToken(user.UserName!, request.Name, secretHash, targetOrgId);
        if (!createResult.IsSuccess)
        {
            return BadRequest(createResult.Reason);
        }

        return Ok(new
        {
            Token = createResult.Value,
            Secret = rawSecret,
            Message = "Save this secret now. It will not be shown again."
        });
    }

    [HttpPut("{keyId}/rename")]
    [RequiresPermission("api-keys:create")]
    public async Task<IActionResult> Rename(string keyId, [FromBody] RenameKeyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.NewName))
        {
            return BadRequest("New name is required.");
        }

        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var renameResult = await _dataService.RenameApiToken(user.UserName!, keyId, request.NewName, targetOrgId);
        if (!renameResult.IsSuccess)
        {
            return BadRequest(renameResult.Reason);
        }

        return Ok(new { Message = "Key renamed successfully." });
    }

    [HttpDelete("{keyId}")]
    [RequiresPermission("api-keys:delete")]
    public async Task<IActionResult> Delete(string keyId)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!PermissionResolver.IsOrganizationAdmin(user))
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var deleteResult = await _dataService.DeleteApiToken(user.UserName!, keyId, targetOrgId);
        if (!deleteResult.IsSuccess)
        {
            return BadRequest(deleteResult.Reason);
        }

        return Ok(new { Message = "Key deleted successfully." });
    }

    private async Task<string> ResolveTargetOrganizationIdAsync(ZepwireUser user)
    {
        if (Request?.Headers != null &&
            Request.Headers.TryGetOrganizationId(out var requestedOrgId) &&
            !string.IsNullOrWhiteSpace(requestedOrgId) &&
            !string.Equals(requestedOrgId, user.OrganizationID, StringComparison.Ordinal))
        {
            if (user.IsServerAdmin || user.IsRootServerAdmin)
            {
                return requestedOrgId;
            }

            var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
            var isChild = targetOrgResult.IsSuccess &&
                          targetOrgResult.Value is not null &&
                          !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) &&
                          string.Equals(targetOrgResult.Value.ParentOrganizationId, user.OrganizationID, StringComparison.Ordinal);
            if (isChild)
            {
                return requestedOrgId;
            }
        }

        return user.OrganizationID;
    }
```

---

#### 3.2.4 `Server/Services/Domain/IUserDataService.cs`, `Server/Services/Domain/IOrganizationDataService.cs`, and `Server/Services/DataService.cs` — Addressing GAP-2 & GAP-4

1. **`Server/Services/Domain/IUserDataService.cs` (`lines 32-36`)**:
   - Add optional `string? organizationId = null` parameter to `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, and `RenameApiToken` (`RenameApiToken` at `line 36` already returns `Task<Result>`).
   - Keep `GetAllApiTokens` synchronous (`ApiToken[] GetAllApiTokens(string userId, string? organizationId = null);`) to preserve binary/source compatibility with all existing callers.
```csharp
    Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash, string? organizationId = null);
    Task<Result> DeleteApiToken(string userName, string tokenId, string? organizationId = null);
    ApiToken[] GetAllApiTokens(string userId, string? organizationId = null);
    Task<Result<ApiToken>> GetApiToken(string apiToken);
    Task<Result> RenameApiToken(string userName, string tokenId, string tokenName, string? organizationId = null);
```

2. **`Server/Services/Domain/IOrganizationDataService.cs` (`line 29`)**:
   - Add optional `string? primaryColor = null, string? secondaryColor = null` parameters to `UpdateBrandingInfo`:
```csharp
    Task UpdateBrandingInfo(string organizationId, string? productName, byte[]? iconBytes, string? primaryColor = null, string? secondaryColor = null);
```

3. **`Server/Services/DataService.cs` (`lines 666-699, 780-803, 1121-1137, 2053-2075, 2249-2275`)**:
   - **`CreateApiToken` (`lines 666-699`)**:
     - Support user lookup by `x.UserName == userName || x.Id == userName` so callers passing either `UserName` or `Id` succeed, trim `tokenName` and enforce `<= 100` chars, and scope `OrganizationID = targetOrgId`:
```csharp
    public async Task<Result<ApiToken>> CreateApiToken(string userName, string tokenName, string secretHash, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var cleanName = (tokenName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanName) || cleanName.Length > 100)
        {
            return Result.Fail<ApiToken>("Token name is required and must be 100 characters or fewer.");
        }

        var user = await dbContext.Users
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.UserName == userName || x.Id == userName);

        if (user is null)
        {
            return Result.Fail<ApiToken>("User not found.");
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId)
            ? organizationId
            : user.OrganizationID;

        var newToken = new ApiToken()
        {
            Name = cleanName,
            OrganizationID = targetOrgId,
            Secret = secretHash
        };
        dbContext.ApiTokens.Add(newToken);
        await dbContext.SaveChangesAsync();
        _logger.LogInformation("API token created. Token: {tokenId}. User: {userName}. Org: {orgId}.", newToken.ID, userName, targetOrgId);
        return Result.Ok(newToken);
    }
```
   - **`DeleteApiToken` (`lines 780-803`)**:
```csharp
    public async Task<Result> DeleteApiToken(string userName, string tokenId, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.UserName == userName || x.Id == userName);

        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId)
            ? organizationId
            : user.OrganizationID;

        var token = await dbContext.ApiTokens
            .FirstOrDefaultAsync(x =>
                x.OrganizationID == targetOrgId &&
                x.ID == tokenId);

        if (token is null)
        {
            return Result.Fail("Token not found.");
        }

        dbContext.ApiTokens.Remove(token);
        await dbContext.SaveChangesAsync();
        _logger.LogInformation("API token deleted. Token: {tokenId}. User: {userName}. Org: {orgId}.", tokenId, userName, targetOrgId);
        return Result.Ok();
    }
```
   - **`GetAllApiTokens` (`lines 1121-1137`)**:
```csharp
    public ApiToken[] GetAllApiTokens(string userId, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users
            .Include(x => x.Organization)
            .FirstOrDefault(x => x.Id == userId || x.UserName == userId);

        if (user is null)
        {
            return Array.Empty<ApiToken>();
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId)
            ? organizationId
            : user.OrganizationID;

        return dbContext.ApiTokens
            .Where(x => x.OrganizationID == targetOrgId)
            .OrderByDescending(x => x.LastUsed)
            .ToArray();
    }
```
   - **`RenameApiToken` (`lines 2053-2075`)**:
```csharp
    public async Task<Result> RenameApiToken(string userName, string tokenId, string tokenName, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var cleanName = (tokenName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanName) || cleanName.Length > 100)
        {
            return Result.Fail("Token name is required and must be 100 characters or fewer.");
        }

        var user = await dbContext.Users
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.UserName == userName || x.Id == userName);

        if (user is null)
        {
            return Result.Fail("User not found.");
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId)
            ? organizationId
            : user.OrganizationID;

        var token = await dbContext.ApiTokens
            .FirstOrDefaultAsync(x =>
                x.OrganizationID == targetOrgId &&
                x.ID == tokenId);

        if (token is null)
        {
            return Result.Fail("Token not found.");
        }

        token.Name = cleanName;
        await dbContext.SaveChangesAsync();
        _logger.LogInformation("API token renamed. Token: {tokenId}. User: {userName}. Org: {orgId}.", tokenId, userName, targetOrgId);
        return Result.Ok();
    }
```
   - **`UpdateBrandingInfo` (`lines 2249-2275`)**:
     - Trim and enforce `[StringLength(25)]` on `Product` (`Shared/Entities/BrandingInfo.cs:20`) and `[StringLength(7)]` on `PrimaryColor` and `SecondaryColor` (`Shared/Entities/BrandingInfo.cs:26-30`):
```csharp
    public async Task UpdateBrandingInfo(
        string organizationId,
        string? productName,
        byte[]? iconBytes,
        string? primaryColor = null,
        string? secondaryColor = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var organization = await dbContext.Organizations
            .Include(x => x.BrandingInfo)
            .FirstOrDefaultAsync(x => x.ID == organizationId);

        if (organization is null)
        {
            return;
        }

        organization.BrandingInfo ??= new BrandingInfo() { OrganizationId = organizationId };

        if (!string.IsNullOrWhiteSpace(productName))
        {
            var trimmedProduct = productName.Trim();
            organization.BrandingInfo.Product = trimmedProduct.Length > 25
                ? trimmedProduct[..25]
                : trimmedProduct;
        }

        if (iconBytes is not null && iconBytes.Length > 0)
        {
            organization.BrandingInfo.Icon = iconBytes;
        }

        if (!string.IsNullOrWhiteSpace(primaryColor))
        {
            var trimmedPrimary = primaryColor.Trim();
            organization.BrandingInfo.PrimaryColor = trimmedPrimary.Length > 7
                ? trimmedPrimary[..7]
                : trimmedPrimary;
        }

        if (!string.IsNullOrWhiteSpace(secondaryColor))
        {
            var trimmedSecondary = secondaryColor.Trim();
            organization.BrandingInfo.SecondaryColor = trimmedSecondary.Length > 7
                ? trimmedSecondary[..7]
                : trimmedSecondary;
        }

        await dbContext.SaveChangesAsync();
    }
```

---

## 4. Verification Strategy & Test Plan

### 4.1 Backend Unit & E2E Tests (`.NET 8 / MSTest`)

#### 1. `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` (Existing File — 14 Tests + 1 New Test)
- Verify all 14 existing Tier 1 tests pass without regression (`R1_OrganizationContext_*`, `R1_BrandingEndpoint_AnonymousPublicAccessAllowedForGet`, `R1_ApiKeysEndpoint_RequiresAuthenticatedOrganizationContext`, `R2_ApiKey_*`, `R3_Branding_*`).
- Add `R3_Branding_Post_UpdatesPrimaryAndSecondaryColors`:
  - Invokes `await controller.Post(Org1.ID, "Alpha Custom Theme", null, "#4F46E5", "#10B981")` as `Org1Admin` and asserts `BrandingInfo.PrimaryColor == "#4F46E5"` and `BrandingInfo.SecondaryColor == "#10B981"`.

#### 2. `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs` (Existing File — 18 Tests + 3 New Tests)
- Verify all 18 existing Tier 2 tests pass (`T2_Boundary_*`, `T2_Unauthorized_*`, `T2_InvalidInput_*`).
- Note on `T2_Boundary_Org1AdminCannotRenameOrg2ApiKey` (`lines 75-100`) and `T2_InvalidInput_RenameNonExistentApiKey_ReturnsFailure` (`lines 269-280`):
  - With `RenameApiToken` returning `Result.Fail("Token not found.")` and `ApiKeysController.Rename` returning `BadRequest(renameResult.Reason)`, both existing tests continue to pass (`Assert.IsNotNull(result)` and `Assert.AreEqual("Org2-Immutable-Key", keyInDb.Name)`), and we can additionally assert `Assert.IsInstanceOfType<BadRequestObjectResult>(result)`.
- Add 3 new direct controller-level cross-tenant and RBAC boundary tests:
  - `T2_Boundary_Org1AdminCannotOverwriteOrg2BrandingViaRouteParameter`: `Org1Admin` calls `BrandingController.Post(Org2.ID, "Hijacked Brand", null)` directly -> returns `ForbidResult` and leaves `Org2` branding untouched in DB.
  - `T2_Boundary_Org1AdminCannotResetOrg2BrandingViaRouteParameter`: `Org1Admin` calls `BrandingController.Delete(Org2.ID)` directly -> returns `ForbidResult` and leaves `Org2` branding untouched in DB.
  - `T2_Unauthorized_DirectControllerCall_NonAdminBlockedFromApiKeysAndBranding`: `Org1User` (`IsAdministrator = false`) calls `ApiKeysController.GetAll()`, `Create()`, `Rename()`, `Delete()` and `BrandingController.Post()`, `Delete()` directly without filter -> all return `ForbidResult`.

#### 3. `Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs` (Existing File — 6 Tests + 2 New Tests)
- Verify `T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately` (`lines 19-52`) passes end-to-end: when `Org1Admin` switches `X-OrganizationId` to `Org3Child.ID`, `ApiKeysController.GetAll()` returns `Org3Child-Key` and does NOT return `Org1-Key`.
- Add 2 new cross-feature tests:
  - `T3_Pairwise_MspAdmin_CanCreateRenameAndDeleteApiKeyInChildOrganization`: `Org1Admin` with `X-OrganizationId: Org3Child.ID` creates, renames, lists, and deletes an API key scoped to `Org3Child.ID`, while `Org1.ID` keys remain untouched.
  - `T3_Pairwise_MspAdmin_CanResetChildOrganizationBranding`: `Org1Admin` with `X-OrganizationId: Org3Child.ID` customizes and resets `Org3Child.ID` branding while `Org1.ID` branding remains intact.

#### 4. `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs` (`[NEW FILE]`)
Create `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs` with `[TestCategory("Tier4")]` implementing 4 real-world multi-step journeys:
1. `T4_Scenario_MspWorkspaceSwitch_FullBrandingAndApiKeysLifecycleAcrossParentAndChild`:
   - `Org1Admin` manages `Org1` branding & creates an `Org1` API key -> switches workspace (`X-OrganizationId: Org3Child.ID`) -> updates `Org3Child` branding and creates an `Org3Child` API key -> verifies complete tenant isolation and key authentication (`ValidateApiKey`) for both organizations.
2. `T4_Scenario_CompromisedTenantAdmin_CrossTenantBrandingAndApiKeyAttack_DefeatedAtEveryLayer`:
   - `Org2Admin` attempts header spoofing (`X-OrganizationId: Org1.ID`), route parameter tampering (`POST /api/Branding/{Org1.ID}`, `DELETE /api/Branding/{Org1.ID}`), and key ID guessing (`PUT /api/ApiKeys/{org1KeyId}/rename`, `DELETE /api/ApiKeys/{org1KeyId}`) -> all rejected without mutating `Org1` state.
3. `T4_Scenario_RoleLifecycle_PromoteToAdmin_ManageBrandingAndKeys_DemoteToTechnician_ImmediateLockout`:
   - Technician (`Org1User`) is blocked (`403` / `ForbidResult`) -> promoted to `IT Administrator` (`IsAdministrator = true`) -> updates branding & creates API key -> demoted back to `Support Technician` (`IsAdministrator = false`) -> immediately blocked at both filter and controller layers.
4. `T4_Scenario_ServerSuperAdmin_GlobalTenantOversightAcrossAllOrganizations`:
   - `ServerAdmin` switches context across `Org1`, `Org2`, `Org3Child`, and `Org4External` and manages Branding and API Keys for each tenant cleanly.

#### 5. `Tests/Server.Tests/ApiKeysControllerTests.cs` (`[NEW FILE]`) & `Tests/Server.Tests/BrandingControllerTests.cs` (`[NEW FILE]`)
- Create unit test classes inside `Tests/Server.Tests/` so `dotnet test Tests/Server.Tests/Server.Tests.csproj` directly exercises controller RBAC, header resolution (`X-OrganizationId` / `OrganizationID`), file upload security gates, and cross-tenant isolation in the unit test project as well.

---

### 4.2 Frontend Unit & Component Tests (`Vitest` + `@testing-library/react`)

#### 1. `Zepwire.Web/src/lib/permissions.test.ts` & `Zepwire.Web/src/lib/security.test.ts` (Existing Files)
- Add test cases asserting:
  - `deriveAllowedTabs(resolvePermissions(role, isServerAdmin, null))` NEVER includes `'branding'` or `'api-keys'` for any built-in role (`Server Administrator`, `System Administrator`, `MSP Administrator`, `IT Administrator`, `Support Technician`, `L1 Technician`, `Billing / Auditor`) or when `isServerAdmin === true`.
  - `deriveAllowedTabs` includes `'organization'` when `PERMISSIONS.ORGANIZATION_VIEW`, `PERMISSIONS.BRANDING_VIEW`, or `PERMISSIONS.API_KEYS_VIEW` is present.
  - `isOrganizationAdmin()` returns `true` for `Server Administrator`, `System Administrator`, `MSP Administrator`, `IT Administrator`, `isServerAdmin: true`, or `isAdministrator: true`, and `false` for `Support Technician`, `L1 Technician`, `Billing / Auditor`, and `null`/`undefined`.

#### 2. `Zepwire.Web/src/components/OrganizationView.test.tsx` (`[NEW FILE]`)
- Test 1: `Sidebar` does not render top-level `Branding` or `API Keys` navigation buttons.
- Test 2: `OrganizationView` renders `General & Policies`, `Members & Invitations`, `Branding`, and `API Keys` sub-tabs for an organization administrator (`MSP Administrator` / `isAdministrator: true`).
- Test 3: Clicking the `Branding` sub-tab (`data-testid="org-subtab-branding"`) or passing `initialSubTab="branding"` renders `BrandingView` inside `OrganizationView` and calls `api.getBranding` with `activeOrgId`.
- Test 4: Clicking the `API Keys` sub-tab (`data-testid="org-subtab-api-keys"`) or passing `initialSubTab="api-keys"` renders `ApiKeysView` inside `OrganizationView` and calls `api.getApiKeys` with `activeOrgId`.
- Test 5: Switching client workspaces in the MSP Command Center updates `activeOrgId` and triggers `api.getBranding(childOrgId)` / `api.getApiKeys(childOrgId)` for the selected child organization.
- Test 6: For a non-admin role (`Support Technician`, `isAdministrator: false`), the `Branding` and `API Keys` sub-tab buttons are hidden and passing `initialSubTab="branding"` or `initialSubTab="api-keys"` falls back to the `'general'` sub-tab.

---

### 4.3 Offline Execution Commands & `TEST_READY.md` Attestation

All builds and test suites must be executed using offline flags per `TEST_INFRA.md`:

```bash
# 1. Backend Unit Tests (Tests/Server.Tests)
dotnet test Tests/Server.Tests/Server.Tests.csproj --no-restore -v normal

# 2. Backend E2E Tests (Tests/E2E.Tests — Tiers 1, 2, 3, and 4)
dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore -v normal

# 3. Frontend Unit & Component Tests (Vitest)
cd Zepwire.Web && npx vitest run

# 4. Frontend Production TypeScript & Vite Bundle Verification
cd Zepwire.Web && npm run build
```

Upon all commands passing with 0 failures and 0 errors, generate `/Users/sam/Documents/zepwire/TEST_READY.md` recording the exact test counts and command outputs.

