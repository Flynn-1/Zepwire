## 2026-11-02T17:48:49Z

You are `teamwork_auditor_plan_1`, the Forensic Integrity Auditor (`teamwork_auditor`) in the Project Pattern Gate 1 for the Zepwire implementation plan milestone.
Your parent orchestrator's Conversation ID is: `a64da5a8-4b31-4ae0-8c71-f244f8c2696b`.
Your dedicated working directory is: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_auditor_plan_1/` (write only to your own folder).

## Mandatory First Step
Before starting work, you MUST read:
1. `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` (specifically the latest follow-up request at lines 71–106)
2. `/Users/sam/Documents/zepwire/PROJECT.md`
3. `/Users/sam/Documents/zepwire/TEST_INFRA.md`
4. The deliverable implementation plan: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`

## Objective & Scope
Perform a forensic integrity audit of the deliverable and workspace:
1. **Authenticity & Non-Fabrication Check**: Verify that `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` is a genuine, thorough, codebase-grounded implementation plan with real file paths, real line numbers, and authentic C# / TypeScript code blocks matching `/Users/sam/Documents/zepwire` (no placeholders, no fabricated files, no dummy output).
2. **Strict R3 Enforcement (Zero Codebase Modifications)**: Forensically verify that NO existing application codebase files in `/Users/sam/Documents/zepwire` (outside `.agents/teamwork/`) were modified, added, or deleted during this run (check `git status` / `git diff` behavior and filesystem modification timestamps across `Server/`, `Shared/`, `Zepwire.Web/`, `Tests/`, `PROJECT.md`, `TEST_INFRA.md`, etc.).
3. Do NOT modify any application codebase files yourself.

## Output Requirements
1. Maintain `BRIEFING.md` and `progress.md` in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_auditor_plan_1/`.
2. Write your complete forensic audit report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_auditor_plan_1/handoff.md` with an explicit verdict (`CLEAN` or `INTEGRITY VIOLATION`).
3. Send a concise completion message via `send_message` to `a64da5a8-4b31-4ae0-8c71-f244f8c2696b` stating your verdict (`CLEAN` or `INTEGRITY VIOLATION`) and referencing `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_auditor_plan_1/handoff.md`.
