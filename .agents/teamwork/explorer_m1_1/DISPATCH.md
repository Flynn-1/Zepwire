# Task Assignment: Milestone 1 Explorer - API Key Scoping & Isolation

- Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_1
- Original Request File: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
- Project Scope File: /Users/sam/Documents/zepwire/PROJECT.md

## Objectives
1. Read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` and `/Users/sam/Documents/zepwire/PROJECT.md`.
2. Review findings from survey in `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/survey_report.md`.
3. Analyze detailed implementation plan for `ApiKeysController.cs` and `DataService.cs`:
   - Exact code changes to extract `organizationId` from `Request.Headers.TryGetOrganizationId(out var orgId)`.
   - Verify caller authorization: caller must be administrator of `orgId` (or server admin).
   - Exact methods in `DataService.cs` to add/update: `GetApiTokensForOrganization`, `CreateApiTokenForOrganization`, `RenameApiTokenForOrganization`, `DeleteApiTokenForOrganization`.
   - Ensure complete multi-tenant isolation: tokens in org A are never visible or modifiable from org B.
4. Formulate specific code modification recommendations with before/after snippets for the Worker.
5. Write handoff report to `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_1/handoff.md` and notify orchestrator.
