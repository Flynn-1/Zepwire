# DISPATCH: teamwork_explorer_m2_2

## Task
Investigate `Zepwire.Web/src/components/HardwareDetailsView.tsx`. Formulate a comprehensive architectural plan to harmonize the view with the enterprise SaaS design system.

## Scope & Focus
1. Analyze specs grid, diagnostic panels, and patch audit table.
2. Plan migration of ad-hoc panels and metric badges to shared primitives (`Card`, `Badge`, `Button`, `Modal`).
3. Plan harmonization of decommission device modal using shared `Modal`.
4. Standardize typography, table styling, status indicators, and spacing scale.
5. Ensure 100% preservation of:
   - Live telemetry diagnostics bar (10 launchers).
   - Patch audit table and vulnerability badges.
   - Decommission workflow and confirmation dialog.
   - SignalR socket connection and telemetry polling.
6. Verify dual-theme contrast in dark and light modes.
7. Provide precise line-by-line recommendations and diff proposals. Do NOT modify source code files. Write findings to `handoff.md`.

## 2026-11-03T08:26:01Z
You are teamwork_explorer_m2_2, an exploration agent for Milestone 2 of the Zepwire.Web UI Unification project.

Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_2
Task Assignment: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_2/DISPATCH.md
Authoritative User Request: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Project Master Plan & Scope: /Users/sam/Documents/zepwire/PROJECT.md

Your Task:
Investigate `Zepwire.Web/src/components/HardwareDetailsView.tsx` and formulate a comprehensive architectural migration plan to harmonize the view with the enterprise SaaS design system.

Scope & Requirements:
1. First read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md`, `/Users/sam/Documents/zepwire/PROJECT.md`, and `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_2/DISPATCH.md`.
2. Inspect `Zepwire.Web/src/components/HardwareDetailsView.tsx` and the shared UI primitives available in `Zepwire.Web/src/components/ui/` (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`, `utils.ts`, `index.ts`).
3. Analyze specs grid, diagnostic panels, and patch audit table.
4. Plan migration of ad-hoc panels and metric badges to shared primitives (`Card`, `Badge`, `Button`, `Modal`).
5. Plan harmonization of the decommission device modal using shared `Modal`.
6. Standardize typography, table styling, status indicators, and spacing scale.
7. Ensure 100% preservation of:
   - Live telemetry diagnostics bar (10 launchers).
   - Patch audit table and vulnerability badges.
   - Decommission workflow and confirmation dialog.
   - SignalR socket connection and telemetry polling.
8. Verify dual-theme support (dark and light modes) with WCAG AA contrast.
9. You are a READ-ONLY explorer: DO NOT modify source code files.
10. Output your findings, precise line numbers, and concrete code replacement proposals to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_2/handoff.md`.
11. Send a completion message via send_message to your orchestrator when done.
