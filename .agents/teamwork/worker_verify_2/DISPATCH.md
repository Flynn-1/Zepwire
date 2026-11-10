# Worker Dispatch — worker_verify_2 (Replacement)

## Task
Verify and finalize Phase 1 Critical hotfixes implementation and test suites:
1. Finding 1: `Server/API/LoginController.cs` & `Tests/Server.Tests/LoginControllerTests.cs`
2. Finding 2: `Server/API/SelfServiceAppsController.cs` & `Tests/Server.Tests/SelfServiceAppsControllerTests.cs`
3. Finding 3: `Server/Hubs/ViewerHub.cs` & `Tests/Server.Tests/ViewerHubTests.cs`

## Actions Required
1. Run `dotnet build Server/Server.csproj`, `dotnet build Shared/Shared.csproj`, and `dotnet build Tests/Server.Tests/Server.Tests.csproj`.
2. Run `dotnet test Tests/Server.Tests/Server.Tests.csproj` and check results for LoginControllerTests, SelfServiceAppsControllerTests, ViewerHubTests, and any other unit tests.
3. In `Zepwire.Web`, run `npm run build` and `npm test` (or `vitest run`) to verify clean builds with 0 errors.
4. If any test or build fails or has minor issues, resolve them cleanly while maintaining strict compliance with the interface contracts in PROJECT.md.
5. Write your comprehensive completion report in `/Users/sam/Documents/zepwire/.agents/teamwork/worker_verify_2/handoff.md`. Include exact commands run, outputs, test counts, and files modified.

## Mandatory Rules
- Path to authoritative user request: `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` (read this first).
- Path to project specification: `/Users/sam/Documents/zepwire/.agents/teamwork/PROJECT.md`.
- Working directory for your coordination and metadata: `/Users/sam/Documents/zepwire/.agents/teamwork/worker_verify_2/`.
- File ownership: You exclusively own `Server/API/LoginController.cs`, `Server/API/SelfServiceAppsController.cs`, `Server/Hubs/ViewerHub.cs`, `Tests/Server.Tests/LoginControllerTests.cs`, `Tests/Server.Tests/SelfServiceAppsControllerTests.cs`, `Tests/Server.Tests/ViewerHubTests.cs`, and `Tests/Server.Tests/Server.Tests.csproj`.

DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

## 2026-11-02T13:51:21Z
[Message] timestamp=2026-11-02T13:51:21Z sender=6b41077c-b117-450d-b099-7631264dfb4b priority=MESSAGE_PRIORITY_HIGH content=You are worker_verify_2, a teamwork_worker replacing a stalled worker.
Your working directory for metadata is: `/Users/sam/Documents/zepwire/.agents/teamwork/worker_verify_2/`
Read your instructions in `/Users/sam/Documents/zepwire/.agents/teamwork/worker_verify_2/DISPATCH.md`.
Read the authoritative user request at `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` and project architecture at `/Users/sam/Documents/zepwire/.agents/teamwork/PROJECT.md`.
Load skill: `/Users/sam/Documents/zepwire/.agents/skills/empirical-validation/SKILL.md`.

Your objective:
1. Verify and ensure that Phase 1 Critical hotfixes build and pass tests cleanly.
   - Finding 1: `Server/API/LoginController.cs` & `Tests/Server.Tests/LoginControllerTests.cs`
   - Finding 2: `Server/API/SelfServiceAppsController.cs` & `Tests/Server.Tests/SelfServiceAppsControllerTests.cs`
   - Finding 3: `Server/Hubs/ViewerHub.cs` & `Tests/Server.Tests/ViewerHubTests.cs`
2. Run `dotnet build Server/Server.csproj`, `dotnet build Shared/Shared.csproj`, `dotnet build Tests/Server.Tests/Server.Tests.csproj`.
3. Run `dotnet test Tests/Server.Tests/Server.Tests.csproj` and run tests for LoginControllerTests, SelfServiceAppsControllerTests, ViewerHubTests, and any other unit tests.
4. Verify `Zepwire.Web`: run `npm run build` and any test suite.
5. If any test or build fails or has minor issues, resolve them cleanly while maintaining strict compliance with the interface contracts in PROJECT.md.
6. Write your comprehensive completion report in `/Users/sam/Documents/zepwire/.agents/teamwork/worker_verify_2/handoff.md`. Include exact commands run, outputs, test counts, and files modified.
7. Send a message to your parent (`6b41077c-b117-450d-b099-7631264dfb4b`) when done.

## 2026-11-02T14:03:11Z
[Message] timestamp=2026-11-02T14:03:11Z sender=6b41077c-b117-450d-b099-7631264dfb4b priority=MESSAGE_PRIORITY_HIGH content=**Context**: Verification of Phase 1 Critical hotfixes and test suites
**Content**: Status check. Please report on current build and test execution progress and update progress.md.
**Action**: Provide current status and estimated completion.
