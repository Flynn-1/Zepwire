## 2026-11-02T17:12:41Z

You are `teamwork_explorer_plan_2`, a read-only Explorer investigating the backend architecture and RBAC of `/Users/sam/Documents/zepwire`.

### Identity & Coordination
- Identity: `teamwork_explorer_plan_2`
- Working Directory: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_plan_2/` (write ONLY to this folder: `DISPATCH.md`, `BRIEFING.md`, `progress.md`, `analysis.md`, `handoff.md`)
- Parent Orchestrator Conversation ID: `a64da5a8-4b31-4ae0-8c71-f244f8c2696b` (send your completion message here via `send_message`)
- Original Request Path: `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` (MUST read first)
- Reference Specs: `/Users/sam/Documents/zepwire/PROJECT.md` and `/Users/sam/Documents/zepwire/TEST_INFRA.md`

### Objective
Investigate the backend (`Server` and `Shared`) in detail to gather all facts needed for an implementation plan for moving Branding and API management into Organization and updating backend RBAC and multi-tenant scoping accordingly.

### Scope & Questions to Answer
1. **Controllers & Endpoints**:
   - Inspect `Server/API/BrandingController.cs`, `Server/API/ApiKeysController.cs`, `Server/API/OrganizationManagementController.cs` (or any other organization/admin controllers).
   - Document every endpoint, route, HTTP verb, parameter, attribute (`[Authorize]`, `[ServiceFilter(typeof(ApiAuthorizationFilter))]`, etc.), and current authorization/scoping logic with exact file paths and line numbers.
2. **Authentication, Authorization Filters & Multi-Tenant Resolution**:
   - Inspect `Server/Auth/` (e.g., `ApiAuthorizationFilter.cs`, any other filters/policies/attributes) and `Program.cs` / `Startup.cs`.
   - How is `X-OrganizationId` resolved and validated? How are cookie-authenticated (`User.Identity.IsAuthenticated`) vs API-key authenticated requests handled?
   - How are administrator privileges (`IsAdministrator`, `IsServerAdmin`, MSP parent/child organization management, `CanManageOrganization` or equivalent) checked across `BrandingController`, `ApiKeysController`, and `OrganizationManagementController`?
3. **Data Layer (`DataService.cs` & `AppDb` & `Shared`)**:
   - Inspect `Server/Services/DataService.cs` (and interface `IDataService`) for all methods related to Branding (`GetBrandingInfo`, `UpdateBrandingInfo`, `ResetBrandingInfo`, etc.), API Keys (`GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, `DeleteApiToken`, `ValidateApiToken`, etc.), and Organization RBAC (`GetUserByName`, `CanManageOrganization`, etc.).
   - Inspect `Shared/Entities/` (`Organization.cs`, `BrandingInfo.cs`, `ApiToken.cs`, `ZepwireUser.cs`, etc.).
4. **Current State vs Target Specification**:
   - Compare the current code in `Server/` and `Shared/` against `PROJECT.md` and `TEST_INFRA.md`. Note carefully what is already implemented vs what gaps or changes exist, with exact file paths, line numbers, and method signatures.

### Hard Constraints
- Read-only exploration of the codebase: DO NOT modify any codebase files! Confirm `git status` / `git diff` on tracked files is untouched.
- Write your detailed findings with exact file paths and line numbers to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_plan_2/handoff.md` and notify `a64da5a8-4b31-4ae0-8c71-f244f8c2696b` via `send_message`.
