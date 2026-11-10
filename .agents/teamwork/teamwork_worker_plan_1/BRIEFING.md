# BRIEFING — 2026-11-02T17:41:00Z

## Mission
Author the complete, self-contained, verification-ready Implementation Plan (`implementation_plan.md`) for moving the Branding tab and API tab inside the Organization tab and updating frontend and backend RBAC accordingly, without modifying any codebase files.

## 🔒 My Identity
- Archetype: worker
- Roles: implementer, qa, specialist
- Working directory: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/`
- Original parent: `a64da5a8-4b31-4ae0-8c71-f244f8c2696b`
- Milestone: Implementation Plan Authoring

## 🔒 Key Constraints
- STRICT REQUIREMENT (R3): DO NOT modify, create, or delete any tracked or application codebase files outside `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/`.
- Write ONLY to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/`.
- Verify upstream explorer findings against the actual codebase before writing the plan.

## Current Parent
- Conversation ID: `a64da5a8-4b31-4ae0-8c71-f244f8c2696b`
- Updated: 2026-11-02T17:41:00Z

## Task Summary
- **What to build**: Comprehensive `implementation_plan.md` covering R1 (moving Branding and API Keys tabs inside OrganizationView) and R2 (frontend and backend RBAC + multi-tenant scoping updates) plus verification strategy.
- **Success criteria**: Complete, line-accurate `implementation_plan.md` and 5-component `handoff.md` in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/` with zero codebase modifications.
- **Interface contracts**: `/Users/sam/Documents/zepwire/PROJECT.md`, `/Users/sam/Documents/zepwire/TEST_INFRA.md`
- **Code layout**: `/Users/sam/Documents/zepwire/PROJECT.md`

## Key Decisions Made
- Verified every file path, line number, and method signature against `/Users/sam/Documents/zepwire` before writing `implementation_plan.md`.
- Corrected upstream explorer assumptions where actual codebase signatures differed:
  - Kept `IUserDataService.GetAllApiTokens(string userId, string? organizationId = null)` synchronous (`ApiToken[]`) to match `Server/Services/Domain/IUserDataService.cs:34` and `Server/Services/DataService.cs:1121`.
  - Preserved `ApiKeysController(IDataService dataService, ILogger<ApiKeysController> logger)` constructor signature (`Server/API/ApiKeysController.cs:18`) used by `Tests/E2E.Tests/E2ETestBase.cs:231`.
  - Confirmed frontend test paths are `Zepwire.Web/src/lib/permissions.test.ts` and `Zepwire.Web/src/lib/security.test.ts`.
  - Added `ResolveTargetOrganizationIdAsync(user)` in `ApiKeysController` so `Tier3_CrossFeatureCombinationsTests.T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately` (`lines 19-52`) resolves `Org3Child.ID` and passes.

## Change Tracker
- **Files modified**: Zero codebase files modified (strict R3 compliance verified via `git status --short`).
- **Build status**: Clean (no code changes made).
- **Pending issues**: None.

## Quality Status
- **Build/test result**: N/A (planning-only task per R3)
- **Lint status**: N/A
- **Tests added/modified**: Specified in Section 4 of `implementation_plan.md`

## Loaded Skills
- None specified in dispatch.

## Artifact Index
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/DISPATCH.md` — Dispatch log
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/BRIEFING.md` — Working memory
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/progress.md` — Heartbeat & progress log
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/implementation_plan.md` — Complete R1 + R2 implementation & verification plan
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_1/handoff.md` — 5-component handoff report
