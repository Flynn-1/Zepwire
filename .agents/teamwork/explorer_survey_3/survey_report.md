# Permissions, Access Control, and Test Architecture Survey Report

**Explorer**: explorer_survey_3  
**Date**: 2026-11-01T22:52:00Z  
**Target Scope**: Access Control & Permissions, Automated Test Suites Baseline, and Comprehensive Test Plan (R1, R2, R3) for Centralizing Branding and API Key Management into Organization.

---

## Executive Summary

This survey examines the permission model, organization-scoping mechanisms, and automated test architecture across Zepwire. The system uses a multi-layered access control model combining ASP.NET Core Identity (`ZepwireUser`), an action authorization filter (`ApiAuthorizationFilter`), role-based permission expansion (`PermissionResolver` / `RolePermissionConfig`), and granular permission attributes (`RequiresPermissionAttribute`). 

Currently, Branding and API Keys operate as standalone top-level tabs and controllers. Crucially:
1. `BrandingController` contains significant authorization and cross-tenant scoping vulnerabilities: unauthenticated `GET /{organizationId}`, and `POST`/`DELETE` endpoints that fail to verify if the caller is an authorized administrator of the target organization.
2. `ApiKeysController` is hard-coded to scope tokens to `user.OrganizationID` in the database without respecting the switched organization context (`X-OrganizationId`) used by MSP administrators, and lacks organization-level administrative authorization guards.
3. Automated test baselines have been established: `npm test` in `Zepwire.Web` passes all 7 existing unit tests (100% pass rate); frontend production build succeeds with zero errors; backend `Server` compiles cleanly with zero warnings/errors.

---

## 1. Access Control & Permissions Architecture

### 1.1 Identity & Organization Membership Model

- **Entity Definition** (`Shared/Entities/ZepwireUser.cs#L7-33`):
  ```csharp
  public class ZepwireUser : IdentityUser
  {
      public bool IsAdministrator { get; set; }
      public bool IsServerAdmin { get; set; }
      public bool IsL1Technician { get; set; }
      public Organization? Organization { get; set; }
      public string OrganizationID { get; set; } = null!;
      public ZepwireUserOptions? UserOptions { get; set; }
  }
  ```
- **Organization Entity** (`Shared/Entities/Organization.cs#L6-45`):
  - Primary Key: `ID` (`string`).
  - Hierarchical Scoping: `ParentOrganizationId` (`string?`) links child client workspaces to an MSP parent organization (`IsMspAccount == true`).
  - Pre-existing Navigation Collections:
    - `Organization.BrandingInfo` (`Shared/Entities/Organization.cs#L12`)
    - `Organization.ApiTokens` (`Shared/Entities/Organization.cs#L10`)
    - `Organization.ZepwireUsers` (`Shared/Entities/Organization.cs#L41`)
- **Membership Model**:
  - Each user is bound to an organization through `ZepwireUser.OrganizationID`.
  - Multi-tenant administrative delegation: MSP Administrators belonging to a parent organization can manage client child workspaces where `clientOrg.ParentOrganizationId == mspUser.OrganizationID`.

---

### 1.2 Administrative Verification Mechanisms

The system checks administrative permissions across three distinct layers:

| Layer | Mechanism | Source Location | Implementation Details |
|---|---|---|---|
| **Host/Server Admin** | `user.IsServerAdmin` | `Server/Auth/ServerAdminRequirementHandler.cs#L29` | Full root access across all tenants and host routes (`server-config`, `server-logs`, `server-tenants`). Bypasses tenant RBAC in `ApiAuthorizationFilter.cs#L54`. |
| **Organization Admin** | `user.IsAdministrator` or Role name match | `Server/Auth/OrganizationAdminRequirementHandler.cs#L33-36` | `isAdmin = user.IsAdministrator \|\| user.IsServerAdmin \|\| role == "System Administrator" \|\| role == "IT Administrator"` |
| **Tenant Context Resolution** | `ApiAuthorizationFilter` | `Server/Auth/ApiAuthorizationFilter.cs#L75-100` | IT/MSP Admins can target a child workspace via `X-OrganizationId` if `requestedOrgId == user.OrganizationID \|\| requestedOrgResult.Value.ParentOrganizationId == user.OrganizationID`. Sets `Request.Headers["OrganizationID"]`. Non-admins are forced to `user.OrganizationID`. |

---

### 1.3 Role & Permission Matrix (RBAC)

The RBAC permission matrix is defined in both backend (`Server/Models/RolePermissionConfig.cs`) and frontend (`Zepwire.Web/src/lib/permissions.ts`), with synchronization via `PermissionResolver.cs`:

- **Permission Tokens Relevant to Mission**:
  - Organization Management: `"organization"` (`PERMISSIONS.ORGANIZATION_VIEW`)
  - Branding: `"branding"` (`PERMISSIONS.BRANDING_VIEW`)
  - API Keys:
    - `"api-keys:view"` (`PERMISSIONS.API_KEYS_VIEW`)
    - `"api-keys:create"` (`PERMISSIONS.API_KEYS_CREATE`)
    - `"api-keys:delete"` (`PERMISSIONS.API_KEYS_DELETE`)
- **Role Permission Grants**:
  - `Server Administrator`: Global super-admin, grants all 39 permissions.
  - `System Administrator`: Full tenant permissions including `organization`, `branding`, and `api-keys:*`.
  - `MSP Administrator`: Full tenant permissions including `organization`, `branding`, and `api-keys:*`.
  - `IT Administrator`: Full tenant permissions including `organization`, `branding`, and `api-keys:*`.
  - `Support Technician`: Restricted to `inventory:view`, `groups:view`, `remote-control:view`, `remote-control:connect`, `audit-logs:view`, `downloads`. **NO access to organization, branding, or api-keys**.
  - `Network Engineer`: No access to organization, branding, or api-keys.
  - `IT Security Specialist`: No access to organization, branding, or api-keys.

---

### 1.4 Analysis of Existing Branding & API Key Endpoints

#### A. Branding Endpoints (`Server/API/BrandingController.cs`)

1. **`GET /api/Branding/{organizationId}` (`#L25-35`)**:
   - **Current State**: Unauthenticated and unrestricted. No `[ServiceFilter(typeof(ApiAuthorizationFilter))]`.
   - **Vulnerability**: Any anonymous caller can query branding details of any organization.
2. **`GET /api/Branding` (`#L37-53`)**:
   - Fetches default organization branding. Unauthenticated.
3. **`POST /api/Branding/{organizationId}` (`#L55-91`)**:
   - Protected by `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[RequiresPermission("branding")]`.
   - **Critical Vulnerability / IDOR**: The action accepts `organizationId` from the route parameter but never checks if the caller is an administrator of `{organizationId}`! Any user with the `branding` permission in Organization A can send a POST request with `{organizationId} = Org B` and overwrite Organization B's product name and logo.
4. **`DELETE /api/Branding/{organizationId}` (`#L93-101`)**:
   - Same IDOR vulnerability as `POST`.

#### B. API Key Endpoints (`Server/API/ApiKeysController.cs`)

1. **`GET /api/ApiKeys` (`#L24-36`)**:
   - Protected by `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[RequiresPermission("api-keys:view")]`.
   - Calls `_dataService.GetAllApiTokens(userResult.Value.Id)`.
   - In `DataService.cs#L1134`: filters by `x.OrganizationID == user.OrganizationID`.
   - **Scoping Defect**: Ignores `Request.Headers.TryGetOrganizationId(out var orgId)` or switched workspace. When an MSP admin manages Client Org B, `GetAllApiTokens` still displays Org A keys!
2. **`POST /api/ApiKeys` (`#L38-58`)**:
   - Calls `_dataService.CreateApiToken(userResult.Value.UserName, request.Name, secretHash)`.
   - In `DataService.cs#L680`: hardcodes `OrganizationID = user.OrganizationID`. Cannot create keys for client workspaces.
3. **`PUT /api/ApiKeys/{keyId}/rename` (`#L60-72`)** and **`DELETE /api/ApiKeys/{keyId}` (`#L74-91`)**:
   - Hardcoded in `DataService.cs#L792` and `#L2064` to match `x.OrganizationID == user.OrganizationID`.
4. **Administrative Check Gap**:
   - Relies only on `[RequiresPermission("api-keys:*")]` without verifying whether the user satisfies `OrganizationAdmin` criteria for the active organization.

---

### 1.5 Required Access Control & Scoping Remediation

To satisfy Requirements R2 and R3:

1. **Organization Scoping & IDOR Prevention**:
   - Replace user-profile-only scoping with resolved organization context (`Request.Headers.TryGetOrganizationId(out var orgId)` or explicit organization route parameters validated against caller rights).
   - Validation Rule:
     ```csharp
     bool isAuthorized = user.IsServerAdmin ||
                         (user.IsAdministrator && (user.OrganizationID == targetOrgId || targetOrg.ParentOrganizationId == user.OrganizationID));
     if (!isAuthorized)
     {
         return Forbid();
     }
     ```
2. **Dual-Layer Authorization**:
   - Layer 1: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` handles authentication, sets verified `OrganizationID` header, and prevents API token credentials from accessing administrative routes.
   - Layer 2: Role permission checks (`[RequiresPermission("organization")]` or specific `branding` / `api-keys:*` permissions) combined with organization admin verification.
3. **Non-Admin Restrictions**:
   - Non-administrators (`Support Technician`, `Network Engineer`, `IT Security Specialist`) must receive HTTP 403 Forbidden if attempting to view or modify branding or API keys.

---

## 2. Existing Automated Test Suites & Baseline

### 2.1 Test Suite Inventory

| Test Suite | Location | Framework / Tools | Test Target |
|---|---|---|---|
| **Web Frontend Unit Tests** | `Zepwire.Web/src/lib/*.test.ts` | Vitest 4.1.10, RTL, JSDOM | RBAC permission resolution (`permissions.test.ts`), XSS/URL security utilities (`security.test.ts`) |
| **Server Integration & Unit Tests** | `Tests/Server.Tests/` | .NET 8, MSTest 3.6.1, Moq 4.18.4, EF Core InMemory 8.0.28 | Hubs, controllers, data service, file upload security, multi-tenant fixtures (`TestData.cs`) |
| **Shared Unit Tests** | `Tests/Shared.Tests/` | .NET 8, MSTest 3.6.1, Coverlet | Random generator, job queues, stream helpers, storage |
| **Desktop Tests** | `Tests/Desktop.Win.Tests/` | .NET 8, MSTest | Windows desktop streaming client |

### 2.2 Baseline Execution Results

1. **Frontend Automated Tests (`npm --prefix Zepwire.Web test`)**:
   - **Result**: **PASS (100%)**
   - **Details**:
     - `src/lib/permissions.test.ts` (3/3 tests passed)
     - `src/lib/security.test.ts` (4/4 tests passed)
     - Total: 7 passed, 0 failed. Duration: 1.41s.
2. **Frontend Production Build (`npm --prefix Zepwire.Web run build`)**:
   - **Result**: **PASS**
   - **Details**: Built in 2.12s. 2029 modules transformed. Zero compilation errors, zero TypeScript typecheck errors.
3. **Backend Server Build (`dotnet build Server/Server.csproj --no-restore`)**:
   - **Result**: **PASS**
   - **Details**: Compiled in 54.50s. Succeeded with 0 Warnings and 0 Errors.
   - Restored via local offline package cache at `/Users/sam/Documents/zepwire/.nuget/packages`.
4. **Backend Shared.Tests Build (`dotnet build Tests/Shared.Tests/Shared.Tests.csproj --no-restore`)**:
   - **Result**: **PASS**
   - **Details**: Compiled in 8.61s. Succeeded with 0 Warnings and 0 Errors.
5. **Environment Sandboxing Observation**:
   - The macOS seatbelt sandbox environment restricts TCP loopback port binding. As a result, running `vstest.console` via `dotnet test` directly inside the sandbox encounters a connection timeout when `vstest.console` communicates with `testhost`. The project source and test libraries compile cleanly.

---

## 3. Comprehensive Test Plan Recommendations

To verify Requirements R1, R2, and R3, the following automated test cases are recommended:

### 3.1 R1: UI Centralization within Organization View

#### Frontend Test Cases (Vitest / RTL)

1. `test_sidebar_excludes_standalone_branding_and_apikeys`:
   - **Objective**: Verify top-level navigation links for 'Branding' and 'API Keys' are removed from `Sidebar.tsx`.
   - **Verification**: Render `Sidebar` with an admin user. Assert that elements with `id: 'branding'` and `id: 'api-keys'` do not exist in the sidebar DOM.
2. `test_organization_view_renders_branding_management`:
   - **Objective**: Verify Branding settings are accessible and manageable directly within `OrganizationView.tsx`.
   - **Verification**: Render `OrganizationView`. Assert presence of product name input, portal icon upload dropzone, preview container, save button, and reset button.
3. `test_organization_view_renders_apikeys_management`:
   - **Objective**: Verify API key management is accessible and manageable directly within `OrganizationView.tsx`.
   - **Verification**: Render `OrganizationView`. Assert presence of token creation form (name input, create button), active tokens table (name, ID, last used, delete action), and secret warning modal.
4. `test_no_standalone_routes_for_branding_or_apikeys`:
   - **Objective**: Ensure that selecting branding or API key management within the UI does not route to separate detached views.

---

### 3.2 R2: Backend and API Organization Scoping & Data Isolation

#### Backend Test Cases (Server.Tests / MSTest)

1. `Branding_ScopedPerOrganization_Isolation`:
   - **Setup**: Create Org1 and Org2 with distinct names and icons in `TestData.cs`.
   - **Actions**:
     - Retrieve branding for Org1 -> asserts Org1 branding.
     - Retrieve branding for Org2 -> asserts Org2 branding.
     - Update Org1 branding (`POST /api/branding/{Org1Id}`) with new name "Org1 Custom" and custom icon.
   - **Verification**:
     - Org1 branding returns "Org1 Custom".
     - Org2 branding remains completely unchanged (data isolation verified).
2. `Branding_CrossOrgUpdate_Prevented`:
   - **Setup**: Org1 Admin (authenticated with Org1 credentials).
   - **Action**: Org1 Admin sends `POST /api/branding/{Org2Id}` attempting to overwrite Org2's branding.
   - **Verification**: Request is rejected with `403 Forbidden` or `404 Not Found`. Org2 branding is intact.
3. `ApiTokens_ScopedPerOrganization_Isolation`:
   - **Setup**: Generate API Token T1 in Org1, Token T2 in Org2.
   - **Actions**:
     - Query API keys with Org1 context -> returns `[T1]`, does NOT contain `T2`.
     - Query API keys with Org2 context -> returns `[T2]`, does NOT contain `T1`.
     - Revoke/Delete T1 in Org1.
   - **Verification**:
     - T1 is deleted from Org1.
     - T2 in Org2 remains active and valid.
4. `ApiTokens_CrossOrgModification_Prevented`:
   - **Setup**: User in Org1.
   - **Action**: Attempt `DELETE /api/apikeys/{T2.Id}` or `PUT /api/apikeys/{T2.Id}/rename` where T2 belongs to Org2.
   - **Verification**: Request is rejected with `400 Bad Request`, `403 Forbidden`, or `404 Not Found`.

---

### 3.3 R3: Access Control and Permission Enforcement

#### Backend & Frontend Test Cases

1. `Branding_NonAdminUser_Forbidden`:
   - **Caller**: User with `Support Technician` role (`IsAdministrator = false`, `IsServerAdmin = false`).
   - **Action**: Call `POST /api/branding/{orgId}` and `DELETE /api/branding/{orgId}`.
   - **Verification**: Returns `403 Forbidden`.
2. `ApiKeys_NonAdminUser_Forbidden`:
   - **Caller**: User with `Support Technician` or `Network Engineer` role.
   - **Action**: Call `GET /api/apikeys`, `POST /api/apikeys`, `DELETE /api/apikeys/{id}`.
   - **Verification**: Returns `403 Forbidden`.
3. `Unauthenticated_Requests_Rejected`:
   - **Caller**: Anonymous request without session cookies or headers.
   - **Action**: Call branding modification or API key endpoints.
   - **Verification**: Returns `401 Unauthorized` or `403 Forbidden`.
4. `MspAdmin_AuthorizedForClientOrg`:
   - **Caller**: MSP Admin belonging to Parent Org1.
   - **Action**: Provide header `X-OrganizationId: ChildOrg2Id` and manage branding / API keys for ChildOrg2.
   - **Verification**: Returns `200 OK`. Changes are saved under ChildOrg2's ID.
5. `ApiKey_CannotAccessAdministrativeEndpoints`:
   - **Caller**: Request authenticated via `X-Api-Key: {id}:{secret}`.
   - **Action**: Attempt to call `/api/branding` or `/api/organizationmanagement`.
   - **Verification**: Returns `403 Forbidden` (`ApiAuthorizationFilter.cs#L224`: "API keys cannot access administrative endpoints").
6. `Frontend_Permissions_DeriveAllowedTabs_ExcludesBrandingAndApiKeys`:
   - **Test**: Run `resolvePermissions` and `deriveAllowedTabs` in `permissions.test.ts` for non-administrative roles.
   - **Verification**: Verify neither `branding` nor `api-keys` are included in allowed tabs.

---

## 4. Key Artifacts & References

- **Identity & Organization Models**:
  - `Shared/Entities/ZepwireUser.cs` (lines 7–33)
  - `Shared/Entities/Organization.cs` (lines 6–45)
  - `Shared/Entities/ApiToken.cs` (lines 9–37)
  - `Shared/Entities/BrandingInfo.cs` (lines 8–31)
- **Authorization Filters & Handlers**:
  - `Server/Auth/ApiAuthorizationFilter.cs` (lines 28–260)
  - `Server/Auth/OrganizationAdminRequirementHandler.cs` (lines 15–46)
  - `Server/Auth/RequiresPermissionAttribute.cs` (lines 9–90)
  - `Server/Auth/PermissionResolver.cs` (lines 67–130)
  - `Server/Filters/RequireOrganizationIdAttribute.cs` (lines 13–32)
  - `Server/Extensions/IHeaderDictionaryExtensions.cs` (lines 15–40)
- **Target Controllers**:
  - `Server/API/BrandingController.cs` (lines 9–102)
  - `Server/API/ApiKeysController.cs` (lines 10–102)
  - `Server/API/OrganizationManagementController.cs` (lines 20–913)
- **Frontend Components**:
  - `Zepwire.Web/src/components/Sidebar.tsx` (lines 103–130)
  - `Zepwire.Web/src/components/OrganizationView.tsx` (lines 12–1387)
  - `Zepwire.Web/src/components/BrandingView.tsx` (lines 15–217)
  - `Zepwire.Web/src/components/ApiKeysView.tsx` (lines 22–386)
  - `Zepwire.Web/src/lib/permissions.ts` (lines 7–366)
- **Automated Tests**:
  - `Zepwire.Web/src/lib/permissions.test.ts`
  - `Zepwire.Web/src/lib/security.test.ts`
  - `Tests/Server.Tests/TestData.cs`
  - `Tests/Server.Tests/AuthAndSecurityControllerTests.cs`
  - `Tests/Shared.Tests/Shared.Tests.csproj`
