# Task: Survey Key Views & Audit Styling Inconsistencies / "AI Slop"

Investigate all primary views and pages in Zepwire.Web for design inconsistencies, "AI slop", and functional components.

## Target Views
- `App.tsx` (App Shell, Top Navigation / Sidebar, Header, Breadcrumbs, Theme Toggle)
- `DashboardView.tsx`
- `HardwareDetailsView.tsx` (Telemetry diagnostics bar, Terminal toggle/drawer, etc.)
- `UserManagementView.tsx` (Role access matrix, 2FA reset dialogs, User table)
- `ServerConfigView.tsx` (Server configuration forms, settings toggles)
- `OrganizationView.tsx` (Branding settings, API keys, Org details)
- Shared Modals, Drawers, Tables, Badges, and Controls across all views

## Objective
1. Inspect each view in detail: layout structure, styling patterns, component usage.
2. Catalog specific UI/UX issues and "AI slop" patterns:
   - Gratuitous neon glows / shadows
   - Inconsistent borders (e.g. mix of border-slate-700, border-gray-800, border-zinc-900, random border widths)
   - Awkward paddings / unbalanced margins
   - Superficial or distracting decorative gradients / animations
   - Contrast and readability issues in both Dark mode and Light mode
   - Inconsistent typography (font sizes, weights, line heights)
3. Inventory all interactive components and state controls in each view that must be strictly preserved without functional regression (diagnostics bars, terminal toggle, role access matrices, 2FA reset dialogs, server config forms, branding forms, API key tables/modals).
4. Recommend view-by-view synchronization changes to achieve a clean, modern enterprise SaaS/MSP monitoring aesthetic.

## Deliverable
Write your comprehensive report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_2/handoff.md`.


## 2026-11-03T06:06:23Z
You are teamwork_explorer_survey_2, working in /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_2.
Your task is defined in /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_2/DISPATCH.md.
MANDATORY: Read the authoritative user request at /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting.

Investigate all primary views in Zepwire.Web (`App.tsx` shell, `DashboardView.tsx`, `HardwareDetailsView.tsx`, `UserManagementView.tsx`, `ServerConfigView.tsx`, `OrganizationView.tsx`, and shared modals/drawers/tables/controls). Catalog specific UI inconsistencies and "AI slop" patterns (gratuitous neon glows, inconsistent borders/padding/typography, dark/light contrast issues). Inventory all interactive components that must be strictly preserved without functional regression.

Write your report to /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_2/handoff.md following the Handoff Protocol (Observation, Logic Chain, Caveats, Conclusion, Verification Method).
When finished, send a message to your parent with your summary and output path.

## 2026-11-03T06:15:47Z
**Context**: Phase 0 Codebase Survey
**Content**: Checking in on your progress for the Key Views & "AI Slop" Audit. Both explorer_survey_1 and explorer_survey_3 have delivered their reports. How is your analysis of App.tsx, DashboardView, HardwareDetailsView, UserManagementView, ServerConfigView, and OrganizationView progressing?
**Action**: Please provide a brief status update or finalize your handoff.md report.
