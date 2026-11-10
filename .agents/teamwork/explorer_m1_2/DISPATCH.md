# Task Assignment: Milestone 1 Explorer - Branding Scoping & Authorization

- Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_2
- Original Request File: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
- Project Scope File: /Users/sam/Documents/zepwire/PROJECT.md

## Objectives
1. Read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` and `/Users/sam/Documents/zepwire/PROJECT.md`.
2. Review findings from survey in `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/survey_report.md` and `explorer_survey_3/survey_report.md`.
3. Analyze detailed implementation plan for `BrandingController.cs` and `DataService.cs`:
   - Exact code changes for `POST api/Branding/{organizationId}` and `DELETE api/Branding/{organizationId}` to validate caller tenant boundary (prevent cross-tenant IDOR).
   - Ensure caller has organization admin privileges (`user.IsServerAdmin || user.IsAdministrator || role == "System Administrator" || role == "IT Administrator"`) and caller's organization matches `{organizationId}` or `{organizationId}` is an authorized child organization.
   - Support updating `PrimaryColor` and `SecondaryColor` in `BrandingController.Post` and `DataService.UpdateBrandingInfo`.
   - Ensure anonymous `GET api/Branding/{organizationId}` remains working for public login/branding display.
4. Formulate specific code modification recommendations with before/after snippets for the Worker.
5. Write handoff report to `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_2/handoff.md` and notify orchestrator.

## 2026-11-01T22:57:32Z
[Message] timestamp=2026-11-01T22:57:32Z sender=71c6605c-eba7-4a8a-b606-383c41e1ce29 priority=MESSAGE_PRIORITY_HIGH content=You are explorer_m1_2, Milestone 1 Branding Scoping Explorer.
Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_2
Original request file: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Project scope file: /Users/sam/Documents/zepwire/PROJECT.md
Dispatch instructions file: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_2/DISPATCH.md

You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md and /Users/sam/Documents/zepwire/PROJECT.md first.

Review the survey findings at /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/survey_report.md and explorer_survey_3/survey_report.md.
Investigate and formulate the exact code change plan for Server/API/BrandingController.cs and Server/Services/DataService.cs:
1. Prevent cross-tenant IDOR on POST api/Branding/{organizationId} and DELETE api/Branding/{organizationId}:
   - Ensure the caller is authenticated and possesses organization administrator rights for target organizationId (user.IsServerAdmin || user.OrganizationID == organizationId || isChildOrg). Return 403 Forbidden if not authorized.
2. Support full branding configuration:
   - Allow updating PrimaryColor and SecondaryColor (which exist on BrandingInfo entity) via POST form parameters.
   - Update DataService.UpdateBrandingInfo to persist PrimaryColor and SecondaryColor.
3. Ensure anonymous GET api/Branding/{organizationId} remains functional.
Provide complete before/after code recommendations for the Worker.
Write your handoff report to /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_2/handoff.md and send a completion message back.
