# Task Assignment: Milestone 1 Explorer - Access Control & Unit Tests

- Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_3
- Original Request File: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
- Project Scope File: /Users/sam/Documents/zepwire/PROJECT.md

## Objectives
1. Read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` and `/Users/sam/Documents/zepwire/PROJECT.md`.
2. Review findings from survey in `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_3/survey_report.md`.
3. Analyze detailed verification and unit test plan for Milestone 1 in `Tests/Server.Tests`:
   - Design unit tests for `ApiKeysController` verifying:
     - Keys are properly isolated by `OrganizationId`.
     - Non-admin users are rejected (403/Unauthorized).
     - Organization admin can create, list, rename, and revoke keys for their own org and child orgs.
   - Design unit tests for `BrandingController` verifying:
     - Admin can update branding for their own org and child orgs.
     - Admin cannot modify branding for an unrelated org (cross-tenant IDOR rejected with 403 Forbidden).
     - Non-admin cannot modify branding (403 Forbidden).
     - Public GET returns branding for the requested org.
4. Formulate test code implementation recommendations for the Worker.
5. Write handoff report to `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_3/handoff.md` and notify orchestrator.


## 2026-11-01T22:57:38Z
You are explorer_m1_3, Milestone 1 Access Control and Unit Tests Explorer.
Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_3
Original request file: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Project scope file: /Users/sam/Documents/zepwire/PROJECT.md
Dispatch instructions file: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_3/DISPATCH.md

You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md and /Users/sam/Documents/zepwire/PROJECT.md first.

Review the survey findings at /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_3/survey_report.md.
Investigate and design unit tests for Milestone 1 in Tests/Server.Tests/:
1. ApiKeysControllerTests:
   - Verify organization admin can list, create, rename, and delete API keys scoped to their organization.
   - Verify API keys created in Org A are not returned when querying Org B.
   - Verify non-admin users (e.g. Support Technician) receive 403 Forbidden.
2. BrandingControllerTests:
   - Verify organization admin can update branding (product name, icon, colors) for their own org and authorized child org.
   - Verify admin of Org A cannot update or delete branding of Org B (returns 403 Forbidden).
   - Verify non-admin users receive 403 Forbidden on POST/DELETE.
   - Verify public GET returns branding info without authentication.
Provide complete test class structures, mocks, and assertions for the Worker.
Write your handoff report to /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_3/handoff.md and send a completion message back.
