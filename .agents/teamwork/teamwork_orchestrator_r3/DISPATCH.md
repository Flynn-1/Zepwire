## 2026-11-02T19:47:19Z

Execute the approved implementation plan in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` to move the Branding tab and API Keys tab inside the Organization tab so they can only be managed from there, and update RBAC and multi-tenant scoping across both frontend (`Zepwire.Web`) and backend (`Server`), along with the corresponding unit, component, and E2E tests and `TEST_READY.md`.

Working directory: /Users/sam/Documents/zepwire
Integrity mode: development

Reference material: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`

## Requirements

### R1. Centralize Branding and API Keys Inside the Organization Tab (Frontend)
Remove `Branding` and `API Keys` as standalone top-level tabs in `Zepwire.Web/src/components/Sidebar.tsx` and `Zepwire.Web/src/App.tsx`, normalize legacy `'branding'` and `'api-keys'` tab state/hashes to `'organization'` with `orgInitialSubTab`, and embed `<BrandingView>` and `<ApiKeysView>` as sub-tabs (`'general' | 'members' | 'branding' | 'api-keys'`) inside `Zepwire.Web/src/components/OrganizationView.tsx` synchronized with the selected `activeOrgId` and `zepwire_org_switched` events, as specified in Section 2 of `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`.

### R2. Frontend and Backend RBAC & Multi-Tenant Scoping Updates
Update frontend permissions and API client (`Zepwire.Web/src/lib/permissions.ts`, `Zepwire.Web/src/lib/api.ts`, `Zepwire.Web/src/types.ts`, `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`) and backend authorization, controllers, and data services (`Server/Auth/PermissionResolver.cs`, `Server/Auth/ApiAuthorizationFilter.cs`, `Server/Auth/RequiresPermissionAttribute.cs`, `Server/API/LoginController.cs`, `Server/API/BrandingController.cs`, `Server/API/ApiKeysController.cs`, `Server/Services/Domain/IUserDataService.cs`, `Server/Services/Domain/IOrganizationDataService.cs`, `Server/Services/DataService.cs`) to enforce organization admin RBAC and multi-tenant scoping (`X-OrganizationId` / `OrganizationID`) and custom theme color persistence, as specified in Section 3 of `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`.

### R3. Test Suite Updates and Test Readiness Attestation
Update and create the backend unit tests (`Tests/Server.Tests/ApiKeysControllerTests.cs`, `Tests/Server.Tests/BrandingControllerTests.cs`), backend E2E tests (`Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs`, `Tier2_BoundaryAndCornerCasesTests.cs`, `Tier3_CrossFeatureCombinationsTests.cs`, `Tier4_RealWorldScenariosTests.cs`), and frontend Vitest tests (`Zepwire.Web/src/lib/permissions.test.ts`, `Zepwire.Web/src/lib/security.test.ts`, `Zepwire.Web/src/components/OrganizationView.test.tsx`), and generate `/Users/sam/Documents/zepwire/TEST_READY.md` as specified in Section 4 of `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`.

