# Frontend UI Survey Report: Centralizing Branding & API Keys into Organization View

**Date**: 2026-11-01  
**Target Project**: `Zepwire.Web` (React 19 + TypeScript + Vite + Tailwind CSS)  
**Surveyed By**: `explorer_survey_1` (Frontend UI Explorer)  
**Integrity Mode**: Development / Read-Only Analysis

---

## Executive Summary

This survey provides an architectural and component-level blueprint for removing the standalone top-level **Branding** and **API Keys** sidebar links and centralizing both management interfaces directly within the **Organization** view (`OrganizationView.tsx`).

Key discoveries:
1. **Sidebar Navigation**: Top-level navigation items for Branding and API Keys are explicitly defined in `Sidebar.tsx` (lines 113–114) and routed in `App.tsx` (lines 895–898).
2. **Current Organization View**: `OrganizationView.tsx` is currently a monolithic single-page view (1,387 lines) with no sub-tabs. Introducing a structured tab bar (`Settings`/`General`, `Members & Invites`, `Branding`, `API Keys`) integrates Branding and API Keys seamlessly and enhances the Organization UX.
3. **Multi-Tenant Context Scoping**: Both `BrandingView.tsx` and `OrganizationView.tsx` manage `activeOrgId` (persisted in `localStorage.getItem('activeOrgId')`) and communicate via the `zepwire_org_switched` custom window event. Embedding them inside `OrganizationView` with an explicit `activeOrgId` prop synchronizes branding and API key operations immediately with the active organization context.
4. **Permissions & Security**: Centralized permissions are already established in `permissions.ts` (`PERMISSIONS.BRANDING_VIEW`, `PERMISSIONS.API_KEYS_VIEW`, `PERMISSIONS.API_KEYS_CREATE`, `PERMISSIONS.API_KEYS_DELETE`). Organization-level administrators already have these permissions by default, while Support Technicians and non-admin roles do not.
5. **Build and Test Verification**: `npm run build` (`vite build`) succeeds with zero errors in 5.13s, and existing frontend automated tests (`vitest run`) pass 100% (2 files, 7 tests).

---

## 1. Sidebar & Application Navigation Mapping

### 1.1 Sidebar Navigation Component
- **File**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/Sidebar.tsx`
- **Imports**:
  - Line 18: `Paintbrush` (Lucide icon used for Branding)
  - Line 19: `Key` (Lucide icon used for API Keys)
- **Top-Level Navigation Items Array (`navItems`)**:
  - Line 112: `{ id: 'organization', label: 'Organization', icon: Briefcase },`
  - Line 113: `{ id: 'branding', label: 'Branding', icon: Paintbrush },`
  - Line 114: `{ id: 'api-keys', label: 'API Keys', icon: Key },`
- **Navigation Item Filter**:
  - Lines 123–132:
    ```tsx
    ].filter(item => {
      if (!adminUser.isServerAdmin && (item.id === 'server-logs' || item.id === 'server-config' || item.id === 'server-tenants')) {
        return false;
      }
      if (item.id === 'dashboard') return true;
      if (allowedTabs) {
        return allowedTabs.includes(item.id);
      }
      return false;
    });
    ```
- **Navigation Click Handlers**:
  - Line 341: `onClick={() => { onTabChange(item.id); setMobileMenuOpen(false); }}`

### 1.2 Top-Level Tab Routing
- **File**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/App.tsx`
- **Lazy Imports**:
  - Line 49: `const OrganizationView = lazy(() => import('./components/OrganizationView'));`
  - Line 57: `const ApiKeysView = lazy(() => import('./components/ApiKeysView'));`
  - Line 60: `const BrandingView = lazy(() => import('./components/BrandingView'));`
- **Router Switch (`renderTabContent`)**:
  - Line 880: `case 'organization': return <OrganizationView adminUser={loggedInUser} />;`
  - Line 895–896:
    ```tsx
    case 'branding':
      return <BrandingView adminUser={loggedInUser} />;
    ```
  - Line 897–898:
    ```tsx
    case 'api-keys':
      return <ApiKeysView />;
    ```
- **Tab State**:
  - Lines 128–130: `const [currentTab, setCurrentTab] = useState<string>(() => localStorage.getItem('zepwire_current_tab') || 'dashboard');`

### 1.3 Permissions Mapping
- **File**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts`
  - Line 49: `ORGANIZATION_VIEW: 'organization',`
  - Line 50: `BRANDING_VIEW: 'branding',`
  - Lines 57–59:
    ```ts
    API_KEYS_VIEW:   'api-keys:view',
    API_KEYS_CREATE: 'api-keys:create',
    API_KEYS_DELETE: 'api-keys:delete',
    ```
  - Lines 347, 353–354 (`deriveAllowedTabs`):
    ```ts
    if (permissionSet.has(PERMISSIONS.API_KEYS_VIEW) || permissionSet.has('api-keys')) tabs.add('api-keys');
    if (permissionSet.has(PERMISSIONS.ORGANIZATION_VIEW) || permissionSet.has('organization')) tabs.add('organization');
    if (permissionSet.has(PERMISSIONS.BRANDING_VIEW) || permissionSet.has('branding')) tabs.add('branding');
    ```

---

## 2. Current Branding UI Component

- **File**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/BrandingView.tsx` (221 lines)
- **Props**: `{ adminUser: AdminUser }`
- **State Variables**:
  - `activeOrgId`: string (default: `localStorage.getItem('activeOrgId') || adminUser.organizationId`)
  - `productName`: string (default: `'Zepwire'`, max length: 25)
  - `currentIcon`: `string | null` (base64 data URL)
  - `newIconFile`: `File | null` (validated: <= 1 MB, PNG image)
  - `loading`: boolean
  - `saving`: boolean
  - `message`: `{ text: string, type: 'success' | 'error' } | null`
  - `showResetConfirm`: boolean (confirmation dialog before resetting to defaults)
- **Context Event Handling**:
  - Listens to window `'zepwire_org_switched'` custom event (lines 27–34).
  - Automatically re-executes `loadBranding()` whenever `activeOrgId` changes.
- **Backend API Endpoints Called**:
  - `api.getBranding(activeOrgId)`: `GET /api/Branding/{organizationId}`
  - `api.updateBranding(activeOrgId, formData)`: `POST /api/Branding/{organizationId}` with `productName` and `icon` file
  - `api.resetBranding(activeOrgId)`: `DELETE /api/Branding/{organizationId}`
- **UI Structure**:
  - Header: Title "Branding" and subtitle "Customize the portal product name and icon."
  - Card Form: Product Name text input, Portal Icon preview with upload file input, Submit button, Reset button.
  - Reset Modal: Confirmation dialog warning that reset cannot be undone.

---

## 3. Current API Keys UI Component

- **File**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx` (390 lines)
- **Props**: None (self-contained)
- **State Variables**:
  - `apiKeys`: `ApiToken[]` (`{ id: string, name: string, lastUsed: string | null }`)
  - `newKeyName`: string (name for new key)
  - `createdSecret`: `string | null` (one-time secret modal/banner)
  - `copied`: boolean (clipboard status)
  - `isLoading`: boolean
  - `showHelp`: boolean (collapsible helper on header usage: `X-Api-Key: {id}:{secret}`)
  - `error`: `string | null`
  - `renamingKeyId`: `string | null`
  - `renameValue`: string
  - `deleteTargetId`: `string | null`
  - `deleteTargetName`: string
- **Permission Hooks Used**:
  - Line 32: `const { disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);`
  - Line 33: `const { disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);`
- **Context Event Handling**:
  - Listens to window `'zepwire_org_switched'` event (lines 47–53) and re-fetches keys.
- **Backend API Endpoints Called**:
  - `api.getApiKeys()`: `GET /api/ApiKeys`
  - `api.createApiKey(name)`: `POST /api/ApiKeys` with `{ Name: name }`
  - `api.renameApiKey(id, newName)`: `PUT /api/ApiKeys/{id}/rename` with `{ NewName: newName }`
  - `api.deleteApiKey(id)`: `DELETE /api/ApiKeys/{id}`
  - `getFetchOptions()` in `api.ts` automatically attaches `headers['X-OrganizationId'] = activeOrgId`.
- **UI Structure**:
  - Header with "Using API Keys" quick-reference button.
  - One-time Secret Warning Banner with clipboard copy button.
  - 2-Column Layout:
    - Left Column: "Generate API Key" form.
    - Right Column: "Active API Keys" table showing Name, Key ID, Last Used timestamp, Inline Rename button, and Delete button.
  - Delete Confirmation Modal.

---

## 4. Current Organization UI Component

- **File**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/OrganizationView.tsx` (1,387 lines)
- **Props**: `{ adminUser: AdminUser }`
- **Current Layout & Structure**:
  Currently, `OrganizationView.tsx` has NO sub-tabs. All settings and sections are rendered in a continuous, stacked layout:
  1. **Top Header**: "Manage Organization" (lines 501–508).
  2. **Notification Alert**: Green/Red status banner (lines 510–518).
  3. **MSP Client Workspaces Management**: Grid of client workspaces with context switching, workspace provisioning modal, and deletion modal (lines 520–620).
  4. **Row 1**:
     - *Organization Details Card* (lines 738–803): Organization ID (read-only), Organization Name input + Save button.
     - *Agent Fleet & Updates Card* (lines 804–884): Online agents counter, server build version, OTA update button, and live progress bar.
     - *Org Security & Agent Config Card* (lines 886–1021): Checkboxes for Allow API Login, Enforce Attended Access, Notify User on RC, Require Auth on RC Page, Enable RC Recording (+ retention days dropdown), and Require 2FA.
  5. **Row 2**:
     - *Users Card* (lines 1024–1128): Filterable table of organization users with admin toggle checkbox, "Edit Groups" button, "Reset Pwd", and "Delete".
     - *Org Network & Policy Lists Card* (lines 1130–1200): Banned devices/IPs input with active banned device list and remove buttons.
  6. **Row 3**:
     - *Invitations Card* (lines 1202–1307): Table of active invitations with join link and delete button, plus "Send New Invite" form (Email input, Admin checkbox, Add button).
  7. **Modals**:
     - Delete Workspace Confirmation Modal (lines 623–665).
     - Provision New Client Workspace Modal (lines 667–734).
     - Assign Device Groups Modal (lines 1309–1383).

---

## 5. Integration Architecture & Design Recommendations

### 5.1 Recommended Architecture: Sub-Tabbed Organization View
To cleanly house Branding and API Keys inside the Organization view without creating an overly long, cluttered single page, `OrganizationView.tsx` should introduce a secondary sub-tab navigation bar immediately below the header.

#### Recommended Tab Navigation:
```
[Manage Organization Header]
[Tabs: ⚙️ General Settings | 👥 Members & Invites | 🎨 Branding | 🔑 API Keys]
```

1. **Tab 1: "General Settings" (`'general'`)**
   - MSP Client Workspaces Management (when MSP account)
   - Organization Details (Org ID, Name) & Agent Fleet Updates
   - Org Security & Agent Config
   - Org Network & Policy Lists (Banned Devices)
2. **Tab 2: "Members & Invites" (`'members'`)**
   - Org Users Table & Device Group Assignment
   - Active Invitations & Send Invite Form
3. **Tab 3: "Branding" (`'branding'`)**
   - Render `BrandingView` (or its embedded card) scoped to `activeOrgId`.
   - Allows configuring custom portal product name, logo/icon upload, and reset to defaults.
4. **Tab 4: "API Keys" (`'api-keys'`)**
   - Render `ApiKeysView` (or its embedded card) scoped to `activeOrgId`.
   - Allows generating new API credentials, viewing active tokens, renaming, and revoking keys.

*Alternative Minimalist Architecture*:
If retaining the existing combined cards is preferred, a 3-tab layout can be used:
- `Overview / Settings`: Retains all existing cards in `OrganizationView.tsx`.
- `Branding`: Houses branding configuration.
- `API Keys`: Houses API key management.

### 5.2 Active Organization Scoping Synchronization
In multi-tenant MSP scenarios, the user can switch the active organization workspace inside `OrganizationView.tsx` via `handleSwitchWorkspace(orgId)`.
- Currently:
  - `OrganizationView` manages `activeOrgId` state.
  - When switched, it writes `localStorage.setItem('activeOrgId', orgId)` and fires `window.dispatchEvent(new CustomEvent('zepwire_org_switched', { detail: { orgId } }))`.
  - Both `BrandingView` and `ApiKeysView` listen to `zepwire_org_switched`.
- **Recommendation**:
  Pass `activeOrgId` explicitly as a prop to `<BrandingView activeOrgId={activeOrgId} adminUser={adminUser} />` and `<ApiKeysView activeOrgId={activeOrgId} />`.
  Add `useEffect(() => { loadBranding(); }, [activeOrgId])` in `BrandingView` and `useEffect(() => { fetchKeys(); }, [activeOrgId])` in `ApiKeysView`.
  This guarantees immediate, bullet-proof reactivity upon switching organization workspaces.

### 5.3 Sidebar & Router Changes
1. **Sidebar (`Sidebar.tsx`)**:
   - Delete `{ id: 'branding', label: 'Branding', icon: Paintbrush }` and `{ id: 'api-keys', label: 'API Keys', icon: Key }` from `navItems` (lines 113–114).
   - Remove unused icon imports `Paintbrush` and `Key` (lines 18–19).
2. **Router (`App.tsx`)**:
   - Update `currentTab` handling: if `currentTab === 'branding'` or `currentTab === 'api-keys'`, redirect to `'organization'` or render `<OrganizationView adminUser={loggedInUser} initialTab={currentTab} />`.
   - In `OrganizationView`, accept an optional `initialTab?: 'general' | 'members' | 'branding' | 'api-keys'` prop so deep links or persisted tabs land on the right sub-tab.

### 5.4 RBAC & Access Control Checks
- **Tab-Level Permission Gates**:
  - The Organization tab itself requires `PERMISSIONS.ORGANIZATION_VIEW` (`'organization'`).
  - Inside `OrganizationView`:
    - The "Branding" sub-tab should check `hasPermission(PERMISSIONS.BRANDING_VIEW)` or administrative status.
    - The "API Keys" sub-tab should check `hasPermission(PERMISSIONS.API_KEYS_VIEW)` or administrative status.
  - If a user lacks the specific permission, either hide the tab or display a permission-denied notice.
- **Action-Level Permission Gates**:
  - `ApiKeysView` already binds `usePermissionProps(PERMISSIONS.API_KEYS_CREATE)` to the token generation button and `usePermissionProps(PERMISSIONS.API_KEYS_DELETE)` to the deletion button.

---

## 6. Build & Test Commands Verification

### 6.1 Frontend Production Build
- **Command**: `npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web run build`
- **Output Directory**: `/Users/sam/Documents/zepwire/Server/wwwroot/`
- **Result**: **PASS** (Zero compilation errors, zero warnings)
- **Build Stats**:
  - Modules transformed: 2,029
  - Build execution time: 5.13 seconds
  - Assets generated: 43 chunks (`OrganizationView-fcarO3KI.js` 40.01 kB, `ApiKeysView-DsL1D57U.js` 11.88 kB, `BrandingView-DmXWiHSw.js` 6.00 kB)

### 6.2 Frontend Unit / Component Tests
- **Command**: `npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web test` (`vitest run`)
- **Result**: **PASS** (100% passing)
- **Test Summary**:
  - `src/lib/permissions.test.ts`: 3 tests passed
  - `src/lib/security.test.ts`: 4 tests passed
  - Total: 2 test files, 7 tests passed (0 failures) in 1.83 seconds

### 6.3 Static Analysis & Linter Findings
- **Command**: `npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web run lint` (`eslint .`)
- **Result**: 2 minor pre-existing unused type import errors in `src/types.ts:6` (`Session`, `SessionData`).
- **Command**: `npx tsc -b`
- **Result**: 7 pre-existing type errors in legacy viewer engine (`src/lib/viewer-engine/`) due to TypeScript 5.8 `erasableSyntaxOnly` flag. Note: Vite production build transpiles these cleanly via `@vitejs/plugin-react` without failure.

---

## 7. Implementation Checklist for Subsequent Execution

- [ ] **Step 1: Update Sidebar Navigation**
  - In `Zepwire.Web/src/components/Sidebar.tsx`, remove `'branding'` and `'api-keys'` from `navItems`.
  - Clean up unused icon imports (`Paintbrush`, `Key`).
- [ ] **Step 2: Add Sub-Tab Navigation to OrganizationView**
  - In `Zepwire.Web/src/components/OrganizationView.tsx`, add sub-tab state `activeSubTab` (`'general'`, `'members'`, `'branding'`, `'api-keys'`).
  - Add sub-tab header pills styled consistently with `UserManagementView` and `ScriptsView`.
  - Embed `BrandingView` and `ApiKeysView` inside their respective sub-tab conditional renders.
  - Pass `activeOrgId` down to ensure instant multi-tenant synchronization.
- [ ] **Step 3: Update App.tsx Routing**
  - Support `initialTab` redirection for any legacy bookmarks or stored `currentTab` values (`'branding'` / `'api-keys'`).
- [ ] **Step 4: Update Permissions / Role Matrix**
  - Verify `deriveAllowedTabs` in `Zepwire.Web/src/lib/permissions.ts`.
  - Ensure permission gate checks for `PERMISSIONS.BRANDING_VIEW` and `PERMISSIONS.API_KEYS_VIEW` protect the sub-tabs.
- [ ] **Step 5: Run Verification Pipeline**
  - Run `npm run build` in `Zepwire.Web`.
  - Run `npm test` in `Zepwire.Web`.
