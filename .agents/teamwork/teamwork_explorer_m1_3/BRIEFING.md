# BRIEFING — 2026-11-03T06:35:00Z

## Mission
Investigate Zepwire.Web/src/App.tsx, Sidebar.tsx, and Topbar.tsx to produce exact implementation specifications synchronizing the application shell, navigation, search picker, and notices with the new design system tokens while preserving routing, active highlighting, and multi-org MSP switching.

## 🔒 My Identity
- Archetype: explorer
- Roles: Teamwork explorer
- Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_3
- Original parent: b7126dd0-e392-496e-a29d-f1333cb8885b
- Milestone: M1

## 🔒 Key Constraints
- Read-only investigation — do NOT implement
- Standardize on semantic tokens from PROJECT.md and M1 token definitions
- 100% preservation of routes, active nav states, SignalR hooks, and multi-org MSP switching
- Anti-AI slop: no neon glows, balanced paddings, WCAG AA contrast across dark & light modes

## Current Parent
- Conversation ID: b7126dd0-e392-496e-a29d-f1333cb8885b
- Updated: 2026-11-03T06:35:00Z

## Investigation State
- **Explored paths**:
  - `Zepwire.Web/src/App.tsx`: Shell layout, session loading screen, TabLoadingFallback, fallback 404 container, ad-hoc globalError modal, RemoteControlTab form.
  - `Zepwire.Web/src/components/Sidebar.tsx`: Brand header alignment (h-64px), navItems filtering & RBAC, font size inconsistency between Inventory (text-xs) and others (text-[10px]), manual JS event handler styling on hover, footer links with hardcoded hex colors.
  - `Zepwire.Web/src/components/Topbar.tsx`: Search split bar, filter dropdown, group and asset search tables, multi-org MSP switcher with severe light-theme contrast failure (`text-slate-300`), ad-hoc Add Org and Delete Org modals, lack of User Profile Pill and Theme Toggle.
  - `Zepwire.Web/src/lib/theme.ts`: 24 runtime theme presets, CSS custom properties (`--bg-app`, `--bg-surface`, `--border`, `--text-primary`, `--accent`, etc.), `applyTheme`, `getSavedThemeId`.
  - `.agents/teamwork/teamwork_explorer_m1_2`: Proposed UI primitives (`Button`, `Modal`, `Input`, `Badge`, `Drawer`, `Card`).
  - Automated tests: `OrganizationView.test.tsx` assertions on Sidebar navigation. Vitest suite passes (6 test files, 25 tests). Vite build passes.
- **Key findings**:
  - App.tsx `isLoading` screen flashes dark slate in light mode. Notice dialog uses ad-hoc hardcoded white modal; can be replaced with shared `Modal` component.
  - Sidebar.tsx has inconsistent font sizes and uses imperative JS `onMouseEnter`/`onMouseLeave` style mutations which should be replaced by declarative CSS/Tailwind classes.
  - Topbar.tsx has severe contrast bugs in light mode inside the MSP org dropdown (`text-slate-300`), uses two ad-hoc modals that can be replaced with shared `Modal`, lacks user profile pill and quick theme toggle.
- **Unexplored areas**: None for M1 shell scope.

## Key Decisions Made
- Use proposed `Modal`, `Button`, `Input`, and `Badge` from `teamwork_explorer_m1_2` for notice and Topbar dialogs.
- Keep sidebar width strictly at 180px (`w-[180px]`) and Topbar height at 64px (`h-[64px]`) to maintain 100% alignment and zero regression.
- Add optional `activeThemeId`, `onThemeChange`, and `onLogout` props to `TopbarProps` to support Quick Theme Toggle and User Profile Pill without breaking existing contracts.

## Artifact Index
- handoff.md — Final 5-component handoff report
- progress.md — Liveness heartbeat and investigation progress
