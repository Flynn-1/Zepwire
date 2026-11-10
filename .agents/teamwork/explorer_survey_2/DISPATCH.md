# Task Assignment: Backend & Scoping Survey for Branding & API Keys

- Working Directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2
- Original Request File: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md

## Objectives
1. Read `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md` thoroughly.
2. Investigate the ASP.NET Core backend (`Server` and related projects like `Shared`):
   - Locate the data models, database entities, EF Core configurations, and migrations for Branding and API Keys.
   - Investigate how Branding settings and API Keys are currently scoped (e.g. are they global, or already have OrganizationId, or require database schema updates / EF navigation properties?).
   - Locate existing API Controllers and services handling Branding and API Keys (e.g. BrandingController, ApiKeysController, OrganizationController).
   - Trace API endpoints for creating, retrieving, updating, and revoking API Keys, and for retrieving and updating branding settings.
   - Detail what changes are needed to ensure strict per-organization scoping in both storage and API endpoints.
3. Investigate backend build commands (`dotnet build`) and test commands (`dotnet test`).
4. Document all findings, file paths, line numbers, and recommendations in `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/survey_report.md` and complete your handoff.

## 2026-11-01T22:40:22Z
You are explorer_survey_2, a Backend Scoping Explorer.
Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2
Original request file: /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Dispatch instructions file: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/DISPATCH.md

Survey the ASP.NET Core backend (Server, Shared, etc.) to map:
1. Data models and DB entities: DbContext, entity configurations, tables for Branding and API Keys. Are they currently global, organization-scoped, or missing explicit foreign keys / navigation properties?
2. Existing API Controllers and services: BrandingController, ApiKeysController, OrganizationController, etc. Exact endpoints for branding retrieval/update and API key generation/listing/revocation/validation.
3. Organization scoping architecture: How OrganizationId is currently passed or resolved in requests. What changes are required across models, repositories, and controllers so that branding and API keys are strictly scoped per-organization with complete data isolation.
4. Build & Test commands: Run and verify the backend build (`dotnet build Server` or equivalent) and any existing tests (`dotnet test`). Document commands and exact outputs.

Write your comprehensive findings to /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/survey_report.md and /Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_2/handoff.md, then send a message back with your report path.
