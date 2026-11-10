# Step-by-Step Execution Plan

## Objective
Produce a detailed, verified implementation plan at `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` for:
1. Moving the Branding tab and API tab inside the Organization tab so that Branding and API can only be managed from within the Organization tab, removing/disabling standalone management entry points.
2. Updating frontend and backend RBAC so viewing and managing Branding and API are governed accordingly within the Organization tab, aligned with the existing codebase and `PROJECT.md`.
3. Maintaining zero modifications to any tracked application codebase files (`git status` / `git diff` clean).

## Steps
1. **Exploration Phase (3 Explorers in parallel)**:
   - `teamwork_explorer_plan_1`: Inspect frontend architecture (`Zepwire.Web/src/App.tsx`, `Sidebar.tsx`, `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`, contexts/hooks, routing, state/workspace switching, and existing frontend tests) to determine current implementation vs target state and exact required changes (if any remain or how it's structured).
   - `teamwork_explorer_plan_2`: Inspect backend architecture (`Server/API/BrandingController.cs`, `Server/API/ApiKeysController.cs`, `Server/Auth/ApiAuthorizationFilter.cs`, `Server/Services/DataService.cs`, `Shared/Entities/`, policies/attributes, and role checks) to determine exact backend RBAC and multi-tenant scoping mechanisms.
   - `teamwork_explorer_plan_3`: Inspect test suites (`Tests/Server.Tests/`, `Tests/E2E.Tests/`, `Zepwire.Web/` tests), `PROJECT.md`, `TEST_INFRA.md`, and current `git status` / `git diff` / `git log` to understand what has already been modified or committed in the repo and design the verification strategy.
2. **Worker Phase (1 Worker)**:
   - `teamwork_worker_plan_1`: Synthesize explorer reports into a comprehensive, file-by-file, line-by-line implementation plan in `.agents/teamwork/teamwork_worker_plan_1/implementation_plan.md` (which we will also mirror/place at `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`), without modifying any codebase files.
3. **Verification Gate Phase (2 Reviewers, 2 Challengers, 1 Forensic Auditor)**:
   - `teamwork_reviewer_plan_1` & `teamwork_reviewer_plan_2`: Verify plan completeness, accuracy, RBAC coverage, and zero codebase changes.
   - `teamwork_challenger_plan_1` & `teamwork_challenger_plan_2`: Empirically verify every referenced file path, component, controller, endpoint, method signature, and `git status` / `git diff`.
   - `teamwork_auditor_plan_1`: Conduct forensic audit for integrity and zero codebase modifications.
4. **Gate Evaluation & Handoff**:
   - Record verdicts in `GATE_STATUS.md`.
   - Write `handoff.md` and report back to parent (`19c12e51-0c94-4313-81dd-af175966009e`).

