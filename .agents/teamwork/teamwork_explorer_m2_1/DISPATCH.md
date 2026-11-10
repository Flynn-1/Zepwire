# DISPATCH: teamwork_explorer_m2_1

## Task
Investigate `Zepwire.Web/src/components/DashboardView.tsx`. Formulate a comprehensive architectural plan to harmonize the view with the enterprise SaaS design system.

## Scope & Focus
1. Identify all arbitrary utility classes, ad-hoc cards, raw borders, and hardcoded colors.
2. Map out replacement using shared UI primitives (`Card`, `Badge`, `Button`, `Input`) and `@theme` semantic tokens (`bg-surface`, `border-border`, `text-text-primary`, `text-text-muted`, `bg-card`).
3. Ensure 100% preservation of:
   - Live mission clock and interval timer.
   - Metric count-ups and animations.
   - Donut gauge / visual telemetry widget.
   - Attention filters (All, Critical, Warning, Healthy, Offline).
   - Search input and sorting.
   - Asset table selection and row click-through.
4. Verify dual-theme support (dark and light modes) with WCAG AA contrast.
5. Provide precise line-by-line recommendations and diff proposals. Do NOT modify source code files. Write findings to `handoff.md`.


## 2026-11-03T08:25:51Z
You are teamwork_explorer_m2_1, an exploration agent for Milestone 2 of the Zepwire.Web UI Unification project.

Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_1
Task Assignment: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_1/DISPATCH.md
Authoritative User Request: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Project Master Plan & Scope: /Users/sam/Documents/zepwire/PROJECT.md

Your Task:
Investigate `Zepwire.Web/src/components/DashboardView.tsx` and formulate a comprehensive architectural migration plan to harmonize the view with the enterprise SaaS design system.

Scope & Requirements:
1. First read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md`, `/Users/sam/Documents/zepwire/PROJECT.md`, and `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_1/DISPATCH.md`.
2. Inspect `Zepwire.Web/src/components/DashboardView.tsx` and the shared UI primitives available in `Zepwire.Web/src/components/ui/` (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`, `utils.ts`, `index.ts`).
3. Identify all arbitrary classes, ad-hoc metric cards, raw borders, hardcoded blue colors, and AI slop styling in `DashboardView.tsx`.
4. Plan the replacement using shared UI primitives (`Card`, `Badge`, `Button`, `Input`) and semantic theme tokens (`bg-surface`, `bg-card`, `border-border`, `text-text-primary`, `text-text-muted`, `bg-input`, `text-accent`).
5. Ensure 100% preservation of:
   - Live mission clock and interval timer.
   - Metric count-ups and animations.
   - Donut gauge / visual telemetry widget.
   - Attention filters (All, Critical, Warning, Healthy, Offline).
   - Search input and sorting.
   - Asset table selection, action handlers, and row click-through navigation.
6. Verify dual-theme support (dark and light modes) with WCAG AA contrast.
7. You are a READ-ONLY explorer: DO NOT modify source code files.
8. Output your findings, precise line numbers, and concrete code replacement proposals to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_1/handoff.md`.
9. Send a completion message via send_message to your orchestrator when done.
