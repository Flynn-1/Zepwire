# Task Assignment: E2E Testing Track - Requirements-Driven Test Suite

- Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/test_writer_e2e
- Original Request File: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
- Project Scope File: /Users/sam/Documents/zepwire/PROJECT.md

## Objectives
1. Read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` and `/Users/sam/Documents/zepwire/PROJECT.md`.
2. Follow the E2E Testing Track Principles and 4-tier methodology:
   - Tier 1: Feature Coverage (>=5 per feature) - Isolation / happy path for R1, R2, R3.
   - Tier 2: Boundary & Corner Cases (>=5 per feature) - Cross-tenant isolation boundaries, invalid tokens, unauthorized access, empty/null parameters.
   - Tier 3: Cross-Feature Combinations (pairwise coverage) - E.g. Org switching + API key creation, Branding update + permission check.
   - Tier 4: Real-World Application Scenarios - Complete end-to-end flows for MSP admin managing multiple client organizations, tenant isolation, and non-admin restriction.
3. Design and implement the test cases and test runner in `Tests/E2E.Tests/` (or integration test classes within the solution):
   - You may create a dedicated project `Tests/E2E.Tests/E2E.Tests.csproj` or tests in `Tests/Server.Tests/E2ETests/` and frontend integration tests.
   - Ensure tests use proper offline package restoration: `DOTNET_CLI_HOME=/tmp dotnet test --no-restore` or `npm --prefix Zepwire.Web test`.
4. Create `/Users/sam/Documents/zepwire/TEST_INFRA.md` at project root documenting test architecture, feature inventory mapping, and coverage thresholds.
5. Publish `/Users/sam/Documents/zepwire/TEST_READY.md` at project root when the test suite is ready with runner commands and coverage summary.
6. Write your handoff report to `/Users/sam/Documents/zepwire/.agents/teamwork/test_writer_e2e/handoff.md` and notify the orchestrator.

## 2026-11-01T22:57:18Z
You are test_writer_e2e, responsible for the E2E Testing Track.
Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/test_writer_e2e
Original request file: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Project scope file: /Users/sam/Documents/zepwire/PROJECT.md
Dispatch instructions file: /Users/sam/Documents/zepwire/.agents/teamwork/test_writer_e2e/DISPATCH.md

You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md and /Users/sam/Documents/zepwire/PROJECT.md first.

Your mission:
Design and implement an opaque-box, requirement-driven E2E test suite covering all features in PROJECT.md:
- Tier 1: Feature Coverage (>=5 per feature) - Isolation / happy path for R1, R2, R3.
- Tier 2: Boundary & Corner Cases (>=5 per feature) - Multi-tenant isolation boundaries, unauthorized attempts, invalid data.
- Tier 3: Cross-Feature Combinations (pairwise coverage) - Tenant switching + API keys + branding interactions.
- Tier 4: Real-World Application Scenarios - Realistic MSP administrator and multi-tenant flows.

Requirements:
- Create /Users/sam/Documents/zepwire/TEST_INFRA.md documenting test architecture, feature inventory, methodology, and coverage thresholds.
- Implement tests in Tests/Server.Tests/E2E/ or Tests/E2E.Tests/ (and/or frontend test suite).
- Ensure test commands work with offline package restoration (`DOTNET_CLI_HOME=/tmp dotnet test --no-restore` or `npm --prefix Zepwire.Web test`).
- Once complete, create /Users/sam/Documents/zepwire/TEST_READY.md with the runner command and coverage summary.
- Write your handoff report to /Users/sam/Documents/zepwire/.agents/teamwork/test_writer_e2e/handoff.md and send a completion message back.
