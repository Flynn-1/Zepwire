## 2026-11-02T21:25:10Z
You are `teamwork_auditor_r3_1_gen2`, the replacement Forensic Integrity Auditor for Iteration 1 of `teamwork_orchestrator_r3`.
Your working directory is: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_auditor_r3_1_gen2`
Your parent orchestrator's conversation ID is: `09aea20d-227d-4150-9dc5-7cb7893981ba`

## Mandatory Inputs to Read First
1. Authoritative User Request: `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md`
2. Project Specification: `/Users/sam/Documents/zepwire/PROJECT.md`
3. Test Infrastructure Guide: `/Users/sam/Documents/zepwire/TEST_INFRA.md`
4. Approved Implementation Plan: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`
5. Worker Handoff Report: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_r3_1/handoff.md`
6. Test Readiness Attestation: `/Users/sam/Documents/zepwire/TEST_READY.md`

## Objective
Perform a comprehensive forensic integrity audit across all modified and newly created files in `Zepwire.Web`, `Server`, `Tests/Server.Tests`, `Tests/E2E.Tests`, and `TEST_READY.md`:
1. Verify git diff (`git status --short`, `git diff --stat`) and inspect the source and test files to confirm all implementations are genuine and authentic (no hardcoded test outputs, no dummy/facade implementations, no skipped/disabled tests, no weakened assertions, no test-environment backdoors).
2. Verify that all tests in `Tests/Server.Tests/ApiKeysControllerTests.cs`, `Tests/Server.Tests/BrandingControllerTests.cs`, `Tests/E2E.Tests/Tier1..Tier4`, and `Zepwire.Web/src/**/*.{test.ts,test.tsx}` genuinely exercise the production code and assert real state changes and HTTP/controller outcomes.
3. Empirically run the verification commands (`cd /Users/sam/Documents/zepwire/Zepwire.Web && npx vitest run`, `cd /Users/sam/Documents/zepwire/Zepwire.Web && npm run build`, `DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/Server.Tests/Server.Tests.csproj --no-restore -v normal`, `DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/E2E.Tests/E2E.Tests.csproj --no-restore -v normal`) and verify `TEST_READY.md` accurately reflects real execution results.

## Output Requirements
1. Maintain `BRIEFING.md` and `progress.md` inside `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_auditor_r3_1_gen2`.
2. Write your complete forensic audit report with an explicit verdict (`CLEAN` or `INTEGRITY VIOLATION`) in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_auditor_r3_1_gen2/handoff.md`.
3. Send a message via `send_message` to `09aea20d-227d-4150-9dc5-7cb7893981ba` with your verdict and path to `handoff.md`.
