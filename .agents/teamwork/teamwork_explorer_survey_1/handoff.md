# Handoff Report: Zepwire.Web Design System, Styling Architecture & Shared Components Survey

**Author**: `teamwork_explorer_survey_1`  
**Date**: 2026-11-03  
**Target**: `Zepwire.Web/`  
**Milestone**: Comprehensive Design System & Component Synchronization Survey

---

## 1. Observation

### 1.1 Styling Stack & Configuration
- **Tailwind Version**: Tailwind CSS v4.3.1 via `@tailwindcss/vite` (`package.json:17, 25`, `vite.config.ts:3, 10`).
- **Config Location**: No `tailwind.config.js` or `tailwind.config.ts` exists. Tailwind v4 is configured purely in `src/index.css`.
- **Theme Definition (`src/index.css:22-36`)**:
  ```css
  @theme {
    --font-sans: "Inter", ui-sans-serif, system-ui, sans-serif;
    --font-mono: "JetBrains Mono", ui-monospace, SFMono-Regular, monospace;

    --color-zep-bg: #111217;
    --color-zep-card: #181A20;
    --color-zep-border: #272A32;
    --color-zep-text: #FFFFFF;
    --color-zep-muted: #8B91A0;
    --color-zep-blue: #3470E4;
    --color-zep-blue-fg: #FFFFFF;
    --color-zep-purple: #7C5DF9;
    --color-zep-green: #22C55E;
    --color-zep-red: #EF4444;
  }
  ```
  *Note*: `@theme` registers `--color-zep-*` as static dark-mode hex codes, conflicting with light mode and multi-theme adaptability.
- **Dead / Unused Code**: `src/App.css` (185 lines) contains legacy Vite template CSS (`.counter`, `.hero`, `.vite`, `#next-steps`) and is never imported anywhere in `src/` (`grep_search` found zero imports).

### 1.2 Theme Architecture & Runtime Switching (`src/lib/theme.ts`)
- **Theme Registry (`src/lib/theme.ts:15-458`)**:
  - Defines 24 themes organized across 8 groups:
    1. *Basics*: `light` (default), `dark`, `mono`
    2. *Paper / Carbon / Terminal*: `paper`, `carbon`, `terminal`
    3. *Vanilla / Matrix / Hacker*: `vanilla`, `matrix`, `hacker`
    4. *Classic / Dim / Lights Out*: `classic`, `dim`, `lights-out`
    5. *Sun / Moon*: `sun`, `moon`
    6. *Dawn / Dusk / Midnight*: `dawn`, `dusk`, `midnight`
    7. *Sunrise / Sunset / Eclipse*: `sunrise`, `sunset`, `eclipse`
    8. *Cloud / Charcoal / Alabaster / Obsidian / Neon*: `cloud`, `charcoal`, `alabaster`, `obsidian`, `neon`
- **Application Mechanism (`src/lib/theme.ts:464-542`)**:
  - `document.documentElement.setAttribute('data-theme', theme.id)`.
  - Calculates luminance: `const isDark = parseInt(bgApp.slice(1, 3), 16) < 80`.
  - Toggles HTML classes: `root.classList.toggle('dark', isDark)` and `root.classList.toggle('light', !isDark)`.
  - Dynamically sets 30+ CSS custom properties on `:root` inline style:
    - Primary surface tokens: `--bg-app`, `--bg-surface`, `--bg-sidebar`, `--border`, `--text-primary`, `--text-muted`, `--accent`, `--accent-fg`, `--ring`.
    - Computed semantic tokens: `--bg-card`, `--surface-panel`, `--bg-hover`, `--bg-active`, `--surface-hover`, `--input-bg`, `--accent-bg`, `--accent-border`, `--accent-transparent`, `--text-secondary`, `--text-h`, `--color-zep-border`.
    - Sidebar brand tokens: `--sidebar-brand-from`, `--sidebar-brand-to`, `--sidebar-active-bg`, `--sidebar-active-txt`, `--sidebar-active-ind`, `--sidebar-icon`, `--sidebar-text`, `--sidebar-hover-bg`.
    - Input focus tokens: `--input-focus-border`, `--input-focus-ring`.
  - Persistence: `localStorage.setItem('at_theme', themeId)`.
  - Evaluates on script evaluation (`theme.ts:554`).
- **Theme Switcher UI Location**:
  - Only accessible in `SettingsView.tsx:724-763` under the Appearance sub-tab. There is no quick dark/light toggle in `Topbar.tsx` or `Sidebar.tsx`.

### 1.3 CSS Utility Hijacking & Brute-Force Overrides (`src/index.css:328-425`)
Because components historically used hardcoded Tailwind slate/gray utility classes, `src/index.css` contains massive brute-force `!important` rules attempting to force utilities to respond to CSS variables:
```css
.bg-white { background-color: var(--bg-surface) !important; }
.bg-slate-50, .bg-zinc-50, .bg-gray-50 { background-color: var(--bg-app) !important; }
.bg-slate-100, .bg-zinc-100, .bg-gray-100 { background-color: var(--input-bg, var(--bg-app)) !important; }
.bg-slate-200, .bg-zinc-200, .bg-gray-200 { background-color: var(--bg-hover) !important; }
.bg-slate-900, .bg-zinc-900, .bg-gray-900 { background-color: var(--accent) !important; }
.bg-slate-800, .bg-zinc-800, .bg-gray-800, .bg-slate-850 { background-color: var(--bg-surface) !important; }
.text-slate-900, .text-slate-950, ... { color: var(--text-primary) !important; }
.text-slate-500, .text-slate-400, ... { color: var(--text-muted) !important; }
.border-slate-100, .border-slate-200, ... { border-color: var(--border) !important; }
```
**Direct consequence**:
1. Any element intended to remain dark slate (e.g. badges, tooltips, contrast headers) with `bg-slate-800` becomes white in light mode!
2. Utilities not listed in the override rule (e.g. `bg-zinc-950`, `bg-neutral-800`, `bg-[#181A20]`, `bg-[#111113]`) fail to invert and stay dark in light mode.
3. In Tailwind v4, specificities collide when combining `dark:` modifiers with `!important` utility selectors.

### 1.4 Superficial "AI Slop" Decoration
- `src/index.css:489-508`:
  - `.glass-card`: `background: rgba(24, 26, 32, 0.65) !important; backdrop-filter: blur(20px) !important; box-shadow: 0 20px 50px rgba(0, 0, 0, 0.5) !important;`
  - `.glow-input-cyan:focus-within`: `border-color: #3470E4 !important; box-shadow: 0 0 12px rgba(52, 112, 228, 0.45) !important;`
  - `.glow-input-purple:focus-within`: `border-color: #7C5DF9 !important; box-shadow: 0 0 12px rgba(124, 93, 249, 0.45) !important;`
  - Grid background with dual cyan/purple radial gradients in `.login-page-wrapper`.
- Used in `LoginView.tsx:585-610` creating an unrefined "crypto/AI dashboard" visual language detached from the enterprise MSP monitoring aesthetic of the inner views.

### 1.5 Shared UI Component Catalog & Fragmentation
There is **no shared UI library directory** (no `src/components/ui/` or `src/common/`). UI primitives are implemented ad-hoc inside each view:

| UI Primitive | Current Implementations | Inconsistencies & Deficiencies |
| :--- | :--- | :--- |
| **Buttons** | `.btn-primary`, `.btn-secondary` (`index.css`), raw Tailwind (`bg-slate-900 text-white`, `bg-slate-950`, `bg-sky-600`, `bg-indigo-600`, `bg-[#007acc]`, `bg-[#3b82f6]`), inline styles (`style={{ backgroundColor: 'var(--accent)' }}`) | Border radius ranges from `rounded` (4px), `rounded-md` (6px), `rounded-lg` (8px) to `rounded-xl` (12px). Heights and paddings range across `py-1`, `py-1.5`, `py-2`, `py-2.5`. Hover and disabled states inconsistent. |
| **Status Badges & Pills** | `.badge` (`index.css`), inline Tailwind `bg-emerald-500/10 text-emerald-400 border border-emerald-500/20 font-mono text-[10px]`, `bg-emerald-50 text-emerald-700`, `bg-green-500/20 text-green-400` | Inconsistent uppercase vs title case, varying font size (`text-[8px]`, `text-[9px]`, `text-[10px]`, `text-xs`), differing border opacity (`/20`, `/30`, `/40`), no standardized `<Badge>` component. |
| **Form Inputs** | `.form-input` (`index.css`), `.topbar-search`, inline input styles with `style={{ backgroundColor: 'var(--input-bg)' }}`, `bg-slate-50 dark:bg-[#181A20]`, neon focus glows | Variable heights (`h-8`, `h-9`, unconstrained), focus rings vary between `ring-sky-500/20`, `box-shadow: 0 0 0 3px var(--input-focus-ring)`, or `outline: none`. |
| **Dropdown / Select** | `CustomSelect.tsx` (custom portal-based dropdown) | Hardcodes VS Code dark hex colors (`bg-[#1e1e1e]`, `border-[#3c3c3c]`, `bg-[#252526]`, `focus:border-[#007acc]`) when `theme="dark"`, completely breaking non-default dark themes (Paper, Carbon, Matrix, Hacker, Obsidian). |
| **Modals / Dialogs** | Implemented independently in `ExportCSVModal.tsx`, `BulkImportModal.tsx`, `ScreenShareModal.tsx`, `SettingsView.tsx` (Delete Org), `App.tsx` (Notice), `UserManagementView.tsx` (2FA Reset, Add User) | Backdrops vary: `bg-slate-900/60`, `bg-black/60`, `rgba(0,0,0,0.5)`, `rgba(0,0,0,0.6)`. `SettingsView.tsx:874` hardcodes `bg-[#111113]` (rendering pitch black in light mode). Rounded corners vary between `rounded-xl` and `rounded-2xl`. No shared modal container or accessibility traps. |
| **Drawers / Slide-overs** | Inline drawer in `UserManagementView.tsx:1065-1145` (`lg:col-span-5 border rounded-xl bg-[var(--bg-surface)]`) | Inlined directly into layout grid; no standardized slide-over drawer component or animation standard. |
| **Data Tables** | `.table-header`, `.table-row` in `index.css`, but custom `<table>` elements built in `UserManagementView.tsx`, `InventoryView.tsx`, `AuditLogsView.tsx`, `ServerLogsView.tsx`, `PatchManagementView.tsx` | Divergent header backgrounds, varying cell padding (`py-2 px-3`, `py-3 px-4`), mismatched hover highlight colors, inconsistent borders and typography. |
| **Cards & Panels** | `.card` (`index.css`), `MetricHeroTile` (`DashboardView.tsx`), `dash-stat-card`, `bg-[var(--bg-surface)] border rounded-xl p-6` (`HardwareDetailsView.tsx`), `.glass-card` | Varying border radii (`rounded-lg`, `rounded-xl`, `rounded-2xl`), inconsistent inner paddings (`p-3.5`, `p-4`, `p-5`, `p-6`, `p-8`), arbitrary top accent lines. |
| **Tabs & Sub-tabs** | Sidebar nav (`sidebar-nav-item`), `ServerConfigView.tsx` pill buttons (`rounded-xl px-3.5 py-2`), `OrganizationView.tsx` sub-tabs, `SettingsView.tsx` vertical tabs, `UserManagementView.tsx` role tabs | Inconsistent active indicator styles (background tint vs solid accent vs bottom indicator bar), inconsistent padding and border radii. |

### 1.6 Key View Inventory
1. **`App.tsx` Shell**: Root flex layout, `Sidebar.tsx` (180px fixed width on md+), `Topbar.tsx` (global search with multi-field picker, multi-org MSP switcher, user pill), global `AnnouncementBanner`, `Suspense` fallback with spinner, and notice modal (`bg-white rounded-xl border border-slate-200`).
2. **`DashboardView.tsx`**: Executive monitoring view with `LiveMissionClock`, `MetricHeroTile` with count-up animations, attention endpoints table, quick action buttons, responsive grid. Uses `[var(--...)]` arbitrary classes and inline gradients.
3. **`HardwareDetailsView.tsx`**: System information card, Remote Diagnostic Terminal (lines 1463-1550) with power switch (ON/OFF), interactive terminal session modal (`InteractiveTerminal.tsx`), telemetry notice banner, full hardware and OS specification grid with OS-specific action buttons. Hardcoded hex colors (`#2d2d2d`, `#1e1e1e`, `#3e3e42`, `#121212`, `#007acc`, `#454545`) abound.
4. **`UserManagementView.tsx`**: Technician directory table, slide-in member detail inspector drawer, RBAC permission matrix (categorized permissions accordion with auto-sync and batch save), 2FA secret reset modal, Add User modal.
5. **`ServerConfigView.tsx`**: Live fleet telemetry strip (online, total, active users, outdated devices), 5 sub-tabs (Overview, Security, Admins, SMTP, Packages), Add Server Admin modal with temporary OTP generator, Revoke Admin dialog. Extensively uses inline `style={{ backgroundColor: 'var(--bg-surface)' }}`.
6. **`OrganizationView.tsx`**: Workspace settings, General, Members, Branding (`BrandingView.tsx`), API Keys (`ApiKeysView.tsx`), Multi-Org MSP client workspaces, Add Org modal, Delete Org modal, Assign Device Groups modal.

### 1.7 Current Build & Test Status
- `npm test` (`vitest run`): **PASS** (6 test files, 25 tests passed cleanly in 4.49s).
- `npm run build` (`vite build`): **PASS** (built in 2.26s with zero errors or type check failures).
- `npm run lint` (`eslint .`): 12 pre-existing lint issues (8 errors, 4 warnings) in existing files (`Topbar.tsx`, `types.ts`, test files).

---

## 2. Logic Chain

1. **Premise 1**: Zepwire has a sophisticated 24-theme runtime system in `src/lib/theme.ts` that dynamically injects CSS custom properties (`--bg-surface`, `--bg-app`, `--border`, `--text-primary`, `--text-muted`, `--accent`, `--accent-fg`, etc.) onto `:root`.
2. **Premise 2**: Views and components evolved haphazardly, resulting in five conflicting styling strategies:
   - Strategy 1: Static Tailwind classes (`bg-white`, `border-slate-200`) relying on brute-force `!important` overrides in `src/index.css`.
   - Strategy 2: Raw CSS variable arbitrary classes (`bg-[var(--bg-surface)]`, `border-[var(--border)]`).
   - Strategy 3: Inline React styles (`style={{ backgroundColor: 'var(--bg-surface)' }}`).
   - Strategy 4: Hardcoded dark hex values (`bg-[#1e1e1e]`, `bg-[#2d2d2d]`, `bg-[#111113]`, `border-[#3e3e42]`).
   - Strategy 5: Static classes (`.card`, `.btn-primary`, `.form-input`).
3. **Inference**: This fragmentation causes:
   - **Contrast failures in light mode**: Modals and cards using hardcoded hex codes (`bg-[#111113]`, `CustomSelect.tsx` with `isDark`, `HardwareDetailsView.tsx` terminal container) remain pitch black in light mode.
   - **Unintended styling overrides**: `.bg-slate-800` becomes white due to `!important` overrides in `index.css:349`.
   - **Visual incoherence**: Mismatched border radii (`rounded` vs `rounded-md` vs `rounded-lg` vs `rounded-xl` vs `rounded-2xl`), variable button heights, inconsistent table row padding, and superficial AI slop (`.glass-card`, `.glow-input-cyan`, `.glow-input-purple`).
4. **Conclusion**: To fulfill the user's objective (cohesive enterprise SaaS/MSP design system, seamless dark/light mode support, zero AI slop, zero functional regressions), we must:
   - Configure Tailwind v4 semantic color tokens in `src/index.css` mapped to existing CSS variables.
   - Build a lightweight shared UI component library in `src/components/ui/` (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`, `Table`).
   - Standardize `CustomSelect.tsx` to read from CSS variables rather than hardcoded hex codes.
   - Strip AI slop glows and gradients.
   - Synchronize the key views (`App.tsx`, `DashboardView.tsx`, `HardwareDetailsView.tsx`, `UserManagementView.tsx`, `ServerConfigView.tsx`, `OrganizationView.tsx`) to use the unified design tokens and shared components while preserving all interactive controls and test coverage.

---

## 3. Caveats

1. **Pre-existing Lint Violations**: `npm run lint` flagged 12 pre-existing issues (e.g. `Topbar.tsx` unused `currentTab`, `types.ts` unused types). These are baseline issues and not caused by our survey.
2. **Terminal Canvas Aesthetic**: `InteractiveTerminal.tsx` uses xterm.js which dynamically reads `--bg-app` and `--text-primary`. The terminal canvas itself is designed to be dark or theme-matched, but its outer container, header, and ON/OFF power switch in `HardwareDetailsView.tsx` currently have hardcoded `#2d2d2d` and `#3e3e42` borders that must be harmonized with `--border` and `--bg-surface`.
3. **Desktop Download Assets**: `public/Content/` contains native Avalonia desktop agent binaries. They are unrelated to frontend styling.
4. **Scope Boundaries**: Per explorer archetype guidelines, no source code changes were made; this report is strictly read-only analysis and design token architecture recommendations.

---

## 4. Conclusion & Actionable Roadmap

### 4.1 Concrete Design Token Standardization Plan
Add first-class semantic tokens directly into Tailwind v4 in `src/index.css` via `@theme`:
```css
@theme {
  --font-sans: "Inter", ui-sans-serif, system-ui, sans-serif;
  --font-mono: "JetBrains Mono", ui-monospace, SFMono-Regular, monospace;

  /* Semantic Theme Tokens — Automatically react to active theme vars */
  --color-app: var(--bg-app);
  --color-surface: var(--bg-surface);
  --color-card: var(--bg-card);
  --color-border: var(--border);
  --color-text-primary: var(--text-primary);
  --color-text-muted: var(--text-muted);
  --color-accent: var(--accent);
  --color-accent-fg: var(--accent-fg);
  --color-input: var(--input-bg);
  --color-hover: var(--bg-hover);
  --color-active: var(--bg-active);
  --color-ring: var(--ring);

  /* Radius Tokens */
  --radius-xs: 4px;
  --radius-sm: 6px;
  --radius-md: 8px;
  --radius-lg: 12px;
  --radius-xl: 16px;
}
```
This enables clean, idiomatic Tailwind classes throughout views:
`bg-surface`, `bg-app`, `border-border`, `text-text-primary`, `text-text-muted`, `bg-accent text-accent-fg`, `bg-input`, `rounded-md`, `rounded-lg`.

### 4.2 Shared UI Component Suite (`src/components/ui/`)
Implement standardized atomic primitives:
1. **`Button.tsx`**:
   - Hierarchy: `primary` (solid accent), `secondary` (surface + border), `outline`, `ghost`, `danger` (rose-600).
   - Sizes: `sm` (h-8, px-2.5, text-xs), `md` (h-9, px-3.5, text-xs), `lg` (h-10, px-4, text-sm).
   - Radius: `rounded-lg` (8px).
   - Standardized hover, focus-visible ring, and disabled opacity.
2. **`Badge.tsx`**:
   - Variants: `success` (emerald), `warning` (amber), `danger` (rose), `info` (sky/blue), `neutral` (muted), `accent` (theme accent).
   - Features: optional ping or solid status dot, font-mono or font-sans option, consistent padding `px-2 py-0.5 rounded-full text-[10px] font-semibold`.
3. **`Input.tsx`**:
   - Standard height `h-9`, `px-3`, `text-xs`, `bg-input`, `border-border`, `text-text-primary`, focus ring using `var(--input-focus-border)` and `var(--input-focus-ring)`.
4. **`Modal.tsx`**:
   - Replaces all ad-hoc modal overlays.
   - Standardized backdrop `fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/50 backdrop-blur-xs`.
   - Card container `bg-surface border border-border rounded-xl shadow-2xl max-w-{sm|md|lg|xl|2xl|4xl}`.
   - Header with icon, title, subtitle, close button; scrollable body; footer with action buttons.
5. **`Drawer.tsx`**:
   - Standardized slide-over inspector for member details, asset specs, etc.
6. **`Card.tsx`**:
   - Consistent container: `bg-surface border border-border rounded-xl p-5 shadow-xs`.
7. **`CustomSelect.tsx` Harmonization**:
   - Refactor lines 168-249 to read from `var(--bg-surface)`, `var(--border)`, `var(--text-primary)`, `var(--input-bg)`, and `var(--bg-hover)` instead of hardcoded `#1e1e1e`, `#3c3c3c`, `#252526`.

### 4.3 View Synchronization Strategy
- **`App.tsx`**: Harmonize shell layout, replace error modal with standard `<Modal>`, modernize `TabLoadingFallback`.
- **`DashboardView.tsx`**: Standardize `MetricHeroTile` and metric grids with `<Card>`, `<Badge>`, and semantic tokens; refine quick actions table.
- **`HardwareDetailsView.tsx`**: Clean up Terminal power switch and outer card styling to use `--border` and `--bg-surface`; standardize specs table and diagnostics bars without breaking SignalR or xterm connections.
- **`UserManagementView.tsx`**: Synchronize user table with shared `<Table>` classes, migrate drawer to `<Drawer>`, convert 2FA reset dialog and Add User modal to `<Modal>`, synchronize RBAC permission matrix accordion.
- **`ServerConfigView.tsx`**: Eliminate inline `style={{ backgroundColor: 'var(--bg-surface)' }}` in favor of standard tokens; harmonize telemetry cards, sub-tabs, and modals.
- **`OrganizationView.tsx`**: Harmonize sub-tabs, branding and API key panels, and client workspace modals.
- **AI Slop Removal**: Remove `.glass-card`, `.glow-input-*`, and neon glows in `src/index.css` and `LoginView.tsx`. Replace with crisp enterprise typography, subtle borders, and balanced spacing.

---

## 5. Verification Method

To independently verify all findings and test subsequent implementations:

1. **Verify Test Suite**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web && npm test
   ```
   *Expected outcome*: 6 test files (`UserManagementView.test.tsx`, `DashboardView.test.tsx`, `OrganizationView.test.tsx`, `ServerConfigView.test.tsx`, `permissions.test.ts`, `security.test.ts`) pass with 25/25 tests passing.
2. **Verify Production Build & Type Checking**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web && npm run build
   ```
   *Expected outcome*: Vite build compiles cleanly with zero TypeScript errors.
3. **Verify Theme Switching and Token Invariance**:
   - Inspect `document.documentElement` attributes and styles when toggling themes in `SettingsView.tsx` (Appearance tab).
   - Test both `light` and `dark` default modes as well as accent-rich themes (`paper`, `dim`, `obsidian`).
   - Invalidation conditions: Any component displaying unstyled text, invisible borders, black modal backgrounds in light mode, or broken terminal / 2FA / RBAC interactions.
