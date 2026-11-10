## 2026-11-01T22:38:35Z

Centralize Branding and API Key management into the Organization view and backend models, establishing Organization as the centralized hub for managing organization branding and API credentials in production.

Integrity mode: development

## Requirements

### R1. UI Centralization within Organization
Move Branding and API Key management into the Organization view. Remove the standalone Branding and API Keys top-level navigation items from the main sidebar so that both features are accessed and managed exclusively through the Organization view.

### R2. Backend and API Organization Scoping
Ensure branding settings and API keys are strictly scoped per-organization across backend models, database entities, and API endpoints, allowing each organization to manage its own isolated branding configuration and API keys.

### R3. Access Control and Permissions
Enforce existing organization administrative and permission checks so that only authorized administrators of an organization can view and modify its branding settings and API keys.

## Acceptance Criteria

### Navigation & UI Centralization
- [ ] Top-level 'Branding' and 'API Keys' navigation links are removed from the main application sidebar.
- [ ] The Organization interface provides access to manage branding settings (e.g. logos, company name, theme configuration).
- [ ] The Organization interface provides access to manage API keys (e.g. creating, viewing, and revoking API keys).
- [ ] Navigation to branding and API key management functions within the Organization view without routing to separate top-level pages.

### Data Isolation & Scoping
- [ ] Branding configurations are stored and retrieved with explicit organization scoping.
- [ ] API keys are stored, generated, validated, and revoked with explicit organization scoping.
- [ ] Updating branding or API keys in one organization does not affect or expose configurations or credentials in any other organization.

### Access Control
- [ ] Non-administrative users or users without permission cannot view or modify organization branding or API keys.
- [ ] Requests to organization branding and API key endpoints enforce authentication and organization-level authorization.

### Verification & Quality
- [ ] Frontend build (`npm run build` or equivalent) in `Zepwire.Web` passes with zero compilation errors and zero TypeScript typecheck errors.
- [ ] Backend build in `Server` passes with zero compilation errors.
- [ ] Existing automated tests continue to pass without regression.


## 2026-11-03T06:04:24Z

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

---
Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/orchestrator
Authoritative Request: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Your Identity: Project Orchestrator (teamwork_orchestrator)
Caller / Sentinel: 4a5a24b6-6e39-4504-b67e-2dc76812f310

## 2026-11-03T07:17:45Z

The server was restarted. Please resume and continue execution of the UI unification project from where you left off. Note that subagents and background tasks were paused by the restart, so please check the status of your active workers (such as teamwork_worker_m1), revive them with a message if needed, restore your heartbeat timers, and continue driving the milestones to completion.

## 2026-11-03T10:44:23Z

[Liveness Nudge] Checking in on orchestrator status: reviewer_m3_1 and reviewer_m3_2 have delivered handoffs (reviewer_m3_2 requested changes on light mode contrast). Please update progress.md upon aggregating remaining verification subagents.
