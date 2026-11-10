# Milestone 3 Explorer Handoff: OrganizationView, BrandingView & ApiKeysView

## 1. Observation

### 1.1 Analyzed Files and Line Counts
- `Zepwire.Web/src/components/OrganizationView.tsx`: 1,514 lines.
- `Zepwire.Web/src/components/BrandingView.tsx`: 249 lines.
- `Zepwire.Web/src/components/ApiKeysView.tsx`: 420 lines.
- `Zepwire.Web/src/components/OrganizationView.test.tsx`: 225 lines (4 tests, passing).
- `Zepwire.Web/src/components/ui/` primitives: `Button.tsx`, `Badge.tsx`, `Input.tsx`, `Modal.tsx`, `Card.tsx`, `Drawer.tsx`.

### 1.2 Automated Test Baseline
- Command: `cd Zepwire.Web && npm test`
- Result: **All 11 test suites and 113 tests passed** with code 0:
  - `src/components/OrganizationView.test.tsx` (4 tests) passed in 680ms.
  - `src/components/ui/ui.test.tsx` (11 tests) passed.
  - `src/components/ui/stress.test.tsx` (17 tests) passed.
  - `src/components/HardwareDetailsView.test.tsx` (19 tests) passed.
  - `src/components/DashboardView.test.tsx` (3 tests) passed.
  - `src/components/DashboardView.stress.test.tsx` (7 tests) passed.
  - `src/components/ServerConfigView.test.tsx` (2 tests) passed.
  - `src/components/Topbar.test.tsx` (17 tests) passed.
  - `src/components/UserManagementView.test.tsx` (15 tests) passed.
  - `src/lib/permissions.test.ts` (14 tests) passed.
  - `src/lib/security.test.ts` (4 tests) passed.

### 1.3 Sub-Tab Architecture & RBAC Contracts
Direct observation in `Zepwire.Web/src/components/OrganizationView.tsx`:
```tsx
// Lines 26-36: RBAC & Sub-Tab initialization
const isOrgAdmin = isOrganizationAdmin(adminUser);
const hasBrandingPerm = usePermission(PERMISSIONS.BRANDING_VIEW);
const hasApiKeysPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);
const canAccessBranding = isOrgAdmin && hasBrandingPerm;
const canAccessApiKeys = isOrgAdmin && hasApiKeysPerm;

const [activeSubTab, setActiveSubTab] = useState<OrgSubTab>(() => {
  if (initialSubTab === 'branding' && !canAccessBranding) return 'general';
  if (initialSubTab === 'api-keys' && !canAccessApiKeys) return 'general';
  return initialSubTab || 'general';
});
```
Sub-tab elements and test attributes:
- `data-testid="org-subtab-general"`: General & Security tab (Lines 555-566). Default view shows "Organization Details".
- `data-testid="org-subtab-members"`: Members & Invitations tab (Lines 572-583). View shows "Invitations".
- `data-testid="org-subtab-branding"`: Branding tab (Lines 590-601). Rendered conditionally when `canAccessBranding === true`. Renders `<BrandingView adminUser={adminUser} activeOrgId={activeOrgId} />` (Line 1429).
- `data-testid="org-subtab-api-keys"`: API Keys tab (Lines 609-620). Rendered conditionally when `canAccessApiKeys === true`. Renders `<ApiKeysView adminUser={adminUser} activeOrgId={activeOrgId} />` (Line 1433).

### 1.4 Multi-Tenant Workspace Switching Protocol
Direct observation in `OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx`:
- When switching workspace context in MSP view:
  `localStorage.setItem('activeOrgId', orgId);`
  `window.dispatchEvent(new CustomEvent('zepwire_org_switched', { detail: { orgId } }));`
- Listener in `OrganizationView.tsx` (Lines 120-127):
  ```tsx
  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const newOrg = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser.organizationId;
      setActiveOrgId(newOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser.organizationId]);
  ```
- Listener in `BrandingView.tsx` (Lines 44-52):
  Updates `activeOrgId` and triggers `loadBranding()`.
- Listener in `ApiKeysView.tsx` (Lines 67-77):
  Clears `createdSecret`, updates `effectiveOrgId`, and calls `fetchKeys(nextOrg)`.

### 1.5 Identified "AI Slop" & Styling Inconsistencies

#### In `BrandingView.tsx` (Severe Dark Mode Bug):
- Lines 139, 145, 148, 156, 162, 163, 168, 180, 201, 219:
  Hardcoded light Tailwind slate classes:
  - `bg-white` (card background and modal background)
  - `bg-slate-50`, `bg-slate-100` (input backgrounds and preview tiles)
  - `text-slate-900`, `text-slate-800`, `text-slate-700`, `text-slate-500`
  - `border-slate-200`, `border-slate-300`, `border-slate-100`
  - In dark themes (`midnight`, `terminal`, `dark`, etc.), `BrandingView` renders as a blinding white card with low-contrast dark text.
- Lines 217-242:
  Ad-hoc modal container `fixed inset-0 z-50 flex items-center justify-center bg-slate-900/50 backdrop-blur-sm p-4` containing an unstyled white dialog with raw buttons.

#### In `ApiKeysView.tsx`:
- Lines 245, 252, 296, 332, 379:
  Hardcoded off-brand `indigo-600` (`bg-indigo-600`, `hover:bg-indigo-500`, `focus:border-indigo-500`, `hover:text-indigo-400`). Zepwire design system standard is `accent` / `sky` / semantic tokens.
- Lines 364-385:
  Ad-hoc error modal: `fixed inset-0 bg-black/60 backdrop-blur-xs z-50 flex items-center justify-center p-4`.
- Lines 388-413:
  Ad-hoc delete confirmation modal: `fixed inset-0 bg-black/60 backdrop-blur-xs z-50 flex items-center justify-center p-4`.
- Lines 200-230:
  Secret warning banner uses heavy `border-2 border-amber-500` and raw `bg-amber-600` button.
- Inconsistent border radiuses: mix of `rounded` (4px), `rounded-xl`, `rounded-md`.

#### In `OrganizationView.tsx`:
- Lines 637, 856, 1004, 1141, 1216, 1321:
  Containers use `rounded-2xl` and inline styles: `style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}`.
- Lines 557, 574, 593, 612:
  Sub-tab navigation pills use hardcoded `bg-sky-600 text-white shadow-xs` instead of `var(--accent)` / `var(--accent-fg)`.
- Lines 737-779:
  Ad-hoc Delete Client Workspace confirmation modal: `fixed inset-0 bg-slate-950/75 backdrop-blur-sm z-50 ...`.
- Lines 781-848:
  Ad-hoc Provision New Client Workspace modal: `fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 ...`.
- Lines 1437-1510:
  Ad-hoc User-Group Assignment modal: `fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 ...`.
- Lines 689-696:
  Raw status spans with `bg-slate-500/20 text-slate-400` instead of `<Badge>`.

---

## 2. Logic Chain

1. **Premise 1 (Design System Standard)**: In Milestone 1, `src/components/ui/` established five core atomic primitives: `Button` (with variants, sizes, and built-in loading spinners), `Badge` (with semantic variants `success`, `warning`, `danger`, `info`, `neutral`, `accent`), `Input` (with standard height `h-9`, label, error, left/right icons, clear button), `Modal` (with portal, escape key listener, scroll lock, backdrop, standardized header/footer), and `Card` (with header, title, description, body, footer, standard border-radius `rounded-xl`).
2. **Premise 2 (Theme Engine Compliance)**: In Milestone 1, `src/lib/theme.ts` and `src/index.css` mapped `@theme` tokens directly to runtime CSS custom properties (`--bg-app`, `--bg-surface`, `--bg-card`, `--border`, `--text-primary`, `--text-muted`, `--accent`, `--accent-fg`, `--input-bg`, `--ring`). Hardcoding hex colors, `bg-white`, `text-slate-900`, `bg-indigo-600`, or `bg-slate-50` violates theme adaptability and produces broken contrast in dark mode.
3. **Step 1 (BrandingView Rectification)**: Based on Observation 1.5, `BrandingView.tsx` breaks completely in dark mode because of hardcoded `bg-white` and `text-slate-900`. Replacing the form wrapper with `<Card>`, form inputs with `<Input>`, action buttons with `<Button variant="primary">` and `<Button variant="secondary">`, and the reset dialog with `<Modal>` eliminates all light-theme hardcoding and guarantees instant theme adaptability across all 24 presets.
4. **Step 2 (ApiKeysView Rectification)**: Based on Observation 1.5, `ApiKeysView.tsx` contains off-brand `indigo` styling, ad-hoc modal containers, and inconsistent buttons. Replacing modals with `<Modal>`, action buttons with `<Button>`, and panel wrappers with `<Card>` unifies the view into the standard SaaS aesthetic while preserving the single-disclosure secret workflow and rename states.
5. **Step 3 (OrganizationView Rectification)**: Based on Observation 1.5, `OrganizationView.tsx` uses three ad-hoc modals, inconsistent `rounded-2xl` radii, inline styles, and raw buttons. Replacing the three modals with `<Modal>`, cards with `<Card>`, status pills with `<Badge>`, and action buttons with `<Button>` aligns the entire administration view to the enterprise standard.
6. **Step 4 (Functional Contract Preservation)**: `OrganizationView.test.tsx` strictly verifies `org-subtab-general`, `org-subtab-members`, `org-subtab-branding`, `org-subtab-api-keys`, the text "Organization Details", the text "Invitations", and the `zepwire_org_switched` propagation to `BrandingView` and `ApiKeysView`. All test IDs, text strings, and event handlers must be preserved verbatim.

---

## 3. Caveats

1. **Secret Disclosure Key Casing**: In `ApiKeysView.tsx:103`, `setCreatedSecret(result.secret ?? result.Secret)` handles dual casing from the backend API. When refactoring `ApiKeysView.tsx`, this fallback MUST be preserved.
2. **Branding File Upload Constraints**: The file input in `BrandingView.tsx` validates that the upload is a PNG and <= 1,024,000 bytes. The native `<input type="file" accept="image/png" />` should remain functional with styled wrapper buttons/labels conforming to design system tokens.
3. **OTA Fleet Update Polling**: In `OrganizationView.tsx`, the OTA fleet update uses a 2000ms polling loop up to 15 attempts. The progress bar visualizer should maintain its progress percentage calculations without altering the asynchronous polling logic.
4. **No Direct Source Changes Made**: As an explorer agent, this investigation is strictly read-only. All recommendations are prepared as an exact blueprint for the worker agent.

---

## 4. Conclusion

`OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx` are fully functional and pass all existing tests, but suffer from significant design system drift:
1. `BrandingView.tsx` is completely broken in dark mode due to hardcoded white/slate styling.
2. `ApiKeysView.tsx` uses off-brand `indigo-600` tokens and ad-hoc modals.
3. `OrganizationView.tsx` contains 3 ad-hoc modals, scattered inline styles, and unstandardized buttons/badges.

All three components can be cleanly refactored using the existing `src/components/ui/` primitives (`Button`, `Badge`, `Input`, `Modal`, `Card`) without altering a single business logic contract or breaking any of the 113 tests in the test suite.

### Target Shared Primitive Mapping Blueprint

```tsx
// 1. In BrandingView.tsx:
import { Button, Input, Modal, Card } from './ui';

// Modal replacement for Reset Confirmation:
<Modal
  isOpen={showResetConfirm}
  onClose={() => setShowResetConfirm(false)}
  title="Reset Branding?"
  maxWidth="sm"
  footer={
    <>
      <Button variant="secondary" size="sm" onClick={() => setShowResetConfirm(false)}>
        Cancel
      </Button>
      <Button variant="danger" size="sm" onClick={confirmReset} loading={saving}>
        Reset to Default
      </Button>
    </>
  }
>
  <p className="text-xs text-[var(--text-muted)]">
    Are you sure you want to reset the branding to default? This action cannot be undone.
  </p>
</Modal>

// 2. In ApiKeysView.tsx:
import { Button, Badge, Input, Modal, Card } from './ui';

// Modal replacement for Delete API Key:
<Modal
  isOpen={Boolean(deleteTargetId)}
  onClose={() => setDeleteTargetId(null)}
  title="Delete API Key"
  maxWidth="sm"
  footer={
    <>
      <Button variant="secondary" size="sm" onClick={() => setDeleteTargetId(null)}>
        Cancel
      </Button>
      <Button variant="danger" size="sm" onClick={handleDelete}>
        Delete Key
      </Button>
    </>
  }
>
  <p className="text-xs text-[var(--text-muted)]">
    Are you sure you want to delete the API key <span className="font-bold text-[var(--text-primary)]">"{deleteTargetName}"</span>? This will instantly revoke access for any client using this token.
  </p>
</Modal>

// 3. In OrganizationView.tsx:
import { Button, Badge, Input, Modal, Card } from './ui';

// Modal replacements for:
// - Delete Client Workspace (icon: AlertTriangle, maxWidth: "md")
// - Provision Client Workspace (icon: Building, maxWidth: "md")
// - User → Device Group Assignment (maxWidth: "md")
```

---

## 5. Verification Method

1. **Automated Unit & Integration Tests**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web
   npm test
   ```
   Must exit with code 0 and all 11 test suites passing (specifically `OrganizationView.test.tsx` with all 4 tests).

2. **Sub-Tab & RBAC Test Target**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web
   npx vitest run src/components/OrganizationView.test.tsx
   ```

3. **Production Build & Type Check**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web
   npm run build
   ```
   Must succeed with zero TypeScript errors or CSS bundling warnings.

4. **Visual Contrast Verification (Light vs Dark Mode)**:
   - Check `BrandingView`: verify background inherits `var(--bg-surface)` instead of `#ffffff`, text is legible in `dark`, `terminal`, `midnight`, `cyberpunk`, `matrix`.
   - Check `ApiKeysView`: verify no remaining `indigo-600` classes, buttons adhere to `var(--accent)`.
   - Check `OrganizationView`: verify all three modals open cleanly with standard backdrop and escape-key handling.

5. **Invalidation Conditions**:
   - Any modification that changes `data-testid="org-subtab-*"` attributes.
   - Any modification that alters the `zepwire_org_switched` custom event listener or dispatch payload.
   - Any omission of the dual-case check `result.secret ?? result.Secret` in `ApiKeysView.tsx`.
   - Any breakage of the role-based conditional hiding of Branding and API Keys sub-tabs for non-admin accounts.
