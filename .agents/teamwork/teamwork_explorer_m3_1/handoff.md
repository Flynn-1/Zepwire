# Handoff Report: UserManagementView UI Unification & Harmonization Analysis

- **Author**: `teamwork_explorer_m3_1` (Explorer)
- **Target Component**: `Zepwire.Web/src/components/UserManagementView.tsx`
- **Milestone**: Milestone 3 — Administration, Server Config & Organization Views Synchronization
- **Timestamp**: 2026-11-03T10:05:00Z
- **Status**: Complete (Hard Handoff)

---

## 1. Observation

### 1.1 Codebase File Locations & Current State
1. **Primary Component**: `Zepwire.Web/src/components/UserManagementView.tsx` (1,690 lines, 78,595 bytes).
2. **Test File**: `Zepwire.Web/src/components/UserManagementView.test.tsx` (302 lines, 6 tests, all currently passing in 659ms).
3. **Shared UI Primitives**: Located in `Zepwire.Web/src/components/ui/` (`Button.tsx`, `Badge.tsx`, `Input.tsx`, `Modal.tsx`, `Drawer.tsx`, `Card.tsx`, `index.ts`). All primitive tests and stress tests pass (`ui.test.tsx`, `stress.test.tsx`).
4. **Legacy Backup**: `Zepwire.Web/src/components/UserManagementView.backup.tsx` (1,281 lines, unreferenced legacy snapshot).

### 1.2 Layout & Architectural Structure of `UserManagementView.tsx`
`UserManagementView.tsx` consists of 4 main sections and 3 overlay modals:
- **Top Header & Tab Bar** (lines 774–830):
  - View title `Users & Access` with breadcrumb `/ Identity & Access Management` (lines 778–780).
  - Segmented control toggling `activeTab`: `'members'` vs `'rbac'` (lines 789–818).
  - Primary action: raw styled `<button>` "Add Member" with `<Plus size={14} />` (lines 820–828).
- **Banner Alerts** (lines 834–856):
  - Error banner using `bg-red-500/10 border-red-500/20 text-red-400` (line 835).
  - Success banner using `bg-emerald-500/10 border-emerald-500/20 text-emerald-400` (line 847).
- **Tab 1: Members Table & Inspector Drawer** (lines 859–1264):
  - Search/Filter Toolbar (lines 862–913): Search input with raw `<input>` and absolute `<Search>` icon; `CustomSelect` for Role filter (`roleFilter`) and 2FA filter (`twoFactorFilter`).
  - Master-Detail Split Layout (line 916): Responsive 12-column grid (`lg:grid-cols-12`). Directory table takes `lg:col-span-7` (when drawer open) or `lg:col-span-12` (when drawer closed).
  - Directory Table (lines 919–1061): Columns: `Member`, `Role`, `Two-Factor (2FA)`, `Assigned Hardware`, `Actions`.
  - Inline Inspector Drawer (lines 1065–1260): Rendered in column `lg:col-span-5` when `isDetailDrawerOpen && selectedUser`. Displays avatar, identity summary, 2FA status card + reset button, Reset Password trigger button, Assigned Endpoints list (linking to `HardwareDetailsView`), Assigned Role tier selector (`CustomSelect`), and "Revoke Member Access" danger button.
- **Tab 2: Roles & Permissions (RBAC) Matrix** (lines 1267–1445):
  - Roles Sidebar (lines 1270–1338): List of roles, built-in vs custom labels, inline "Create Role" input form.
  - Matrix Container (lines 1341–1443): Selected role title, "System Role" vs "Custom" badge, "Save Changes" button, "Delete Role" button, and 2-column grid (`grid grid-cols-1 md:grid-cols-2 gap-4`) of 15 permission categories with toggle switches.
- **Inline Modal Overlays**:
  - **2FA Reset Confirmation Modal** (lines 1449–1490): Ad-hoc fixed backdrop overlay (`fixed inset-0 z-50 bg-black/60 backdrop-blur-xs`). Unstyled button on line 1482: `className="px-4 py-1.5 text-xs font-semibold text-black bg-amber-400 hover:bg-amber-300 rounded-lg transition-all cursor-pointer shadow-xs"`.
  - **Provision Member Modal** (lines 1493–1592): Ad-hoc fixed backdrop overlay with raw inputs for Full Name, Corporate Email, Password (with eye toggle and Generate Strong Password button), and Role select.
  - **Reset Password Modal** (lines 1595–1686): Ad-hoc fixed backdrop overlay with New Password and Confirm Password inputs.

### 1.3 Verbatim Hardcoded Colors & AI Slop Tokens
Directly extracted from `UserManagementView.tsx`:
1. **Unstyled 2FA Confirmation Button (Line 1482)**:
   ```tsx
   <button
     type="button"
     onClick={handleConfirmReset2FA}
     disabled={isResetting2FA}
     className="px-4 py-1.5 text-xs font-semibold text-black bg-amber-400 hover:bg-amber-300 rounded-lg transition-all cursor-pointer shadow-xs"
   >
     {isResetting2FA ? 'Resetting 2FA...' : 'Confirm Reset 2FA'}
   </button>
   ```
2. **Table Role Badges (Lines 990–997)**:
   ```tsx
   <span className={`inline-flex items-center px-2 py-0.5 rounded text-[10px] font-medium border font-mono ${
     isRoot
       ? 'bg-amber-500/10 text-amber-400 border-amber-500/30'
       : isServerAdmin
       ? 'bg-sky-500/10 text-sky-400 border-sky-500/30'
       : (user.role || '').toLowerCase().includes('admin')
       ? 'bg-purple-500/10 text-purple-400 border-purple-500/30'
       : 'bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]'
   }`}>
   ```
   *Light mode flaw*: `text-amber-400`, `text-sky-400`, `text-purple-400` produce illegible contrast (< 2.8:1) against light backgrounds.
3. **Table 2FA Status Indicators (Lines 1005–1014)**:
   ```tsx
   {is2FA ? (
     <span className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded-full text-[10px] font-medium bg-emerald-500/10 text-emerald-400 border border-emerald-500/20 font-mono">
       <span className="w-1.5 h-1.5 rounded-full bg-emerald-400" />
       Active
     </span>
   ) : (
     <span className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded-full text-[10px] font-medium bg-[var(--input-bg)] text-[var(--text-muted)] border border-[var(--border)] font-mono">
       <span className="w-1.5 h-1.5 rounded-full bg-zinc-500" />
       Not configured
     </span>
   )}
   ```
4. **Table Action Icons (Line 1037)**:
   ```tsx
   className="p-1.5 rounded-md text-[var(--text-muted)] hover:text-amber-400 hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
   ```
5. **ROOT Pill Badges (Lines 979, 1088)**:
   ```tsx
   <span className="px-1 py-0.2 text-[8px] font-mono font-bold bg-amber-500/20 text-amber-400 border border-amber-500/30 rounded shrink-0">ROOT</span>
   ```
6. **Alert and Error Banners (Lines 835, 847, 1614, 1620)**:
   - `bg-red-500/10 border border-red-500/20 text-red-400`
   - `bg-emerald-500/10 border border-emerald-500/20 text-emerald-400`
7. **Danger Buttons (Lines 1251, 1373)**:
   - Line 1251 (Revoke Access): `text-red-400 bg-red-500/10 hover:bg-red-500/20 border-red-500/20 cursor-pointer`
   - Line 1373 (Delete Role): `text-red-400 bg-red-500/10 hover:bg-red-500/20 border border-red-500/20 rounded-lg cursor-pointer`
8. **Outer Container Radius (Line 773)**:
   - `className="... rounded-2xl ..."` (violation of standard `rounded-xl` in `PROJECT.md`).

### 1.4 Test Verification Contracts in `UserManagementView.test.tsx`
The test suite enforces the following exact contracts:
1. `screen.getByText('Users & Access')`: Header title.
2. `screen.getByText('Members')` and `screen.getByText('Roles & Matrix')`: Tab switcher buttons.
3. User names and emails rendered in table: `'Sam Admin'`, `'John Tech'`, `'sam@zepwire.com'`, `'john@zepwire.com'`.
4. Status badges: `'Active'` (for 2FA enabled), `'Not configured'` (for 2FA disabled).
5. Row click opens drawer: Clicking row `'Sam Admin'` opens drawer displaying `'Member Details'` and `'Apple MacBook Pro 16"'`.
6. Asset navigation jump: Clicking `'Apple MacBook Pro 16"'` calls `onSelectAssetAndTab('LPT-2041', 'summary')`.
7. Drawer member switching: Clicking `'John Tech'` in the table while drawer is open updates the drawer to display `'Dell Precision 3660'`. **CRITICAL**: Because test 3 interacts with the table while the drawer is already open, the drawer MUST remain in the desktop split-screen layout rather than a full-screen backdrop modal that blocks table clicks.
8. Quick 2FA reset button: `screen.getAllByTitle('Reset Two-Factor Authentication')`. The button MUST retain `title="Reset Two-Factor Authentication"`.
9. 2FA Reset Dialog & Confirm:
   - Dialog opens with text `'Reset Two-Factor Authentication?'` and `/You are about to reset 2FA for/i`.
   - Confirm button found by `screen.getByRole('button', { name: /Confirm Reset 2FA/i })`.
   - Calls `api.resetUserTwoFactor('usr-1')` and `api.addActivity` with `{ type: 'maintenance', text: expect.stringContaining('sam@zepwire.com') }`.
10. Password Reset Dialog:
    - Triggered by button with text `'Reset Account Password'`.
    - Modal has title `'Reset Password'`.
    - Generates password via button `'Generate Strong Password'`.
    - Submits via button `'Update Password'`.
    - Calls `api.addActivity`.
11. Roles & Permissions Tab:
    - Tab click `'Roles & Matrix'` displays `'Roles Architecture'`, `'System Administrator'`, `'Inventory'`, and `'Audit Logs'`.

---

## 2. Logic Chain

1. **Premise 1 (Design System Standard)**: `PROJECT.md` mandates that all views use the shared UI primitives (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`) and CSS variables (`--bg-surface`, `--bg-app`, `--border`, `--text-primary`, `--text-muted`, `--accent`, `--accent-fg`).
2. **Premise 2 (Accessibility & Contrast)**: Raw text classes such as `text-amber-400`, `text-red-400`, `text-emerald-400`, and `text-sky-400` fail WCAG AA contrast on light theme presets (e.g., `theme-light`, `theme-latte`, `theme-nord-light`). They must be dual-themed (e.g., `text-amber-600 dark:text-amber-400`, `text-rose-600 dark:text-rose-400`, `text-emerald-600 dark:text-emerald-400`) or replaced with `<Badge>` / `<Button>` primitives that encapsulate dual-theme contrast.
3. **Premise 3 (Button Primitive Warning Support)**:
   - The unstyled button `text-black bg-amber-400 hover:bg-amber-300` in the 2FA reset modal is an ad-hoc element that ignores theme styling and font weights.
   - `src/components/ui/Button.tsx` currently supports variants: `'primary' | 'secondary' | 'outline' | 'ghost' | 'danger'`.
   - Adding `'warning'` to `ButtonVariant` with styles `'bg-amber-500 text-white hover:bg-amber-600 active:bg-amber-700 shadow-xs border border-transparent focus-visible:ring-amber-500 dark:bg-amber-600 dark:hover:bg-amber-700'` provides a reusable enterprise warning button across Milestone 3 views (UserManagement, ServerConfig, Organization) while preserving 100% backward compatibility with existing Button tests.
   - Alternatively, `<Button variant="secondary" className="bg-amber-500 text-white hover:bg-amber-600 ...">` can be used without altering `ButtonProps`.
4. **Premise 4 (Modal Modernization)**:
   - The 2FA Reset Dialog, Add Member Modal, and Reset Password Modal all use ad-hoc `<div className="fixed inset-0 ...">` backdrops rather than the shared `<Modal>` component (`src/components/ui/Modal.tsx`).
   - Migrating them to `<Modal>` standardizes backdrops (`bg-black/60 backdrop-blur-[2px]`), border radiuses (`rounded-xl`), headers, close buttons, escape key handling, and focus locking.
5. **Premise 5 (Inspector Drawer Interaction Safety)**:
   - `UserManagementView.test.tsx` test 3 verifies that while the drawer is open, clicking another row in the directory table dynamically switches the active inspector target.
   - If the inspector were converted to an overlay modal with a full backdrop, table clicks would be intercepted by the backdrop overlay.
   - Therefore, the inspector drawer must remain an inline split-screen card panel (`lg:col-span-5`) or a non-blocking drawer, styled with `Card` tokens and standard headers.
6. **Premise 6 (Input & Badge Integration)**:
   - Search toolbar, modal forms, and password inputs can directly adopt `<Input>` with `leftIcon`, `error`, `label`, and `onClear`.
   - Table status pills (Active / Not configured) and role badges directly map to `<Badge variant="success" dot pill>`, `<Badge variant="neutral" dot pill>`, `<Badge variant="info">`, and `<Badge variant="warning">`.

---

## 3. Caveats

1. **Pagination in Table**: Unlike `HardwareDetailsView.tsx` which includes a paginated patch table, `UserManagementView.tsx` currently renders all filtered team members in a single scrollable table with a count indicator (`filteredUsers.length`). Adding pagination is not requested in dispatch and would alter DOM contracts; the current layout should be preserved.
2. **Hierarchy Permissions Check**: The role change dropdown in the drawer uses `canModifyUserRole` and `getRoleRank`. If the user is not allowed to change roles, the dropdown is disabled (`opacity: 0.6, pointerEvents: 'none'`). This logic must be preserved exactly as-is.
3. **Accessibility Title on 2FA Button**: The quick 2FA reset button in the table has `title="Reset Two-Factor Authentication"`. Vitest uses `screen.getAllByTitle('Reset Two-Factor Authentication')` to find these buttons; any refactoring must retain this exact attribute.
4. **Button accessible name on Confirm 2FA**: Vitest uses `screen.getByRole('button', { name: /Confirm Reset 2FA/i })`. If `loadingText` or children are modified, "Confirm Reset 2FA" must remain the accessible label when idle.

---

## 4. Conclusion

`UserManagementView.tsx` is completely functional and covered by 6 automated Vitest tests, but suffers from several design-system inconsistencies and raw color tokens:
1. **Raw 2FA Button**: Unstyled `text-black bg-amber-400 hover:bg-amber-300` button in the 2FA confirmation dialog must be upgraded to a semantic `<Button>` warning primitive.
2. **Ad-hoc Modals**: 3 modal overlays (2FA Reset, Add Member, Reset Password) should be migrated to the shared `<Modal>` component.
3. **Badges**: Role badges, ROOT badges, and 2FA status indicators should be replaced with `<Badge>` (`variant="success" | "warning" | "info" | "accent" | "neutral"`).
4. **Inputs**: Form inputs and search bars should be replaced with `<Input>` (`src/components/ui/Input.tsx`).
5. **Buttons**: Action buttons across the top bar, drawer, and RBAC matrix should be replaced with `<Button>` variants (`primary`, `secondary`, `outline`, `ghost`, `danger`).
6. **Dark/Light Contrast**: Eradicate all raw `text-*-400` classes on light backgrounds in alert banners, role tags, and icons.

### Implementation Blueprint for Executor:

| Area | Current Code | Proposed Modernization |
|---|---|---|
| **Container Radius** | `rounded-2xl` (line 773) | `rounded-xl` per design system tokens |
| **Top Bar Add Member** | Raw `<button className="... bg-[var(--accent)] ...">` (line 821) | `<Button variant="primary" icon={Plus} onClick={() => setIsModalOpen(true)} {...inviteProps}>Add Member</Button>` |
| **Search Input** | Raw `<input className="...">` with absolute `<Search>` (lines 866–880) | `<Input leftIcon={Search} value={searchQuery} onChange={e => setSearchQuery(e.target.value)} onClear={() => setSearchQuery('')} placeholder="Filter by name, email, or role..." />` |
| **Table Role Badges** | `bg-amber-500/10 text-amber-400`, `bg-sky-500/10 text-sky-400`, `bg-purple-500/10 text-purple-400` (lines 990–997) | `<Badge variant={isRoot ? 'warning' : isServerAdmin ? 'info' : isAdmin ? 'accent' : 'neutral'}>{roleLabel}</Badge>` |
| **Table 2FA Badges** | Raw `<span>` with `bg-emerald-500/10 text-emerald-400` & dot (lines 1005–1014) | `{is2FA ? <Badge variant="success" dot pill>Active</Badge> : <Badge variant="neutral" dot pill>Not configured</Badge>}` |
| **Table Quick 2FA Button** | Raw `<button className="p-1.5 ...">` (line 1034) | `<button type="button" title="Reset Two-Factor Authentication" className="p-1.5 rounded-lg text-[var(--text-muted)] hover:text-amber-600 dark:hover:text-amber-400 hover:bg-[var(--bg-hover)] transition-colors cursor-pointer" ...>` |
| **Inspector Drawer Container** | `lg:col-span-5 border border-[var(--border)] rounded-xl bg-[var(--bg-surface)]` (line 1066) | Keep inline split-screen layout to maintain table accessibility; style header with `px-5 py-4 border-b border-[var(--border)] bg-[var(--bg-app)] flex items-center justify-between` |
| **Drawer 2FA Reset Button** | Raw amber text button (line 1140) | `<Button variant="secondary" fullWidth icon={RotateCcw} onClick={...} className="text-amber-600 dark:text-amber-400 border-amber-500/30 hover:bg-amber-500/10">Reset 2FA Secret</Button>` |
| **Drawer Reset Password Button** | Raw ad-hoc button (line 1158) | `<Button variant="secondary" fullWidth icon={Key} onClick={...}>Reset Account Password</Button>` |
| **Drawer Revoke Access Button** | Raw `text-red-400 bg-red-500/10` button (line 1251) | `<Button variant="danger" fullWidth icon={Trash2} disabled={...} onClick={...}>Revoke Member Access</Button>` |
| **RBAC Save Button** | Raw `<button>` (line 1356) | `<Button variant={isDirty ? 'primary' : 'secondary'} disabled={isSavingPermissions || !isDirty} icon={Save} loading={isSavingPermissions} onClick={handleSavePermissions}>{isDirty ? 'Save Changes' : 'Saved'}</Button>` |
| **RBAC Delete Role Button** | Raw red `<button>` (line 1373) | `<Button variant="danger" size="sm" icon={Trash2} onClick={() => handleDeleteRole(selectedRoleTab)}>Delete</Button>` |
| **2FA Reset Modal** | Ad-hoc overlay with `text-black bg-amber-400` (lines 1449–1490) | `<Modal isOpen={Boolean(twoFactorUserToReset)} onClose={() => setTwoFactorUserToReset(null)} title="Reset Two-Factor Authentication?" icon={RotateCcw} maxWidth="md" footer={<><Button variant="ghost" onClick={...}>Cancel</Button><Button variant="primary" className="bg-amber-500 hover:bg-amber-600 active:bg-amber-700 text-white border-transparent focus-visible:ring-amber-500 dark:bg-amber-600 dark:hover:bg-amber-700" onClick={handleConfirmReset2FA} loading={isResetting2FA} loadingText="Resetting 2FA...">Confirm Reset 2FA</Button></>}>...</Modal>` |
| **Add Member Modal** | Ad-hoc overlay with raw inputs (lines 1493–1592) | `<Modal isOpen={isModalOpen} onClose={() => setIsModalOpen(false)} title="Add Team Member" icon={User} maxWidth="md" footer={<><Button variant="ghost" onClick={...}>Cancel</Button><Button variant="primary" type="submit" form="add-member-form">Add Member</Button></>}>...</Modal>` using `<Input>` |
| **Reset Password Modal** | Ad-hoc overlay with raw inputs (lines 1595–1686) | `<Modal isOpen={isResetPasswordModalOpen} onClose={() => setIsResetPasswordModalOpen(false)} title="Reset Password" icon={Key} maxWidth="md" footer={<><Button variant="ghost" onClick={...}>Cancel</Button><Button variant="primary" type="submit" form="reset-password-form">Update Password</Button></>}>...</Modal>` using `<Input>` |

---

## 5. Verification Method

### 5.1 Test Execution Commands
Run the Vitest suite specifically targeting `UserManagementView.test.tsx` and UI primitives:
```bash
cd Zepwire.Web
npx vitest run src/components/UserManagementView.test.tsx
npx vitest run src/components/ui/ui.test.tsx
npx vitest run src/components/ui/stress.test.tsx
```
Full test run:
```bash
cd Zepwire.Web
npm test
```
Production Vite build verification:
```bash
cd Zepwire.Web
npm run build
```

### 5.2 Files to Inspect
1. `Zepwire.Web/src/components/UserManagementView.tsx` — Verify replacement of all hardcoded colors, adoption of UI primitives (`Button`, `Badge`, `Input`, `Modal`), and removal of `text-black bg-amber-400`.
2. `Zepwire.Web/src/components/UserManagementView.test.tsx` — Verify that all 6 tests pass without requiring any alterations to test assertions.

### 5.3 Invalidation Conditions
- Any failure in `UserManagementView.test.tsx` (e.g., failure to find `'Reset Two-Factor Authentication'` title or `'Confirm Reset 2FA'` button text).
- Breakdown of master-detail interaction in test 3 (drawer blocking table row clicks).
- Contrast ratio failures on light theme presets (any remaining `text-amber-400` or `text-red-400` on light surfaces).
- Any TypeScript compilation or build error in `npm run build`.
