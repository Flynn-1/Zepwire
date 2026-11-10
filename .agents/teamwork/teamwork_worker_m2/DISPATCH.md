## 2026-11-03T08:40:40Z
You are teamwork_worker_m2, the implementation worker for Milestone 2 of the Zepwire.Web UI Unification project.

Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m2
Task Assignment: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m2/DISPATCH.md
Authoritative User Request: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Project Master Plan: /Users/sam/Documents/zepwire/PROJECT.md

Your Exclusive File Write Boundaries:
1. `Zepwire.Web/src/components/DashboardView.tsx`
2. `Zepwire.Web/src/components/HardwareDetailsView.tsx`

Do NOT modify any other files in Zepwire.Web/ unless strictly necessary for compilation.

Inputs & Blueprints to read:
1. Read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` and `/Users/sam/Documents/zepwire/PROJECT.md`.
2. Read the 3 Explorer handoff reports:
   - Explorer 1 (DashboardView & validated code proposal):
     `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_1/handoff.md`
     `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_1/proposed_DashboardView.tsx`
   - Explorer 2 (HardwareDetailsView architecture, specs, modals, diagnostics strip):
     `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_2/handoff.md`
   - Explorer 3 (Terminal container, power switch, neon glow eradication, SignalR lifecycle):
     `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_3/handoff.md`

Your Objectives:
1. Implement the UI harmonization of `DashboardView.tsx`:
   - Replace ad-hoc panels and hero tile containers with `<Card>` from `./ui`.
   - Replace ad-hoc badge spans and hardcoded color maps with `<Badge>` from `./ui` using semantic variants.
   - Replace raw buttons with `<Button>` from `./ui`.
   - Replace raw search input with `<Input>` from `./ui`.
   - Eradicate AI slop styling (top hairline gradients, arbitrary zinc borders, hardcoded blue/amber text failing WCAG AA).
   - 100% preservation of: live mission clock, count-ups, SVG donut gauge, attention filter segmented buttons matching `/Attention/i`, search input, row click navigation (`.cursor-pointer` calling `onSelectAssetAndTab`), and all button IDs (`dashboard-btn-report`, `dashboard-btn-add-asset`, etc.).
   - Note: Explorer 1 prepared a thoroughly checked proposal in `proposed_DashboardView.tsx`. Review it, ensure it fits all requirements, and integrate it into `Zepwire.Web/src/components/DashboardView.tsx`.

2. Implement the UI harmonization of `HardwareDetailsView.tsx`:
   - Import and integrate shared UI primitives: `Button`, `Badge`, `Input`, `Modal`, `Card` from `./ui`.
   - Replace hardcoded `bg-white`, `border-slate-200`, and `text-slate-*` utilities with dynamic semantic tokens (`bg-[var(--bg-surface)]`, `border-[var(--border)]`, `text-[var(--text-primary)]`, `text-[var(--text-muted)]`, etc.).
   - Modernize the device header:
     - Add standard `Badge` for Online/Offline state and for asset status (`statusBadgeStyle` -> `Badge`).
     - Add explicit "Decommission" danger button in header actions triggering `setIsDecommissionConfirmOpen(true)`.
     - Standardize specs edit buttons and Remote Control trigger with `<Button>`.
   - Harmonize the ad-hoc Reassignment panel with semantic tokens.
   - Modernize the Specs Grid and System Information cards with semantic borders and typography.
   - Unify the Live Telemetry Diagnostics Bar into a clean enterprise diagnostic toolbar preserving all 10 launcher callbacks (`device-services`, `device-files`, `device-software`, `device-processes`, `device-registry`, `device-events`, `device-tasks`, `device-health`, `device-security`, `device-network`).
   - Harmonize the Terminal Container & Controls:
     - Eradicate ALL 3 neon glows:
       - Line 1497: `shadow-[0_0_10px_rgba(16,185,129,0.5)]`
       - Line 1517: `shadow-[0_0_6px_rgba(52,211,153,0.8)]`
       - Line 1555: `shadow-[0_0_6px_rgba(16,185,129,0.6)]`
     - Replaced with crisp enterprise focus and state badges (`Badge`, subtle semantic highlight).
     - Modernize outer terminal frame with `rounded-xl bg-[var(--bg-surface)] border border-[var(--border)]`.
     - Maintain 100% SignalR terminal socket lifecycle (`startTerminalSession`, `joinTerminalSession`, `leaveTerminalSession`, `stop`).
   - Harmonize Patch Management Table:
     - Replace ad-hoc severity/status badges with `<Badge>`.
     - Replace batch upgrade and single upgrade triggers with `<Button>`.
   - Migrate all custom modal backdrops to shared `<Modal>`:
     - Decommission Confirmation Modal
     - Error Notification Modal
     - Success Notification Modal
     - Move Group Modal

3. Run Mandatory Verification Checks (Remember: repo root has no package.json; run commands with `npm --prefix Zepwire.Web` or `cd Zepwire.Web`):
   - `npm --prefix Zepwire.Web test -- --run` (all 87+ tests must pass)
   - `cd Zepwire.Web && npx tsc --noEmit` (0 errors)
   - `cd Zepwire.Web && npx eslint src/components/DashboardView.tsx src/components/HardwareDetailsView.tsx` (0 errors, 0 warnings)
   - `cd Zepwire.Web && npx vite build` (clean build)

MANDATORY INTEGRITY WARNING:
DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

4. Write your completion report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m2/handoff.md` and notify the orchestrator via send_message.
