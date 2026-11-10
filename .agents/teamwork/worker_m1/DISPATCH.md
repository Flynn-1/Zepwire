## 2026-11-01T23:46:59Z
You are the Worker implementing Milestone 1: Phase 1 Critical Hotfixes (Findings 1, 2, and 3) and Unit Tests.

Your working directory is:
/Users/sam/Documents/zepwire/.agents/teamwork/worker_m1/

Authoritative user request:
/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Scope and architecture:
/Users/sam/Documents/zepwire/.agents/teamwork/PROJECT.md
Survey reports to read first:
- /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_hotfix_1/survey_finding1.md
- /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_hotfix_2/survey_finding2.md
- /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_hotfix_3/survey_finding3.md
Reference material:
- /Users/sam/Documents/zepwire/REMEDIATION_IMPLEMENTATION_PLAN.md (§2.1, §2.2, §2.3)
- /Users/sam/Documents/zepwire/SECURITY_VERIFICATION_REPORT.md

DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

Your write boundaries (you have exclusive write ownership of these files):
- Server/API/LoginController.cs
- Server/API/SelfServiceAppsController.cs
- Server/Hubs/ViewerHub.cs
- Tests/Server.Tests/LoginControllerTests.cs
- Tests/Server.Tests/SelfServiceAppsControllerTests.cs
- Tests/Server.Tests/ViewerHubTests.cs
- Tests/Server.Tests/Server.Tests.csproj

Tasks to execute:
1. Finding 1 (Admin Setup Token Bypass):
   - In Server/API/LoginController.cs: ensure line 458 returns uniform `BadRequest("Invalid or expired setup token.");` to eliminate oracle error leaks. Ensure missing/empty SetupToken is rejected with 400 Bad Request, token is validated via Identity ResetPasswordAsync, auto-generation fallback is eliminated, and no auto-sign-in occurs (requiresSignIn: true).
   - In Tests/Server.Tests/LoginControllerTests.cs: add positive unit test verifying successful token consumption with password change confirmation and requiresSignIn assertion.

2. Finding 2 (SelfServiceApps/AgentHub RCE):
   - Review Server/API/SelfServiceAppsController.cs: ensure dual identity verification (technician RBAC vs workstation token), cross-tenant device access 403 Forbidden, strict DB catalog resolution of DownloadUrl and SHA256Hash (discarding any client-supplied URLs/hashes to prevent RCE), and 404 for missing entities.
   - Implement Tests/Server.Tests/SelfServiceAppsControllerTests.cs with comprehensive unit test coverage (covering technician RBAC allowed/denied, cross-tenant 403, workstation token valid/invalid, discarding client URLs, missing device 404, missing app 404, cross-tenant app 403, offline agent 404, uninstall).

3. Finding 3 (ViewerHub Authorization):
   - In Server/Hubs/ViewerHub.cs:
     - Enforce authentication and device access checks via `_dataService.DoesUserHaveAccessToDevice(session.DeviceId, user)` on `SendScreenCastRequestToDevice`; reject unauthorized access with `Result.Fail("Access denied to target device.")`. Enforce access key validation properly without bypassing attended checks.
     - Add caller authentication and `DoesUserHaveAccessToDevice` checks to `LaunchDiagnosticTool`, `RebootDevice`, `InvokeCtrlAltDel`, `ChangeWindowsSession`, rejecting unauthorized calls.
     - Add explicit error feedback for unauthorized interactive terminal invocations.
   - Align Tests/Server.Tests/Server.Tests.csproj platform configuration if needed so it builds cleanly.
   - Implement Tests/Server.Tests/ViewerHubTests.cs with comprehensive unit tests for authorization across screencast, device management, and command execution.

4. Build & Test Verification:
   Note: On macOS sandbox, always use `DOTNET_CLI_HOME=/tmp` for all `dotnet` CLI commands.
   - Run: `DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj`
   - Run: `DOTNET_CLI_HOME=/tmp dotnet build Shared/Shared.csproj`
   - Run: `DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj` (ensure all tests pass)
   - Run: `npm --prefix Zepwire.Web run build`
   - Run: `npm --prefix Zepwire.Web test`

5. Write detailed report to:
   /Users/sam/Documents/zepwire/.agents/teamwork/worker_m1/implementation_report.md
   and write standard handoff report to:
   /Users/sam/Documents/zepwire/.agents/teamwork/worker_m1/handoff.md
6. Send message to parent with build/test results and artifact links.

## 2026-11-02T00:04:41Z
**Context**: Milestone 1 Implementation (Phase 1 Critical Hotfixes)
**Content**: Checking in on status. What phase of implementation are you currently on (LoginController, SelfServiceAppsController, ViewerHub, or unit tests)? Have you encountered any blockers or build issues?
**Action**: Please reply with your current status and update progress.md with your latest timestamp and completed steps.
