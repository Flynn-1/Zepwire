# Zepwire E2E Testing Infrastructure Specification

## 1. Test Architecture & Harness Overview

This document specifies the opaque-box, requirements-driven End-to-End (E2E) testing framework for Zepwire's Organization-Centralized Branding and API Key Management features (R1, R2, R3 in `PROJECT.md` and `ORIGINAL_REQUEST.md`).

### 1.1 Architecture & Components
- **Test Framework**: MSTest 3.11.1 (`Microsoft.NET.Test.Sdk` 17.14.2), Microsoft .NET 10.0 (SDK pinned in `global.json`).
- **Data Persistence**: In-Memory Entity Framework Core 10.0.16 backing `AppDb` with complete entity relation graphs.
- **Pipeline Simulation**: Full HTTP pipeline simulation exercising `ApiAuthorizationFilter`, `ApiKeysController`, `BrandingController`, `DataService`, and `AppDb`.
- **Isolation Model**: Each test creates its own isolated database instance, initializes deterministic multi-tenant data, exercises operations through opaque-box contracts, and guarantees zero side-effects across test executions.

### 1.2 Execution Environment & Offline Guarantees
All test suites are configured for strictly offline execution with pre-cached dependencies:
```bash
# Run full E2E test suite offline
dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore

# Run specific tier
dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore --filter "TestCategory=Tier1"
dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore --filter "TestCategory=Tier2"
dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore --filter "TestCategory=Tier3"
dotnet test Tests/E2E.Tests/E2E.Tests.csproj --no-restore --filter "TestCategory=Tier4"
```

### 1.3 Current Suite Counts (verified 2026-12-11)

| Suite | Project | Tests |
|---|---|---|
| Server unit/integration | `Tests/Server.Tests` | 231 |
| Shared | `Tests/Shared.Tests` | 8 |
| E2E (this spec) | `Tests/E2E.Tests` | 51 |
| Frontend (Vitest) | `Zepwire.Web` | see `npm test` |

CI (`.github/workflows/ci.yml`) runs all backend suites plus ESLint, `tsc --noEmit`, Vitest, and the production frontend build on every pull request to `main`.

---

## 2. Feature Inventory & Requirements Mapping

| Feature ID | Feature Name | Requirement | Target Spec | Test Class | Test Tier |
|---|---|---|---|---|---|
| F1 | Sidebar Link Removal & UI Centralization | R1 | Top-level links removed, embedded in Organization view | `Tier1_FeatureCoverageTests`, `Tier4_RealWorldScenariosTests` | Tier 1, Tier 4 |
| F2 | Organization Sub-Tab UI Navigation | R1 | General, Members, Branding, API Keys subtabs | `Tier1_FeatureCoverageTests`, `Tier3_CrossFeatureCombinationsTests` | Tier 1, Tier 3 |
| F3 | Embedded Branding Management | R1, R2 | BrandingView scoped to active organization | `Tier1_FeatureCoverageTests`, `Tier3_CrossFeatureCombinationsTests` | Tier 1, Tier 3 |
| F4 | Embedded API Key Management | R1, R2 | ApiKeysView scoped to active organization | `Tier1_FeatureCoverageTests`, `Tier3_CrossFeatureCombinationsTests` | Tier 1, Tier 3 |
| F5 | Route Compatibility Redirection | R1 | Legacy routes safely redirect to organization sub-tabs | `Tier1_FeatureCoverageTests` | Tier 1 |
| F6 | API Key Organization Scoping | R2 | Keys created, retrieved, renamed, deleted strictly per Org | `Tier1_FeatureCoverageTests`, `Tier2_BoundaryAndCornerCasesTests` | Tier 1, Tier 2 |
| F7 | Branding Cross-Tenant Authorization | R2, R3 | Caller rights validated against target org on POST/DELETE | `Tier2_BoundaryAndCornerCasesTests`, `Tier3_CrossFeatureCombinationsTests` | Tier 2, Tier 3 |
| F8 | Multi-Tenant Data Isolation | R2 | One org's updates never expose or modify another org | `Tier1_FeatureCoverageTests`, `Tier2_BoundaryAndCornerCasesTests` | Tier 1, Tier 2 |
| F9 | Administrative Access Control Enforcement | R3 | Admins only can view and modify branding & API keys | `Tier1_FeatureCoverageTests`, `Tier2_BoundaryAndCornerCasesTests` | Tier 1, Tier 2 |
| F10 | Non-Admin Permission Denial | R3 | Non-admin users rejected with 403 Forbidden | `Tier2_BoundaryAndCornerCasesTests`, `Tier4_RealWorldScenariosTests` | Tier 2, Tier 4 |

---

## 3. Four-Tier Testing Methodology

### Tier 1: Feature Coverage (>=5 per feature)
Covers baseline happy paths and expected operation under isolated, valid conditions:
- **R1 UI Centralization & Context Scoping**:
  1. `R1_OrganizationContext_ResolvesActiveOrganizationId`
  2. `R1_OrganizationContext_FallsBackToUserDefaultOrganization`
  3. `R1_OrganizationContext_SuperAdminCanTargetAnyOrganization`
  4. `R1_BrandingEndpoint_AnonymousPublicAccessAllowedForGet`
  5. `R1_ApiKeysEndpoint_RequiresAuthenticatedOrganizationContext`
- **R2 API Key Scoping & Lifecycle**:
  1. `R2_ApiKey_Create_GeneratesScopedKeyWithHash`
  2. `R2_ApiKey_GetAll_ReturnsOnlyCallerOrganizationKeys`
  3. `R2_ApiKey_Rename_UpdatesKeyNameWithinOrganization`
  4. `R2_ApiKey_Delete_RevokesKeyWithinOrganization`
  5. `R2_ApiKey_Validation_ValidatesActiveKeyAgainstOrganization`
- **R3 Branding Scoping & Customization**:
  1. `R3_Branding_Get_ReturnsSpecificOrganizationBranding`
  2. `R3_Branding_Post_UpdatesProductNameAndIcon`
  3. `R3_Branding_Delete_ResetsOrganizationBrandingToDefaults`
  4. `R3_Branding_GetDefault_ReturnsSystemDefaultBranding`
  5. `R3_Branding_Update_PersistsAcrossSubsequentQueries`

### Tier 2: Boundary & Corner Cases (>=5 per feature)
Covers edge cases, cross-tenant isolation enforcement, adversarial inputs, and unauthorized attempts:
- **Cross-Tenant Boundary Protection**:
  1. `T2_Boundary_Org1AdminCannotViewOrg2ApiKeysViaHeader`
  2. `T2_Boundary_Org1AdminCannotCreateApiKeyInOrg2`
  3. `T2_Boundary_Org1AdminCannotRenameOrg2ApiKey`
  4. `T2_Boundary_Org1AdminCannotDeleteOrg2ApiKey`
  5. `T2_Boundary_Org1AdminCannotUpdateOrg2Branding`
  6. `T2_Boundary_Org1AdminCannotDeleteOrg2Branding`
- **RBAC & Non-Admin Denial**:
  7. `T2_Unauthorized_NonAdminCannotGetAllApiKeys`
  8. `T2_Unauthorized_NonAdminCannotCreateApiKey`
  9. `T2_Unauthorized_NonAdminCannotRenameApiKey`
  10. `T2_Unauthorized_NonAdminCannotDeleteApiKey`
  11. `T2_Unauthorized_NonAdminCannotUpdateBranding`
  12. `T2_Unauthorized_NonAdminCannotDeleteBranding`
  13. `T2_Unauthorized_AnonymousCallerCannotAccessApiKeys`
- **Adversarial & Invalid Input Handling**:
  14. `T2_InvalidInput_CreateApiKeyWithEmptyName_HandledGracefully`
  15. `T2_InvalidInput_RenameNonExistentApiKey_ReturnsFailure`
  16. `T2_InvalidInput_DeleteNonExistentApiKey_ReturnsFailure`
  17. `T2_InvalidInput_BrandingPathTraversalAttempt_SanitizedOrRejected`
  18. `T2_InvalidInput_BrandingOversizedIconUpload_ReturnsBadRequest`
  19. `T2_InvalidInput_BrandingDisallowedExtensionUpload_ReturnsBadRequest`
  20. `T2_InvalidInput_BrandingFakeImageSignatureMismatch_ReturnsBadRequest`

### Tier 3: Cross-Feature Combinations (Pairwise Coverage)
Covers interactions between tenant switching, credential lifecycle, branding updates, and permission changes:
1. `T3_Pairwise_TenantSwitching_UpdatesApiKeyListingsImmediately`
2. `T3_Pairwise_TenantSwitching_MaintainsIsolatedBrandingProfiles`
3. `T3_Pairwise_MspAdmin_SwitchesBetweenParentAndChildTenants`
4. `T3_Pairwise_MspAdmin_BlockedFromUnauthorizedUnrelatedTenant`
5. `T3_Pairwise_ConcurrentBrandingAndApiKeyOperations_NoCrossContamination`
6. `T3_Pairwise_MidSessionUserPermissionRevocation_ImmediatelyEnforced`

### Tier 4: Real-World Application Scenarios
Simulates realistic end-to-end production workflows:
1. `T4_Scenario1_MspAdministratorMultiTenantOnboardingAndProvisioningFlow`
2. `T4_Scenario2_TenantAdministratorSelfServiceBrandingAndKeyRotationFlow`
3. `T4_Scenario3_AdversarialTenantBreachAndPrivilegeEscalationDefenseFlow`

---

## 4. Coverage Thresholds & Quality Gates

| Metric | Target Requirement | Verification Mechanism |
|---|---|---|
| Tier 1 Feature Coverage | >= 5 tests per feature (min 15) | `[TestCategory("Tier1")]` count >= 15 |
| Tier 2 Boundary Coverage | >= 5 tests per feature (min 15) | `[TestCategory("Tier2")]` count >= 20 |
| Tier 3 Combinations Coverage | >= 5 pairwise combinations | `[TestCategory("Tier3")]` count >= 6 |
| Tier 4 Scenarios Coverage | >= 3 end-to-end workflows | `[TestCategory("Tier4")]` count >= 3 |
| Test Pass Rate | 100% Pass (0 failures, 0 skipped) | `dotnet test` exit code 0 |
| Network Independence | 100% Offline (no external API calls) | `--no-restore` verification |
