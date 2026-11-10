# Frontend Architecture Investigation & Implementation Plan Input (`Zepwire.Web`)

**Agent**: `teamwork_explorer_plan_1`  
**Date**: 2026-11-02T17:25:00Z  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_plan_1/`  
**Handoff Type**: Hard (Task Complete)

**Core Summary**: Branding (`BrandingView.tsx`) and API Keys (`ApiKeysView.tsx`) are currently exposed as top-level sidebar tabs in `Sidebar.tsx`, routed directly in `App.tsx`, and included as standalone top-level tabs in `deriveAllowedTabs` (`permissions.ts`), while `OrganizationView.tsx` renders a single un-tabbed vertical layout. Moving Branding and API Keys into sub-tabs inside `OrganizationView.tsx`, removing top-level sidebar links/tabs, adding legacy route/tab redirection in `App.tsx`, and enforcing organization-administrator + RBAC permission checks across `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`, and `permissions.ts` cleanly fulfills all frontend requirements (`F1`–`F5`, `F9`, `F10`).

---

## 1. Observation

### 1.1 Navigation & Entry Points (`Sidebar.tsx`, `App.tsx`, `Topbar.tsx`)
1. **`Zepwire.Web/src/components/Sidebar.tsx`**:
   - Lines 18–19: Imports `Paintbrush` and `Key` icons from `'lucide-react'`.
   - Lines 103–123 (`navItems` array):
     ```tsx
     { id: 'organization', label: 'Organization', icon: Briefcase }, // line 112
     { id: 'branding', label: 'Branding', icon: Paintbrush },        // line 113
     { id: 'api-keys', label: 'API Keys', icon: Key },               // line 114
     ```
   - Lines 123–132 (`navItems.filter`):
     ```tsx
     if (['server-logs', 'server-config', 'server-tenants'].includes(item.id) && !adminUser.isServerAdmin) {
       return false;
     }
     if (item.id === 'dashboard') return true;
     if (allowedTabs) {
       return allowedTabs.includes(item.id);
     }
     return true;
     ```
   - Line 341: Clicking a sidebar item calls `onClick={() => { onTabChange(item.id); setMobileMenuOpen(false); }}`.

2. **`Zepwire.Web/src/App.tsx`**:
   - Lazy-loaded view imports:
     - Line 49: `const OrganizationView = lazy(() => import('./components/OrganizationView'));`
     - Line 57: `const ApiKeysView = lazy(() => import('./components/ApiKeysView'));`
     - Line 60: `const BrandingView = lazy(() => import('./components/BrandingView'));`
   - Active tab and URL state:
     - Lines 128–130: `const [currentTab, setCurrentTab] = useState<string>(() => { return localStorage.getItem('zepwire_current_tab') || 'dashboard'; });`
     - Lines 134–136: `useEffect(() => { localStorage.setItem('zepwire_current_tab', currentTab); }, [currentTab]);`
     - Line 167: `const [urlHash, setUrlHash] = useState<string>(() => window.location.hash);`
   - Permission calculation in `App.tsx`:
     - Lines 586–592:
       ```tsx
       const userPermissions = loggedInUser
         ? (loggedInUser.isServerAdmin
             ? ALL_PERMISSION_IDS
             : (loggedInUser.allowedPermissions ?? DEFAULT_ROLE_PERMISSIONS[loggedInUser.role] ?? ['dashboard']))
         : [];
       const allowedTabs = loggedInUser ? deriveAllowedTabs(userPermissions, loggedInUser.isServerAdmin) : ['dashboard'];
       ```
   - Tab rendering in `renderTabContent()` (lines 615–930):
     - Lines 616–621:
       ```tsx
       if (!allowedTabs.includes(currentTab)) {
         return <ForbiddenView onReturnToDashboard={() => setCurrentTab('dashboard')} />;
       }
       ```
     - Lines 879–880:
       ```tsx
       case 'organization':
         return <OrganizationView adminUser={loggedInUser} />;
       ```
     - Lines 895–898:
       ```tsx
       case 'branding':
         return <BrandingView adminUser={loggedInUser} />;
       case 'api-keys':
         return <ApiKeysView />;
       ```
   - Sidebar invocation at line 1020: `<Sidebar currentTab={currentTab} onTabChange={handleTabChange} ... allowedTabs={allowedTabs} />`.

3. **Other Navigation / Command Palette Components**:
   - `Zepwire.Web/src/components/Topbar.tsx` (lines 1–800): Search bar and quick actions only navigate to `'hardware-details'`, `'inventory'`, `'groups'`, and `'add-asset'`. Zero references to `'branding'` or `'api-keys'`.
   - `grep_search` across `Zepwire.Web/src/` confirms no other components navigate to `'branding'` or `'api-keys'`.

---

### 1.2 Organization View & Sub-Views (`OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`, `api.ts`)
1. **`Zepwire.Web/src/components/OrganizationView.tsx` (lines 1–1387)**:
   - Component signature (line 12): `export default function OrganizationView({ adminUser }: { adminUser: AdminUser })`
   - Active organization state (line 13):
     ```tsx
     const [activeOrgId, setActiveOrgId] = useState<string>(() => localStorage.getItem('activeOrgId') || adminUser.organizationId);
     ```
   - Permission hooks (lines 15–19):
     ```tsx
     const { disabledProps: editSettingsProps } = usePermissionProps(PERMISSIONS.ORGANIZATION_EDIT_SETTINGS);
     const { disabledProps: manageUsersProps } = usePermissionProps(PERMISSIONS.ORGANIZATION_MANAGE_USERS);
     const { disabledProps: sendInvitesProps } = usePermissionProps(PERMISSIONS.ORGANIZATION_SEND_INVITES);
     const { disabledProps: revokeInvitesProps } = usePermissionProps(PERMISSIONS.ORGANIZATION_REVOKE_INVITES);
     ```
   - Event listener for workspace switch (lines 86–93):
     ```tsx
     useEffect(() => {
       const handleOrgSwitch = (e: any) => {
         const newOrgId = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser.organizationId;
         setActiveOrgId(newOrgId);
       };
       window.addEventListener('zepwire_org_switched', handleOrgSwitch);
       return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
     }, [adminUser.organizationId]);
     ```
   - Data fetching on `activeOrgId` change (lines 95–155): Fetches `api.getOrganizationName(activeOrgId)`, `api.getUsers()`, `api.getRelayPreset(activeOrgId)`, `api.getInvites()`, `api.getOrgConfig(activeOrgId)`, and (when `adminUser.isMspAccount || adminUser.isServerAdmin`) `api.getClientOrganizations()`.
   - Workspace switching handler (lines 157–161):
     ```tsx
     const handleSwitchWorkspace = (orgId: string) => {
       localStorage.setItem('activeOrgId', orgId);
       setActiveOrgId(orgId);
       window.dispatchEvent(new CustomEvent('zepwire_org_switched', { detail: { orgId } }));
     };
     ```
   - Current layout (lines 499–1386): Renders a single vertical page with no sub-tab navigation:
     - Header & Tenant Badge (lines 500–519)
     - MSP Client Workspaces Command Center (lines 521–620)
     - Modals: Provision Client Modal (lines 622–677),Invite User Modal (lines 679–734)
     - Row 1 (lines 737–1021): Organization Details Card (note: line 764 displays `value={adminUser.organizationId}` instead of `activeOrgId`) + Org Security & Agent Config Card
     - Row 2 (lines 1024–1200): Users Card + Org Network & Policy Lists Card
     - Row 3 (lines 1202–1307): Invitations Card
     - Confirm Modal (lines 1309–1384)

2. **`Zepwire.Web/src/components/BrandingView.tsx` (lines 1–221)**:
   - Component signature (line 15): `export default function BrandingView({ adminUser }: { adminUser: AdminUser })`
   - Active organization state (line 16): `const [activeOrgId, setActiveOrgId] = useState<string>(() => localStorage.getItem('activeOrgId') || adminUser.organizationId);`
   - Event listener (lines 26–34): Listens to `'zepwire_org_switched'` window event to update `activeOrgId`.
   - Data operations:
     - `loadBranding()` (lines 36–55): Calls `api.getBranding(activeOrgId)` (`GET /api/Branding/${encodeURIComponent(orgId)}`, `api.ts:1132-1138`).
     - `handleSubmit()` (lines 64–90): Builds `FormData` (`productName`, optional `icon`) and calls `api.updateBranding(activeOrgId, formData)` (`POST /api/Branding/${encodeURIComponent(orgId)}`, `api.ts:1139-1146`).
     - `handleReset()` (lines 92–111): Calls `api.resetBranding(activeOrgId)` (`DELETE /api/Branding/${encodeURIComponent(orgId)}`, `api.ts:1147-1153`).
   - UI & Permissions: Currently has **no** frontend permission hooks (`usePermission` / `usePermissionProps`) or admin role checks on its inputs, Reset button (lines 170–177), or Save Configuration button (lines 178–184).

3. **`Zepwire.Web/src/components/ApiKeysView.tsx` (lines 1–390)**:
   - Component signature (line 22): `export default function ApiKeysView()` (currently accepts no props).
   - Permission hooks (lines 32–33):
     ```tsx
     const { disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
     const { disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);
     ```
     Note: Rename button (lines 299–308) has no permission guard.
   - Event listener (lines 43–53): Calls `fetchKeys()` on mount and when `'zepwire_org_switched'` fires.
   - Data operations:
     - `fetchKeys()` (lines 55–66): Calls `api.getApiKeys()` (`GET /api/ApiKeys`, `api.ts:1156-1160`).
     - `handleCreateKey()` (lines 68–85): Calls `api.createApiKey(newKeyName.trim())` (`POST /api/ApiKeys/create`, `api.ts:1162-1167`). At line 79, reads `setCreatedSecret(result.secret)` (safe to handle `result.secret ?? result.Secret`).
     - `handleRenameKey()` (lines 87–102): Calls `api.renameApiKey(id, renameValue.trim())` (`PUT /api/ApiKeys/${encodeURIComponent(id)}/rename`, `api.ts:1169-1174`).
     - `handleDeleteKey()` (lines 104–117): Calls `api.deleteApiKey(deleteTargetId)` (`DELETE /api/ApiKeys/${encodeURIComponent(id)}`, `api.ts:1176-1180`).
   - Header transmission in `Zepwire.Web/src/lib/api.ts`:
     - Lines 17–20 (`getFetchOptions`):
       ```ts
       const activeOrgId = localStorage.getItem('activeOrgId');
       if (activeOrgId) {
         headers['X-OrganizationId'] = activeOrgId;
       }
       ```
     - Note: If a user has never switched workspaces via MSP switcher, `localStorage.getItem('activeOrgId')` may be `null`. Passing `activeOrgId` explicitly to `api.getApiKeys(orgId?)`, `api.createApiKey(name, orgId?)`, `api.renameApiKey(id, name, orgId?)`, `api.deleteApiKey(id, orgId?)`, and `api.updateBranding` / `api.resetBranding` (just like `api.getOrgConfig(orgId?: string)` at `api.ts:1090-1095`) guarantees `X-OrganizationId` is always sent for the active organization.

---

### 1.3 Frontend RBAC & Permission Guards (`permissions.ts`, `PermissionContext.tsx`, `types.ts`, `UserManagementView.tsx`)
1. **`Zepwire.Web/src/types.ts` (lines 93–106)**:
   - `AdminUser` interface:
     ```ts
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
     ```
   - In `Zepwire.Web/src/lib/api.ts` (lines 285–317), `getMe()` maps `/api/Login/Me` response (`id`, `userName`, `email`, `organizationId`, `isServerAdmin`, `isRootServerAdmin`, `isMspAccount`, `role`, `allowedTabs`, `allowedPermissions`). Note: `/api/Login/Me` (`Server/API/LoginController.cs`) can also expose `isAdministrator` (or frontend can check `isAdminRole(user)`).

2. **`Zepwire.Web/src/lib/permissions.ts` (lines 1–367)**:
   - Permission constants (lines 48–60):
     ```ts
     // Organization
     ORGANIZATION_VIEW: 'organization',
     BRANDING_VIEW: 'branding',
     ORGANIZATION_EDIT_SETTINGS: 'organization:edit-settings',
     ORGANIZATION_MANAGE_USERS: 'organization:manage-users',
     ORGANIZATION_SEND_INVITES: 'organization:send-invites',
     ORGANIZATION_REVOKE_INVITES: 'organization:revoke-invites',

     // API Keys
     API_KEYS_VIEW: 'api-keys:view',
     API_KEYS_CREATE: 'api-keys:create',
     API_KEYS_DELETE: 'api-keys:delete',
     ```
   - `DEFAULT_ROLE_PERMISSIONS` (lines 140–183):
     - `'Server Administrator'`, `'System Administrator'`, `'MSP Administrator'`, `'IT Administrator'`: `ALL_PERMISSION_IDS` (lines 141–144).
     - `'Support Technician'` (lines 145–158), `'Network Engineer'` (lines 159–171), `'IT Security Specialist'` (lines 172–182): Do **not** include `ORGANIZATION_VIEW`, `BRANDING_VIEW`, or `API_KEYS_*`.
   - `deriveAllowedTabs(permissions: string[], isServerAdmin?: boolean)` (lines 316–366):
     - Line 347: `if (permissionSet.has(PERMISSIONS.API_KEYS_VIEW) || permissionSet.has('api-keys')) tabs.add('api-keys');`
     - Line 353: `if (permissionSet.has(PERMISSIONS.ORGANIZATION_VIEW) || permissionSet.has('organization')) tabs.add('organization');`
     - Line 354: `if (permissionSet.has(PERMISSIONS.BRANDING_VIEW) || permissionSet.has('branding')) tabs.add('branding');`
     - Note: Even if a user only has `BRANDING_VIEW` or `API_KEYS_VIEW`, those are no longer standalone top-level sidebar tabs; instead, `'organization'` is the top-level tab where they live.

3. **`Zepwire.Web/src/components/UserManagementView.tsx` (lines 180–213, 269–271, 998)**:
   - Lines 180–213 (`PERMISSION_CATEGORIES`): Defines `'Organization Settings'` (`organization`, `organization:edit-settings`, `organization:manage-users`, `organization:send-invites`, `organization:revoke-invites`), `'Brand Configuration'` (`branding`), and `'API Keys'` (`api-keys:view`, `api-keys:create`, `api-keys:delete`).
   - Lines 269–271: Checks admin status via:
     ```tsx
     const isCurrentUserAdmin = Boolean(
       loggedInUser?.isServerAdmin || (loggedInUser as any)?.isAdministrator || loggedInUser?.role === 'System Administrator' || loggedInUser?.role === 'IT Administrator' || loggedInUser?.role === 'MSP Administrator' || loggedInUser?.role === 'Server Administrator'
     );
     ```

---

### 1.4 Frontend Tests (`Zepwire.Web/src/**/*.test.ts`, `package.json`)
1. **`Zepwire.Web/package.json` (lines 6–13)**:
   - `"build": "vite build"`
   - `"test": "vitest run"`
   - Dev dependencies include `vitest: ^4.1.2`, `@testing-library/react: ^16.3.2`, `@testing-library/jest-dom: ^6.9.1`, `jsdom: ^29.0.1`.
2. **Existing Test Files**:
   - `Zepwire.Web/src/lib/permissions.test.ts` (lines 1–27): Tests `ALL_PERMISSION_IDS`, `DEFAULT_ROLE_PERMISSIONS['Support Technician']`, and `deriveAllowedTabs(['dashboard', 'remote-control:view'], false)`.
   - `Zepwire.Web/src/lib/security.test.ts` (lines 1–33): Tests URL validation and token storage.
   - `Zepwire.Web/src/test/setup.ts` (lines 1–2): Imports `@testing-library/jest-dom/vitest`.

---

## 2. Logic Chain

1. **Removing Standalone Sidebar Entries (F1 & F2)**:
   - Because `Sidebar.tsx` renders `navItems` (lines 103–123) filtered by `allowedTabs` (lines 128–130), removing `{ id: 'branding', label: 'Branding', icon: Paintbrush }` (line 113) and `{ id: 'api-keys', label: 'API Keys', icon: Key }` (line 114) from `Sidebar.tsx` and removing `'branding'` and `'api-keys'` from the return set of `deriveAllowedTabs()` in `Zepwire.Web/src/lib/permissions.ts` (lines 347, 354) guarantees that neither Branding nor API Keys ever appears as a top-level sidebar tab.

2. **Embedding Branding and API Keys Inside `OrganizationView.tsx` (F3 & F4)**:
   - `OrganizationView.tsx` currently renders all cards on one page (lines 500–1385).
   - Adding a sub-tab state in `OrganizationView.tsx`:
     `export type OrgSubTab = 'general' | 'members' | 'branding' | 'api-keys';` (or accepting `initialSubTab?: OrgSubTab` prop from `App.tsx`) allows `OrganizationView` to organize its content into clean tabs:
     - **General Settings (`'general'`)**: Organization Details & Agent Fleet Updates Card + Org Security & Agent Config Card + Org Network & Policy Lists Card.
     - **Members & Invites (`'members'`)**: Users Card + Invitations Card.
     - **Branding (`'branding'`)**: Renders `<BrandingView adminUser={adminUser} activeOrgId={activeOrgId} />` (only accessible/visible to organization administrators with branding permission).
     - **API Keys (`'api-keys'`)**: Renders `<ApiKeysView adminUser={adminUser} activeOrgId={activeOrgId} />` (only accessible/visible to organization administrators with API keys permission).
   - Keeping the **MSP Client Workspaces Command Center** (lines 521–620) above the sub-tab bar (or visible across all sub-tabs) ensures that when an MSP/Server Admin switches workspaces via `handleSwitchWorkspace(orgId)`, `activeOrgId` updates immediately and propagates via props (`activeOrgId={activeOrgId}`) and the `'zepwire_org_switched'` event to both `BrandingView` and `ApiKeysView`.

3. **Legacy Route & Tab Redirection in `App.tsx` (F5)**:
   - Users may have `'branding'` or `'api-keys'` saved in `localStorage.getItem('zepwire_current_tab')` or navigate via URL hash/path (`#/branding`, `/branding`, `#/api-keys`, `/api-keys`).
   - In `App.tsx`:
     - Remove lazy imports of `BrandingView` and `ApiKeysView` (lines 57, 60) or keep routing centralized through `OrganizationView`.
     - Detect legacy tab or URL (`currentTab === 'branding'`, `currentTab === 'api-keys'`, `window.location.pathname === '/branding'`, `window.location.hash === '#/branding'`, etc.), normalize `currentTab` to `'organization'`, and pass `initialSubTab="branding"` or `initialSubTab="api-keys"` (or persist in `sessionStorage`/`localStorage` key `zepwire_org_subtab`) into `<OrganizationView adminUser={loggedInUser} initialSubTab={...} />`.
     - In `renderTabContent()` (lines 895–898), if `case 'branding':` or `case 'api-keys':` is ever hit before the state redirect effect runs, render `<OrganizationView adminUser={loggedInUser} initialSubTab="branding" />` (or `"api-keys"`) gated by organization access check.

4. **Frontend RBAC & Organization Admin Guards (F9 & F10)**:
   - Per `PROJECT.md` (R3, F9, F10) and `Server/Auth/OrganizationAdminRequirementHandler.cs` (lines 33–36), only organization administrators may view or manage Branding and API Keys.
   - Define a reusable helper in `Zepwire.Web/src/lib/permissions.ts`:
     ```ts
     export function isOrganizationAdmin(user?: {
       isServerAdmin?: boolean;
       isAdministrator?: boolean;
       role?: string;
     } | null): boolean {
       if (!user) return false;
       if (user.isServerAdmin || user.isAdministrator) return true;
       const role = (user.role || '').trim().toLowerCase();
       return (
         role === 'server administrator' ||
         role === 'system administrator' ||
         role === 'msp administrator' ||
         role === 'it administrator'
       );
     }
     ```
   - In `OrganizationView.tsx`:
     - Compute `const isOrgAdmin = isOrganizationAdmin(adminUser);`
     - Compute `const canAccessBranding = isOrgAdmin && hasPermission(PERMISSIONS.BRANDING_VIEW);`
     - Compute `const canAccessApiKeys = isOrgAdmin && (hasPermission(PERMISSIONS.API_KEYS_VIEW) || hasPermission(PERMISSIONS.API_KEYS_CREATE) || hasPermission(PERMISSIONS.API_KEYS_DELETE));`
     - Only show/enable the `Branding` and `API Keys` sub-tab buttons when `canAccessBranding` / `canAccessApiKeys` are true (or if a non-admin attempts to force the sub-tab via `initialSubTab`, display an explicit access-denied card or fall back to `'general'`).
   - In `BrandingView.tsx` and `ApiKeysView.tsx`:
     - Accept `activeOrgId?: string` and `adminUser?: AdminUser` props.
     - Sync internal `activeOrgId` when the `activeOrgId` prop changes (`useEffect(() => { if (propActiveOrgId) setActiveOrgId(propActiveOrgId); }, [propActiveOrgId])`).
     - Guard component rendering and mutation controls with `isOrganizationAdmin(adminUser)` and `usePermissionProps` (`PERMISSIONS.BRANDING_VIEW` in `BrandingView`; `PERMISSIONS.API_KEYS_VIEW`, `PERMISSIONS.API_KEYS_CREATE`, `PERMISSIONS.API_KEYS_DELETE` including the Rename button in `ApiKeysView`).
   - In `Zepwire.Web/src/lib/api.ts`:
     - Update `getApiKeys(orgId?: string)`, `createApiKey(name: string, orgId?: string)`, `renameApiKey(id: string, newName: string, orgId?: string)`, and `deleteApiKey(id: string, orgId?: string)` (lines 1156–1180) as well as `getBranding`, `updateBranding`, `resetBranding` (lines 1132–1153) to explicitly pass `'X-OrganizationId': orgId` in headers when `orgId` is provided, ensuring multi-tenant header consistency with backend `TryGetOrganizationId`.

---

## 3. Caveats

1. **Pre-existing Minor Bug in `OrganizationView.tsx:764`**:
   - Line 764 in `OrganizationView.tsx` renders `<input type="text" readOnly value={adminUser.organizationId} ... />` for the Organization ID field instead of `value={activeOrgId}`. Updating it to `value={activeOrgId}` when refactoring `OrganizationView.tsx` will make the displayed Organization ID accurately reflect the selected MSP workspace.
2. **Pre-existing `api.updateOrganizationName` Signature (`api.ts:1126`)**:
   - `updateOrganizationName: async (_id: string, name: string)` ignores `_id` and relies solely on `getFetchOptions()` (`localStorage.getItem('activeOrgId')`). Passing `headers: _id ? { 'X-OrganizationId': _id } : undefined` is safer.
3. **JSON Property Casing on `createApiKey` (`ApiKeysView.tsx:79`)**:
   - `ApiKeysView.tsx` line 79 accesses `result.secret`. Supporting `result.secret || result.Secret` protects against any backend DTO/anonymous-object casing differences.

---

## 4. Conclusion

The frontend refactoring plan requires targeted modifications to **7 files** in `Zepwire.Web/src/`:

| File Path | Key Lines | Required Action in Implementation Plan |
|---|---|---|
| `Zepwire.Web/src/components/Sidebar.tsx` | `18-19`, `112-114` | Remove `{ id: 'branding', ... }` and `{ id: 'api-keys', ... }` from `navItems` (and unused icon imports). |
| `Zepwire.Web/src/lib/permissions.ts` | `48-60`, `316-366` | Remove `'branding'` and `'api-keys'` as standalone top-level tabs in `deriveAllowedTabs()`. If a user has `BRANDING_VIEW` or `API_KEYS_VIEW`, grant `'organization'` tab if appropriate. Add `isOrganizationAdmin(user)` helper. |
| `Zepwire.Web/src/App.tsx` | `57`, `60`, `128-136`, `615-621`, `879-898` | Remove standalone `BrandingView` and `ApiKeysView` rendering. Redirect legacy `'branding'` and `'api-keys'` tab states / URL hashes (`#/branding`, `#/api-keys`, `/branding`, `/api-keys`) to `currentTab = 'organization'` and pass `initialSubTab` (`'branding'` or `'api-keys'`) to `<OrganizationView />`. |
| `Zepwire.Web/src/components/OrganizationView.tsx` | `12-19`, `86-161`, `500-1385` | Add sub-tab navigation (`'general'`, `'members'`, `'branding'`, `'api-keys'`). Keep MSP Workspace Switcher accessible above sub-tabs. Embed `<BrandingView adminUser={adminUser} activeOrgId={activeOrgId} />` and `<ApiKeysView adminUser={adminUser} activeOrgId={activeOrgId} />`. Gate `branding` and `api-keys` sub-tabs using `isOrganizationAdmin(adminUser)` and `hasPermission(...)`. Fix line 764 to show `activeOrgId`. |
| `Zepwire.Web/src/components/BrandingView.tsx` | `15-55`, `64-111`, `122-218` | Accept `activeOrgId?: string` prop and sync state on prop change. Enforce `isOrganizationAdmin(adminUser)` and `usePermission(PERMISSIONS.BRANDING_VIEW)` on view & form controls. |
| `Zepwire.Web/src/components/ApiKeysView.tsx` | `22-117`, `220-318` | Accept `activeOrgId?: string` and `adminUser?: AdminUser` props; re-fetch keys when `activeOrgId` changes and pass `activeOrgId` to `api.*` methods. Enforce `isOrganizationAdmin(adminUser)` and permission guards on Create, Rename, and Delete actions. |
| `Zepwire.Web/src/lib/api.ts` | `303-316`, `1132-1180` | Map `isAdministrator` in `getMe()`. Accept optional `orgId?: string` in `getApiKeys`, `createApiKey`, `renameApiKey`, `deleteApiKey`, `getBranding`, `updateBranding`, `resetBranding` to explicitly set `X-OrganizationId` header. |
| `Zepwire.Web/src/lib/permissions.test.ts` | `1-27` | Update/expand Vitest unit tests to verify `deriveAllowedTabs` never returns top-level `'branding'` or `'api-keys'` tabs, and test `isOrganizationAdmin` + role permission matrices for R1/R3 compliance. |

---

## 5. Verification Method

1. **Verify Clean Read-Only State**:
   ```bash
   git status --short
   ```
   *Expected*: Zero modified tracked files in the repository.

2. **Verify Frontend Build & Unit Tests**:
   ```bash
   npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web test
   npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web run build
   ```
   *Expected*: Vitest suites pass (`Exit code 0`) and Vite production build succeeds (`Exit code 0`).

3. **Files & Lines to Inspect**:
   - `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/Sidebar.tsx` (lines 103–132)
   - `/Users/sam/Documents/zepwire/Zepwire.Web/src/App.tsx` (lines 49–60, 128–136, 586–621, 879–898)
   - `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/OrganizationView.tsx` (lines 12–161, 500–1385)
   - `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/BrandingView.tsx` (lines 15–111, 165–186)
   - `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx` (lines 22–117, 220–320)
   - `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts` (lines 48–60, 140–183, 316–366)
   - `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/api.ts` (lines 12–34, 285–317, 1132–1180)
   - `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.test.ts` (lines 1–27)

4. **Invalidation Conditions**:
   - Any modification to `Sidebar.tsx`, `App.tsx`, `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`, or `permissions.ts` would shift line numbers and require re-verifying against the updated files.
