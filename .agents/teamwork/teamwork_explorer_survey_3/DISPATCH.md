# Task: Survey Verification Infrastructure, Build Scripts, Tests & Interactive Behaviors

Investigate Zepwire.Web's build, test, and verification setup.

## Target
`Zepwire.Web/` package scripts, configurations, test suites, and interactive component test hooks.

## Objective
1. Inspect `package.json`, Vite configuration, TypeScript configs (`tsconfig.json`), ESLint / styling linters.
2. Check existing tests: test framework (Vitest, Jest, React Testing Library, etc.), existing test files, test coverage, and execution results.
3. Identify verification commands for:
   - TypeScript compilation (`tsc --noEmit` or similar)
   - Vite / npm frontend build (`npm run build`)
   - Test execution (`npm test` or `npx vitest` etc.)
   - Linting (`npm run lint` if present)
4. Survey interactive components and their state handlers / callbacks across `App.tsx`, `DashboardView.tsx`, `HardwareDetailsView.tsx`, `UserManagementView.tsx`, `ServerConfigView.tsx`, `OrganizationView.tsx`.
   - Identify how each interactive element works (e.g. state management, mock data or API calls, event handlers).
   - Document any test cases or regression risks for:
     - Terminal toggle
     - Telemetry diagnostics bars
     - Role matrices
     - 2FA reset dialog
     - Server config forms
     - Theme toggle (light/dark persistence and toggle behavior)
5. Provide a verification checklist and commands for testing UI consistency, theme switching, and regression-free operation.

## Deliverable
Write your comprehensive report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_3/handoff.md`.

## 2026-11-03T06:06:28Z
You are teamwork_explorer_survey_3, working in /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_3.
Your task is defined in /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_3/DISPATCH.md.
MANDATORY: Read the authoritative user request at /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting.

Investigate Zepwire.Web's build, test, and verification setup (`package.json`, Vite, TypeScript, ESLint, Vitest/Jest). Enumerate existing tests and their current status. Survey all interactive components and their state handlers across `App.tsx`, `DashboardView.tsx`, `HardwareDetailsView.tsx`, `UserManagementView.tsx`, `ServerConfigView.tsx`, and `OrganizationView.tsx` (terminal toggle, telemetry diagnostics bar, role matrices, 2FA reset dialog, server config forms, theme toggle). Provide exact verification commands and regression risk checklist.

Write your report to /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_3/handoff.md following the Handoff Protocol (Observation, Logic Chain, Caveats, Conclusion, Verification Method).
When finished, send a message to your parent with your summary and output path.

