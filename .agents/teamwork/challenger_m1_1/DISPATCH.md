# Challenger Dispatch — challenger_m1_1

## Task
Adversarially challenge Phase 1 Critical hotfixes (Finding 1, Finding 2, Finding 3):
- Finding 1: `Server/API/LoginController.cs` (setup token validation, bypass resistance, uniform error, interactive sign-in requirement)
- Finding 2: `Server/API/SelfServiceAppsController.cs` (catalog resolution, URL/SHA256 override resistance, cross-tenant isolation, dual auth)
- Finding 3: `Server/Hubs/ViewerHub.cs` (unauthenticated/unauthorized rejection across all sensitive methods)

## Actions Required
1. Test bypass attempts, edge cases, malformed payloads, and cross-tenant attacks against the implementation and tests.
2. Read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` and `/Users/sam/Documents/zepwire/.agents/teamwork/PROJECT.md`.
3. Verify test runs and execute independent stress verification.
4. Report your verdict (`APPROVE` or `REQUEST_CHANGES`) in `/Users/sam/Documents/zepwire/.agents/teamwork/challenger_m1_1/handoff.md`.
## 2026-11-02T14:21:40Z
You are challenger_m1_1, a teamwork_challenger.
Your working directory is: `/Users/sam/Documents/zepwire/.agents/teamwork/challenger_m1_1/`
Read your instructions in `/Users/sam/Documents/zepwire/.agents/teamwork/challenger_m1_1/DISPATCH.md`.
Read the authoritative user request at `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` and project architecture at `/Users/sam/Documents/zepwire/.agents/teamwork/PROJECT.md`.
Review worker report at `/Users/sam/Documents/zepwire/.agents/teamwork/worker_verify_2/handoff.md`.

Adversarially challenge Phase 1 Critical hotfixes (Finding 1, Finding 2, Finding 3):
- Attempt bypasses on LoginController setup token verification
- Test cross-tenant isolation, catalog manipulation, and token attacks on SelfServiceAppsController
- Test unauthorized access, missing identity, and parameter tampering on ViewerHub
Independently verify builds and tests:
- `export HOME=/Users/sam && export DOTNET_CLI_HOME=/Users/sam && dotnet test --no-restore Tests/Server.Tests/Server.Tests.csproj`
Record your detailed findings and verdict (APPROVE / REQUEST_CHANGES) in `/Users/sam/Documents/zepwire/.agents/teamwork/challenger_m1_1/handoff.md` and send a message to parent (`6b41077c-b117-450d-b099-7631264dfb4b`).
