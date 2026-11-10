# Original User Request

## Approved Task Prompt — 2026-11-03T06:03:42Z

Synchronize and unify the entire user interface of Zepwire.Web into a consistent, modern enterprise SaaS/MSP design system, eliminating inconsistent styling and avoiding generic "AI slop" while supporting both dark and light modes.

Integrity mode: development

## Requirements

### R1. Unified Design System & Component Synchronization
Synchronize all key views (`App.tsx` shell, `DashboardView.tsx`, `HardwareDetailsView.tsx`, `UserManagementView.tsx`, `ServerConfigView.tsx`, `OrganizationView.tsx`, and shared modals, drawers, tables, badges, and controls) into a cohesive design system. Standardize typography, color tokens, spacing scales, border radiuses, button hierarchy, form inputs, status badges, and interactive states.

### R2. Enterprise UI/UX ("Anti-AI Slop") & Theme Support
Apply professional, refined SaaS and MSP monitoring design principles. Avoid generic neon glows, inconsistent borders, awkward paddings, unbalanced layouts, or superficial decoration. Fully support both dark and light modes, preserving existing theme-switching behavior and ensuring consistent contrast and readability in both themes.

### R3. Functional & Layout Preservation
Preserve all existing functionality, interactive controls (such as terminal toggles, telemetry diagnostics bars, role matrices, and configuration forms), test coverage, and responsive layouts across all viewports without functional regression.

## Verification Resources
Use the existing build and test scripts discovered within `Zepwire.Web` (including `npm run build`, Vite build, and any configured test and lint commands in `package.json`).

## Acceptance Criteria

### Build & Integrity
- [ ] Frontend build (`npm run build` or Vite build) completes with zero errors or TypeScript type check failures.
- [ ] All existing automated tests and lint checks in `Zepwire.Web` pass.

### UI & Theme Consistency
- [ ] Shared UI elements (buttons, badges, inputs, modal containers, data tables) use consistent styling, spacing, and border radius tokens across all listed views.
- [ ] Both dark and light themes render cleanly across all views with proper contrast, zero unstyled elements, and working theme toggles.
- [ ] No superficial "AI slop" styling (e.g. gratuitous neon glows, irregular borders, inconsistent padding scales).

### Functional Verification
- [ ] All existing view-specific interactive components (diagnostics bars, terminal toggle, role access matrices, 2FA reset dialogs, server config forms) remain fully operational.


## Follow-up — 2026-11-03T07:17:00Z

The server was restarted. Please resume and continue execution of the UI unification project from where you left off.
