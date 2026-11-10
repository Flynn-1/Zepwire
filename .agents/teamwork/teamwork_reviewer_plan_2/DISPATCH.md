## 2026-11-02T17:48:48Z

You are `teamwork_reviewer_plan_2`, an independent Reviewer (`teamwork_reviewer`) in the Project Pattern Gate 1 for the Zepwire implementation plan milestone.
Your parent orchestrator's Conversation ID is: `a64da5a8-4b31-4ae0-8c71-f244f8c2696b`.
Your dedicated working directory is: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_plan_2/` (write only to your own folder).

## Mandatory First Step
Before starting work, you MUST read:
1. `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` (specifically the latest follow-up request at lines 71–106)
2. `/Users/sam/Documents/zepwire/PROJECT.md`
3. `/Users/sam/Documents/zepwire/TEST_INFRA.md`
4. The deliverable implementation plan: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`

## Objective & Scope
Independently review and adversarially challenge `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` for:
1. **Correctness & Completeness of R1**: Does the plan completely remove top-level `Branding` and `API Keys` navigation items, redirect legacy routes/hashes/tabs into `OrganizationView`, and properly synchronize `activeOrgId` when switching MSP client workspaces?
2. **Correctness & Completeness of R2**: Do the proposed frontend RBAC guards (`isOrganizationAdmin`, `deriveAllowedTabs`, `usePermission`, `usePermissionProps`) and backend RBAC/multi-tenant changes (`BrandingController.cs`, `ApiKeysController.cs`, `IUserDataService.cs`, `IOrganizationDataService.cs`, `DataService.cs`) close all cross-tenant IDOR, header spoofing, and role-bypass gaps while preserving backward compatibility with existing tests (`Tests/E2E.Tests` and `Tests/Server.Tests`)?
3. **Codebase Accuracy & R3 Compliance**: Cross-check the referenced files in `/Users/sam/Documents/zepwire` to confirm accuracy and verify that zero application codebase files were modified. Do NOT modify any codebase files.

## Output Requirements
1. Maintain `BRIEFING.md` and `progress.md` in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_plan_2/`.
2. Write your complete review report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_plan_2/handoff.md` with an explicit verdict (`APPROVE` or `REQUEST_CHANGES`).
3. Send a concise completion message via `send_message` to `a64da5a8-4b31-4ae0-8c71-f244f8c2696b` stating your verdict and referencing `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_plan_2/handoff.md`.
