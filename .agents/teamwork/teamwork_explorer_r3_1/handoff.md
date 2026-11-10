# Handoff Report — Frontend (`Zepwire.Web`) Verification for R1 & R2 (`teamwork_explorer_r3_1`)

**Core Summary**: All 9 target frontend files in `Zepwire.Web/src/` exist on disk with the exact total line counts cited in `implementation_plan.md`, and zero codebase files were modified. However, line-by-line verification uncovered **6 important snippet/line-number discrepancies and React/TypeScript edge cases** (in `Sidebar.tsx`, `App.tsx`, `OrganizationView.tsx`, `ApiKeysView.tsx`, `api.ts`, and `PermissionContext.tsx` for tests) that the Worker must follow when applying changes.

---

## 1. Observation

### 1.1 File Verification & Exact Line Numbers Matrix

| # | File Path | Total Lines on Disk | Plan Target Lines | Actual Verified Lines on Disk | Match Status |
|---|---|---|---|---|---|
| 1 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/Sidebar.tsx` | `425` | `18-19, 103-123` | `18-19` (`Paintbrush`, `Key` imports), `103-132` (`navItems` array + chained `.filter(...)`), specifically `113-114` (`branding`, `api-keys`) | **Exact line match** — **WARNING on snippet** (see §1.2.1) |
| 2 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/App.tsx` | `1174` | `49-60, 128-136, 167-180, 615-623, 879-899` | `49` (`OrganizationView`), `57` (`ApiKeysView`), `60` (`BrandingView`), `128-136` (`currentTab` state & `localStorage` effect), `167-177` (`urlHash` & `hashchange` effect), `615-623` (`renderTabContent` guard & `switch (currentTab)`), `879-880` (`case 'organization':`), `895-898` (`case 'branding':`, `case 'api-keys':`) | **Exact line match** — **2 subtle caveats** (see §1.2.2) |
| 3 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/OrganizationView.tsx` | `1387` | `12-19, 86-161, 499-1387` | `10` (Lucide imports), `12-13` (signature + `activeOrgId`), `86-103` (`zepwire_org_switched` + data load effects), `157-161` (`handleSwitchWorkspace`), `521-620` (MSP Command Center), `623-734` (Delete/Add Org modals), `736-1021` (Row 1: Org Details + Security Config), `764` (`value={adminUser.organizationId}`), `1023-1200` (Row 2: Users Card `1025-1128` + Org Network & Policy Lists Card `1130-1199`), `1202-1307` (Row 3: Invitations Card), `1310-1383` (Assign Device Groups Modal) | **Exact line match** — JSX layout split needed for Row 2 (see §1.2.3) |
| 4 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/BrandingView.tsx` | `221` | `1-221` | `15` (component signature), `16-24` (state hooks), `26-39` (`zepwire_org_switched` & `loadBranding` effects), `40-50` (`loadBranding`), `64-86` (`handleSubmit`), `88-106` (`handleReset`, `confirmReset`), `125-132` (Product Name input), `149-155` (File input), `170-184` (Reset & Submit buttons), `189-214` (Reset confirmation modal) | **Exact line match** |
| 5 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx` | `390` | `1-390` | `22` (component signature), `23-41` (state + `usePermissionProps`), `43-53` (`useEffect` hooks), `55-65` (`fetchKeys`), `67-85` (`handleCreateKey`), `87-103` (`handleRename`), `105-120` (`handleDelete`), `225-232` (Create button), `275-280` (Save rename button), `299-320` (Edit & Delete action buttons) | **Exact line match** — **State/handler identifier differences vs plan** (see §1.2.4) |
| 6 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts` | `367` | `48-60, 140-183, 316-366` | `48-60` (Management & API Keys permission constants), `140-183` (`DEFAULT_ROLE_PERMISSIONS`), `316-366` (`deriveAllowedTabs`, with `'api-keys'` at `line 347` and `'branding'` at `line 354`) | **Exact line match** (see §1.2.5) |
| 7 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/api.ts` | `2242` | `12-34, 295-317, 1132-1180` | `10-28` (`getFetchOptions`), `295-317` (`getMe()`), **`1040-1057`** (`getBranding`, `updateBranding`, `resetBranding`), **`1155-1180`** (`getApiKeys`, `createApiKey`, `renameApiKey`, `deleteApiKey`) | **Line number discrepancy for Branding methods** (`1040-1057`, not `1132-1153`) & **`getMe()` body difference** (see §1.2.6) |
| 8 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/types.ts` | `225` | `93-106` | `93-106` (`export interface AdminUser`) | **Exact line match** (`id?: string` on line 94) |
| 9 | `/Users/sam/Documents/zepwire/Zepwire.Web/src/hooks/usePermission.ts` | `47` | `1-47` | `12-15` (`export function usePermission`), `25-46` (`export function usePermissionProps`) | **Exact line match** (Read-only reference file) |

---

### 1.2 Detailed File-by-File Observations & Discrepancies

#### 1.2.1 `Zepwire.Web/src/components/Sidebar.tsx` (`425` lines)
- **Lines 10–31 (Imports)**:
  ```tsx
  17:   Briefcase,
  18:   Paintbrush,
  19:   Key,
  20:   FileText,
  ```
- **Lines 103–132 (`navItems` definition)**:
  ```tsx
  103:   const navItems = [
  104:     { id: 'dashboard', label: 'Home', icon: Home },
  105:     { id: 'inventory', label: 'Devices', icon: Monitor },
  106:     { id: 'groups', label: 'Groups', icon: Layers },
  107:     { id: 'scripts', label: 'Scripts', icon: TerminalSquare },
  108:     { id: 'remote-control', label: 'Remote Control', icon: Monitor },
  109:     { id: 'deploy', label: 'Deploy', icon: UploadCloud },
  110:     { id: 'downloads', label: 'Downloads', icon: CloudDownload },
  111:     { id: 'user-management', label: 'Users', icon: Users },
  112:     { id: 'organization', label: 'Organization', icon: Briefcase },
  113:     { id: 'branding', label: 'Branding', icon: Paintbrush },
  114:     { id: 'api-keys', label: 'API Keys', icon: Key },
  115:     { id: 'webhooks', label: 'Webhooks', icon: CloudDownload },
  116:     { id: 'remediation', label: 'Auto-Remediation', icon: ShieldAlert },
  117:     { id: 'patching', label: 'Patch Management', icon: Package },
  118:     { id: 'self-service-apps', label: 'Self Service Apps', icon: Package },
  119:     { id: 'audit-logs', label: 'Audit Logs', icon: FileText },
  120:     { id: 'server-tenants', label: 'Tenants Directory', icon: Building2 },
  121:     { id: 'server-logs', label: 'Server Logs', icon: FileText },
  122:     { id: 'server-config', label: 'Server Config', icon: Wrench },
  123:   ].filter(item => {
  ```
- **Critical Observation**: The code block shown in `implementation_plan.md` Section 2.1 (`lines 97-139` of the plan) used illustrative icon names (`Folder`, `Terminal`, `Share2`, `Globe`, `Download`, `Webhook`, `Sparkles`, `Activity`, `Settings`) that are **NOT imported** in `Sidebar.tsx` and omitted `.filter(item => { ... })` at line 123! If a Worker blindly copy-pastes the plan's `navItems` block into `Sidebar.tsx`, TypeScript compilation (`npm run build`) will fail with 9 undefined identifier errors and break tab filtering. The Worker must **only** remove lines `18-19` (`Paintbrush`, `Key`) and lines `113-114` (`branding` and `api-keys` entries).

#### 1.2.2 `Zepwire.Web/src/App.tsx` (`1174` lines)
- **Lines 49, 57, 60 (Lazy imports)**:
  ```tsx
  49: const OrganizationView       = lazy(() => import('./components/OrganizationView'));
  ...
  57: const ApiKeysView            = lazy(() => import('./components/ApiKeysView'));
  58: const AuditLogsView          = lazy(() => import('./components/AuditLogsView'));
  59: const ServerLogsView         = lazy(() => import('./components/ServerLogsView'));
  60: const BrandingView           = lazy(() => import('./components/BrandingView'));
  ```
- **Lines 128–136 (`currentTab` state)**:
  ```tsx
  128:   const [currentTab, setCurrentTab] = useState<string>(() => {
  129:     return localStorage.getItem('zepwire_current_tab') || 'dashboard';
  130:   });
  131:   const [mobileMenuOpen, setMobileMenuOpen] = useState<boolean>(false);
  132: 
  133:   // Sync currentTab to localStorage
  134:   useEffect(() => {
  135:     localStorage.setItem('zepwire_current_tab', currentTab);
  136:   }, [currentTab]);
  ```
- **Lines 167–177 (`urlHash` state & listener)**:
  ```tsx
  167:   const [urlHash, setUrlHash] = useState<string>(() => window.location.hash);
  168: 
  169:   const [activeOrgId, setActiveOrgId] = useState<string>(localStorage.getItem('activeOrgId') || '');
  170: 
  171:   useEffect(() => {
  172:     const handleHashChange = () => {
  173:       setUrlHash(window.location.hash);
  174:     };
  175:     window.addEventListener('hashchange', handleHashChange);
  176:     return () => window.removeEventListener('hashchange', handleHashChange);
  177:   }, []);
  ```
  - **Edge Case 1**: Notice `urlHash` is tracked in state on `hashchange` (`lines 167-177`). Including `urlHash` in the dependency array of the legacy route/hash redirection `useEffect` (`[currentTab, urlHash]`) ensures that navigating via `window.location.hash = '#/branding'` or `'#/api-keys'` at runtime also triggers redirection to `'organization'`.
- **Lines 615–624 (`renderTabContent`)**:
  ```tsx
  615:   const renderTabContent = () => {
  616:     const alwaysAllowed = ['dashboard', 'account', 'about'];
  617:     if (loggedInUser && isPermissionsLoaded && !alwaysAllowed.includes(currentTab)) {
  618:       if (!allowedTabs.includes(currentTab)) {
  619:         return <ForbiddenView onReturnToDashboard={() => setCurrentTab('dashboard')} />;
  620:       }
  621:     }
  622: 
  623:     switch (currentTab) {
  ```
  - **Edge Case 2**: On disk, line 616 is `const alwaysAllowed = ['dashboard', 'account', 'about'];` (the plan snippet accidentally wrote `'downloads'` instead of `'account'`). Keep `'account'` in `alwaysAllowed` (`['dashboard', 'account', 'about']`) so non-admin users can still open Account settings!
  - **Edge Case 3**: Line 623 is `switch (currentTab)`. It MUST be updated to `switch (effectiveTab)` so that if `currentTab` is momentarily `'branding'` or `'api-keys'` during the render pass before the effect settles, `switch (effectiveTab)` hits `case 'organization':` rather than falling through to `default:`.
- **Lines 879–898 (`organization`, `branding`, `api-keys` switch cases)**:
  ```tsx
  879:       case 'organization':
  880:         return <OrganizationView adminUser={loggedInUser} />;
  ...
  895:       case 'branding':
  896:         return <BrandingView adminUser={loggedInUser} />;
  897:       case 'api-keys':
  898:         return <ApiKeysView />;
  ```

#### 1.2.3 `Zepwire.Web/src/components/OrganizationView.tsx` (`1387` lines)
- **Line 10 (Lucide imports)**:
  ```tsx
  10: import { Briefcase, Users, Link as LinkIcon, Save, Plus, Shield, Globe, X, Check, Search, Trash2, KeyRound, Building, LayoutDashboard, ExternalLink, AlertTriangle, Loader2, CheckCircle2, RefreshCw } from 'lucide-react';
  ```
  Needs `Paintbrush` and `Key` added to the `'lucide-react'` import list.
- **Line 764 (Read-only Organization ID input)**:
  ```tsx
  761:                 <input
  762:                   type="text"
  763:                   readOnly
  764:                   value={adminUser.organizationId}
  ```
  Confirmed on disk at line 764: changing `value={adminUser.organizationId}` to `value={activeOrgId}` fixes the workspace ID display when switching MSP child organizations.
- **JSX Row Grouping (`lines 736-1307`)**:
  On disk, the cards are currently arranged in 3 rows:
  - **Row 1 (`lines 736-1021`)**: `<div className="grid grid-cols-1 md:grid-cols-2 gap-6 items-stretch">` containing:
    - Organization Details Card (`lines 739-885`)
    - Org Security & Agent Config Card (`lines 887-1020`)
  - **Row 2 (`lines 1023-1200`)**: `<div className="grid grid-cols-1 md:grid-cols-2 gap-6 items-stretch">` containing:
    - Users Card (`lines 1026-1128`)
    - Org Network & Policy Lists Card (`lines 1131-1199`)
  - **Row 3 (`lines 1202-1307`)**:
    - Invitations Card (`lines 1203-1307`)
  - **Modal (`lines 1309-1383`)**:
    - User → Device Group Assignment Modal (`{assignModalUser && (...)}`)
  - **Structural Care for Worker**:
    - Under `activeSubTab === 'general'`, render Row 1 (Organization Details Card + Org Security & Agent Config Card) AND the Org Network & Policy Lists Card (`lines 1131-1199`).
    - Under `activeSubTab === 'members'`, render the Users Card (`lines 1026-1128`) AND the Invitations Card (`lines 1203-1307`), keeping `{assignModalUser && (...)}` (`lines 1310-1383`) available.
    - Under `activeSubTab === 'branding' && canAccessBranding`, render `<BrandingView adminUser={adminUser} activeOrgId={activeOrgId} />`.
    - Under `activeSubTab === 'api-keys' && canAccessApiKeys`, render `<ApiKeysView adminUser={adminUser} activeOrgId={activeOrgId} />`.

#### 1.2.4 `Zepwire.Web/src/components/BrandingView.tsx` (`221` lines)
- **Lines 15–39**:
  ```tsx
  15: export default function BrandingView({ adminUser }: { adminUser: AdminUser }) {
  16:   const [activeOrgId, setActiveOrgId] = useState<string>(() => localStorage.getItem('activeOrgId') || adminUser.organizationId);
  ...
  26:   useEffect(() => {
  27:     const handleOrgSwitch = (e: Event) => {
  28:       const customEvent = e as CustomEvent<{ orgId?: string }>;
  29:       const newOrg = customEvent.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser.organizationId;
  30:       setActiveOrgId(newOrg);
  31:     };
  32:     window.addEventListener('zepwire_org_switched', handleOrgSwitch);
  33:     return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  34:   }, [adminUser.organizationId]);
  35: 
  36:   useEffect(() => {
  37:     loadBranding();
  38:   }, [activeOrgId, adminUser.organizationId]);
  ```
- **Edge Case**: When `propActiveOrgId` changes from `OrganizationView`, updating `activeOrgId` via `useEffect` (`if (propActiveOrgId && propActiveOrgId !== activeOrgId) setActiveOrgId(propActiveOrgId);`) will trigger the existing `useEffect` at line 36 (`[activeOrgId, adminUser.organizationId]`), which calls `loadBranding()`. However, on initial mount when `propActiveOrgId` is passed, `useState(() => propActiveOrgId || localStorage.getItem('activeOrgId') || adminUser.organizationId)` already initializes `activeOrgId` to `propActiveOrgId`, so `loadBranding()` runs once on mount with the right `activeOrgId`.
- Also check `confirmReset` (`line 92`): in addition to gating the `Reset` button (`line 170`) and `Submit` button (`line 178`), gate `handleSubmit` (`if (!canManageBranding) return;`) and `confirmReset` (`if (!canManageBranding) return;`) for defense-in-depth.

#### 1.2.5 `Zepwire.Web/src/components/ApiKeysView.tsx` (`390` lines)
- **Actual State & Function Names on Disk (`lines 22-120`)**:
  - State for keys list is `[apiKeys, setApiKeys]` (`line 23`), NOT `keys`.
  - State for loading is `[isLoading, setIsLoading]` (`line 27`), NOT `loading`.
  - There is NO `creating` state on disk (`lines 23-41`).
  - Rename handler is `handleRename(id: string)` (`line 87`), NOT `handleRenameKey`.
  - Delete handler is `handleDelete()` (`line 105`), NOT `handleDeleteKey`.
  - In `handleCreateKey` (`line 79`): `setCreatedSecret(result.secret ?? result.Secret);` (currently `setCreatedSecret(result.secret);` at line 79 — adding `?? result.Secret` is safer for PascalCase responses).
  - In `fetchKeys(orgId = effectiveOrgId)` (`line 55`): `handleCreateKey` (`line 81`), `handleRename` (`line 99`), and `handleDelete` (`line 116`) all call `fetchKeys()` with no arguments, so giving `fetchKeys(orgId: string = effectiveOrgId)` a default parameter `effectiveOrgId` ensures all 3 mutation handlers automatically re-fetch keys for `effectiveOrgId`!
  - In `ApiKeysView` props (`line 22`):
    ```tsx
    interface ApiKeysViewProps {
      adminUser?: AdminUser | null;
      activeOrgId?: string;
    }
    export default function ApiKeysView({ adminUser, activeOrgId }: ApiKeysViewProps = {})
    ```
    Note that in `tsconfig.app.json`, `"erasableSyntaxOnly": true` is enabled (`line 25`). Standard `interface` and default parameter `{ adminUser, activeOrgId }: ApiKeysViewProps = {}` in function components are completely valid under `erasableSyntaxOnly`.

#### 1.2.6 `Zepwire.Web/src/lib/permissions.ts` (`367` lines)
- **Lines 342–359 (`deriveAllowedTabs`)**:
  ```ts
  342:   // 2. Category tabs (strictly required view permission)
  343:   if (permissionSet.has(PERMISSIONS.GROUPS_VIEW) || permissionSet.has('groups')) tabs.add('groups');
  344:   if (permissionSet.has(PERMISSIONS.SCRIPTS_VIEW) || permissionSet.has('scripts')) tabs.add('scripts');
  345:   if (permissionSet.has(PERMISSIONS.REMOTE_CONTROL_VIEW) || permissionSet.has('remote-control')) tabs.add('remote-control');
  346:   if (permissionSet.has(PERMISSIONS.USERS_VIEW) || permissionSet.has('user-management')) tabs.add('user-management');
  347:   if (permissionSet.has(PERMISSIONS.API_KEYS_VIEW) || permissionSet.has('api-keys')) tabs.add('api-keys');
  348:   if (permissionSet.has(PERMISSIONS.AUDIT_LOGS_VIEW) || permissionSet.has('audit-logs')) tabs.add('audit-logs');
  349:   if (permissionSet.has(PERMISSIONS.PATCHING_VIEW) || permissionSet.has('patching')) tabs.add('patching');
  350:   if (permissionSet.has(PERMISSIONS.REMEDIATION_VIEW) || permissionSet.has('remediation')) tabs.add('remediation');
  351: 
  352:   // 3. Single-toggle Management tabs
  353:   if (permissionSet.has(PERMISSIONS.ORGANIZATION_VIEW) || permissionSet.has('organization')) tabs.add('organization');
  354:   if (permissionSet.has(PERMISSIONS.BRANDING_VIEW) || permissionSet.has('branding')) tabs.add('branding');
  355:   if (permissionSet.has(PERMISSIONS.WEBHOOKS_VIEW) || permissionSet.has('webhooks')) tabs.add('webhooks');
  356:   if (permissionSet.has(PERMISSIONS.DEPLOY_VIEW) || permissionSet.has('deploy')) tabs.add('deploy');
  357:   if (permissionSet.has(PERMISSIONS.DOWNLOADS_VIEW) || permissionSet.has('downloads')) tabs.add('downloads');
  358:   if (permissionSet.has(PERMISSIONS.APPS_VIEW) || permissionSet.has('self-service-apps')) tabs.add('self-service-apps');
  ```
- Removing line 347 (`tabs.add('api-keys')`) and line 354 (`tabs.add('branding')`), and updating line 353 to add `'organization'` when `ORGANIZATION_VIEW`, `'organization'`, `BRANDING_VIEW`, `'branding'`, `API_KEYS_VIEW`, or `'api-keys'` is in `permissionSet` matches the actual file structure.

#### 1.2.7 `Zepwire.Web/src/lib/api.ts` (`2242` lines) & `Zepwire.Web/src/types.ts` (`225` lines)
- **Discrepancy 1 (`getMe()` at `api.ts:295-317`)**:
  On disk, `getMe()` (`lines 303-316`) is:
  ```ts
  303:     return {
  304:       id: data.id,
  305:       name: data.name,
  306:       email: data.email,
  307:       role: data.role || (data.isServerAdmin ? "IT Administrator" : "Support Technician"),
  308:       avatar: "https://images.unsplash.com/photo-1472099645785-5658abf4ff4e?auto=format&fit=crop&w=256&q=80",
  309:       organizationId: data.organizationId,
  310:       isServerAdmin: !!data.isServerAdmin,
  311:       isRootServerAdmin: !!(data.isRootServerAdmin ?? data.IsRootServerAdmin),
  312:       isMspAccount: data.isMspAccount,
  313:       allowedTabs: data.allowedTabs || [],
  314:       allowedPermissions: data.allowedPermissions || [],
  315:       messageOfTheDay: data.messageOfTheDay || data.MessageOfTheDay || '',
  316:     };
  ```
  The Worker should keep lines 304–315 intact and insert `isAdministrator: !!(data.isAdministrator ?? data.IsAdministrator),` at line 313.
- **Discrepancy 2 (`getBranding`, `updateBranding`, `resetBranding` Line Numbers in `api.ts`)**:
  - `implementation_plan.md` cited lines `1132-1153` for Branding methods in `api.ts`, but on disk:
    - Lines `1131-1153` are `getAllOrganizations`, `createOrganization`, `deleteOrganization`, `setOrganizationDefault`, `generateInvite`!
    - **`getBranding`, `updateBranding`, and `resetBranding` are actually at lines `1040-1057`** of `Zepwire.Web/src/lib/api.ts`:
      ```ts
      1040:   // Phase 2: Branding
      1041:   async getBranding(organizationId: string) {
      1042:     try {
      1043:       const res = await fetch(`${API_URL}/api/Branding/${organizationId}`, getFetchOptions('GET'));
      1044:       if (res.ok) {
      1045:         return await res.json();
      1046:       }
      1047:     } catch { /* ignore */ }
      1048:     return { product: "Zepwire", icon: null };
      1049:   },
      1050:   async updateBranding(organizationId: string, formData: FormData) {
      1051:     const res = await fetch(`${API_URL}/api/Branding/${organizationId}`, getFetchOptions('POST', formData, false));
      1052:     if (!res.ok) throw new Error("Failed to save branding");
      1053:   },
      1054:   async resetBranding(organizationId: string) {
      1055:     const res = await fetch(`${API_URL}/api/Branding/${organizationId}`, getFetchOptions('DELETE'));
      1056:     if (!res.ok) throw new Error("Failed to reset branding");
      1057:   },
      ```
  - Meanwhile, **`getApiKeys`, `createApiKey`, `renameApiKey`, and `deleteApiKey` are at lines `1155-1180`** (matching the plan):
    ```ts
    1155:   // Phase 3: API Keys
    1156:   async getApiKeys() {
    1157:     const res = await fetch(`${API_URL}/api/ApiKeys`, getFetchOptions());
    1158:     if (!res.ok) {
    1159:       if (res.status === 403) return [];
    1160:       throw new Error("Failed to fetch API keys");
    1161:     }
    1162:     return await res.json();
    1163:   },
    1164:   async createApiKey(name: string) {
    1165:     const res = await fetch(`${API_URL}/api/ApiKeys`, getFetchOptions('POST', { Name: name }));
    1166:     if (!res.ok) {
    1167:       const errText = await res.text();
    1168:       throw new Error(errText || "Failed to create API key");
    1169:     }
    1170:     return await res.json(); // returns { Secret, Message }
    1171:   }, async renameApiKey(id: string, newName: string) {
    1172:     const res = await fetch(`${API_URL}/api/ApiKeys/${id}/rename`, getFetchOptions('PUT', { NewName: newName }));
    1173:     if (!res.ok) throw new Error("Failed to rename API key");
    1174:     return await res.json();
    1175:   },
    1176:   async deleteApiKey(id: string) {
    1177:     const res = await fetch(`${API_URL}/api/ApiKeys/${id}`, getFetchOptions('DELETE'));
    1178:     if (!res.ok) throw new Error("Failed to delete API key");
    1179:     return await res.json();
    1180:   },
    ```

#### 1.2.8 `Zepwire.Web/src/context/PermissionContext.tsx` (`57` lines) & `usePermission.ts` (`47` lines)
- In `Zepwire.Web/src/hooks/usePermission.ts`:
  - `usePermission(permissionId)` calls `const { hasPermission } = usePermissionContext(); return hasPermission(permissionId);`.
- In `Zepwire.Web/src/context/PermissionContext.tsx`:
  - The default context value (when rendered outside `<PermissionProvider>`) is `{ hasPermission: () => false, isServerAdmin: false }` (`lines 15-18`).
  - Inside `PermissionProvider` (`lines 33-38`), it computes:
    ```ts
    const userRole = (user.role || '').trim().toLowerCase();
    const isServerAdmin = !!user.isServerAdmin ||
      userRole === 'server administrator' ||
      userRole === 'system administrator' ||
      userRole === 'msp administrator';
    const allowed = resolvePermissions(user.role, isServerAdmin, permissionsConfig);
    ```
  - **Edge Case for `OrganizationView.test.tsx` & `PermissionContext`**:
    1. Any component test in `OrganizationView.test.tsx` that renders `<OrganizationView>` MUST wrap it in `<PermissionProvider user={adminUser} permissionsConfig={null}>` (or mock `usePermission` / `usePermissionProps`), otherwise `usePermission(PERMISSIONS.BRANDING_VIEW)` and `usePermission(PERMISSIONS.API_KEYS_VIEW)` will return `false` by default and hide the `Branding` and `API Keys` sub-tabs even for an admin user!
    2. If `adminUser` in a test has `isAdministrator: true` and `role: 'IT Administrator'` or `'MSP Administrator'`, `resolvePermissions` grants `ALL_PERMISSION_IDS` (which includes `PERMISSIONS.BRANDING_VIEW` and `PERMISSIONS.API_KEYS_VIEW`). However, if `adminUser` has `isAdministrator: true` and `role: ''` (empty string), `resolvePermissions('', false, null)` falls back to `'Support Technician'`. Therefore, either tests should always provide an admin role string (e.g. `role: 'MSP Administrator'`) or `PermissionContext.tsx` / `resolvePermissions` should fall back to `'MSP Administrator'` when `user.isAdministrator` is true.

---

## 2. Logic Chain

1. **Top-Level Navigation Removal (R1)**:
   - Because `Sidebar.tsx` renders `navItems` filtered by `allowedTabs` (`lines 103-132`), removing `branding` (`line 113`) and `api-keys` (`line 114`) from `navItems` and removing `'branding'` and `'api-keys'` from `deriveAllowedTabs()` in `permissions.ts` (`lines 347, 354`) guarantees those items never appear in the top-level sidebar.
   - Because `Sidebar.tsx` uses specific Lucide icons (`Layers`, `TerminalSquare`, `UploadCloud`, `CloudDownload`, `Wrench`) and chains `.filter(...)` on `navItems` at line 123, surgical removal of lines 18–19 and 113–114 preserves all other navigation items and avoids broken imports.
2. **Legacy Route / Tab Normalization Without `ForbiddenView` Flash (R1)**:
   - In `App.tsx`, `renderTabContent()` checks `if (!allowedTabs.includes(currentTab))` (`line 618`) before `switch (currentTab)` (`line 623`).
   - Once `'branding'` and `'api-keys'` are removed from `allowedTabs`, any user with `localStorage.getItem('zepwire_current_tab') === 'branding'` or `'api-keys'` or a legacy hash would hit `<ForbiddenView>` unless `currentTab` is normalized synchronously in the `useState` initializer (`lines 128-130`) AND mapped to `effectiveTab = 'organization'` at line 616 before `allowedTabs.includes(effectiveTab)` and `switch (effectiveTab)`.
3. **Centralized Sub-Tab Rendering & Workspace Sync in `OrganizationView.tsx` (R1 & R2)**:
   - Keeping the MSP Client Workspaces Command Center (`lines 521-620`) above the new sub-tab bar allows `handleSwitchWorkspace(org.id)` (`lines 157-161`) to update `activeOrgId` in state, update `localStorage`, and dispatch `zepwire_org_switched`, which propagates `activeOrgId` both via props (`activeOrgId={activeOrgId}`) and via event listener to `<BrandingView>` and `<ApiKeysView>`.
4. **Frontend RBAC Gating & API Client Header Scoping (R2)**:
   - Adding `isOrganizationAdmin(user)` to `permissions.ts` and `isAdministrator?: boolean` to `AdminUser` in `types.ts` (populated by `api.getMe()` at `api.ts:303-316`) allows `OrganizationView`, `BrandingView`, and `ApiKeysView` to enforce both role/flag checks (`isOrganizationAdmin`) and granular permission checks (`usePermission` / `usePermissionProps`).
   - Updating `getBranding`, `updateBranding`, `resetBranding` at `api.ts:1040-1057` and `getApiKeys`, `createApiKey`, `renameApiKey`, `deleteApiKey` at `api.ts:1155-1180` to accept `orgId` and set `'X-OrganizationId': orgId` ensures explicit tenant scoping on all Branding and API Key requests.

---

## 3. Caveats

- Only frontend (`Zepwire.Web`) files were inspected in depth per the scope of `teamwork_explorer_r3_1` (backend files are covered by the sibling explorer).
- No files in the repository were modified during this investigation.

---

## 4. Conclusion

The frontend implementation plan in `implementation_plan.md` (Sections 1, 2, and 3.1) is structurally sound and all 9 target files exist at their expected paths and total line counts. The Frontend Worker is ready to proceed immediately, provided it follows these **6 surgical guardrails**:
1. **`Sidebar.tsx`**: Delete **only** lines `18-19` (`Paintbrush`, `Key` imports) and lines `113-114` (`branding` and `api-keys` entries). Do **not** overwrite the rest of `navItems` (`lines 103-132`) with the plan's illustrative icon names or remove the chained `.filter(...)` at line 123.
2. **`App.tsx`**: Preserve `'account'` in `const alwaysAllowed = ['dashboard', 'account', 'about'];` (`line 616`), change `switch (currentTab)` (`line 623`) to `switch (effectiveTab)`, and include `urlHash` in the legacy redirection `useEffect` dependencies (`[currentTab, urlHash]`).
3. **`OrganizationView.tsx`**: Split Row 2 (`lines 1023-1200`) cleanly so the Org Network & Policy Lists Card (`lines 1131-1199`) stays in `activeSubTab === 'general'` (with Row 1 `lines 736-1021`), while the Users Card (`lines 1026-1128`) and Invitations Card (`lines 1202-1307`) render in `activeSubTab === 'members'`. Also update line `764` from `value={adminUser.organizationId}` to `value={activeOrgId}`.
4. **`ApiKeysView.tsx`**: Use the actual state and handler names on disk (`apiKeys`, `isLoading`, `handleRename`, `handleDelete`, `fetchKeys(orgId = effectiveOrgId)`) and support both casing conventions on key creation (`result.secret ?? result.Secret`).
5. **`api.ts`**: Apply the Branding method edits at **lines `1040-1057`** (NOT `1132-1153`, which are `OrganizationManagement` methods!), apply the API Keys method edits at **lines `1155-1180`**, and in `getMe()` (`lines 303-316`) add `isAdministrator: !!(data.isAdministrator ?? data.IsAdministrator)` without overwriting the existing `getMe()` property mappings.
6. **`OrganizationView.test.tsx`**: Wrap rendered `<OrganizationView>` instances in `<PermissionProvider user={adminUser} permissionsConfig={null}>` (from `src/context/PermissionContext.tsx`) so `usePermission` and `usePermissionProps` resolve permissions accurately during tests.

---

## 5. Verification Method

After the Worker applies the frontend changes, verify independently using:
```bash
# 1. Run Vitest unit and component tests (permissions.test.ts, security.test.ts, OrganizationView.test.tsx)
cd /Users/sam/Documents/zepwire/Zepwire.Web && npx vitest run

# 2. Run production TypeScript & Vite bundle build
cd /Users/sam/Documents/zepwire/Zepwire.Web && npm run build
```
Both commands must exit with code `0` and 0 TypeScript/bundle errors.
