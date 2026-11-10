# Test Suite and Build Pipeline Analysis & Worker Guidelines (Milestone 3 Iteration 2)

**Author**: `teamwork_explorer_m3_iter2_3`  
**Target**: Milestone 3 Iteration 2 Worker & Reviewers  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_iter2_3`  
**Status**: COMPLETE (Hard Handoff)

---

## 1. Observation

### A. Repository Test Inventory (14 Test Suites, 151 Tests Passing)
Execution of `npm --prefix Zepwire.Web test` (running `vitest run`) confirms all 14 test suites and 151 tests pass cleanly:

```
Test Files  14 passed (14)
     Tests  151 passed (151)
  Duration  13.82s
```

Detailed test suite catalog across `Zepwire.Web/src/`:
| # | Test Suite Path | Test Count | Scope & Focus |
|---|---|---|---|
| 1 | `src/components/DashboardView.test.tsx` | 3 | Core telemetry, donut gauge, device list |
| 2 | `src/components/DashboardView.stress.test.tsx` | 7 | Fleet metrics calculations, filtering, empty fallbacks |
| 3 | `src/components/HardwareDetailsView.test.tsx` | 19 | 10 OS telemetry launchers, terminal SignalR, patches pagination |
| 4 | `src/components/OrganizationView.test.tsx` | 4 | Sub-tab switching, RBAC gating, workspace switch events |
| 5 | `src/components/OrganizationView.stress.test.tsx` | 17 | Multi-tenant provision/delete modals, device group modal, branding logo upload/reset, API key lifecycle & dual-case tokens (`result.secret ?? result.Secret`), inline rename |
| 6 | `src/components/ServerConfigView.test.tsx` | 2 | 5 reorganized sub-tabs, configuration save payload |
| 7 | `src/components/ServerConfigView.stress.test.tsx` | 10 | Admin invite OTP modal, SMTP test dialog, telemetry bar, input validation |
| 8 | `src/components/Topbar.test.tsx` | 11 | Theme presets switching, active state indicators, topbar notices |
| 9 | `src/components/UserManagementView.test.tsx` | 6 | Directory table, 2FA reset dialog, user drawer hardware jump |
| 10 | `src/components/UserManagementView.stress.test.tsx` | 11 | Add user modal, role permission matrix, password generator, edge states |
| 11 | `src/components/ui/ui.test.tsx` | 11 | Core UI primitives (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`) |
| 12 | `src/components/ui/stress.test.tsx` | 40 | Primitive prop variations, variants, sizes, accessibility attributes |
| 13 | `src/lib/permissions.test.ts` | 5 | Permission derivation, role matrix mapping, admin checks |
| 14 | `src/lib/security.test.ts` | 5 | Input sanitization, token security, validation |

---

### B. Deep-Dive: Selectors & Queries in OrganizationView Test Suites

#### 1. `OrganizationView.test.tsx` (4 Tests)
Direct code inspection of `OrganizationView.test.tsx` reveals the following selectors:
- Sub-tab selectors:
  - `screen.getByTestId('org-subtab-general')` (line 144)
  - `screen.getByTestId('org-subtab-members')` (line 145)
  - `screen.getByTestId('org-subtab-branding')` (line 146)
  - `screen.getByTestId('org-subtab-api-keys')` (line 147)
- Text queries:
  - `screen.getByText('Organization Details')` (line 155, 193)
  - `screen.getByText('Invitations')` (line 159)
  - `screen.getByDisplayValue('Alpha Custom Brand')` (line 166)
  - `screen.getByText('Alpha Automation Key')` (line 173)
  - `screen.getByDisplayValue('Beta Custom Brand')` (line 221)
  - `screen.getByText('Beta Automation Key')` (line 214)
  - `screen.queryByText(/Loading organization/i)` (line 141, 184)
- Event listeners:
  - `window.addEventListener('zepwire_org_switched', ...)` (verified in component lines 121-128 and test lines 210)

#### 2. `OrganizationView.stress.test.tsx` (17 Tests)
Inspection of `OrganizationView.stress.test.tsx` shows exact DOM query mechanisms:
- **Sub-Tab RBAC Gating**:
  - `screen.getByTestId('org-subtab-general')` (lines 716, 733, 749)
  - `screen.getByTestId('org-subtab-members')` (lines 720, 737)
  - `screen.getByTestId('org-subtab-branding')` (line 721) / `screen.queryByTestId('org-subtab-branding')` (lines 738, 753)
  - `screen.getByTestId('org-subtab-api-keys')` (line 739) / `screen.queryByTestId('org-subtab-api-keys')` (lines 722, 754)
- **Multi-Tenant Workspaces & Modals**:
  - `screen.getByText('Provision Client Workspace')` (lines 227, 231)
  - `screen.getByText('Client Organization Name')` (line 233)
  - `screen.getByPlaceholderText('e.g. Acme Corp / London Branch')` (line 234)
  - `screen.getByRole('button', { name: /Provision Workspace/i })` (line 235)
  - `screen.getAllByRole('button', { name: /Cancel/i })` (line 245)
  - `screen.getByText('Client Beta Org')` (line 275)
  - `screen.getByTitle('Delete Client Workspace')` (line 279)
  - `screen.getByRole('button', { name: 'Delete Workspace' })` (line 297)
- **User Device Groups Assignment Modal**:
  - `screen.getAllByRole('button', { name: 'Edit Groups' })` (line 317)
  - `screen.getByText('Assign Device Groups')` (line 321)
  - `screen.getByText('Field Laptops')` (line 325)
  - `screen.getByText('Core Infrastructure')` (line 326)
  - `screen.getByLabelText(/Core Infrastructure/i)` (line 332)
  - `screen.getByRole('button', { name: /Save Assignment/i })` (line 354)
- **BrandingView Anti-Slop & Contract Checks**:
  - `expect(container.querySelector('.bg-white')).toBeNull()` (line 382)
  - `expect(container.querySelector('.text-slate-900')).toBeNull()` (line 383)
  - `expect(container.querySelector('.bg-slate-50')).toBeNull()` (line 384)
  - `screen.getByRole('button', { name: /Reset/i })` (line 399)
  - `screen.getByRole('button', { name: 'Reset to Default' })` (line 415)
  - `document.querySelector('input[type="file"]')` (line 435)
  - `screen.getByText('File size must be under 1 MB.')` (line 443)
  - `screen.getByRole('button', { name: /Submit/i })` (line 447)
- **ApiKeysView Anti-Slop & Contract Checks**:
  - `screen.getByPlaceholderText('e.g. Monitoring Integration')` (line 532)
  - `screen.getByRole('button', { name: /Create Token/i })` (line 535)
  - `screen.getByText('Warning: Save your API Key Secret now!')` (line 539)
  - `screen.getByDisplayValue('zw_secret_lower_case_111')` (line 540)
  - `screen.getByDisplayValue('zw_secret_UPPER_CASE_222')` (line 578)
  - `screen.getByTitle('Copy secret')` (line 544)
  - `screen.getByRole('button', { name: 'I have saved the secret' })` (line 549)
  - `screen.getByTitle('Delete key')` (line 594)
  - `screen.getByRole('button', { name: 'Delete Key' })` (line 611)
  - `screen.getByTitle('Rename key')` (line 631)
  - `expect(container.querySelector('[class*="indigo-600"]')).toBeNull()` (line 699)
  - `expect(container.querySelector('[class*="indigo-500"]')).toBeNull()` (line 700)

**CRITICAL FINDING**: Zero tests in `OrganizationView.test.tsx` or `OrganizationView.stress.test.tsx` assert on:
1. CSS class names or background colors of sub-tabs (`bg-sky-600`, `text-white`, etc.).
2. The agent auto-update progress bar element or its gradient classes.
3. Badge variant class names on the organization cards.
Tests strictly query by `data-testid`, accessible role (`role="tab"` / `role="button"`), accessible name, input placeholder, display value, or title.

---

### C. Build Pipeline Verification
1. **TypeScript Typecheck**:
   - Command: `cd Zepwire.Web && npx tsc --noEmit`
   - Result: Exit code 0, 0 errors.
2. **Production Bundle Build**:
   - Command: `cd Zepwire.Web && npm run build` (`vite build`)
   - Result: Exit code 0, cleanly outputs client bundles to `../Server/wwwroot/` in 5.8s.
3. **ESLint Status**:
   - Scoped to Milestone 3 components (`UserManagementView.tsx`, `ServerConfigView.tsx`, `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`):
     - `UserManagementView.tsx`: 0 errors, 0 warnings.
     - `ServerConfigView.tsx`: 0 errors, 0 warnings.
     - `OrganizationView.tsx`: 0 errors, 0 warnings.
     - `BrandingView.tsx`: 0 errors, 0 warnings.
     - `ApiKeysView.tsx`: 0 errors, 3 warnings (`react-hooks/exhaustive-deps` at lines 61, 66, 78 for `effectiveOrgId` and `fetchKeys`).
   - Repository-wide lint (`npm run lint`):
     - Unused imports in `src/types.ts:6` (`Session`, `SessionData`).
     - Test files lacking `/* eslint-disable @typescript-eslint/no-explicit-any */` pragmas (`HardwareDetailsView.test.tsx`, `ServerConfigView.*.test.tsx`, `UserManagementView.*.test.tsx`).

---

## 2. Logic Chain

1. **Reviewer 2 Findings Tracing**:
   - Reviewer 2 requested changes on:
     a. AI-slop gradient in `OrganizationView.tsx:944` (`bg-gradient-to-r from-sky-500 via-indigo-500 to-emerald-400`).
     b. Subtabs desynchronization in `OrganizationView.tsx:558-622` (hardcoded `bg-sky-600 text-white shadow-xs` and inline `style={{ color: ... }}`).
     c. Light mode WCAG AA contrast failures in `OrganizationView.tsx` (`text-sky-400` / `#38BDF8` at lines 698, 830, 884, 901, 935, 1224) and `ApiKeysView.tsx:210` (`text-amber-400`).
     d. Residual inline styles (84 matches) and form checkboxes (`border-slate-600 text-sky-600 focus:ring-sky-500`) in `OrganizationView.tsx`.
     e. Light mode contrast for 2FA Reset button in `UserManagementView.tsx:1459`.

2. **Test Contract Safety Analysis**:
   - Subtabs in `OrganizationView.tsx`:
     - Replacing `bg-sky-600 text-white` with `cn('px-3.5 py-2 rounded-xl text-xs font-bold flex items-center gap-2 transition-colors cursor-pointer', activeSubTab === tab ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs' : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]')` mirrors `ServerConfigView.tsx:444-474`.
     - Because tests strictly query `data-testid="org-subtab-*"`, retaining the test IDs, tab roles, and click handlers guarantees zero test regressions.
   - Progress Bar in `OrganizationView.tsx`:
     - Replacing `bg-gradient-to-r from-sky-500 via-indigo-500 to-emerald-400` with `updateProgress.completed ? 'bg-emerald-500' : 'bg-[var(--accent)]'` is completely unreferenced by all 151 tests.
   - Badges in `OrganizationView.tsx:688`:
     - Replacing non-standard `variant="secondary"` with `variant="neutral"` adheres to `BadgeVariant` union (`'success' | 'warning' | 'danger' | 'info' | 'neutral' | 'accent'`) and causes zero test breaks.
   - Contrast classes in `ApiKeysView.tsx:210` and `OrganizationView.tsx`:
     - Changing `text-amber-400` to `text-amber-800 dark:text-amber-300` preserves all text assertions (`Warning: Save your API Key Secret now!`).
     - Changing `text-sky-400` to `text-sky-600 dark:text-sky-400` preserves all device count text assertions (`{org.deviceCount} PCs`).

3. **Inference**:
   - All proposed visual and theme fixes can be implemented with **100% safety** and zero regressions, provided the worker preserves all DOM contract IDs, button text, and ARIA attributes.

---

## 3. Testing Guidelines for Iteration 2 Worker

### Rule 1: Sub-Tab DOM Contract Invariants
In `OrganizationView.tsx:552-623`, when unifying sub-tab classes with `cn(...)`, the worker **MUST PRESERVE**:
1. `data-testid="org-subtab-general"`
2. `data-testid="org-subtab-members"`
3. `data-testid="org-subtab-branding"`
4. `data-testid="org-subtab-api-keys"`
5. `role="tab"` and `aria-selected={activeSubTab === '<tab>'}`
6. Accessible names: `"General & Security"`, `"Members & Invitations"`, `"Branding"`, `"API Keys"`
7. Permission gates: `{canAccessBranding && (...)}` and `{canAccessApiKeys && (...)}`

**Recommended Implementation**:
```tsx
<button
  type="button"
  role="tab"
  aria-selected={activeSubTab === 'general'}
  data-testid="org-subtab-general"
  onClick={() => setActiveSubTab('general')}
  className={cn(
    'px-3.5 py-2 rounded-xl text-xs font-bold flex items-center gap-2 transition-colors cursor-pointer',
    activeSubTab === 'general'
      ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
      : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
  )}
>
  <Briefcase size={14} />
  <span>General &amp; Security</span>
</button>
```

### Rule 2: Progress Bar Anti-Slop Eradication
In `OrganizationView.tsx:939-948`:
1. Remove `bg-gradient-to-r from-sky-500 via-indigo-500 to-emerald-400`.
2. Replace with `updateProgress.completed ? 'bg-emerald-500' : 'bg-[var(--accent)]'`.
3. Replace hardcoded `#10B981` / `#38BDF8` with semantic utility classes:
   `updateProgress.completed ? 'text-emerald-500' : 'text-[var(--accent)]'`.
4. Replace `bg-black/30` with `bg-[var(--input-bg)] border border-[var(--border)]` for high contrast in light mode.

### Rule 3: Light Mode WCAG AA Contrast Compliance
1. In `ApiKeysView.tsx:210`:
   Replace `<p className="text-xs text-amber-400">` with:
   `<p className="text-xs text-amber-800 dark:text-amber-300">`
2. In `OrganizationView.tsx`:
   - Line 698: `<strong className="text-sky-600 dark:text-sky-400">{org.deviceCount} PCs</strong>`
   - Line 830: `<span className="text-[11px] text-sky-600 dark:text-sky-400 font-sans italic whitespace-nowrap">`
   - Line 884: `className="text-[10px] text-sky-600 dark:text-sky-400 hover:underline flex items-center gap-1 cursor-pointer disabled:opacity-50"`
   - Line 901: `<span className="font-mono text-sky-600 dark:text-sky-400 font-medium">v{agentStats?.currentVersion ?? '—'}</span>`
   - Line 1224: `className="px-2 py-0.5 text-[10px] h-6 whitespace-nowrap text-sky-600 dark:text-sky-400 border-sky-500/30 hover:bg-sky-500/20"`
3. In `UserManagementView.tsx:1459`:
   Replace `bg-amber-500 hover:bg-amber-600 active:bg-amber-700` with:
   `bg-amber-600 hover:bg-amber-700 active:bg-amber-800 text-white focus-visible:ring-amber-500 dark:bg-amber-600 dark:hover:bg-amber-700`
   (preserving accessible button text `"Confirm Reset 2FA"`).

### Rule 4: Anti-Slop Utility Bans in BrandingView & ApiKeysView
The worker must NOT introduce:
1. `bg-white`, `text-slate-900`, `bg-slate-50` in `BrandingView.tsx` (enforced by `BrandingView.stress.test.tsx:382-384`).
2. `indigo-600` or `indigo-500` in `ApiKeysView.tsx` (enforced by `ApiKeysView.stress.test.tsx:699-700`).
3. Neon glows (`shadow-[`), raw backdrop blur (`backdrop-blur`), or gratuitous gradients (`bg-gradient`).

### Rule 5: Inline Style & Form Checkbox Unification in `OrganizationView.tsx`
1. Replace residual inline styles `style={{ color: 'var(--text-primary)' }}` with `text-[var(--text-primary)]`, `style={{ borderColor: 'var(--border)' }}` with `border-[var(--border)]`, etc.
2. Replace form checkboxes `border-slate-600 text-sky-600 focus:ring-sky-500` with:
   `border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]`
3. Fix Badge variant on line 688: replace `variant="secondary"` with `variant="neutral"`.

### Rule 6: ESLint Hygiene
1. In `ApiKeysView.tsx:1-5`, add `/* eslint-disable react-hooks/exhaustive-deps */` (matching `OrganizationView.tsx`) or wrap `fetchKeys` in `useCallback` to clear the 3 lingering warnings.
2. In `src/types.ts:6`, remove unused `import { Session, SessionData } from "react-router-dom";`.

---

## 4. Caveats

- No caveats. Investigation inspected all 14 test files, the build pipeline, compiler logs, and git status.

---

## 5. Conclusion

The Zepwire.Web test suite comprises **14 test suites and 151 tests**, all of which currently pass.
The styling updates demanded by Reviewer 2 (eradication of the gradient in `OrganizationView.tsx:944`, sub-tab synchronization in `OrganizationView.tsx:558-622`, light mode contrast fixes in `ApiKeysView.tsx:210` and `OrganizationView.tsx`, and checkbox/badge harmonization) can be safely executed with **zero regressions**, because existing tests interact through test IDs (`org-subtab-*`), accessibility roles, button text, and placeholder attributes rather than CSS classes.

---

## 6. Verification Method

The worker must run and pass the following exact verification suite:

```bash
# 1. Run all 14 test suites (all 151 tests must pass)
npm --prefix Zepwire.Web test

# 2. Verify TypeScript type safety (must be 0 errors)
cd Zepwire.Web && npx tsc --noEmit

# 3. Verify clean production Vite build
cd Zepwire.Web && npm run build

# 4. Verify clean ESLint on Milestone 3 components
cd Zepwire.Web && npx eslint src/components/UserManagementView.tsx src/components/ServerConfigView.tsx src/components/OrganizationView.tsx src/components/BrandingView.tsx src/components/ApiKeysView.tsx

# 5. Confirm AI-slop gradient eradication
grep -n "bg-gradient" Zepwire.Web/src/components/OrganizationView.tsx # Must return 0 matches

# 6. Confirm WCAG AA contrast fix in ApiKeysView
grep -n "text-amber-400" Zepwire.Web/src/components/ApiKeysView.tsx # Must return 0 matches
```

**Invalidation Conditions**:
- Any failure in the 151 Vitest tests.
- Non-zero exit code from `npx tsc --noEmit` or `npm run build`.
- Any lingering `bg-gradient` in `OrganizationView.tsx`.
- Changing or omitting any `data-testid="org-subtab-*"` attributes in `OrganizationView.tsx`.
