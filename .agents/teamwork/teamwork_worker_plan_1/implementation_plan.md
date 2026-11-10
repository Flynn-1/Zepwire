# Implementation Plan: Centralizing Branding and API Key Management Inside Organization Tab & Hardening Multi-Tenant RBAC

## 1. Executive Summary & Architecture Overview

### 1.1 Architectural Context & Problem Statement
In Zepwire's multi-tenant domain model (`Shared/Entities/Organization.cs`), the `Organization` entity serves as the root tenant anchor:
- **1-to-1 Branding Profile**: Each `Organization` owns a single `BrandingInfo` (`Shared/Entities/BrandingInfo.cs`, keyed by `OrganizationId`, with `Product`, `Icon`, `PrimaryColor`, and `SecondaryColor`).
- **1-to-Many API Tokens**: Each `Organization` owns a collection of `ApiToken` records (`Shared/Entities/ApiToken.cs`, scoped by `OrganizationID`).
- **Parent-Child MSP Hierarchy**: An MSP parent `Organization` (`IsMspOrganization = true`) can manage child client organizations (`ChildOrganizations` where `ParentOrganizationId == mspOrg.ID`).

When an authenticated user switches between workspaces in the React portal (`OrganizationView.tsx`), the frontend stores the selected `activeOrgId` in `localStorage` (`activeOrgId`), dispatches the `zepwire_org_switched` browser event, and attaches the `X-OrganizationId` HTTP header on outgoing `fetch` calls (`Zepwire.Web/src/lib/api.ts:12-34`). On the backend, `ApiAuthorizationFilter` (`Server/Auth/ApiAuthorizationFilter.cs:192-218`) intercepts the incoming `X-OrganizationId` header, verifies whether the caller is a `ServerAdmin` or an MSP parent of the requested organization (`_dataService.IsChildOrganizationAsync(userOrgId, requestedOrgId!)`), and writes the validated tenant ID into `HttpContext.Request.Headers["OrganizationID"]`, which downstream controllers read via `Request.Headers.TryGetOrganizationId(out var orgId)` (`Server/Extensions/IHeaderDictionaryExtensions.cs:21-38`).

Currently, two architectural and security issues exist:
1. **Fragmented UI Entry Points (R1)**: `Branding` (`BrandingView.tsx`) and `API Keys` (`ApiKeysView.tsx`) are rendered as standalone top-level tabs in `Sidebar.tsx` (`lines 113-114`) and `App.tsx` (`lines 896-898`), disconnected from the `Organization` workspace command center (`OrganizationView.tsx`). Because `BrandingView` binds to `adminUser.organizationId` instead of `activeOrgId` and `ApiKeysView` does not re-fetch on `activeOrgId` changes, switching MSP client workspaces in `OrganizationView` leaves Branding and API Keys out of sync with the selected tenant context.
2. **Frontend & Backend RBAC / Multi-Tenant Scoping Gaps (R2)**:
   - **Frontend**: `deriveAllowedTabs()` (`Zepwire.Web/src/lib/permissions.ts:347, 354`) exposes `'api-keys'` and `'branding'` as standalone top-level tabs; `AdminUser` (`Zepwire.Web/src/types.ts:93-106`) omits `isAdministrator`; `BrandingView.tsx` has zero permission hooks (`usePermissionProps`) or admin role guards; and `OrganizationView.tsx` lacks sub-tab RBAC gating.
   - **Backend**:
     - **GAP-1 (Cross-Tenant Branding IDOR)**: `BrandingController.Post` (`Server/API/BrandingController.cs:55`) and `BrandingController.Delete` (`line 93`) accept `{organizationId}` from the URL route without verifying that the authenticated caller is an administrator authorized to manage `{organizationId}` (`CanManageOrganization`), allowing an authenticated admin of `Org1` to overwrite or reset `Org2`'s branding via route manipulation.
     - **GAP-2 (Custom Theme Colors Persistence)**: `BrandingController.Post` (`line 55`) and `DataService.UpdateBrandingInfo` (`Server/Services/DataService.cs:2092`) do not accept optional `primaryColor` and `secondaryColor` parameters, even though `BrandingInfo` (`Shared/Entities/BrandingInfo.cs:31-35`) defines both columns.
     - **GAP-3 (Active Tenant Header Propagation in `ApiKeysController`)**: `ApiKeysController` (`Server/API/ApiKeysController.cs:34, 51, 70, 91`) passes only `userResult.Value.Id` to `_dataService.GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, and `DeleteApiToken` without resolving the active `OrganizationID` / `X-OrganizationId` header or enforcing controller-level `IsServerAdmin || IsAdministrator` checks for direct controller invocations.
     - **GAP-4 (Service-Level Tenant Scoping & Return Value on `RenameApiToken`)**: `IUserDataService` (`Server/Services/Domain/IUserDataService.cs:31-35`) and `DataService` (`Server/Services/DataService.cs:666, 750, 795, 1121`) hard-bind `ApiToken` operations to `user.OrganizationID` instead of an explicit validated `organizationId` (breaking MSP parent management of child org keys, e.g., `Tier3_CrossFeatureCombinationsTests.T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately`), and `RenameApiToken` returns `Task` instead of `Task<Result>` when a key is missing or belongs to another tenant.

---

### 1.2 Complete File Inventory Table

#### A. Existing Files to Modify (13 Files — Verified on Disk)

| # | Relative Path | Absolute Path | Verified Lines | Summary of Planned Modifications |
|---|---|---|---|---|
| 1 | `Zepwire.Web/src/components/Sidebar.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/Sidebar.tsx` | `18-19, 103-132` (total `425`) | Remove top-level `branding` (`line 113`) and `api-keys` (`line 114`) items from `navItems` array and remove unused `Key`, `Paintbrush` imports if no longer referenced. |
| 2 | `Zepwire.Web/src/App.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/App.tsx` | `49-60, 128-136, 167, 586-621, 879-898` (total `1174`) | Remove standalone `<BrandingView>` (`line 896`) and `<ApiKeysView>` (`line 898`) branches; add `orgInitialSubTab` state; redirect legacy `currentTab === 'branding' \| 'api-keys'` and URL hashes `#/branding`, `#/api-keys` to `currentTab = 'organization'` with `initialSubTab`. |
| 3 | `Zepwire.Web/src/components/OrganizationView.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/OrganizationView.tsx` | `12-19, 86-161, 499-1387` (total `1387`) | Add `export type OrgSubTab = 'general' \| 'members' \| 'branding' \| 'api-keys'`, `initialSubTab?: OrgSubTab` prop, sub-tab navigation bar below the MSP Client Workspaces Command Center, RBAC tab visibility guards, fix line 764 `value={activeOrgId}`, and embed `<BrandingView>` and `<ApiKeysView>`. |
| 4 | `Zepwire.Web/src/components/BrandingView.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/BrandingView.tsx` | `1-221` (total `221`) | Add `activeOrgId?: string` prop; resolve `effectiveOrgId = activeOrgId \|\| localStorage.getItem('activeOrgId') \|\| adminUser?.organizationId`; re-fetch on `effectiveOrgId` and `zepwire_org_switched`; gate form controls and buttons with `isOrganizationAdmin(adminUser)` and `usePermissionProps(PERMISSIONS.BRANDING_VIEW)`. |
| 5 | `Zepwire.Web/src/components/ApiKeysView.tsx` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx` | `1-390` (total `390`) | Add `adminUser?: AdminUser` and `activeOrgId?: string` props; re-fetch keys when `activeOrgId` or `zepwire_org_switched` changes; pass `activeOrgId` to `api.*` calls; gate Create, Rename, and Delete controls with `isOrganizationAdmin(adminUser)` and `usePermissionProps`. |
| 6 | `Zepwire.Web/src/lib/permissions.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts` | `48-60, 140-183, 316-366` (total `367`) | Remove `'api-keys'` (`line 347`) and `'branding'` (`line 354`) from `deriveAllowedTabs()`; map `BRANDING_VIEW` / `API_KEYS_VIEW` to `'organization'` tab eligibility; add `export function isOrganizationAdmin(user)`. |
| 7 | `Zepwire.Web/src/lib/api.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/api.ts` | `12-34, 285-317, 1040-1058, 1132-1180` (total `2242`) | Map `isAdministrator: !!data.isAdministrator` in `getMe()` (`line 299`); add optional `orgId?: string` parameter to `getBranding`, `updateBranding`, `resetBranding`, `getApiKeys`, `createApiKey`, `renameApiKey`, and `deleteApiKey` to attach explicit `'X-OrganizationId': orgId` header. |
| 8 | `Zepwire.Web/src/types.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/types.ts` | `93-106` (total `225`) | Add `isAdministrator?: boolean;` to `AdminUser` interface. |
| 9 | `Server/API/BrandingController.cs` | `/Users/sam/Documents/zepwire/Server/API/BrandingController.cs` | `1-103` (total `103`) | Enforce authenticated user resolution and `CanManageOrganizationAsync(user, safeOrgId)` in `Post` (`line 55`) and `Delete` (`line 93`), returning `Unauthorized()` / `Forbid()`; add optional `[FromForm] string? primaryColor = null, [FromForm] string? secondaryColor = null` parameters on `Post`. |
| 10 | `Server/API/ApiKeysController.cs` | `/Users/sam/Documents/zepwire/Server/API/ApiKeysController.cs` | `1-103` (total `103`) | Enforce `if (!user.IsServerAdmin && !user.IsAdministrator) return Forbid();` across `GetAll`, `Create`, `Rename`, and `Delete`; add `ResolveTargetOrganizationIdAsync(user)` to resolve and validate `OrganizationID` / `X-OrganizationId` header; pass `targetOrgId` to `_dataService.*ApiToken*` methods; return `BadRequest(result.Reason)` when `RenameApiToken` fails. |
| 11 | `Server/Services/Domain/IUserDataService.cs` | `/Users/sam/Documents/zepwire/Server/Services/Domain/IUserDataService.cs` | `31-35` (total `39`) | Add optional `string? organizationId = null` to `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, and `RenameApiToken`; change `RenameApiToken` return type from `Task` to `Task<Result>`. |
| 12 | `Server/Services/Domain/IOrganizationDataService.cs` | `/Users/sam/Documents/zepwire/Server/Services/Domain/IOrganizationDataService.cs` | `28` (total `34`) | Add optional `string? primaryColor = null, string? secondaryColor = null` parameters to `UpdateBrandingInfo`. |
| 13 | `Server/Services/DataService.cs` | `/Users/sam/Documents/zepwire/Server/Services/DataService.cs` | `666-699, 750-776, 795-805, 1121-1138, 2092-2126` (total `2816`) | Update `CreateApiToken`, `DeleteApiToken`, `RenameApiToken` (returning `Task<Result>`), and `GetAllApiTokens` to scope by validated `targetOrgId = !string.IsNullOrWhiteSpace(organizationId) ? organizationId : user.OrganizationID`; update `UpdateBrandingInfo` to persist `PrimaryColor` and `SecondaryColor`. |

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
| `Shared/Entities/BrandingInfo.cs` | `/Users/sam/Documents/zepwire/Shared/Entities/BrandingInfo.cs` | Tenant branding entity (`OrganizationId`, `Product`, `Icon`, `PrimaryColor`, `SecondaryColor`). |
| `Shared/Entities/ApiToken.cs` | `/Users/sam/Documents/zepwire/Shared/Entities/ApiToken.cs` | Tenant API key entity (`ID`, `Name`, `Secret`, `OrganizationID`, `LastUsed`). |
| `Shared/Entities/ZepwireUser.cs` | `/Users/sam/Documents/zepwire/Shared/Entities/ZepwireUser.cs` | User entity (`Id`, `UserName`, `OrganizationID`, `IsAdministrator`, `IsServerAdmin`, `UserOptions`). |
| `Server/Auth/ApiAuthorizationFilter.cs` | `/Users/sam/Documents/zepwire/Server/Auth/ApiAuthorizationFilter.cs` | Request filter enforcing `IsApiKeyAllowed`, `TabPermissions` map (`branding` -> `"branding"`, `apikeys` -> `"api-keys:view"`), and `X-OrganizationId` -> `OrganizationID` resolution. |
| `Server/Auth/RequiresPermissionAttribute.cs` | `/Users/sam/Documents/zepwire/Server/Auth/RequiresPermissionAttribute.cs` | Action-level filter checking `RolePermissionConfig` and `OrganizationID` header scoping. |
| `Server/Auth/OrganizationAdminRequirement.cs` | `/Users/sam/Documents/zepwire/Server/Auth/OrganizationAdminRequirement.cs` | Policy requirement marker (`PolicyName = "OrganizationAdminPolicy"`). |
| `Server/Auth/OrganizationAdminRequirementHandler.cs` | `/Users/sam/Documents/zepwire/Server/Auth/OrganizationAdminRequirementHandler.cs` | Policy handler checking `dbUser.IsServerAdmin \|\| dbUser.IsAdministrator` or role in `Server/System/MSP/IT Administrator`. |
| `Server/Models/RolePermissionConfig.cs` | `/Users/sam/Documents/zepwire/Server/Models/RolePermissionConfig.cs` | Canonical backend role-to-permission dictionary (`GetDefault()`). |
| `Server/Extensions/IHeaderDictionaryExtensions.cs` | `/Users/sam/Documents/zepwire/Server/Extensions/IHeaderDictionaryExtensions.cs` | `TryGetOrganizationId` helper checking `OrganizationID` then `X-OrganizationId`. |
| `Zepwire.Web/src/hooks/usePermission.ts` | `/Users/sam/Documents/zepwire/Zepwire.Web/src/hooks/usePermission.ts` | React hooks `usePermission()` and `usePermissionProps()` for UI element gating. |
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

### 2.1 `Zepwire.Web/src/components/Sidebar.tsx` (`lines 18-19, 103-132`)
**Objective**: Remove `Branding` and `API Keys` from the top-level sidebar navigation so they can only be accessed inside the `Organization` tab.

1. **Lines 18–19**: Remove unused `Key` and `Paintbrush` icon imports from `'lucide-react'` (verified via file inspection that neither icon is used elsewhere in `Sidebar.tsx`).
2. **Lines 103–132**: Remove `{ id: 'branding', label: 'Branding', icon: Paintbrush }` (`line 113`) and `{ id: 'api-keys', label: 'API Keys', icon: Key }` (`line 114`) from `navItems`.

**Exact Modification (`Zepwire.Web/src/components/Sidebar.tsx:103-122`)**:
```tsx
// BEFORE (lines 103-122):
  const navItems = [
    { id: 'dashboard', label: 'Overview', icon: LayoutGrid },
    { id: 'inventory', label: 'Devices', icon: Box },
    { id: 'device-Map', label: 'Device Map', icon: MapPin },
    { id: 'deployments', label: 'Deployments', icon: DownloadCloud },
    { id: 'remote-logs', label: 'Audit Logs', icon: ScrollText },
    { id: 'scripts', label: 'Scripting', icon: Terminal },
    { id: 'alerts', label: 'Monitoring & Alerts', icon: ShieldAlert },
    { id: 'organization', label: 'Organization', icon: Building },
    { id: 'user-management', label: 'User Roles', icon: Shield },
    { id: 'branding', label: 'Branding', icon: Paintbrush },
    { id: 'api-keys', label: 'API Keys', icon: Key },
    { id: 'webhooks', label: 'Webhooks', icon: Webhook },
    { id: 'self-service', label: 'App Store', icon: AppWindow },

// AFTER:
  const navItems = [
    { id: 'dashboard', label: 'Overview', icon: LayoutGrid },
    { id: 'inventory', label: 'Devices', icon: Box },
    { id: 'device-Map', label: 'Device Map', icon: MapPin },
    { id: 'deployments', label: 'Deployments', icon: DownloadCloud },
    { id: 'remote-logs', label: 'Audit Logs', icon: ScrollText },
    { id: 'scripts', label: 'Scripting', icon: Terminal },
    { id: 'alerts', label: 'Monitoring & Alerts', icon: ShieldAlert },
    { id: 'organization', label: 'Organization', icon: Building },
    { id: 'user-management', label: 'User Roles', icon: Shield },
    { id: 'webhooks', label: 'Webhooks', icon: Webhook },
    { id: 'self-service', label: 'App Store', icon: AppWindow },
```

---

### 2.2 `Zepwire.Web/src/App.tsx` (`lines 49-60, 128-136, 167, 586-621, 879-898`)
**Objective**: Eliminate standalone `<BrandingView />` and `<ApiKeysView />` rendering branches in `App.tsx`, add `orgInitialSubTab` state, and redirect any legacy navigation (`currentTab === 'branding' | 'api-keys'`, `#/branding`, `#/api-keys`, `/branding`, `/api-keys`) into `<OrganizationView initialSubTab={orgInitialSubTab} />`.

1. **Lines 49–50**: Remove unused top-level `import { BrandingView } from './components/BrandingView';` and `import { ApiKeysView } from './components/ApiKeysView';` from `App.tsx`, and import `OrgSubTab` from `'./components/OrganizationView'`.
2. **Lines 135–136**: Add `const [orgInitialSubTab, setOrgInitialSubTab] = useState<OrgSubTab>('general');` right next to `currentTab` state.
3. **Legacy Route / Hash & Tab Redirection Effect (insert after line 179)**:
   - Listen to initial `window.location.hash` / `window.location.pathname` (`#/branding`, `#/api-keys`, `/branding`, `/api-keys`) and any programmatic `currentTab === 'branding'` or `currentTab === 'api-keys'` transitions:
```tsx
  // Redirect legacy 'branding' and 'api-keys' tabs or URL hashes into OrganizationView sub-tabs
  useEffect(() => {
    const hash = window.location.hash.replace(/^#\/?/, '').toLowerCase();
    const path = window.location.pathname.replace(/^\/+/, '').toLowerCase();
    if (currentTab === 'branding' || hash === 'branding' || path === 'branding') {
      setOrgInitialSubTab('branding');
      setCurrentTab('organization');
      if (window.location.hash) window.history.replaceState(null, '', '#/organization');
    } else if (currentTab === 'api-keys' || hash === 'api-keys' || path === 'api-keys') {
      setOrgInitialSubTab('api-keys');
      setCurrentTab('organization');
      if (window.location.hash) window.history.replaceState(null, '', '#/organization');
    }
  }, [currentTab]);
```
4. **Lines 586–621**: Remove unused `currentTab === 'branding'` (`line 600`) and `currentTab === 'api-keys'` (`line 601`) header title branches (or keep `'Organization Management'` on `'organization'`).
5. **Lines 893–898**: Pass `initialSubTab={orgInitialSubTab}` to `<OrganizationView />` and remove the standalone `currentTab === 'branding'` (`line 896`) and `currentTab === 'api-keys'` (`line 898`) branches:
```tsx
// BEFORE (lines 893-899):
          ) : currentTab === 'organization' ? (
            <OrganizationView adminUser={loggedInUser} />
          ) : currentTab === 'branding' ? (
            <BrandingView adminUser={loggedInUser} />
          ) : currentTab === 'api-keys' ? (
            <ApiKeysView />
          ) : currentTab === 'webhooks' ? (

// AFTER:
          ) : currentTab === 'organization' ? (
            <OrganizationView
              adminUser={loggedInUser}
              initialSubTab={orgInitialSubTab}
            />
          ) : currentTab === 'webhooks' ? (
```

---

### 2.3 `Zepwire.Web/src/components/OrganizationView.tsx` (`lines 12-19, 86-161, 499-1387`)
**Objective**: Make `OrganizationView` the single command center for Organization Settings, Members & Invitations, Branding, and API Keys, keeping the MSP Client Workspaces Command Center persistently above the sub-tab bar so workspace switching immediately updates all sub-tabs.

1. **Imports & Types (`lines 12-25`)**:
   - Import `Paintbrush` along with existing Lucide icons (`Building`, `Users`, `Key`, `Shield`, etc.).
   - Import `BrandingView` from `'./BrandingView'` and `ApiKeysView` from `'./ApiKeysView'`.
   - Import `usePermission` from `'../hooks/usePermission'` and `PERMISSIONS`, `isOrganizationAdmin` from `'../lib/permissions'`.
   - Export the sub-tab union type and update `OrganizationViewProps`:
```tsx
export type OrgSubTab = 'general' | 'members' | 'branding' | 'api-keys';

interface OrganizationViewProps {
  adminUser?: AdminUser | null;
  initialSubTab?: OrgSubTab;
}
```
2. **State & Permission Resolution (`lines 86-161`)**:
   - Accept `{ adminUser, initialSubTab = 'general' }: OrganizationViewProps`.
   - Add `const [activeSubTab, setActiveSubTab] = useState<OrgSubTab>(initialSubTab);`.
   - Compute sub-tab RBAC flags using `usePermission()` and `isOrganizationAdmin(adminUser)`:
```tsx
  const { hasPermission } = usePermission();
  const isOrgAdmin = isOrganizationAdmin(adminUser);
  const canAccessBranding = isOrgAdmin && hasPermission(PERMISSIONS.BRANDING_VIEW);
  const canAccessApiKeys = isOrgAdmin && hasPermission(PERMISSIONS.API_KEYS_VIEW);
```
   - Synchronize `activeSubTab` when `initialSubTab` prop changes, falling back to `'general'` if the user lacks permission for a restricted sub-tab:
```tsx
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
   - **Top Header (`lines 501-518`)**: Keep as-is (`Organization Management` header + active workspace badge).
   - **MSP Client Workspaces Command Center (`lines 521-620`)**: Keep **above** the sub-tab bar so MSP admins can switch `activeOrgId` (`handleSwitchWorkspace` at `lines 157-161`) from any sub-tab (`general`, `members`, `branding`, or `api-keys`) and see the active workspace indicator at all times.
   - **Sub-Tab Navigation Bar (insert at line 621, immediately after MSP Command Center)**:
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
     - `activeSubTab === 'general'`: Renders the Organization Details & Agent Fleet Updates card (`lines 625-777`), Organization Security & Agent Configuration card (`lines 1031-1255`), and Organization Network & Policy Lists card (`lines 1258-1384`).
       - **Important Bug Fix at `line 764`**: Change `value={orgId}` to `value={activeOrgId}` on the read-only Organization ID input so switching MSP client workspaces displays the currently active workspace ID rather than only the parent org ID.
     - `activeSubTab === 'members'`: Renders the Users card (`lines 779-915`) and Invitations card (`lines 917-1028`).
     - `activeSubTab === 'branding' && canAccessBranding`: Renders `<BrandingView adminUser={adminUser} activeOrgId={activeOrgId} />`.
     - `activeSubTab === 'api-keys' && canAccessApiKeys`: Renders `<ApiKeysView adminUser={adminUser} activeOrgId={activeOrgId} />`.

---

### 2.4 `Zepwire.Web/src/components/BrandingView.tsx` (`lines 15-111, 122-218`)
**Objective**: Scope `BrandingView` to the active organization (`activeOrgId`) transferred from `OrganizationView`, re-fetch branding whenever the MSP workspace changes, and apply RBAC permission props.

1. **Props & Active Organization Resolution (`lines 15-35`)**:
```tsx
interface BrandingViewProps {
  adminUser?: AdminUser | null;
  activeOrgId?: string;
}

export function BrandingView({ adminUser, activeOrgId }: BrandingViewProps) {
  const effectiveOrgId =
    activeOrgId ||
    localStorage.getItem('activeOrgId') ||
    adminUser?.organizationId ||
    'default';
```
2. **Dynamic Fetching & Event Listener (`lines 36-57`)**:
   - Replace `adminUser?.organizationId` references in `useEffect`, `fetchBranding`, `handleSave`, and `handleReset` with `effectiveOrgId`, and pass `effectiveOrgId` to `api.getBranding(effectiveOrgId)`, `api.updateBranding(effectiveOrgId, formData)`, and `api.resetBranding(effectiveOrgId)`.
   - Listen to `zepwire_org_switched` so switching workspaces immediately reloads branding:
```tsx
  const fetchBranding = useCallback(async (targetOrgId: string) => {
    if (!targetOrgId) return;
    setIsLoading(true);
    try {
      const data = await api.getBranding(targetOrgId);
      setProductName(data.product || 'Zepwire');
      if (data.icon) {
        setIconBase64(`data:image/png;base64,${data.icon}`);
      } else {
        setIconBase64(null);
      }
      setIconFile(null);
    } catch (err: any) {
      setError(err.message || 'Failed to load branding');
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    fetchBranding(effectiveOrgId);
  }, [effectiveOrgId, fetchBranding]);

  useEffect(() => {
    const onOrgSwitch = (e: any) => {
      const switchedOrgId = e.detail?.orgId || localStorage.getItem('activeOrgId') || effectiveOrgId;
      if (switchedOrgId) fetchBranding(switchedOrgId);
    };
    window.addEventListener('zepwire_org_switched', onOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', onOrgSwitch);
  }, [effectiveOrgId, fetchBranding]);
```

---

### 2.5 `Zepwire.Web/src/components/ApiKeysView.tsx` (`lines 22-117, 220-320`)
**Objective**: Scope `ApiKeysView` to `activeOrgId` inside `OrganizationView`, reload keys when the active organization changes, clear stale newly-created secret banners on workspace switch, and enforce RBAC guards.

1. **Props & Active Organization Sync (`lines 22-55`)**:
```tsx
interface ApiKeysViewProps {
  adminUser?: AdminUser | null;
  activeOrgId?: string;
}

export function ApiKeysView({ adminUser, activeOrgId }: ApiKeysViewProps = {}) {
  const effectiveOrgId =
    activeOrgId ||
    localStorage.getItem('activeOrgId') ||
    adminUser?.organizationId ||
    '';
```
2. **Dynamic Fetching on `effectiveOrgId` & `zepwire_org_switched` (`lines 42-55`)**:
   - Pass `effectiveOrgId` to `api.getApiKeys(effectiveOrgId)`, `api.createApiKey(newKeyName.trim(), effectiveOrgId)`, `api.renameApiKey(id, editName.trim(), effectiveOrgId)`, and `api.deleteApiKey(keyToRevoke.id, effectiveOrgId)`.
   - Re-run `fetchKeys()` and clear `createdKey` whenever `effectiveOrgId` changes or `zepwire_org_switched` fires:
```tsx
  useEffect(() => {
    setCreatedKey(null);
    fetchKeys(effectiveOrgId);
  }, [effectiveOrgId]);

  useEffect(() => {
    const onOrgSwitch = (e: any) => {
      const switchedOrgId = e.detail?.orgId || localStorage.getItem('activeOrgId') || effectiveOrgId;
      setCreatedKey(null);
      fetchKeys(switchedOrgId);
    };
    window.addEventListener('zepwire_org_switched', onOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', onOrgSwitch);
  }, [effectiveOrgId]);
```

---

### 2.6 `Zepwire.Web/src/lib/api.ts` (`lines 285-317, 1040-1058, 1132-1180`) & `Zepwire.Web/src/types.ts` (`lines 93-106`)
**Objective**: Expose `isAdministrator` on `AdminUser` from `/api/Me` and allow explicit `orgId` override on Branding and API Key client calls.

1. **`Zepwire.Web/src/types.ts` (`lines 93-106`)**:
```ts
export interface AdminUser {
  id?: string;
  name: string;
  email: string;
  role: string;
  avatar: string;
  organizationId: string;
  organizationName: string;
  isMspAccount?: boolean;
  isServerAdmin?: boolean;
  isAdministrator?: boolean;
  twoFactorEnabled?: boolean;
  customPermissions?: string[];
}
```
2. **`Zepwire.Web/src/lib/api.ts` (`line 299`)**:
   - In `getMe()`, include `isAdministrator: !!data.isAdministrator` in the returned `AdminUser` object:
```ts
        isServerAdmin: !!data.isServerAdmin,
        isAdministrator: !!data.isAdministrator,
        twoFactorEnabled: !!data.twoFactorEnabled
```
3. **`Zepwire.Web/src/lib/api.ts` (`lines 1040-1058` and `1132-1180`)**:
   - Update `getBranding`, `updateBranding`, `resetBranding` (`lines 1041-1057`) and `getApiKeys`, `createApiKey`, `renameApiKey`, `deleteApiKey` (`lines 1143-1179`) to accept an optional `orgId?: string` and merge `{ 'X-OrganizationId': orgId }` into the request headers when provided:
```ts
  // Phase 2: Branding (lines 1040-1057)
  async getBranding(organizationId: string) {
    try {
      const opts = getFetchOptions('GET');
      if (organizationId) {
        opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': organizationId };
      }
      const res = await fetch(`${API_URL}/api/Branding/${organizationId}`, opts);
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
    const res = await fetch(`${API_URL}/api/Branding/${organizationId}`, opts);
    if (!res.ok) throw new Error("Failed to save branding");
  },
  async resetBranding(organizationId: string) {
    const opts = getFetchOptions('DELETE');
    if (organizationId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': organizationId };
    }
    const res = await fetch(`${API_URL}/api/Branding/${organizationId}`, opts);
    if (!res.ok) throw new Error("Failed to reset branding");
  },
```
```ts
  // Phase 3: API Keys & Webhooks (lines 1143-1179)
  async getApiKeys(orgId?: string): Promise<ApiKeyToken[]> {
    try {
      const opts = getFetchOptions('GET');
      if (orgId) {
        opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': orgId };
      }
      const res = await fetch(`${API_URL}/api/ApiKeys`, opts);
      if (res.ok) {
        const data = await res.json();
        saveLocalApiKeys(data);
        return data;
      }
    } catch { /* fallback */ }
    return getLocalApiKeys();
  },
  async createApiKey(name: string, orgId?: string): Promise<{ id: string; name: string; secret: string; lastUsed?: string }> {
    const opts = getFetchOptions('POST', { name });
    if (orgId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': orgId };
    }
    const res = await fetch(`${API_URL}/api/ApiKeys`, opts);
    if (!res.ok) throw new Error("Failed to create API key");
    return await res.json();
  },
  async renameApiKey(id: string, newName: string, orgId?: string) {
    const opts = getFetchOptions('PUT', { newName });
    if (orgId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': orgId };
    }
    const res = await fetch(`${API_URL}/api/ApiKeys/${id}/rename`, opts);
    if (!res.ok) throw new Error("Failed to rename API key");
  },
  async deleteApiKey(id: string, orgId?: string) {
    const opts = getFetchOptions('DELETE');
    if (orgId) {
      opts.headers = { ...(opts.headers as Record<string, string>), 'X-OrganizationId': orgId };
    }
    const res = await fetch(`${API_URL}/api/ApiKeys/${id}`, opts);
    if (!res.ok) throw new Error("Failed to revoke API key");
  },
```

---

## 3. Requirement R2 Plan — Frontend and Backend RBAC & Multi-Tenant Scoping Updates

### 3.1 Frontend RBAC Updates

#### 3.1.1 `Zepwire.Web/src/lib/permissions.ts` (`lines 48-60, 140-183, 316-366`)
1. **Add `ORG_ADMIN_ROLES` and `isOrganizationAdmin(user)` Helper** (aligned with `Server/Auth/OrganizationAdminRequirementHandler.cs:33-36` and `Server/Models/RolePermissionConfig.cs:19-87`):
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
    isAdministrator?: boolean;
  } | null
): boolean {
  if (!user) return false;
  if (user.isServerAdmin || user.isAdministrator) return true;
  if (user.role && ORG_ADMIN_ROLES.has(user.role.trim())) return true;
  return false;
}
```
2. **Update `deriveAllowedTabs(resolvedPermissions)` (`lines 316-366`)**:
   - Remove standalone `tabs.add('api-keys')` (`line 347`) and `tabs.add('branding')` (`line 354`) so `'branding'` and `'api-keys'` are NEVER returned as top-level sidebar tabs.
   - Instead, if a user has `PERMISSIONS.ORGANIZATION_VIEW`, `PERMISSIONS.BRANDING_VIEW`, or `PERMISSIONS.API_KEYS_VIEW`, grant the `'organization'` top-level tab:
```ts
// BEFORE (lines 340-356):
  if (has(PERMISSIONS.ORGANIZATION_VIEW) || has('organization')) {
    tabs.add('organization');
  }
  if (has(PERMISSIONS.USERS_VIEW) || has('user-management')) {
    tabs.add('user-management');
  }
  if (has(PERMISSIONS.API_KEYS_VIEW) || has('api-keys')) {
    tabs.add('api-keys');
  }
  if (has(PERMISSIONS.WEBHOOKS_VIEW) || has('webhooks')) {
    tabs.add('webhooks');
  }
  if (has(PERMISSIONS.SELF_SERVICE_VIEW) || has('self-service')) {
    tabs.add('self-service');
  }
  if (has(PERMISSIONS.BRANDING_VIEW) || has('branding')) {
    tabs.add('branding');
  }

// AFTER:
  if (
    has(PERMISSIONS.ORGANIZATION_VIEW) ||
    has('organization') ||
    has(PERMISSIONS.BRANDING_VIEW) ||
    has('branding') ||
    has(PERMISSIONS.API_KEYS_VIEW) ||
    has('api-keys')
  ) {
    tabs.add('organization');
  }
  if (has(PERMISSIONS.USERS_VIEW) || has('user-management')) {
    tabs.add('user-management');
  }
  if (has(PERMISSIONS.WEBHOOKS_VIEW) || has('webhooks')) {
    tabs.add('webhooks');
  }
  if (has(PERMISSIONS.SELF_SERVICE_VIEW) || has('self-service')) {
    tabs.add('self-service');
  }
```

#### 3.1.2 UI Permission Guards in `OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx`
1. **`OrganizationView.tsx`**:
   - Sub-tab buttons for `Branding` (`data-testid="org-subtab-branding"`) and `API Keys` (`data-testid="org-subtab-api-keys"`) are rendered ONLY when `canAccessBranding` (`isOrganizationAdmin(adminUser) && hasPermission(PERMISSIONS.BRANDING_VIEW)`) and `canAccessApiKeys` (`isOrganizationAdmin(adminUser) && hasPermission(PERMISSIONS.API_KEYS_VIEW)`) evaluate to `true`.
   - Even if `initialSubTab="branding"` or `initialSubTab="api-keys"` is passed for a non-admin user (e.g., `Support Technician`, `L1 Technician`, `Billing / Auditor`), `OrganizationView` automatically falls back to `activeSubTab = 'general'` and does not mount `<BrandingView />` or `<ApiKeysView />`.
2. **`BrandingView.tsx`**:
   - Call `const brandingPermProps = usePermissionProps(PERMISSIONS.BRANDING_VIEW);` and `const canManageBranding = isOrganizationAdmin(adminUser) && !brandingPermProps.disabled;`.
   - If `!canManageBranding`, render a clear read-only/access-denied alert banner (`data-testid="branding-rbac-denied"`) and disable the product name `<input>`, file upload `<input>`, `Reset Defaults` `<button>`, and `Save Changes` `<button>` (`disabled={!canManageBranding || isSaving}`).
3. **`ApiKeysView.tsx`**:
   - Compute:
     - `const isOrgAdmin = isOrganizationAdmin(adminUser ?? { role: 'MSP Administrator', isAdministrator: true });` (when `adminUser` is explicitly provided as a non-admin user, `isOrgAdmin` is `false`; default fallback preserves standalone unit-test rendering if `adminUser` is omitted).
     - `const viewPermProps = usePermissionProps(PERMISSIONS.API_KEYS_VIEW);`
     - `const createPermProps = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);`
     - `const deletePermProps = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);`
   - Gate `Generate New Key` button with `disabled={!isOrgAdmin || createPermProps.disabled}`, inline `Rename` action with `disabled={!isOrgAdmin || createPermProps.disabled}`, and `Revoke` button with `disabled={!isOrgAdmin || deletePermProps.disabled}`.

---

### 3.2 Backend RBAC & Multi-Tenant Scoping Updates

#### 3.2.1 Trace of Existing Filter & Policy Layer & Why Defense-in-Depth Is Required
1. **Request Filter Layer (`Server/Auth/ApiAuthorizationFilter.cs:24-297`)**:
   - Maps route segment `"branding"` -> `"branding"` (`line 36`) and `"apikeys"` -> `"api-keys:view"` (`line 39`).
   - Blocks API token callers (`X-Api-Key`) from accessing any administrative endpoint in `TabPermissions` (`lines 108-115`), returning `403 Forbidden` (`"API tokens cannot access administrative endpoints."`).
   - Resolves `X-OrganizationId` header (`lines 192-218`): if `requestedOrgId != userOrgId`, only allows switching if `isServerAdmin` or `await _dataService.IsChildOrganizationAsync(userOrgId, requestedOrgId!)`, then writes the validated tenant ID to `HttpContext.Request.Headers["OrganizationID"]`.
2. **Action Permission Filter Layer (`Server/Auth/RequiresPermissionAttribute.cs:15-89`)**:
   - Checks `RolePermissionConfig` (`Server/Models/RolePermissionConfig.cs:19-87`) for the action's granular permission (`"branding"`, `"api-keys:view"`, `"api-keys:create"`, `"api-keys:delete"`).
3. **Why Controller-Level & Service-Level Hardening Is Required**:
   - **Route Parameter Bypass (`GAP-1`)**: `BrandingController.Post(string organizationId, ...)` and `BrandingController.Delete(string organizationId)` take `{organizationId}` from the URL path (`/api/Branding/{organizationId}`), NOT from `Request.Headers["OrganizationID"]`. `ApiAuthorizationFilter` checks `X-OrganizationId` header, NOT the `{organizationId}` route parameter! Without controller-level validation in `BrandingController`, `Org1Admin` can pass `X-OrganizationId: Org1.ID` (passing the filter) while calling `POST /api/Branding/{Org2.ID}`, overwriting `Org2`'s branding.
   - **Direct Controller Invocation in Tests (`Tests/E2E.Tests` & `Tests/Server.Tests`)**: Test suites often instantiate `BrandingController` or `ApiKeysController` directly via `CreateBrandingController(http)` / `CreateApiKeysController(http)` without running the ASP.NET middleware/filter pipeline. Enforcing admin RBAC and tenant ownership inside the controllers and `DataService` guarantees defense-in-depth for both HTTP requests and direct controller calls.

---

#### 3.2.2 `Server/API/BrandingController.cs` (`lines 25-103`) — Addressing GAP-1 & GAP-2
1. **Preserve Anonymous Read Access**:
   - `GET /api/Branding/{organizationId}` (`line 25`) and `GET /api/Branding` (`line 37`) remain public (`[AllowAnonymous]` / no auth filter) so unauthenticated login pages and agents can fetch tenant branding (`Tier1_FeatureCoverageTests.R1_BrandingEndpoint_AnonymousPublicAccessAllowedForGet`).
2. **Add Helper `AuthorizeOrganizationBrandingAdminAsync(string targetOrgId)`**:
   - Resolves the authenticated user via `User.Identity?.IsAuthenticated == true` and `_dataService.GetUserByName($"{User.Identity?.Name}")`.
   - Returns `Unauthorized()` (`401`) if unauthenticated or user record not found.
   - Verifies that the user is an administrator (`user.IsServerAdmin || user.IsAdministrator`) AND is authorized to manage `targetOrgId`:
     - `user.IsServerAdmin == true`, OR
     - `string.Equals(user.OrganizationID, targetOrgId, StringComparison.Ordinal)`, OR
     - `await _dataService.IsChildOrganizationAsync(user.OrganizationID, targetOrgId) == true`.
   - Returns `Forbid()` (`403`) if any check fails.
3. **Support Optional `primaryColor` and `secondaryColor` Form Parameters on `Post` (`GAP-2`)**:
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
                return BadRequest("Icon file size exceeds the 1 MB limit.");
            }

            var ext = Path.GetExtension(icon.FileName)?.ToLowerInvariant();
            if (string.IsNullOrEmpty(ext) || !FileUploadSecurity.AllowedBrandingIconExtensions.Contains(ext))
            {
                return BadRequest("Unsupported icon format. Allowed formats: PNG, JPG, JPEG, ICO, WEBP. SVG is not supported for security reasons.");
            }

            using var checkStream = icon.OpenReadStream();
            if (!FileUploadSecurity.ValidateImageSignature(checkStream, ext))
            {
                return BadRequest("File content does not match the declared image format signature.");
            }

            using var ms = new MemoryStream();
            await icon.CopyToAsync(ms);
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
        if (!user.IsServerAdmin && !user.IsAdministrator)
        {
            return Forbid();
        }

        if (user.IsServerAdmin || string.Equals(user.OrganizationID, targetOrgId, StringComparison.Ordinal))
        {
            return null;
        }

        var isChild = await _dataService.IsChildOrganizationAsync(user.OrganizationID, targetOrgId);
        if (!isChild)
        {
            return Forbid();
        }

        return null;
    }
```

---

#### 3.2.3 `Server/API/ApiKeysController.cs` (`lines 10-103`) — Addressing GAP-3
1. **Controller-Level Admin Gate**:
   - In `GetAll`, `Create`, `Rename`, and `Delete`, after resolving `userResult = await _dataService.GetUserByName($"{User.Identity?.Name}")`, verify:
     ```csharp
     if (!userResult.Value.IsServerAdmin && !userResult.Value.IsAdministrator)
     {
         return Forbid();
     }
     ```
2. **Active Organization Resolution Helper (`ResolveTargetOrganizationIdAsync(ZepwireUser user)`)**:
   - Reads `Request.Headers.TryGetOrganizationId(out var requestedOrgId)`.
   - If `requestedOrgId` is missing or equals `user.OrganizationID`, returns `user.OrganizationID`.
   - If `user.IsServerAdmin` or `await _dataService.IsChildOrganizationAsync(user.OrganizationID, requestedOrgId)` is `true`, returns `requestedOrgId`.
   - Otherwise (e.g., an attacker spoofed `X-OrganizationId: Org2.ID` without running `ApiAuthorizationFilter`), safely falls back to `user.OrganizationID` so cross-tenant header spoofing is impossible even in direct controller calls (`Tier2_BoundaryAndCornerCasesTests.T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2` and `Tier3_CrossFeatureCombinationsTests.T3_Pairwise_MspAdmin_BlockedFromUnauthorizedUnrelatedTenant`).
3. **Pass `targetOrgId` to `_dataService` Methods & Handle `RenameApiToken` Result**:
   - `GetAll`: `var apiTokens = _dataService.GetAllApiTokens(user.Id, targetOrgId);`
   - `Create`: `var createResult = await _dataService.CreateApiToken(user.Id, request.Name, secretHash, targetOrgId);`
   - `Rename`: `var renameResult = await _dataService.RenameApiToken(user.Id, id, request.NewName, targetOrgId); if (!renameResult.IsSuccess) return BadRequest(renameResult.Reason);`
   - `Delete`: `var deleteResult = await _dataService.DeleteApiToken(user.Id, id, targetOrgId); if (!deleteResult.IsSuccess) return BadRequest(deleteResult.Reason);`

**Exact Replacement for `Server/API/ApiKeysController.cs` (`lines 22-102`)**:
```csharp
    [HttpGet]
    [RequiresPermission("api-keys:view")]
    public async Task<ActionResult<IEnumerable<ApiToken>>> GetAll()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!user.IsServerAdmin && !user.IsAdministrator)
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var apiTokens = _dataService.GetAllApiTokens(user.Id, targetOrgId);
        return Ok(apiTokens);
    }

    [HttpPost]
    [RequiresPermission("api-keys:create")]
    public async Task<IActionResult> Create([FromBody] CreateKeyRequest request)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!user.IsServerAdmin && !user.IsAdministrator)
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var secret = RandomGenerator.GenerateString(48);
        var secretHash = new PasswordHasher<string>().HashPassword(string.Empty, secret);

        var createResult = await _dataService.CreateApiToken(user.Id, request.Name, secretHash, targetOrgId);
        if (!createResult.IsSuccess)
        {
            return BadRequest(createResult.Reason);
        }

        return Ok(new
        {
            Token = createResult.Value,
            Secret = secret
        });
    }

    [HttpPut("{id}/rename")]
    [RequiresPermission("api-keys:create")]
    public async Task<IActionResult> Rename(string id, [FromBody] RenameKeyRequest request)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!user.IsServerAdmin && !user.IsAdministrator)
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var renameResult = await _dataService.RenameApiToken(user.Id, id, request.NewName, targetOrgId);
        if (!renameResult.IsSuccess)
        {
            return BadRequest(renameResult.Reason);
        }

        return Ok(new { Id = id, Name = request.NewName });
    }

    [HttpDelete("{id}")]
    [RequiresPermission("api-keys:delete")]
    public async Task<IActionResult> Delete(string id)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess || userResult.Value is null)
        {
            return Unauthorized();
        }

        var user = userResult.Value;
        if (!user.IsServerAdmin && !user.IsAdministrator)
        {
            return Forbid();
        }

        var targetOrgId = await ResolveTargetOrganizationIdAsync(user);
        var deleteResult = await _dataService.DeleteApiToken(user.Id, id, targetOrgId);
        if (!deleteResult.IsSuccess)
        {
            return BadRequest(deleteResult.Reason);
        }

        return Ok(new { Id = id, Deleted = true });
    }

    private async Task<string> ResolveTargetOrganizationIdAsync(ZepwireUser user)
    {
        if (Request?.Headers != null &&
            Request.Headers.TryGetOrganizationId(out var requestedOrgId) &&
            !string.IsNullOrWhiteSpace(requestedOrgId) &&
            !string.Equals(requestedOrgId, user.OrganizationID, StringComparison.Ordinal))
        {
            if (user.IsServerAdmin || await _dataService.IsChildOrganizationAsync(user.OrganizationID, requestedOrgId))
            {
                return requestedOrgId;
            }
        }

        return user.OrganizationID;
    }
```

---

#### 3.2.4 `Server/Services/Domain/IUserDataService.cs`, `Server/Services/Domain/IOrganizationDataService.cs`, and `Server/Services/DataService.cs` — Addressing GAP-2 & GAP-4

1. **`Server/Services/Domain/IUserDataService.cs` (`lines 31-35`)**:
   - Add optional `string? organizationId = null` parameter to `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, and `RenameApiToken`.
   - Keep `GetAllApiTokens` synchronous (`ApiToken[] GetAllApiTokens(string userId, string? organizationId = null);`) to preserve binary/source compatibility with all existing callers.
   - Change `RenameApiToken` return type from `Task` to `Task<Result>` so callers can inspect `IsSuccess` / `Reason`.
```csharp
    Task<Result<ApiToken>> CreateApiToken(string userId, string tokenName, string secretHash, string? organizationId = null);
    Task<Result> DeleteApiToken(string userId, string tokenId, string? organizationId = null);
    ApiToken[] GetAllApiTokens(string userId, string? organizationId = null);
    Task<Result> RenameApiToken(string userId, string tokenId, string newTokenName, string? organizationId = null);
```

2. **`Server/Services/Domain/IOrganizationDataService.cs` (`line 28`)**:
   - Add optional `string? primaryColor = null, string? secondaryColor = null` parameters to `UpdateBrandingInfo`:
```csharp
    Task UpdateBrandingInfo(string organizationId, string? productName, byte[]? iconBytes, string? primaryColor = null, string? secondaryColor = null);
```

3. **`Server/Services/DataService.cs` (`lines 666-699, 750-776, 795-805, 1121-1138, 2092-2126`)**:
   - **`CreateApiToken` (`lines 666-699`)**:
```csharp
    public async Task<Result<ApiToken>> CreateApiToken(string userId, string tokenName, string secretHash, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.Id == userId);

        if (user is null)
        {
            return Result.Fail<ApiToken>("User not found.");
        }

        var targetOrgId = !string.IsNullOrWhiteSpace(organizationId)
            ? organizationId
            : user.OrganizationID;

        var newToken = new ApiToken()
        {
            Name = InputValidation.SanitizeString(tokenName, 100),
            OrganizationID = targetOrgId,
            Secret = secretHash
        };
        dbContext.ApiTokens.Add(newToken);
        await dbContext.SaveChangesAsync();
        _logger.LogInformation("API token created. Token: {tokenId}. User: {userId}. Org: {orgId}.", newToken.ID, userId, targetOrgId);
        return Result.Ok(newToken);
    }
```
   - **`DeleteApiToken` (`lines 750-776`)**:
```csharp
    public async Task<Result> DeleteApiToken(string userId, string tokenId, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.Id == userId);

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
        _logger.LogInformation("API token deleted. Token: {tokenId}. User: {userId}. Org: {orgId}.", tokenId, userId, targetOrgId);
        return Result.Ok();
    }
```
   - **`RenameApiToken` (`lines 795-805`)**:
```csharp
    public async Task<Result> RenameApiToken(string userId, string tokenId, string newTokenName, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = await dbContext.Users
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.Id == userId);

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

        token.Name = InputValidation.SanitizeString(newTokenName, 100);
        await dbContext.SaveChangesAsync();
        _logger.LogInformation("API token renamed. Token: {tokenId}. User: {userId}. Org: {orgId}.", tokenId, userId, targetOrgId);
        return Result.Ok();
    }
```
   - **`GetAllApiTokens` (`lines 1121-1138`)**:
```csharp
    public ApiToken[] GetAllApiTokens(string userId, string? organizationId = null)
    {
        using var dbContext = _appDbFactory.GetContext();

        var user = dbContext.Users
            .Include(x => x.Organization)
            .FirstOrDefault(x => x.Id == userId);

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
   - **`UpdateBrandingInfo` (`lines 2092-2126`)**:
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
            organization.BrandingInfo.Product = InputValidation.SanitizeString(productName, 25);
        }

        if (iconBytes is not null && iconBytes.Length > 0)
        {
            organization.BrandingInfo.Icon = iconBytes;
        }

        if (!string.IsNullOrWhiteSpace(primaryColor))
        {
            organization.BrandingInfo.PrimaryColor = InputValidation.SanitizeString(primaryColor, 20);
        }

        if (!string.IsNullOrWhiteSpace(secondaryColor))
        {
            organization.BrandingInfo.SecondaryColor = InputValidation.SanitizeString(secondaryColor, 20);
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
