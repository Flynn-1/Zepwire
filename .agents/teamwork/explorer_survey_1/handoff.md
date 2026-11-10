# Handoff Report: Frontend UI Survey for Branding & API Keys Centralization

**Agent**: `explorer_survey_1` (Frontend UI Explorer)  
**Date**: 2026-11-01  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_1`  
**Handoff Type**: Hard (Task Complete)

---

## 1. Observation

1. **Sidebar Navigation Elements**:
   - In `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/Sidebar.tsx`:
     - Line 18: `Paintbrush,`
     - Line 19: `Key,`
     - Lines 113–114 in `navItems`:
       ```tsx
       { id: 'branding', label: 'Branding', icon: Paintbrush },
       { id: 'api-keys', label: 'API Keys', icon: Key },
       ```
     - Filtering occurs at lines 128–131: `if (allowedTabs) { return allowedTabs.includes(item.id); }`
     - Click dispatch occurs at line 341: `onClick={() => { onTabChange(item.id); setMobileMenuOpen(false); }}`

2. **Top-Level Route Handling**:
   - In `/Users/sam/Documents/zepwire/Zepwire.Web/src/App.tsx`:
     - Line 57: `const ApiKeysView = lazy(() => import('./components/ApiKeysView'));`
     - Line 60: `const BrandingView = lazy(() => import('./components/BrandingView'));`
     - Lines 895–898 in `renderTabContent`:
       ```tsx
       case 'branding':
         return <BrandingView adminUser={loggedInUser} />;
       case 'api-keys':
         return <ApiKeysView />;
       ```
     - Line 880 in `renderTabContent`:
       ```tsx
       case 'organization':
         return <OrganizationView adminUser={loggedInUser} />;
       ```

3. **Current Branding Component**:
   - In `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/BrandingView.tsx`:
     - Line 15: `export default function BrandingView({ adminUser }: { adminUser: AdminUser })`
     - Line 16: `const [activeOrgId, setActiveOrgId] = useState<string>(() => localStorage.getItem('activeOrgId') || adminUser.organizationId);`
     - Lines 27–34: Listens to `'zepwire_org_switched'` custom window event to update `activeOrgId`.
     - Lines 40–50: `api.getBranding(activeOrgId)` queries `GET /api/Branding/{organizationId}`.
     - Lines 64–86: `api.updateBranding(activeOrgId, formData)` calls `POST /api/Branding/{organizationId}`.
     - Lines 92–106: `api.resetBranding(activeOrgId)` calls `DELETE /api/Branding/{organizationId}`.

4. **Current API Keys Component**:
   - In `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx`:
     - Line 22: `export default function ApiKeysView()`
     - Lines 32–33:
       ```tsx
       const { disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
       const { disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);
       ```
     - Lines 48–53: Listens to `'zepwire_org_switched'` window event to reload keys.
     - Lines 58, 72, 90, 108: Calls `api.getApiKeys()`, `api.createApiKey()`, `api.renameApiKey()`, and `api.deleteApiKey()`.
     - In `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/api.ts` lines 17–20: `getFetchOptions()` automatically appends `headers['X-OrganizationId'] = activeOrgId`.

5. **Current Organization Component Structure**:
   - In `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/OrganizationView.tsx` (1,387 lines):
     - Line 12: `export default function OrganizationView({ adminUser }: { adminUser: AdminUser })`
     - Line 13: `const [activeOrgId, setActiveOrgId] = useState<string>(() => localStorage.getItem('activeOrgId') || adminUser.organizationId);`
     - Lines 157–161: `handleSwitchWorkspace` updates `activeOrgId`, writes to `localStorage`, and fires `'zepwire_org_switched'`.
     - Lines 500–1385: Single stacked page with no sub-tabs. Contains MSP Client Workspaces Command Center (lines 521–620), Organization Details & Agent Fleet Updates (lines 738–884), Org Security & Agent Config (lines 886–1021), Users (lines 1024–1128), Org Network & Policy Lists (lines 1130–1200), and Invitations (lines 1202–1307).

6. **Build & Test Outputs**:
   - Command: `npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web run build`
     - Output: `vite v8.3.0 building client environment for production... ✓ 2029 modules transformed. ✓ built in 5.13s` (Exit code 0).
   - Command: `npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web test`
     - Output: `✓ src/lib/permissions.test.ts (3 tests) 6ms`, `✓ src/lib/security.test.ts (4 tests) 6ms`, `Test Files 2 passed (2), Tests 7 passed (7)` (Exit code 0).

---

## 2. Logic Chain

1. **Sidebar Link Removal**:
   - *Observation 1* shows top-level links are hardcoded in `Sidebar.tsx` (lines 113–114).
   - Removing `{ id: 'branding' }` and `{ id: 'api-keys' }` from `navItems` in `Sidebar.tsx` eliminates them from the sidebar while leaving all other navigation items intact.

2. **Integration into OrganizationView via Sub-Tabs**:
   - *Observation 5* shows that `OrganizationView` is currently a single long page without tabs, while *Observation 3 and 4* show that `BrandingView` and `ApiKeysView` are clean, self-contained components with dedicated state management.
   - Introducing sub-tabs in `OrganizationView.tsx` (`General Settings`, `Members & Invites`, `Branding`, `API Keys`) allows both components to be hosted cleanly as sub-views without layout friction or UX degradation.

3. **Multi-Tenant Scoping Synchronization**:
   - *Observations 3, 4, and 5* reveal that all three components maintain `activeOrgId` and communicate via `zepwire_org_switched`.
   - By rendering `<BrandingView activeOrgId={activeOrgId} adminUser={adminUser} />` and `<ApiKeysView activeOrgId={activeOrgId} />` directly inside `OrganizationView`, changes made via the MSP Workspace Switcher immediately propagate down via React props as well as the window event.

4. **Access Control Enforcement**:
   - *Observation 4* shows that `ApiKeysView` already uses RBAC permission hooks (`PERMISSIONS.API_KEYS_CREATE`, `PERMISSIONS.API_KEYS_DELETE`).
   - Adding a permission check (`hasPermission(PERMISSIONS.BRANDING_VIEW)` and `hasPermission(PERMISSIONS.API_KEYS_VIEW)`) in `OrganizationView` ensures that non-admin or unauthorized users cannot access the Branding or API Keys sub-tabs.

5. **Routing Backward Compatibility**:
   - *Observation 2* shows that `App.tsx` routes `currentTab === 'branding'` and `currentTab === 'api-keys'`.
   - Instead of breaking users with stored `zepwire_current_tab` values or bookmarks, `App.tsx` can redirect those routes to `'organization'` with `initialTab="branding"` or `initialTab="api-keys"`.

---

## 3. Caveats

- **Backend Scoping Dependency**: While `BrandingController.cs` already accepts `organizationId` in route parameters (`/api/Branding/{organizationId}`), `ApiKeysController.cs` in the backend currently scopes tokens per-user (`_dataService.GetAllApiTokens(userResult.Value.Id)`) rather than per-organization. The frontend `getFetchOptions()` sends `X-OrganizationId`, but backend changes (coordinated by the backend explorer) will determine if the API route signature changes to `/api/Organizations/{orgId}/ApiKeys` or if it reads `X-OrganizationId`.
- **Pre-existing Linter Warnings**: `eslint .` flagged 2 pre-existing unused type errors in `src/types.ts` (`Session` and `SessionData`). Vite builds cleanly despite this, but the file can be cleaned up during implementation.
- **Pre-existing TS Engine Errors**: `npx tsc -b` flagged 7 pre-existing errors in `src/lib/viewer-engine/` due to TypeScript 5.8 `erasableSyntaxOnly` flag. The production build (`vite build`) succeeds with zero errors.

---

## 4. Conclusion

Centralizing Branding and API Keys into the Organization view is cleanly achievable with zero architecture risk:
1. Delete `'branding'` and `'api-keys'` from `navItems` in `Zepwire.Web/src/components/Sidebar.tsx`.
2. Add a sub-tab navigation header in `Zepwire.Web/src/components/OrganizationView.tsx` with tabs: `General Settings`, `Members & Invites`, `Branding`, and `API Keys`.
3. Embed `BrandingView` and `ApiKeysView` within their respective sub-tabs in `OrganizationView.tsx`, binding them explicitly to `activeOrgId`.
4. Enforce permission gates using `PERMISSIONS.BRANDING_VIEW` and `PERMISSIONS.API_KEYS_VIEW` for the sub-tabs.
5. In `App.tsx`, redirect legacy `'branding'` and `'api-keys'` tabs to `'organization'`.

---

## 5. Verification Method

To independently verify all findings and validate the frontend after changes:

1. **Verify Files & Line Numbers**:
   - Inspect `Zepwire.Web/src/components/Sidebar.tsx:113-114`
   - Inspect `Zepwire.Web/src/App.tsx:57-60, 895-898`
   - Inspect `Zepwire.Web/src/components/BrandingView.tsx:15, 43, 74, 96`
   - Inspect `Zepwire.Web/src/components/ApiKeysView.tsx:22, 58, 72, 90, 108`
   - Inspect `Zepwire.Web/src/components/OrganizationView.tsx:12-13, 157-161, 521-1385`

2. **Run Frontend Production Build**:
   ```bash
   npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web run build
   ```
   *Expected Output*: Exit code 0, all chunks built into `../Server/wwwroot/`.

3. **Run Frontend Automated Tests**:
   ```bash
   npm --prefix /Users/sam/Documents/zepwire/Zepwire.Web test
   ```
   *Expected Output*: Exit code 0, 7/7 tests passed in `permissions.test.ts` and `security.test.ts`.

4. **Invalidation Conditions**:
   - If `npm run build` fails with Vite or JSX compilation errors.
   - If tests in `permissions.test.ts` fail.
   - If top-level 'Branding' or 'API Keys' links still show up in `Sidebar.tsx`.
