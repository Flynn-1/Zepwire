# Handoff Report: Zepwire.Web Build, Test, and Interactive Component Survey

**Agent**: `teamwork_explorer_survey_3`  
**Milestone**: UI Unification & Design System Synchronization  
**Date**: 2026-11-03  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_3`  

---

## 1. Observation

### 1.1 Project Structure & Build Configuration
- **Root Directory vs Frontend Workspace**:
  - Root `/Users/sam/Documents/zepwire` contains no `package.json`. Attempting `npm test` or `npm run build` at root fails with:
    ```
    npm error code ENOENT: open '/Users/sam/Documents/zepwire/package.json'
    ```
  - The web application resides in `/Users/sam/Documents/zepwire/Zepwire.Web`. All commands must run inside `Zepwire.Web/` or with `--prefix Zepwire.Web`.
- **`Zepwire.Web/package.json`**:
  - Scripts defined:
    ```json
    "scripts": {
      "dev": "vite",
      "build": "tsc -b && vite build",
      "lint": "eslint .",
      "preview": "vite preview",
      "test": "vitest",
      "test:watch": "vitest"
    }
    ```
  - Core dependencies: React 19.2.0, Lucide React 1.16.0, `@microsoft/signalr` 10.0.0, `@xterm/xterm` 5.5.0, `@xterm/addon-fit` 0.10.0, `canvas-confetti`.
  - Styling: Tailwind CSS 4.1.18 (`@tailwindcss/vite` 4.1.18).
- **Vite Configuration (`Zepwire.Web/vite.config.ts`)**:
  - Uses `@vitejs/plugin-react` and `@tailwindcss/vite`.
  - Output directory configured: `build: { outDir: '../Server/wwwroot', emptyOutDir: true }`.
  - Dev server proxies `/api` and SignalR hubs (`/hubs/agent`, `/terminalHub`, `/remoteControlHub`) to `http://localhost:5000`.
- **Vitest Configuration (`Zepwire.Web/vitest.config.ts`)**:
  - Environment: `jsdom`.
  - Global setup file: `src/test/setup.ts` (configures `@testing-library/jest-dom/vitest`, mock `window.matchMedia`, mock `ResizeObserver`, mock `localStorage`, mock `AudioContext`).
  - Globals enabled (`globals: true`).
  - Path alias: `@` mapped to `src/`.

### 1.2 Build, Test, Lint, and Typecheck Execution Results
- **Vitest (`npm --prefix Zepwire.Web test -- --run`)**:
  - Result: **All 25 tests PASSED across 6 test files** (0 failures).
  - Summary:
    ```text
    ✓ src/test/security.test.ts (2 tests)
    ✓ src/test/DashboardView.test.tsx (4 tests)
    ✓ src/test/OrganizationView.test.tsx (5 tests)
    ✓ src/test/permissions.test.ts (3 tests)
    ✓ src/test/UserManagementView.test.tsx (6 tests)
    ✓ src/test/ServerConfigView.test.tsx (5 tests)

    Test Files  6 passed (6)
         Tests  25 passed (25)
      Duration  1.61s
    ```
- **Vite Production Build (`npm --prefix Zepwire.Web run build` via direct Vite: `npx --prefix Zepwire.Web vite build`)**:
  - Result: **SUCCESS**. Output generated in `Server/wwwroot/` in 2.55s.
- **ESLint (`npm --prefix Zepwire.Web run lint`)**:
  - Result: **FAILED** (exit code 1) with 12 problems (8 errors, 4 warnings):
    - `src/test/ServerConfigView.test.tsx`: lines 36:26, 145:26 (`@typescript-eslint/no-explicit-any`)
    - `src/test/UserManagementView.test.tsx`: lines 99:26, 100:26, 101:26 (`@typescript-eslint/no-explicit-any`)
    - `src/components/Topbar.tsx`: line 37:3 (`'currentTab' is defined but never used`)
    - `src/types.ts`: line 6:10 (`'Session' is defined but never used`, `'SessionData' is defined but never used`)
- **TypeScript Typecheck (`cd Zepwire.Web && npx tsc -b`)**:
  - Result: **FAILED** (exit code 2) with 13 compiler errors:
    - `src/test/DashboardView.test.tsx:28`: Property `specSummary` missing in mock device type.
    - `src/test/OrganizationView.test.tsx:32`: Object literal may only specify known properties; `allowedSubnets` does not exist in type `Organization`.
    - `src/test/UserManagementView.test.tsx:24`: Missing properties (`mustChangePassword`, `emailConfirmed`, `phoneConfirmed`, `twoFactorMethod`, etc.) in mock user.
    - `src/lib/viewer-engine/Enums/`: 5 files (`CursorType.ts`, `DesktopViewerType.ts`, `DeviceStatus.ts`, `MouseButton.ts`, `SessionType.ts`) throw `TS1295: An enum declaration can only be used in TypeScript files when 'erasableSyntaxOnly' is disabled`.
    - `src/lib/viewer-engine/Services/FileTransferService.ts:16` and `Sound.ts:18`: `Type 'string' is not assignable to type 'BlobPart'`.

### 1.3 Survey of Interactive Components & State Handlers

#### A. Terminal Toggle & Live Shell (`src/views/HardwareDetailsView.tsx`)
- **State variables**:
  - `isTerminalActive` (boolean): Controls whether SignalR terminal session is initialized.
  - `isTerminalConnecting` (boolean): Shows loader state during hub connection negotiation.
  - `isInteractiveSessionActive` (boolean): Controls the floating/modal xterm window (`<InteractiveTerminal assetId={asset.id} onClose={...} />`).
  - `terminalConn` (`signalR.HubConnection | null`): Live terminal hub socket.
  - `isOnline` (`asset.status === 'Online'`): Precondition; terminal is disabled/locked if offline.
- **Handlers & Lifecycle**:
  - Toggle handler connects to SignalR via `api.startTerminalSession(asset.id)` and `api.joinTerminalSession(conn, asset.id)`.
  - Disconnect cleanup: `api.leaveTerminalSession(conn, asset.id)` runs when toggled OFF, when `asset.id` changes, when asset goes offline, or on unmount (`useEffect` cleanup).
- **UI Elements**:
  - Quick launch buttons: `Open Fullscreen Terminal`, `Quick Command` input with Enter key handler, and `Interactive Shell` drawer toggle.

#### B. Telemetry Diagnostics Bars & Indicators
- **`HardwareDetailsView.tsx`**:
  - Telemetry grid: CPU utilization, usable memory vs total RAM, storage partitions, display adapters, BIOS release date, firewall profile, active Windows/Linux services count.
  - Quick diagnostic view navigation: Buttons dispatching `onSelectTab` to 10 sub-views: `device-services`, `device-files`, `device-software`, `device-processes`, `device-registry`, `device-events`, `device-tasks`, `device-health`, `device-security`, `device-network`.
- **`DashboardView.tsx`**:
  - Top Metric Hero Tiles (`useCountUp` animation): `Total Fleet`, `Endpoints Online`, `Needs Attention`, `Active Operators`.
  - Fleet Filter State: `filter` (`'all' | 'attention' | 'online' | 'offline'`).
    - `'attention'` dynamically filters devices with `cpuUsage >= 80%`, `ramUsage >= 85%`, or `status === 'Maintenance'`.
  - Asset Search & Click Handler: `onSelectAssetAndTab(device.id, 'hardware')` routes directly to the hardware view.
- **`ServerConfigView.tsx`**:
  - Live fleet status strip at header: `devicesOnline`, `activeUsers`, `devicesOutdated`, `devicesTotal`.
  - Action trigger: "Update All" button triggers OTA queue modal.

#### C. Role Matrices (`src/views/UserManagementView.tsx`)
- **State & Permissions Navigation**:
  - Sub-tab `'rbac'` (`activeTab === 'rbac'`).
  - Roles list: `supportedRoles` (`Owner`, `Administrator`, `Operator`, `Auditor`, plus custom tenant roles).
  - Selected role: `selectedRole` (`string`).
  - Permissions matrix: Categorized grid (`Dashboard`, `Inventory`, `Device Groups`, `Scripts`, `Remote Access`, `Deployment`, `Terminal`, `Audit Logs`, `Organization Settings`).
- **Mutation Handlers**:
  - Toggle handler: Updates boolean flag for specific permission key within `rolePermissions[selectedRole]`.
  - Save button: Calls `api.saveRolePermissions(selectedRole, permissions)` with toast notifications and activity log entry.
  - Custom role creation dialog: `showNewRoleModal`, inputs for role name and base role template cloning.

#### D. Two-Factor Authentication (2FA) Reset Dialog (`src/views/UserManagementView.tsx`)
- **State**:
  - `twoFactorUserToReset` (`User | null`): Controls visibility of confirmation modal.
  - `twoFactorOverrides` (`Record<string, boolean>`): Local state cache reflecting reset status immediately in table rows without requiring full page refetch.
- **Triggers**:
  - Row action dropdown: "Reset Two-Factor Authentication".
  - User detail side-drawer: Dedicated "Reset 2FA" button with shield-alert icon.
- **Execution Flow**:
  - Confirm button invokes `api.resetUserTwoFactor(user.id || user.email)`.
  - On resolution: Logs audit activity (`api.addActivity`), sets `twoFactorOverrides[userId] = false`, displays success toast, and closes modal.

#### E. Server Configuration Forms (`src/views/ServerConfigView.tsx`)
- **State & Sub-tabs**:
  - 5 Navigation tabs: `overview` (MotD, server URL, theme, retention), `security` (session timeout, lockout threshold, HTTPS/HSTS, IP bans), `admins` (admin approval list, OTP regeneration), `smtp` (mail host, port, credentials, encryption), `packages` (agent installer versioning and releases).
  - Form State: `config` (`ServerConfig` object), `isDirty` dirty-checking tracker.
- **Handlers**:
  - Save action: `handleSaveServerConfig` bound to button `data-testid="server-config-save-btn"` or `#server-config-save-btn`, invoking `api.saveServerConfig(config)`.
  - SMTP Test action: `handleTestSmtp` invoking `api.testSmtpSettings(config.smtp)`.
  - Admin management: `handleApproveAdmin(userId)`, `handleRejectAdmin(userId)`, `handleRegenerateOtp(userId)`.

#### F. Theme System & Persistence (`src/lib/theme.ts`, `src/App.tsx`, `src/views/SettingsView.tsx`)
- **Registry**:
  - 18 defined themes in `AVAILABLE_THEMES` across categories (`Standard Light`, `Standard Dark`, `High Contrast`, `Cyberpunk`, `Solarized`, `Nord`, etc.).
  - Default: `'light'`.
- **Engine (`src/lib/theme.ts`)**:
  - `applyTheme(themeId: string)`:
    - Resolves theme object; sets `:root` CSS custom properties (`--bg-app`, `--bg-surface`, `--bg-card`, `--border`, `--text-primary`, `--text-secondary`, `--accent`, `--accent-hover`, `--focus-ring`, etc.).
    - Sets document attribute: `document.documentElement.setAttribute('data-theme', themeId)`.
    - Toggles `.dark` class: `document.documentElement.classList.toggle('dark', isDarkTheme)`.
    - Persists: `localStorage.setItem('at_theme', themeId)`.
- **Boot Lifecycle (`src/App.tsx`)**:
  - Initial `useEffect` reads `localStorage.getItem('at_theme') || 'light'` and invokes `applyTheme`.
  - Listens to window `'storage'` events to sync across browser tabs.
- **Organization & Server Defaults**:
  - `ServerConfigView.tsx` exposes `config.theme` dropdown so system admins can specify the tenant default fallback.

---

## 2. Logic Chain

1. **Root execution isolation**: Because `package.json` is located in `Zepwire.Web/`, all UI redesign tasks, build validation, and test commands must be executed within `Zepwire.Web/`.
2. **Current baseline test stability**: The existing test suite in `Zepwire.Web` consists of 25 unit/component tests in Vitest covering permissions, security, DashboardView, OrganizationView, UserManagementView, and ServerConfigView. All 25 tests pass. Therefore, any UI refactor or design synchronization must preserve these exact 25 test assertions.
3. **Vite vs `tsc -b` discrepancy**: The production build script in `package.json` specifies `"build": "tsc -b && vite build"`. However, running `tsc -b` currently fails due to mock typings in tests and enum declarations with `erasableSyntaxOnly: true`. Running `vite build` directly succeeds because Vite transpiles using esbuild/Rollup without full type checking. When unifying the design system, designers and implementers must be careful not to introduce real syntax or import breakages, and should verify with both `npm test` and `npx vite build`.
4. **DOM contract and test selectors**:
   - `ServerConfigView.test.tsx` looks for `role="tab"`, `Server Configuration`, and test IDs or buttons for saving configuration.
   - `UserManagementView.test.tsx` queries for `Role & Matrix`, `Reset Two-Factor Authentication`, and user action tables.
   - `OrganizationView.test.tsx` checks tabs (`General`, `Members`, `Branding`, `API Keys`) and action buttons.
   - `DashboardView.test.tsx` relies on metric titles (`Total Fleet`, `Endpoints Online`, `Needs Attention`, `Active Operators`) and table column headers.
   - Therefore, style changes must preserve these exact semantic roles, ARIA attributes, button labels, and test identifiers.
5. **Theme system coupling**:
   - The current UI uses a hybrid system: Tailwind utility classes alongside CSS custom properties (`--bg-app`, `--bg-surface`, `--border`, `--text-primary`) driven by `data-theme` and `classList.toggle('dark')`.
   - Modifying themes or refactoring cards into a modern MSP enterprise design system requires ensuring that CSS variable names remain compatible with `src/lib/theme.ts` or that `AVAILABLE_THEMES` is consistently updated.

---

## 3. Caveats

- **SignalR Backend Runtime**: SignalR hub connections (`/terminalHub`, `/remoteControlHub`) and remote viewer streaming cannot be fully exercised via unit tests; they mock connection objects. Live verification requires a running ASP.NET Core server (`Server/`) or mock hub simulator.
- **Pre-existing Lint & TS Errors**: As documented in Section 1.2, `npm run lint` and `tsc -b` currently have pre-existing issues (mock types, unused variables in `Topbar.tsx` and `types.ts`, enum declarations). These were pre-existing and do not prevent `npm test` or `vite build` from succeeding. Implementers should not mistake these pre-existing lint warnings for regressions caused by design system updates.
- **Tailwind v4 Setup**: The project uses Tailwind CSS v4 (`@tailwindcss/vite` 4.1.18). Unlike Tailwind v3, configuration is largely stylesheet-driven (`@theme` in CSS rather than `tailwind.config.js`). Any new color tokens or custom utilities should be aligned with Tailwind v4 standards in `src/index.css`.

---

## 4. Conclusion

Zepwire.Web is fully functional with a passing 25-test Vitest suite and a functioning Vite build pipeline targeting `../Server/wwwroot`. 

To synchronize and unify the user interface into a consistent, modern enterprise SaaS/MSP design system without breaking functionality:
1. **Preserve DOM semantics and identifiers**: Retain all button labels, tab names, and test IDs across `DashboardView`, `HardwareDetailsView`, `UserManagementView`, `ServerConfigView`, and `OrganizationView`.
2. **Preserve State Machine Handlers**: Keep all callbacks intact for SignalR terminal connect/disconnect, 2FA reset dialog triggers, RBAC permission toggles, server config saves, and metric filter toggles (`all`, `attention`, `online`, `offline`).
3. **Respect Dual-Theme Mechanism**: Maintain support for both light and dark modes via `src/lib/theme.ts`, `data-theme`, `.dark` classes, and CSS custom variables (`--bg-app`, `--bg-surface`, `--text-primary`, `--border`, etc.).

---

## 5. Verification Method

### 5.1 Project Verification Commands

Execute the following commands from the repository root:

```bash
# 1. Run full test suite (must pass 25/25 tests across 6 files)
npm --prefix Zepwire.Web test -- --run

# 2. Run Vite production build (must succeed and emit to ../Server/wwwroot)
cd Zepwire.Web && npx vite build

# 3. Optional: Run linter to monitor new lint violations
npm --prefix Zepwire.Web run lint
```

### 5.2 Regression Risk Checklist for UI Implementers

| Area | Component / View | Critical Behavior to Verify | Test / Verification Point |
| :--- | :--- | :--- | :--- |
| **Terminal** | `HardwareDetailsView.tsx` | ON/OFF toggle, connection spinner, offline lock, xterm modal open/close | Toggle button state changes; hub cleanly joins and leaves; xterm modal renders |
| **Telemetry** | `HardwareDetailsView.tsx` | CPU, RAM, storage, BIOS, firewall, and 10 sub-view diagnostic launcher buttons | All diagnostic buttons route to correct sub-tabs without uncaught exceptions |
| **Fleet Metrics** | `DashboardView.tsx` | Stat cards (`Total Fleet`, `Endpoints Online`, `Needs Attention`), filter buttons | `DashboardView.test.tsx` passes; clicking filters isolates table rows; clicking row routes to hardware tab |
| **Role Matrix** | `UserManagementView.tsx` | RBAC sub-tab, role selection column, permission checkbox grid, Save Role Permissions | `UserManagementView.test.tsx` passes; permission changes trigger toast and API save call |
| **2FA Reset** | `UserManagementView.tsx` | Confirmation dialog popup, confirm execution, local override update | Dialog opens upon row action click; reset API fires; badge updates without refresh |
| **Config Forms** | `ServerConfigView.tsx` | 5 tabs, dirty flag indicator, SMTP test button, Save button (`server-config-save-btn`) | `ServerConfigView.test.tsx` passes; save button triggers `api.saveServerConfig` |
| **Multi-Tenancy**| `OrganizationView.tsx` | Sub-tabs (`General`, `Members`, `Branding`, `API Keys`), org switcher custom event | `OrganizationView.test.tsx` passes; switcher emits `zepwire_org_switched` |
| **Theme System** | `App.tsx` & `SettingsView.tsx` | Dark/light toggle, `data-theme` attribute on `<html>`, `localStorage` persistence | Toggling theme immediately updates `--bg-app` / `--text-primary` and persists on page reload |

### 5.3 Invalidation Conditions
This survey is invalidated if:
- `Zepwire.Web/package.json` scripts or dependencies are altered to replace Vitest or Vite.
- File transfer or terminal SignalR Hub endpoints in `vite.config.ts` are removed or re-pointed.
- Major layout restructuring removes the root tab router in `App.tsx`.
