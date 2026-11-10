# BRIEFING — 2026-11-01T23:05:00Z

## Mission
Investigate and formulate the exact code change plan for Server/API/ApiKeysController.cs and Server/Services/DataService.cs for Milestone 1: API Keys Scoping & Multi-Tenant Isolation.

## 🔒 My Identity
- Archetype: explorer
- Roles: explorer, synthesizer
- Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_1
- Original parent: 71c6605c-eba7-4a8a-b606-383c41e1ce29
- Milestone: Milestone 1 API Keys Scoping

## 🔒 Key Constraints
- Read-only investigation — do NOT implement
- Multi-tenant scoping: API keys must be strictly isolated per organization
- Caller must be org administrator or server admin (return 403 if unauthorized)
- Exact before/after code recommendations for Worker

## Current Parent
- Conversation ID: 71c6605c-eba7-4a8a-b606-383c41e1ce29
- Updated: not yet

## Investigation State
- **Explored paths**:
  - `Server/API/ApiKeysController.cs`: analyzed GetAll, Create, Rename, Delete endpoints and existing user-tied implementation
  - `Server/Services/DataService.cs` & `Server/Services/Domain/IUserDataService.cs`: analyzed GetAllApiTokens, CreateApiToken, RenameApiToken, DeleteApiToken, GetApiKey, ValidateApiKey
  - `Server/Extensions/IHeaderDictionaryExtensions.cs`: analyzed TryGetOrganizationId resolution order
  - `Server/Auth/ApiAuthorizationFilter.cs`: analyzed header population and role-based permissions
  - `Server/API/OrganizationManagementController.cs` & `TeamMembersController.cs`: verified authorization check patterns
  - `Tests/Server.Tests/`: analyzed TestData, DataServiceTests, DevicesControllerTests, LoginControllerTests
- **Key findings**:
  - `ApiKeysController` currently operates strictly on `userResult.Value.Id` and `user.OrganizationID`, ignoring multi-tenant header context.
  - Adding `ResolveTargetOrgId` and `IsAuthorizedForOrg` enforces strict administrator checks (Server Admin or Org Administrator of target/child org), rejecting non-admins with 403.
  - `DataService` requires 4 new organization-scoped methods (`GetApiTokensForOrganization`, `CreateApiTokenForOrganization`, `RenameApiTokenForOrganization`, `DeleteApiTokenForOrganization`) while overloading the existing signatures for 100% backward compatibility.
  - Complete multi-tenant data isolation is guaranteed at both controller level (403 on cross-tenant requests) and data access level (queries and mutations strictly scoped to `OrganizationID == orgId`).
- **Unexplored areas**: None for M1 API keys scope.

## Key Decisions Made
- Formulate complete before/after replacement code for `ApiKeysController.cs`, `DataService.cs`, and `IUserDataService.cs`.
- Design unit tests for both `ApiKeysControllerTests.cs` and `DataServiceTests.cs`.
- Package findings into a complete 5-component handoff report.

## Artifact Index
- /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_1/handoff.md — Handoff report with before/after recommendations
- /Users/sam/Documents/zepwire/.agents/teamwork/explorer_m1_1/progress.md — Liveness heartbeat
