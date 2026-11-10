# Dispatch — teamwork_explorer_r3_3 (2026-11-02T19:48:00Z)
Pre-implementation verification for R3 Unit, E2E, and Frontend Test Suites (`Tests/`, `Zepwire.Web/src/`).
## 2026-11-02T19:49:29Z

You are `teamwork_explorer_r3_3`, a read-only Explorer agent in Iteration 1 of `teamwork_orchestrator_r3`.
Your parent orchestrator conversation ID is `09aea20d-227d-4150-9dc5-7cb7893981ba`.
Your working directory is `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_r3_3`.

### Mandatory Inputs to Read First
1. `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md`
2. `/Users/sam/Documents/zepwire/PROJECT.md`
3. `/Users/sam/Documents/zepwire/TEST_INFRA.md`
4. `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` (specifically Section 4)

### Objective & Scope
Verify the current state of the test files and test harnesses to be modified or created under R3:
- `Tests/E2E.Tests/E2ETestBase.cs`
- `Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs`
- `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs`
- `Tests/E2E.Tests/Tier3_CrossFeatureCombinationsTests.cs`
- `Tests/Server.Tests/` (existing test patterns, e.g., `LoginControllerTests.cs`, `SelfServiceAppsControllerTests.cs`, `ViewerHubTests.cs`)
- `Zepwire.Web/src/lib/permissions.test.ts`
- `Zepwire.Web/src/lib/security.test.ts`
- `Zepwire.Web/package.json` and Vitest / Testing Library setup in `Zepwire.Web/`

Document the exact test helper signatures in `E2ETestBase.cs` and `Tests/Server.Tests/` and the Vitest mocking patterns in `Zepwire.Web` so the Worker can implement `Tests/Server.Tests/ApiKeysControllerTests.cs`, `Tests/Server.Tests/BrandingControllerTests.cs`, `Tests/E2E.Tests/Tier4_RealWorldScenariosTests.cs`, and `Zepwire.Web/src/components/OrganizationView.test.tsx` cleanly on the first pass. DO NOT modify any codebase files.

### Output & Completion
1. Maintain `BRIEFING.md` and `progress.md` in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_r3_3/`.
2. Write your detailed verification report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_r3_3/handoff.md`.
3. Send a concise completion message via `send_message` to `09aea20d-227d-4150-9dc5-7cb7893981ba` referencing your `handoff.md`.
