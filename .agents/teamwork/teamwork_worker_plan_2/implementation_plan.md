# Zepwire Implementation Plan: Consolidate Organization Branding & API Keys into Organization Settings and Enforce Strict Organization-Scoped Authorization

**Document Version**: 2.0 (Gate 1 Remediated — Iteration 2)  
**Target Workspace**: `/Users/sam/Documents/zepwire`  
**Status**: Execution-Ready Implementation Plan (Zero Codebase Modifications Performed)

---

## 1. Executive Summary & Architectural Goals

### 1.1 Problem Statement
Currently in Zepwire (`Zepwire.Web` and `Zepwire.Server`):
1. **Navigation Fragmentation**: **Branding** (`branding`) and **API Keys** (`api-keys`) are exposed as standalone top-level navigation items under the `MANAGEMENT` group in `Zepwire.Web/src/components/Sidebar.tsx` (lines 113–114) and rendered as top-level tabs in `Zepwire.Web/src/App.tsx` (lines 57, 60, 128–136, 615–623, 879–899), rather than being consolidated inside the **Organization** (`organization`) view alongside Sub-Organizations / Tenant Management, Users & Roles, Authentication / SSO, Billing, and Audit Logs.
2. **Backend Multi-Tenant Data & Authorization Leaks**:
   - **API Keys Global Leak (`Server/API/ApiKeysController.cs` & `Server/Services/DataService.cs`)**:
     - `ApiKeysController.GetAll` (`Server/API/ApiKeysController.cs:29`) calls `_dataService.GetAllApiTokens(userId)` (`Server/Services/DataService.cs:1121-1137`), which verifies `user?.IsAdministrator == true` and then returns `dbContext.ApiTokens.OrderByDescending(x => x.LastUsed).ToListAsync()` with **no `.Where(x => x.OrganizationID == ...)` filter** — leaking every organization's API tokens across the entire server instance to any administrator.
     - `DataService.RenameApiToken` (`Server/Services/DataService.cs:2053-2075`) and `DataService.DeleteApiToken` (`Server/Services/DataService.cs:780-803`) check `user?.IsAdministrator != true` (lines 2060 and 787) and then query `dbContext.ApiTokens.FirstOrDefaultAsync(x => x.ID == tokenId)` **without filtering by `x.OrganizationID`** (lines 2066 and 792) — allowing cross-tenant IDOR rename and deletion of any organization's API keys.
     - `ApiKeysController` (`Server/API/ApiKeysController.cs:16`) only checks `[Authorize]` at the controller level without `[RequiresPermission(...)]` attributes (`api-keys:view`, `api-keys:create`, `api-keys:delete`), and does not validate or honor `X-OrganizationId` for parent/MSP child-organization scoping.
   - **Branding Controller Authorization & Role-Sync Gap (`Server/API/BrandingController.cs`)**:
     - `BrandingController.Get` (`Server/API/BrandingController.cs:26-44`) allows `[AllowAnonymous]` fallback to the first organization in the database when unauthenticated (`lines 39-40`), and when authenticated only checks `HttpContext.Request.Headers.TryGetValue("X-OrganizationId", ...)` if `user.IsServerAdmin` (`lines 32-35`), ignoring `X-OrganizationId` for parent-organization admins managing child sub-organizations and lacking a dedicated authenticated `/api/Branding/organization` endpoint.
     - `BrandingController.Post` (`lines 49-85`) and `BrandingController.Reset` (`lines 87-101`) only check `if (!user.IsAdministrator && !user.IsServerAdmin) return Forbid();` (`lines 56, 94`), without `[RequiresPermission("branding:view")]`, without checking `UserOptions.Role` via `PermissionResolver`, and without allowing a parent-organization administrator to manage a child sub-organization via `X-OrganizationId`.
   - **Dual Admin Model Desynchronization (`ZepwireUser.IsAdministrator` vs `ZepwireUser.UserOptions.Role`)**:
     - In `Server/Auth/RequiresPermissionAttribute.cs:51` and `Server/Auth/ApiAuthorizationFilter.cs:124`, role resolution currently computes `var role = userResult.Value.UserOptions?.Role ?? (userResult.Value.IsServerAdmin ? "Server Administrator" : "Support Technician");`. If a user has `IsAdministrator == true` on `ZepwireUser` (`Shared/Entities/ZepwireUser.cs:25`) while `UserOptions.Role` is `null`, they fall back to `"Support Technician"` (which lacks `branding:view`, `api-keys:view`, `api-keys:create`, `api-keys:delete`), causing `[RequiresPermission]` to return `403 Forbidden`. Conversely, if a user is assigned `"IT Administrator"` or `"MSP Administrator"` via `UserOptions.Role` while `IsAdministrator` boolean is `false`, checks that only inspect `user.IsAdministrator` reject them.
     - Furthermore, `Server/API/LoginController.cs` (`Me()`, lines 240–296) does not return `IsAdministrator` in its JSON payload and still emits `"branding"` and `"api-keys"` in `AllowedTabs`.

### 1.2 Architectural Goals
1. **Navigation & UI Consolidation**:
   - Remove standalone `branding` and `api-keys` items from `Sidebar.tsx` (`navItems`).
   - Consolidate `BrandingView` and `ApiKeysView` as sub-tabs (`'branding'` and `'api-keys'`) inside `OrganizationView.tsx`.
   - Preserve deep-link / bookmark backward compatibility in `App.tsx`: normalize `'branding'` and `'api-keys'` to `'organization'` synchronously before `allowedTabs.includes(...)` (preventing any flash of `<ForbiddenView />`) while passing `initialSubTab` (`'branding'` or `'api-keys'`) to `<OrganizationView />`.
   - Support sub-organization context switching inside `OrganizationView.tsx` so an Organization Admin of a parent/MSP organization can view and manage Branding and API Keys for its direct child sub-organizations (`ParentOrganizationId == user.OrganizationID`).
2. **Unified Organization-Admin & Role Resolution (`PermissionResolver`)**:
   - Add `PermissionResolver.IsOrganizationAdmin(ZepwireUser? user)` and `PermissionResolver.ResolveEffectiveRole(ZepwireUser? user)` in `Server/Auth/PermissionResolver.cs`.
   - Use these methods consistently across `BrandingController.cs`, `ApiKeysController.cs`, `DataService.cs`, `ApiAuthorizationFilter.cs`, `RequiresPermissionAttribute.cs`, and `LoginController.cs` (`Me()`).
   - Add `isOrganizationAdmin(user)` in `Zepwire.Web/src/lib/permissions.ts` and `isAdministrator?: boolean` on `AdminUser` in `Zepwire.Web/src/types.ts` (populated from `/api/Login/Me` in `Zepwire.Web/src/lib/api.ts`).
3. **Strict Multi-Tenant Isolation & Defense-in-Depth**:
   - Scope all `ApiKeysController` and `DataService` token queries (`GetAllApiTokens`, `CreateApiToken`, `RenameApiToken`, `DeleteApiToken`) by `targetOrganizationId`.
   - Enforce `[RequiresPermission]` attributes (`branding:view`, `api-keys:view`, `api-keys:create`, `api-keys:delete`) on `BrandingController` and `ApiKeysController`.
   - Validate parent-child organization hierarchy using `_dataService.GetOrganizationById(targetOrgId)` (`targetOrgResult.IsSuccess && !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) && targetOrgResult.Value.ParentOrganizationId == user.OrganizationID`).

---

## 2. Complete Inventory of Files to Modify & Create

> **Note on File Counts**: This plan modifies **14 primary existing codebase files** across Frontend (`Zepwire.Web`) and Backend (`Server`) — plus **3 supporting Auth files** in `Server/Auth/` (`PermissionResolver.cs`, `ApiAuthorizationFilter.cs`, `RequiresPermissionAttribute.cs`) that implement the unified `PermissionResolver.IsOrganizationAdmin` / `ResolveEffectiveRole` helper — and specifies **5 `[NEW FILE]` automated test suites** (total **14 primary existing files + 3 `Server/Auth/` files + 5 `[NEW FILE]` test files**).

### 2.1 Primary Existing Files to Modify (14 Files) + Auth Helpers (3 Files)

| # | File Path | Layer | Exact Line Numbers Affected | Responsibility & Summary of Changes |
|---|---|---|---|---|
| 1 | `Zepwire.Web/src/components/Sidebar.tsx` | Frontend (UI) | Lines 18–19, 103–123 | Remove standalone `{ id: 'branding', label: 'Branding', icon: Paintbrush, group: 'MANAGEMENT' }` (line 113) and `{ id: 'api-keys', label: 'API Keys', icon: Key, group: 'MANAGEMENT' }` (line 114) from `navItems`, and remove unused `Paintbrush` and `Key` imports from `lucide-react` (lines 18–19). |
| 2 | `Zepwire.Web/src/App.tsx` | Frontend (Routing) | Lines 49, 57, 60, 128–136, 615–625, 879–899 | Remove lazy imports `ApiKeysView` (line 57) and `BrandingView` (line 60); add `orgInitialSubTab` state; normalize legacy `'branding'` and `'api-keys'` tabs synchronously in `useState` initializer (`lines 128-130`), `useEffect`, and top of `renderTabContent()` (`lines 615-623`) before `allowedTabs.includes(...)`; pass `initialSubTab={orgInitialSubTab}` and `activeOrgId={activeOrgId}` to `<OrganizationView />` (line 880); remove `case 'branding':` and `case 'api-keys':` from `switch` (`lines 892-895`). |
| 3 | `Zepwire.Web/src/components/OrganizationView.tsx` | Frontend (UI) | Lines 1–53, 87–149, 505–625, 650–665 | Import default exports `BrandingView` and `ApiKeysView`, `usePermission`, `PERMISSIONS`, `isOrganizationAdmin`, and `Key`, `Paintbrush` icons; accept `initialSubTab` and `activeOrgId` props; extend `activeSubTab` union with `'branding' \| 'api-keys'`; gate tabs on `isOrganizationAdmin(adminUser) && usePermission(...)`; add target-organization selector for MSP/parent orgs; render `<BrandingView />` and `<ApiKeysView />` inside `OrganizationView`. |
| 4 | `Zepwire.Web/src/components/BrandingView.tsx` | Frontend (UI) | Lines 1–75, 110–145, 200–221 | Keep `export default function BrandingView`; add `BrandingViewProps` (`adminUser`, `activeOrgId`, `readOnly`); destructure `{ allowed: hasBrandingPerm, disabledProps: brandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_VIEW)`; enforce `canManageBranding = !readOnly && isOrganizationAdmin(adminUser) && hasBrandingPerm`; pass `effectiveOrgId` to `getBranding`, `updateBranding`, and `resetBranding`. |
| 5 | `Zepwire.Web/src/components/ApiKeysView.tsx` | Frontend (UI) | Lines 1–138, 175–215 | Keep `export default function ApiKeysView`; add `ApiKeysViewProps` (`adminUser`, `activeOrgId`, `readOnly`); destructure `{ allowed: canCreatePerm, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE)` and `{ allowed: canDeletePerm, disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE)`; enforce `isOrganizationAdmin(adminUser)` defense-in-depth guard; pass `effectiveOrgId` to `getApiKeys`, `createApiKey`, `renameApiKey`, and `deleteApiKey`. |
| 6 | `Zepwire.Web/src/lib/api.ts` | Frontend (API) | Lines 10–28, 295–317, 1040–1057, 1155–1180 | Map `isAdministrator: !!(data.isAdministrator ?? data.IsAdministrator)` in `getMe()` (`lines 295-317`); call `/api/Branding/organization` when authenticated or when `organizationId` is passed in `getBranding`, and accept optional `organizationId?: string` in `getBranding`, `updateBranding`, `resetBranding` (`lines 1040-1057`) and `getApiKeys`, `createApiKey`, `renameApiKey`, `deleteApiKey` (`lines 1155-1180`) with explicit `'X-OrganizationId'` header override. |
| 7 | `Zepwire.Web/src/types.ts` | Frontend (Types) | Lines 93–108 | Add `isAdministrator?: boolean;` to `export interface AdminUser` (`lines 93-108`). |
| 8 | `Zepwire.Web/src/lib/permissions.ts` | Frontend (Auth) | Lines 326–367 | Add `isOrganizationAdmin(user)` helper checking `user.isServerAdmin`, `user.isAdministrator`, and `ADMIN_ROLES` (`IT Administrator`, `MSP Administrator`, `System Administrator`, `Server Administrator`, `Root Server Administrator`); remove `'branding'` and `'api-keys'` from `TAB_PERMISSION_MAP` (`lines 329-330`) and default return array in `getAllowedTabsForRole` (`line 352`). |
| 9 | `Zepwire.Web/src/hooks/usePermission.ts` | Frontend (Auth) | Lines 1–47 | Export `useIsOrganizationAdmin()` convenience hook alongside existing `usePermission(permission)` (`boolean`) and `usePermissionProps(permission)` (`{ allowed, disabledProps }`). |
| 10 | `Server/API/BrandingController.cs` | Backend (API) | Lines 1–103 | Add `[RequiresPermission("branding:view")]` and authenticated `[HttpGet("organization")]` (`GetOrganizationBranding`); keep `[AllowAnonymous]` `[HttpGet]` for login/public branding without honoring `X-OrganizationId` unless authenticated & authorized; add `AuthorizeOrganizationBrandingAdminAsync` using `PermissionResolver.IsOrganizationAdmin(user)` and `_dataService.GetOrganizationById(targetOrgId)` parent-org check; preserve exact `ext == ".svg"` and `allowedImageExts` check (`lines 66-74`). |
| 11 | `Server/API/ApiKeysController.cs` | Backend (API) | Lines 1–103 | Add `[RequiresPermission("api-keys:view")]`, `[RequiresPermission("api-keys:create")]`, and `[RequiresPermission("api-keys:delete")]`; add `ResolveTargetOrganizationIdAsync` using `PermissionResolver.IsOrganizationAdmin(user)` and `_dataService.GetOrganizationById(requestedOrgId)` parent-org check; preserve `{keyId}` route parameters (`[HttpPut("{keyId}/rename")]`, `[HttpDelete("{keyId}")]`); pass `targetOrgResult.Value` into `_dataService` methods. |
| 12 | `Server/API/LoginController.cs` | Backend (API) | Lines 221–296 | In `Me()` (`[HttpGet("Me")]`): resolve role via `PermissionResolver.ResolveEffectiveRole(userResult.Value)`; map `"api-keys"`, `"api-keys:view"`, `"branding"`, `"branding:view"` to `tabSet.Add("organization")` instead of standalone `"api-keys"` / `"branding"` tabs; remove `"branding"` and `"api-keys"` from fallback `allowedTabs`; include `IsAdministrator = userResult.Value.IsAdministrator` in response object. |
| 13 | `Server/Services/Domain/IUserDataService.cs` | Backend (Domain) | Lines 32–36 | Add optional `string? targetOrganizationId = null` parameter to `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, and `RenameApiToken` (preserving `Task<Result>` return type on `RenameApiToken`). |
| 14 | `Server/Services/DataService.cs` | Backend (Data) | Lines 666–686, 780–803, 1121–1137, 2053–2075, 2249–2275 | Update `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, and `RenameApiToken` to resolve user by `x.Id == userNameOrId \|\| x.UserName == userNameOrId`, verify `PermissionResolver.IsOrganizationAdmin(user)`, resolve `effectiveOrgId` (with parent-org check when `targetOrganizationId` differs from `user.OrganizationID`), filter queries strictly by `x.OrganizationID == effectiveOrgId`, validate token name with `.Trim()` and `<= 100` length, and in `UpdateBrandingInfo` enforce `.Trim()` and `[StringLength(25)]` on `Product` and `[StringLength(7)]` on `PrimaryColor` and `SecondaryColor`. |
| 15 | `Server/Auth/PermissionResolver.cs` | Backend (Auth) | Lines 1–154 | Add `using Zepwire.Shared.Entities;`, `PermissionResolver.IsOrganizationAdmin(ZepwireUser? user)`, and `PermissionResolver.ResolveEffectiveRole(ZepwireUser? user)`. |
| 16 | `Server/Auth/ApiAuthorizationFilter.cs` | Backend (Auth) | Lines 76, 105, 116, 124, 144 | Replace `userResult.Value.IsAdministrator` checks with `PermissionResolver.IsOrganizationAdmin(userResult.Value)` and use `PermissionResolver.ResolveEffectiveRole(userResult.Value)` at line 124. |
| 17 | `Server/Auth/RequiresPermissionAttribute.cs` | Backend (Auth) | Line 51 | Replace inline role fallback with `var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);` so users with `IsAdministrator == true` and `UserOptions.Role == null` resolve to `"IT Administrator"` instead of `"Support Technician"`. |

### 2.2 New Test Files to Create (5 `[NEW FILE]` Suites)

| # | File Path | Status | Test Runner | Coverage Scope |
|---|---|---|---|---|
| 1 | `Server.Tests/BrandingControllerTests.cs` | `[NEW FILE]` | xUnit (`dotnet test`) | Unit & integration tests for `BrandingController` (`Get`, `GetOrganizationBranding`, `Post`, `Reset`): unauthenticated public branding, org-admin enforcement, non-admin `403 Forbid`, cross-org `403 Forbid`, parent-org-to-child-org `X-OrganizationId` delegation, SVG rejection, and `allowedImageExts` enforcement. |
| 2 | `Server.Tests/ApiKeysControllerTests.cs` | `[NEW FILE]` | xUnit (`dotnet test`) | Unit & integration tests for `ApiKeysController` and `DataService` API key methods: strict organization scoping on `GetAllApiTokens`, cross-org IDOR prevention on `RenameApiToken` and `DeleteApiToken`, `CreateApiToken` organization binding, parent-to-child org delegation, and non-admin `403 Forbid`. |
| 3 | `Zepwire.Web/src/components/__tests__/Sidebar.test.tsx` | `[NEW FILE]` | Vitest + RTL | Verifies `Sidebar.tsx` does not render standalone `Branding` or `API Keys` navigation items for any role while keeping `Organization` visible. |
| 4 | `Zepwire.Web/src/components/__tests__/OrganizationView.brandingApiKeys.test.tsx` | `[NEW FILE]` | Vitest + RTL | Verifies `OrganizationView.tsx` renders `Branding` and `API Keys` sub-tabs for Organization Admins, hides them for non-admin roles (`Support Technician`, `Read-Only Auditor`), supports `initialSubTab` deep-linking from `App.tsx`, and passes `activeOrgId` when switching sub-organizations. |
| 5 | `Zepwire.Web/src/components/__tests__/BrandingAndApiKeysViews.auth.test.tsx` | `[NEW FILE]` | Vitest + RTL | Verifies defense-in-depth RBAC guards and `usePermissionProps` disabled states inside `BrandingView.tsx` and `ApiKeysView.tsx`, and verifies `X-OrganizationId` header propagation in `api.ts`. |

---

## 3. Detailed Design & Exact Code Modifications

### 3.1 Phase 1 — Backend Authorization Unification (`Server/Auth/` & `Server/API/LoginController.cs`)

#### 3.1.1 `Server/Auth/PermissionResolver.cs` (Lines 1–154)
Currently, `Server/Auth/PermissionResolver.cs` defines `DefaultRolePermissions`, `ResolvePermissions(string? roleName, ...)`, and `HasPermission(...)`, but does not provide a unified helper to determine whether a `ZepwireUser` is an Organization Administrator or to resolve a `ZepwireUser`'s effective role when `UserOptions.Role` is null and `IsAdministrator` is true.

**BEFORE (`Server/Auth/PermissionResolver.cs`, lines 1–10 and 138–154)**:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace Zepwire.Server.Auth
{
    public static class PermissionResolver
    {
```
```csharp
        public static bool HasPermission(
            string? roleName,
            string requiredPermission,
            IEnumerable<(string Name, List<string> Permissions)>? customRoles = null)
        {
            if (string.IsNullOrWhiteSpace(requiredPermission))
            {
                return true;
            }

            var resolved = ResolvePermissions(roleName, customRoles);
            return resolved.Contains(requiredPermission, StringComparer.OrdinalIgnoreCase);
        }
    }
}
```

**AFTER (`Server/Auth/PermissionResolver.cs`)**:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Auth
{
    public static class PermissionResolver
    {
```
```csharp
        public static bool HasPermission(
            string? roleName,
            string requiredPermission,
            IEnumerable<(string Name, List<string> Permissions)>? customRoles = null)
        {
            if (string.IsNullOrWhiteSpace(requiredPermission))
            {
                return true;
            }

            var resolved = ResolvePermissions(roleName, customRoles);
            return resolved.Contains(requiredPermission, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Unified check for whether a user holds Organization Administrator (or higher) privileges.
        /// Honors both the legacy ZepwireUser.IsAdministrator boolean flag and RBAC UserOptions.Role.
        /// </summary>
        public static bool IsOrganizationAdmin(ZepwireUser? user)
        {
            if (user is null) return false;
            if (user.IsServerAdmin || user.IsRootServerAdmin || user.IsAdministrator) return true;
            var role = user.UserOptions?.Role?.Trim();
            return role is not null && (
                role.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase) ||
                role.Equals("MSP Administrator", StringComparison.OrdinalIgnoreCase) ||
                role.Equals("System Administrator", StringComparison.OrdinalIgnoreCase) ||
                role.Equals("Server Administrator", StringComparison.OrdinalIgnoreCase) ||
                role.Equals("Root Server Administrator", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Resolves the effective RBAC role name for a user, ensuring users with IsAdministrator == true
        /// and no explicit UserOptions.Role resolve to "IT Administrator" rather than "Support Technician".
        /// </summary>
        public static string ResolveEffectiveRole(ZepwireUser? user)
        {
            if (user is null) return "Support Technician";
            if (user.IsRootServerAdmin) return "Root Server Administrator";
            if (user.IsServerAdmin) return "Server Administrator";
            if (!string.IsNullOrWhiteSpace(user.UserOptions?.Role)) return user.UserOptions.Role.Trim();
            return user.IsAdministrator ? "IT Administrator" : "Support Technician";
        }
    }
}
```

---

#### 3.1.2 `Server/Auth/RequiresPermissionAttribute.cs` (Lines 45–60)
Update `RequiresPermissionAttribute.OnAuthorizationAsync` at line 51 so that users with `IsAdministrator == true` and `UserOptions?.Role == null` resolve to `"IT Administrator"` via `PermissionResolver.ResolveEffectiveRole(userResult.Value)`.

**BEFORE (`Server/Auth/RequiresPermissionAttribute.cs`, lines 45–60)**:
```csharp
                var userResult = dataService.GetUserByNameWithOrg(username);
                if (!userResult.IsSuccess || userResult.Value is null)
                {
                    context.Result = new UnauthorizedResult();
                    return;
                }
                var role = userResult.Value.UserOptions?.Role ?? (userResult.Value.IsServerAdmin ? "Server Administrator" : "Support Technician");
                
                IEnumerable<(string Name, List<string> Permissions)>? customRoles = null;
```

**AFTER (`Server/Auth/RequiresPermissionAttribute.cs`, lines 45–60)**:
```csharp
                var userResult = dataService.GetUserByNameWithOrg(username);
                if (!userResult.IsSuccess || userResult.Value is null)
                {
                    context.Result = new UnauthorizedResult();
                    return;
                }
                var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);
                
                IEnumerable<(string Name, List<string> Permissions)>? customRoles = null;
```

---

#### 3.1.3 `Server/Auth/ApiAuthorizationFilter.cs` (Lines 74–150)
Update `ApiAuthorizationFilter.OnAuthorizationAsync` to use `PermissionResolver.IsOrganizationAdmin(userResult.Value)` (lines 76, 105, 116, 144) and `PermissionResolver.ResolveEffectiveRole(userResult.Value)` (line 124).

**BEFORE (`Server/Auth/ApiAuthorizationFilter.cs`, lines 74–150)**:
```csharp
                    if (userResult.Value.OrganizationID != targetOrgId)
                    {
                        if (!userResult.Value.IsAdministrator)
                        {
                            context.Result = new ForbidResult();
                            return;
                        }

                        var targetOrgResult = await _dataService.GetOrganizationById(targetOrgId);
                        if (!targetOrgResult.IsSuccess || 
                            string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) || 
                            targetOrgResult.Value.ParentOrganizationId != userResult.Value.OrganizationID)
                        {
                            context.Result = new ForbidResult();
                            return;
                        }
                    }

                    context.HttpContext.Items["OrganizationId"] = targetOrgId;
                }
                else
                {
                    context.HttpContext.Items["OrganizationId"] = userResult.Value.OrganizationID;
                }

                // Store identity metadata for downstream controllers (used for granular RBAC filtering)
                context.HttpContext.Items["ZepwireUser"] = userResult.Value;
                context.HttpContext.Items["UserRole"] = userResult.Value.UserOptions?.Role ?? "IT Administrator";
                context.HttpContext.Items["UserId"] = userResult.Value.Id;

                var path = context.HttpContext.Request.Path.Value?.ToLowerInvariant() ?? "";
                if (!userResult.Value.IsAdministrator && !userResult.Value.IsServerAdmin)
                {
                    if (path.StartsWith("/api/organizationmanagement") ||
                        path.StartsWith("/api/billing") ||
                        path.StartsWith("/api/users") ||
                        path.StartsWith("/api/roles") ||
                        path.StartsWith("/api/webhooks") ||
                        path.StartsWith("/api/compliance"))
                    {
                        context.Result = new ForbidResult();
                        return;
                    }
                }
                if (!userResult.Value.IsAdministrator && !userResult.Value.IsServerAdmin &&
                    (context.HttpContext.Request.Method != "GET" && context.HttpContext.Request.Method != "HEAD"))
                {
                    // Legacy fallback: allow if user has explicit RBAC role with required permissions,
                    // otherwise block non-GET for non-admins unless handled by [RequiresPermission]
                    var hasRequiresPermission = context.ActionDescriptor.EndpointMetadata
                        .Any(m => m is RequiresPermissionAttribute);
                    if (!hasRequiresPermission)
                    {
                        var role = userResult.Value.UserOptions?.Role ?? "Support Technician";
                        IEnumerable<(string Name, List<string> Permissions)>? customRoles = null;
                        if (!string.IsNullOrWhiteSpace(userResult.Value.OrganizationID))
                        {
                            var orgRoles = await _dataService.GetCustomRolesAsync(userResult.Value.OrganizationID);
                            customRoles = orgRoles.Select(r => (r.Name, r.Permissions));
                        }
                        var perms = PermissionResolver.ResolvePermissions(role, customRoles);
                        // Allow non-GET only if user has at least one write/action permission beyond view
                        var hasWritePerm = perms.Any(p =>
                            !p.EndsWith(":view", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("devices", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("organization", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("audit", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("billing", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("settings", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("account", StringComparison.OrdinalIgnoreCase));
                        if (!hasWritePerm)
                        {
                            context.Result = new ForbidResult();
                            return;
                        }
                    }
                }
                if (userResult.Value.IsAdministrator)
                {
                    return;
                }
```

**AFTER (`Server/Auth/ApiAuthorizationFilter.cs`, lines 74–150)**:
```csharp
                    var isOrgAdmin = PermissionResolver.IsOrganizationAdmin(userResult.Value);
                    if (userResult.Value.OrganizationID != targetOrgId)
                    {
                        if (!isOrgAdmin)
                        {
                            context.Result = new ForbidResult();
                            return;
                        }

                        var targetOrgResult = await _dataService.GetOrganizationById(targetOrgId);
                        if (!targetOrgResult.IsSuccess || 
                            string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) || 
                            targetOrgResult.Value.ParentOrganizationId != userResult.Value.OrganizationID)
                        {
                            context.Result = new ForbidResult();
                            return;
                        }
                    }

                    context.HttpContext.Items["OrganizationId"] = targetOrgId;
                }
                else
                {
                    context.HttpContext.Items["OrganizationId"] = userResult.Value.OrganizationID;
                }

                // Store identity metadata for downstream controllers (used for granular RBAC filtering)
                var effectiveRole = PermissionResolver.ResolveEffectiveRole(userResult.Value);
                var isAdmin = PermissionResolver.IsOrganizationAdmin(userResult.Value);
                context.HttpContext.Items["ZepwireUser"] = userResult.Value;
                context.HttpContext.Items["UserRole"] = effectiveRole;
                context.HttpContext.Items["UserId"] = userResult.Value.Id;

                var path = context.HttpContext.Request.Path.Value?.ToLowerInvariant() ?? "";
                if (!isAdmin && !userResult.Value.IsServerAdmin)
                {
                    if (path.StartsWith("/api/organizationmanagement") ||
                        path.StartsWith("/api/billing") ||
                        path.StartsWith("/api/users") ||
                        path.StartsWith("/api/roles") ||
                        path.StartsWith("/api/webhooks") ||
                        path.StartsWith("/api/compliance"))
                    {
                        context.Result = new ForbidResult();
                        return;
                    }
                }
                if (!isAdmin && !userResult.Value.IsServerAdmin &&
                    (context.HttpContext.Request.Method != "GET" && context.HttpContext.Request.Method != "HEAD"))
                {
                    // Legacy fallback: allow if user has explicit RBAC role with required permissions,
                    // otherwise block non-GET for non-admins unless handled by [RequiresPermission]
                    var hasRequiresPermission = context.ActionDescriptor.EndpointMetadata
                        .Any(m => m is RequiresPermissionAttribute);
                    if (!hasRequiresPermission)
                    {
                        var role = effectiveRole;
                        IEnumerable<(string Name, List<string> Permissions)>? customRoles = null;
                        if (!string.IsNullOrWhiteSpace(userResult.Value.OrganizationID))
                        {
                            var orgRoles = await _dataService.GetCustomRolesAsync(userResult.Value.OrganizationID);
                            customRoles = orgRoles.Select(r => (r.Name, r.Permissions));
                        }
                        var perms = PermissionResolver.ResolvePermissions(role, customRoles);
                        // Allow non-GET only if user has at least one write/action permission beyond view
                        var hasWritePerm = perms.Any(p =>
                            !p.EndsWith(":view", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("devices", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("organization", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("audit", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("billing", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("settings", StringComparison.OrdinalIgnoreCase) &&
                            !p.Equals("account", StringComparison.OrdinalIgnoreCase));
                        if (!hasWritePerm)
                        {
                            context.Result = new ForbidResult();
                            return;
                        }
                    }
                }
                if (isAdmin)
                {
                    return;
                }
```

---

#### 3.1.4 `Server/API/LoginController.cs` (`Me()`, Lines 215–297)
In `Server/API/LoginController.cs`, `Me()` (`[HttpGet("Me")]`) resolves the user's role, computes `allowedTabs`, and returns the current user profile JSON.
We update `Me()` to:
1. Resolve `role` via `Zepwire.Server.Auth.PermissionResolver.ResolveEffectiveRole(userResult.Value)` (line 221).
2. Map `"api-keys" || "api-keys:view"` and `"branding" || "branding:view"` to `tabSet.Add("organization")` instead of adding standalone `"api-keys"` and `"branding"` top-level tabs (lines 247, 253).
3. Remove `"branding"` and `"api-keys"` from the fallback `allowedTabs` list (lines 270–277).
4. Include `IsAdministrator = userResult.Value.IsAdministrator` in the anonymous object returned by `Ok(new { ... })` (lines 283–296).

**BEFORE (`Server/API/LoginController.cs`, lines 215–297)**:
```csharp
            var userResult = _dataService.GetUserByNameWithOrg(username);
            if (!userResult.IsSuccess || userResult.Value is null)
            {
                return Unauthorized();
            }

            var role = userResult.Value.UserOptions?.Role ?? (userResult.Value.IsServerAdmin ? "Server Administrator" : "IT Administrator");

            // Load custom roles for the user's organization so custom role permissions are resolved
            IEnumerable<(string Name, List<string> Permissions)>? customRoles = null;
            if (!string.IsNullOrWhiteSpace(userResult.Value.OrganizationID))
            {
                var orgRoles = await _dataService.GetCustomRolesAsync(userResult.Value.OrganizationID);
                customRoles = orgRoles.Select(r => (r.Name, r.Permissions));
            }

            var permissions = Zepwire.Server.Auth.PermissionResolver.ResolvePermissions(role, customRoles).ToList();

            // Map granular permissions to allowed navigation tabs
            var tabSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dashboard", "account" };
            foreach (var p in permissions)
            {
                if (p == "devices" || p.StartsWith("devices:")) { tabSet.Add("devices"); tabSet.Add("device-groups"); }
                if (p == "remote" || p.StartsWith("remote:")) tabSet.Add("remote-control");
                if (p == "scripts" || p.StartsWith("scripts:")) { tabSet.Add("scripts"); tabSet.Add("automation"); }
                if (p == "deployments" || p.StartsWith("deployments:")) tabSet.Add("deployments");
                if (p == "patch-management" || p.StartsWith("patch-management:")) tabSet.Add("patch-management");
                if (p == "users" || p.StartsWith("users:")) tabSet.Add("users");
                if (p == "roles" || p.StartsWith("roles:")) tabSet.Add("users");
                if (p == "organization" || p.StartsWith("organization:")) tabSet.Add("organization");
                if (p == "audit" || p.StartsWith("audit:")) tabSet.Add("audit");
                if (p == "billing" || p.StartsWith("billing:")) tabSet.Add("billing");
                if (p == "api-keys" || p.StartsWith("api-keys:")) tabSet.Add("api-keys");
                if (p == "webhooks" || p.StartsWith("webhooks:")) tabSet.Add("webhooks");
                if (p == "reports" || p.StartsWith("reports:")) tabSet.Add("reports");
                if (p == "compliance" || p.StartsWith("compliance:")) tabSet.Add("compliance");
                if (p == "alerts" || p.StartsWith("alerts:")) tabSet.Add("alerts");
                if (p == "settings" || p.StartsWith("settings:")) tabSet.Add("settings");
                if (p == "branding" || p.StartsWith("branding:")) tabSet.Add("branding");
                if (p == "server-admin" || p.StartsWith("server-admin:")) tabSet.Add("server-admin");
            }

            if (userResult.Value.IsServerAdmin)
            {
                tabSet.Add("server-admin");
            }
            if (userResult.Value.IsRootServerAdmin)
            {
                tabSet.Add("root-admin");
            }

            var allowedTabs = tabSet.Count > 2
                ? tabSet.ToList()
                : new List<string>
                {
                    "dashboard", "devices", "device-groups", "scripts", "deployments",
                    "patch-management", "users", "organization", "branding", "api-keys",
                    "webhooks", "reports", "compliance", "alerts", "audit", "billing",
                    "settings", "account"
                };

            var mfaEnforced = await _dataService.GetOrganizationMfaEnforcedAsync(userResult.Value.OrganizationID);
            var twoFactorEnabled = await _userManager.GetTwoFactorEnabledAsync(userResult.Value);
            var mfaSetupRequired = mfaEnforced && !twoFactorEnabled;

            return Ok(new
            {
                Id = userResult.Value.Id,
                UserName = userResult.Value.UserName,
                Email = userResult.Value.Email,
                OrganizationId = userResult.Value.OrganizationID,
                OrganizationName = userResult.Value.Organization?.OrganizationName ?? "Default Organization",
                IsServerAdmin = userResult.Value.IsServerAdmin,
                IsRootServerAdmin = userResult.Value.IsRootServerAdmin,
                Role = role,
                AllowedTabs = allowedTabs,
                Permissions = permissions,
                MfaEnforced = mfaEnforced,
                TwoFactorEnabled = twoFactorEnabled,
                MfaSetupRequired = mfaSetupRequired
            });
```

**AFTER (`Server/API/LoginController.cs`, lines 215–297)**:
```csharp
            var userResult = _dataService.GetUserByNameWithOrg(username);
            if (!userResult.IsSuccess || userResult.Value is null)
            {
                return Unauthorized();
            }

            var role = Zepwire.Server.Auth.PermissionResolver.ResolveEffectiveRole(userResult.Value);

            // Load custom roles for the user's organization so custom role permissions are resolved
            IEnumerable<(string Name, List<string> Permissions)>? customRoles = null;
            if (!string.IsNullOrWhiteSpace(userResult.Value.OrganizationID))
            {
                var orgRoles = await _dataService.GetCustomRolesAsync(userResult.Value.OrganizationID);
                customRoles = orgRoles.Select(r => (r.Name, r.Permissions));
            }

            var permissions = Zepwire.Server.Auth.PermissionResolver.ResolvePermissions(role, customRoles).ToList();

            // Map granular permissions to allowed navigation tabs
            var tabSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dashboard", "account" };
            foreach (var p in permissions)
            {
                if (p == "devices" || p.StartsWith("devices:")) { tabSet.Add("devices"); tabSet.Add("device-groups"); }
                if (p == "remote" || p.StartsWith("remote:")) tabSet.Add("remote-control");
                if (p == "scripts" || p.StartsWith("scripts:")) { tabSet.Add("scripts"); tabSet.Add("automation"); }
                if (p == "deployments" || p.StartsWith("deployments:")) tabSet.Add("deployments");
                if (p == "patch-management" || p.StartsWith("patch-management:")) tabSet.Add("patch-management");
                if (p == "users" || p.StartsWith("users:")) tabSet.Add("users");
                if (p == "roles" || p.StartsWith("roles:")) tabSet.Add("users");
                if (p == "organization" || p.StartsWith("organization:")) tabSet.Add("organization");
                if (p == "audit" || p.StartsWith("audit:")) tabSet.Add("audit");
                if (p == "billing" || p.StartsWith("billing:")) tabSet.Add("billing");
                if (p == "api-keys" || p.StartsWith("api-keys:")) tabSet.Add("organization");
                if (p == "webhooks" || p.StartsWith("webhooks:")) tabSet.Add("webhooks");
                if (p == "reports" || p.StartsWith("reports:")) tabSet.Add("reports");
                if (p == "compliance" || p.StartsWith("compliance:")) tabSet.Add("compliance");
                if (p == "alerts" || p.StartsWith("alerts:")) tabSet.Add("alerts");
                if (p == "settings" || p.StartsWith("settings:")) tabSet.Add("settings");
                if (p == "branding" || p.StartsWith("branding:")) tabSet.Add("organization");
                if (p == "server-admin" || p.StartsWith("server-admin:")) tabSet.Add("server-admin");
            }

            if (userResult.Value.IsServerAdmin)
            {
                tabSet.Add("server-admin");
            }
            if (userResult.Value.IsRootServerAdmin)
            {
                tabSet.Add("root-admin");
            }

            var allowedTabs = tabSet.Count > 2
                ? tabSet.ToList()
                : new List<string>
                {
                    "dashboard", "devices", "device-groups", "scripts", "deployments",
                    "patch-management", "users", "organization",
                    "webhooks", "reports", "compliance", "alerts", "audit", "billing",
                    "settings", "account"
                };

            var mfaEnforced = await _dataService.GetOrganizationMfaEnforcedAsync(userResult.Value.OrganizationID);
            var twoFactorEnabled = await _userManager.GetTwoFactorEnabledAsync(userResult.Value);
            var mfaSetupRequired = mfaEnforced && !twoFactorEnabled;

            return Ok(new
            {
                Id = userResult.Value.Id,
                UserName = userResult.Value.UserName,
                Email = userResult.Value.Email,
                OrganizationId = userResult.Value.OrganizationID,
                OrganizationName = userResult.Value.Organization?.OrganizationName ?? "Default Organization",
                IsAdministrator = userResult.Value.IsAdministrator,
                IsServerAdmin = userResult.Value.IsServerAdmin,
                IsRootServerAdmin = userResult.Value.IsRootServerAdmin,
                Role = role,
                AllowedTabs = allowedTabs,
                Permissions = permissions,
                MfaEnforced = mfaEnforced,
                TwoFactorEnabled = twoFactorEnabled,
                MfaSetupRequired = mfaSetupRequired
            });
```

---

### 3.2 Phase 2 — Backend Controllers & Data Layer (`BrandingController.cs`, `ApiKeysController.cs`, `IUserDataService.cs`, `DataService.cs`)

#### 3.2.1 `Server/API/BrandingController.cs` (Lines 1–103)
Key requirements for `BrandingController.cs`:
1. Preserve `[HttpGet]` (`Get`) with `[AllowAnonymous]` for initial login-page / public shell branding, while preventing unauthenticated callers from probing arbitrary organizations via `X-OrganizationId`. When authenticated, if `X-OrganizationId` differs from `user.OrganizationID`, allow it only if `user.IsServerAdmin || user.IsRootServerAdmin` or if the user is an Organization Admin (`PermissionResolver.IsOrganizationAdmin(user)`) of the parent organization (`_dataService.GetOrganizationById(requestedOrgId)` check).
2. Add authenticated `[HttpGet("organization")]` with `[Authorize]` and `[RequiresPermission("branding:view")]` for the Organization Settings Branding management tab, enforcing `AuthorizeOrganizationBrandingAdminAsync(organizationId)`.
3. Enforce `[Authorize]` and `[RequiresPermission("branding:view")]` on `[HttpPost]` (`Post`) and `[HttpPost("reset")]` (`Reset`), using `AuthorizeOrganizationBrandingAdminAsync(organizationId)` to verify `PermissionResolver.IsOrganizationAdmin(user)` and parent-organization ownership when `X-OrganizationId` or `organizationId` targets a child organization.
4. Preserve the exact existing file extension validation in `Post` (`ext == ".svg"` and `var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };` at `BrandingController.cs:66-74`). Do **not** reference any non-existent `FileUploadSecurity.AllowedBrandingIconExtensions`.

**BEFORE (`Server/API/BrandingController.cs`, lines 1–103)**:
```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Zepwire.Server.API
{
    [Route("api/[controller]")]
    [ApiController]
    public class BrandingController : ControllerBase
    {
        private readonly IDataService _dataService;

        public BrandingController(IDataService dataService)
        {
            _dataService = dataService;
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<BrandingInfo>> Get([FromQuery] string? organizationId = null)
        {
            if (string.IsNullOrWhiteSpace(organizationId) && User.Identity?.IsAuthenticated == true)
            {
                var userResult = _dataService.GetUserByNameWithOrg(User.Identity.Name!);
                if (userResult.IsSuccess)
                {
                    if (userResult.Value.IsServerAdmin && HttpContext.Request.Headers.TryGetValue("X-OrganizationId", out var requestedOrgId) && !string.IsNullOrWhiteSpace(requestedOrgId))
                    {
                        organizationId = requestedOrgId;
                    }
                    else
                    {
                        organizationId = userResult.Value.OrganizationID;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(organizationId))
            {
                var defaultOrg = await _dataService.GetDefaultOrganization();
                organizationId = defaultOrg.IsSuccess ? defaultOrg.Value.ID : string.Empty;
            }

            var result = await _dataService.GetBrandingInfo(organizationId);
            return Ok(result);
        }

        [HttpPost]
        [Authorize]
        [RequestSizeLimit(2_097_152)] // Max 2 MB branding icon upload
        public async Task<IActionResult> Post([FromForm] string? productName, [FromForm] string? primaryColor, [FromForm] string? secondaryColor, [FromForm] IFormFile? icon)
        {
            if (User.Identity?.IsAuthenticated != true) return Unauthorized();
            var userResult = _dataService.GetUserByNameWithOrg(User.Identity.Name!);
            if (!userResult.IsSuccess) return Unauthorized();

            if (!userResult.Value.IsAdministrator && !userResult.Value.IsServerAdmin)
            {
                return Forbid();
            }

            var targetOrgId = userResult.Value.OrganizationID;
            if (userResult.Value.IsServerAdmin && HttpContext.Request.Headers.TryGetValue("X-OrganizationId", out var requestedOrgId) && !string.IsNullOrWhiteSpace(requestedOrgId))
            {
                targetOrgId = requestedOrgId!;
            }

            byte[]? iconBytes = null;
            if (icon != null && icon.Length > 0)
            {
                if (icon.Length > 2 * 1024 * 1024)
                {
                    return BadRequest("Icon file size must not exceed 2 MB.");
                }
                var ext = Path.GetExtension(icon.FileName).ToLowerInvariant();
                if (ext == ".svg")
                {
                    return BadRequest("SVG is not supported for branding icons (XSS risk).");
                }
                var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };
                if (!allowedImageExts.Contains(ext))
                {
                    return BadRequest("Only PNG, JPEG, ICO, GIF, or WEBP images are allowed (SVG is not supported for security reasons).");
                }

                var magicCheck = await FileUploadSecurity.ValidateImageUploadAsync(icon, 2 * 1024 * 1024);
                if (!magicCheck.IsValid)
                {
                    return BadRequest(magicCheck.Error);
                }

                using var ms = new MemoryStream();
                await icon.CopyToAsync(ms);
                iconBytes = ms.ToArray();
            }

            var updateResult = await _dataService.UpdateBrandingInfo(targetOrgId, productName ?? "", iconBytes, primaryColor, secondaryColor);
            if (!updateResult.IsSuccess)
            {
                return BadRequest(updateResult.Reason);
            }

            return Ok(updateResult.Value);
        }

        [HttpPost("reset")]
        [Authorize]
        public async Task<IActionResult> Reset()
        {
            if (User.Identity?.IsAuthenticated != true) return Unauthorized();
            var userResult = _dataService.GetUserByNameWithOrg(User.Identity.Name!);
            if (!userResult.IsSuccess) return Unauthorized();

            if (!userResult.Value.IsAdministrator && !userResult.Value.IsServerAdmin)
            {
                return Forbid();
            }

            var targetOrgId = userResult.Value.OrganizationID;
            if (userResult.Value.IsServerAdmin && HttpContext.Request.Headers.TryGetValue("X-OrganizationId", out var requestedOrgId) && !string.IsNullOrWhiteSpace(requestedOrgId))
            {
                targetOrgId = requestedOrgId!;
            }

            var resetResult = await _dataService.ResetBrandingInfo(targetOrgId);
            if (!resetResult.IsSuccess)
            {
                return BadRequest(resetResult.Reason);
            }

            return Ok(resetResult.Value);
        }
    }
}
```

**AFTER (`Server/API/BrandingController.cs`)**:
```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Entities;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Zepwire.Server.API
{
    [Route("api/[controller]")]
    [ApiController]
    public class BrandingController : ControllerBase
    {
        private readonly IDataService _dataService;

        public BrandingController(IDataService dataService)
        {
            _dataService = dataService;
        }

        /// <summary>
        /// Public/shell branding endpoint used by the login screen and initial app shell.
        /// When authenticated, resolves the caller's organization (or an authorized child/server-admin org).
        /// </summary>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<BrandingInfo>> Get([FromQuery] string? organizationId = null)
        {
            string? resolvedOrgId = organizationId;

            if (User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(User.Identity.Name))
            {
                var userResult = _dataService.GetUserByNameWithOrg(User.Identity.Name);
                if (userResult.IsSuccess && userResult.Value is not null)
                {
                    var user = userResult.Value;
                    var requestedOrgId = !string.IsNullOrWhiteSpace(organizationId)
                        ? organizationId.Trim()
                        : (HttpContext.Request.Headers.TryGetValue("X-OrganizationId", out var headerOrg) && !string.IsNullOrWhiteSpace(headerOrg)
                            ? headerOrg.ToString().Trim()
                            : null);

                    if (!string.IsNullOrWhiteSpace(requestedOrgId) &&
                        !string.Equals(requestedOrgId, user.OrganizationID, StringComparison.Ordinal))
                    {
                        if (user.IsServerAdmin || user.IsRootServerAdmin)
                        {
                            resolvedOrgId = requestedOrgId;
                        }
                        else if (PermissionResolver.IsOrganizationAdmin(user))
                        {
                            var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
                            if (targetOrgResult.IsSuccess &&
                                !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) &&
                                targetOrgResult.Value.ParentOrganizationId == user.OrganizationID)
                            {
                                resolvedOrgId = requestedOrgId;
                            }
                            else
                            {
                                return Forbid();
                            }
                        }
                        else
                        {
                            return Forbid();
                        }
                    }
                    else
                    {
                        resolvedOrgId = user.OrganizationID;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(resolvedOrgId))
            {
                var defaultOrg = await _dataService.GetDefaultOrganization();
                resolvedOrgId = defaultOrg.IsSuccess ? defaultOrg.Value.ID : string.Empty;
            }

            var result = await _dataService.GetBrandingInfo(resolvedOrgId);
            return Ok(result);
        }

        /// <summary>
        /// Authenticated Organization Settings endpoint for viewing/editing Branding inside OrganizationView.
        /// Strictly requires Organization Admin status and branding:view permission.
        /// </summary>
        [HttpGet("organization")]
        [Authorize]
        [RequiresPermission("branding:view")]
        public async Task<ActionResult<BrandingInfo>> GetOrganizationBranding([FromQuery] string? organizationId = null)
        {
            var authResult = await AuthorizeOrganizationBrandingAdminAsync(organizationId);
            if (!authResult.IsSuccess)
            {
                return authResult.Reason == "Unauthorized" ? Unauthorized() : Forbid();
            }

            var result = await _dataService.GetBrandingInfo(authResult.Value);
            return Ok(result);
        }

        [HttpPost]
        [Authorize]
        [RequiresPermission("branding:view")]
        [RequestSizeLimit(2_097_152)] // Max 2 MB branding icon upload
        public async Task<IActionResult> Post(
            [FromForm] string? productName,
            [FromForm] string? primaryColor,
            [FromForm] string? secondaryColor,
            [FromForm] IFormFile? icon,
            [FromForm] string? organizationId = null)
        {
            var authResult = await AuthorizeOrganizationBrandingAdminAsync(organizationId);
            if (!authResult.IsSuccess)
            {
                return authResult.Reason == "Unauthorized" ? Unauthorized() : Forbid();
            }

            var targetOrgId = authResult.Value;

            byte[]? iconBytes = null;
            if (icon != null && icon.Length > 0)
            {
                if (icon.Length > 2 * 1024 * 1024)
                {
                    return BadRequest("Icon file size must not exceed 2 MB.");
                }
                var ext = Path.GetExtension(icon.FileName).ToLowerInvariant();
                if (ext == ".svg")
                {
                    return BadRequest("SVG is not supported for branding icons (XSS risk).");
                }
                var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };
                if (!allowedImageExts.Contains(ext))
                {
                    return BadRequest("Only PNG, JPEG, ICO, GIF, or WEBP images are allowed (SVG is not supported for security reasons).");
                }

                var magicCheck = await FileUploadSecurity.ValidateImageUploadAsync(icon, 2 * 1024 * 1024);
                if (!magicCheck.IsValid)
                {
                    return BadRequest(magicCheck.Error);
                }

                using var ms = new MemoryStream();
                await icon.CopyToAsync(ms);
                iconBytes = ms.ToArray();
            }

            var updateResult = await _dataService.UpdateBrandingInfo(targetOrgId, productName ?? "", iconBytes, primaryColor, secondaryColor);
            if (!updateResult.IsSuccess)
            {
                return BadRequest(updateResult.Reason);
            }

            return Ok(updateResult.Value);
        }

        [HttpPost("reset")]
        [Authorize]
        [RequiresPermission("branding:view")]
        public async Task<IActionResult> Reset([FromQuery] string? organizationId = null)
        {
            var authResult = await AuthorizeOrganizationBrandingAdminAsync(organizationId);
            if (!authResult.IsSuccess)
            {
                return authResult.Reason == "Unauthorized" ? Unauthorized() : Forbid();
            }

            var targetOrgId = authResult.Value;

            var resetResult = await _dataService.ResetBrandingInfo(targetOrgId);
            if (!resetResult.IsSuccess)
            {
                return BadRequest(resetResult.Reason);
            }

            return Ok(resetResult.Value);
        }

        private async Task<Result<string>> AuthorizeOrganizationBrandingAdminAsync(string? explicitOrgId = null)
        {
            if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
            {
                return Result.Fail<string>("Unauthorized");
            }

            var userResult = _dataService.GetUserByNameWithOrg(User.Identity.Name);
            if (!userResult.IsSuccess || userResult.Value is null)
            {
                return Result.Fail<string>("Unauthorized");
            }

            var user = userResult.Value;
            if (!PermissionResolver.IsOrganizationAdmin(user))
            {
                return Result.Fail<string>("Forbidden");
            }

            var targetOrgId = user.OrganizationID;
            var requestedOrgId = !string.IsNullOrWhiteSpace(explicitOrgId)
                ? explicitOrgId.Trim()
                : (HttpContext.Request.Headers.TryGetValue("X-OrganizationId", out var headerOrg) && !string.IsNullOrWhiteSpace(headerOrg)
                    ? headerOrg.ToString().Trim()
                    : null);

            if (!string.IsNullOrWhiteSpace(requestedOrgId) &&
                !string.Equals(requestedOrgId, user.OrganizationID, StringComparison.Ordinal))
            {
                if (user.IsServerAdmin || user.IsRootServerAdmin)
                {
                    targetOrgId = requestedOrgId;
                }
                else
                {
                    var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
                    if (!targetOrgResult.IsSuccess ||
                        string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) ||
                        targetOrgResult.Value.ParentOrganizationId != user.OrganizationID)
                    {
                        return Result.Fail<string>("Forbidden");
                    }
                    targetOrgId = requestedOrgId;
                }
            }

            if (string.IsNullOrWhiteSpace(targetOrgId))
            {
                return Result.Fail<string>("Forbidden");
            }

            return Result.Ok(targetOrgId);
        }
    }
}
```

---

#### 3.2.2 `Server/API/ApiKeysController.cs` (Lines 1–103)
Key requirements for `ApiKeysController.cs`:
1. Add `[RequiresPermission("api-keys:view")]` on `GetAll`, `[RequiresPermission("api-keys:create")]` on `Create` and `Rename`, and `[RequiresPermission("api-keys:delete")]` on `Delete`.
2. Preserve existing route parameter names `{keyId}` (`[HttpPut("{keyId}/rename")]`, `[HttpDelete("{keyId}")]`).
3. Add `ResolveTargetOrganizationIdAsync()` which verifies `PermissionResolver.IsOrganizationAdmin(user)` and validates any cross-organization `X-OrganizationId` header using `_dataService.GetOrganizationById(requestedOrgId)` (`targetOrgResult.IsSuccess && !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) && targetOrgResult.Value.ParentOrganizationId == user.OrganizationID`).
4. Pass `targetOrgResult.Value` (`targetOrganizationId`) to `_dataService.GetAllApiTokens`, `_dataService.CreateApiToken`, `_dataService.RenameApiToken`, and `_dataService.DeleteApiToken`.

**BEFORE (`Server/API/ApiKeysController.cs`, lines 1–103)**:
```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Services;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Zepwire.Server.API
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ApiKeysController : ControllerBase
    {
        private readonly IDataService _dataService;

        public ApiKeysController(IDataService dataService)
        {
            _dataService = dataService;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.Identity?.Name;
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();

            var keys = await _dataService.GetAllApiTokens(userId);
            return Ok(keys.Select(k => new
            {
                id = k.ID,
                name = k.Name,
                keyPrefix = !string.IsNullOrEmpty(k.Secret) && k.Secret.Length >= 8 ? k.Secret.Substring(0, 8) + "..." : "********",
                createdAt = k.LastUsed ?? System.DateTimeOffset.UtcNow,
                lastUsedAt = k.LastUsed
            }));
        }

        public class CreateKeyRequest
        {
            public string Name { get; set; } = string.Empty;
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateKeyRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.Identity?.Name;
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();

            var (rawSecret, result) = await _dataService.CreateApiToken(
                userId, 
                request.Name, 
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");

            if (!result.IsSuccess)
                return BadRequest(result.Reason);

            return Ok(new
            {
                id = result.Value.ID,
                name = result.Value.Name,
                secret = rawSecret, // Returned only once upon creation
                createdAt = System.DateTimeOffset.UtcNow
            });
        }

        public class RenameKeyRequest
        {
            public string Name { get; set; } = string.Empty;
        }

        [HttpPut("{keyId}/rename")]
        public async Task<IActionResult> Rename(string keyId, [FromBody] RenameKeyRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.Identity?.Name;
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();

            var result = await _dataService.RenameApiToken(
                userId, 
                keyId, 
                request.Name, 
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");

            if (!result.IsSuccess)
                return BadRequest(result.Reason);

            return Ok();
        }

        [HttpDelete("{keyId}")]
        public async Task<IActionResult> Delete(string keyId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.Identity?.Name;
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();

            var result = await _dataService.DeleteApiToken(
                userId, 
                keyId, 
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");

            if (!result.IsSuccess)
                return BadRequest(result.Reason);

            return Ok();
        }
    }
}
```

**AFTER (`Server/API/ApiKeysController.cs`)**:
```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;
using Zepwire.Shared;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Zepwire.Server.API
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ApiKeysController : ControllerBase
    {
        private readonly IDataService _dataService;

        public ApiKeysController(IDataService dataService)
        {
            _dataService = dataService;
        }

        [HttpGet]
        [RequiresPermission("api-keys:view")]
        public async Task<IActionResult> GetAll([FromQuery] string? organizationId = null)
        {
            var (userKey, targetOrgResult) = await ResolveTargetOrganizationIdAsync(organizationId);
            if (string.IsNullOrEmpty(userKey))
                return Unauthorized();
            if (!targetOrgResult.IsSuccess)
                return targetOrgResult.Reason == "Unauthorized" ? Unauthorized() : Forbid();

            var keys = await _dataService.GetAllApiTokens(userKey, targetOrgResult.Value);
            return Ok(keys.Select(k => new
            {
                id = k.ID,
                name = k.Name,
                organizationId = k.OrganizationID,
                keyPrefix = !string.IsNullOrEmpty(k.Secret) && k.Secret.Length >= 8 ? k.Secret.Substring(0, 8) + "..." : "********",
                createdAt = k.LastUsed ?? System.DateTimeOffset.UtcNow,
                lastUsedAt = k.LastUsed
            }));
        }

        public class CreateKeyRequest
        {
            public string Name { get; set; } = string.Empty;
        }

        [HttpPost]
        [RequiresPermission("api-keys:create")]
        public async Task<IActionResult> Create([FromBody] CreateKeyRequest request, [FromQuery] string? organizationId = null)
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Name))
                return BadRequest("API key name is required.");

            var (userKey, targetOrgResult) = await ResolveTargetOrganizationIdAsync(organizationId);
            if (string.IsNullOrEmpty(userKey))
                return Unauthorized();
            if (!targetOrgResult.IsSuccess)
                return targetOrgResult.Reason == "Unauthorized" ? Unauthorized() : Forbid();

            var (rawSecret, result) = await _dataService.CreateApiToken(
                userKey,
                request.Name.Trim(),
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                targetOrgResult.Value);

            if (!result.IsSuccess)
                return BadRequest(result.Reason);

            return Ok(new
            {
                id = result.Value.ID,
                name = result.Value.Name,
                organizationId = result.Value.OrganizationID,
                secret = rawSecret, // Returned only once upon creation
                createdAt = System.DateTimeOffset.UtcNow
            });
        }

        public class RenameKeyRequest
        {
            public string Name { get; set; } = string.Empty;
        }

        [HttpPut("{keyId}/rename")]
        [RequiresPermission("api-keys:create")]
        public async Task<IActionResult> Rename(string keyId, [FromBody] RenameKeyRequest request, [FromQuery] string? organizationId = null)
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Name))
                return BadRequest("API key name is required.");

            var (userKey, targetOrgResult) = await ResolveTargetOrganizationIdAsync(organizationId);
            if (string.IsNullOrEmpty(userKey))
                return Unauthorized();
            if (!targetOrgResult.IsSuccess)
                return targetOrgResult.Reason == "Unauthorized" ? Unauthorized() : Forbid();

            var result = await _dataService.RenameApiToken(
                userKey,
                keyId,
                request.Name.Trim(),
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                targetOrgResult.Value);

            if (!result.IsSuccess)
                return BadRequest(result.Reason);

            return Ok();
        }

        [HttpDelete("{keyId}")]
        [RequiresPermission("api-keys:delete")]
        public async Task<IActionResult> Delete(string keyId, [FromQuery] string? organizationId = null)
        {
            var (userKey, targetOrgResult) = await ResolveTargetOrganizationIdAsync(organizationId);
            if (string.IsNullOrEmpty(userKey))
                return Unauthorized();
            if (!targetOrgResult.IsSuccess)
                return targetOrgResult.Reason == "Unauthorized" ? Unauthorized() : Forbid();

            var result = await _dataService.DeleteApiToken(
                userKey,
                keyId,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                targetOrgResult.Value);

            if (!result.IsSuccess)
                return BadRequest(result.Reason);

            return Ok();
        }

        private async Task<(string? UserKey, Result<string> TargetOrg)> ResolveTargetOrganizationIdAsync(string? explicitOrgId = null)
        {
            var userName = User.Identity?.Name;
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? userName;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return (null, Result.Fail<string>("Unauthorized"));
            }

            var lookupKey = !string.IsNullOrWhiteSpace(userName) ? userName : userId;
            var userResult = _dataService.GetUserByNameWithOrg(lookupKey);
            if (!userResult.IsSuccess || userResult.Value is null)
            {
                return (userId, Result.Fail<string>("Unauthorized"));
            }

            var user = userResult.Value;
            if (!PermissionResolver.IsOrganizationAdmin(user))
            {
                return (user.UserName ?? userId, Result.Fail<string>("Forbidden"));
            }

            var targetOrgId = user.OrganizationID;
            var requestedOrgId = !string.IsNullOrWhiteSpace(explicitOrgId)
                ? explicitOrgId.Trim()
                : (HttpContext.Request.Headers.TryGetValue("X-OrganizationId", out var headerOrg) && !string.IsNullOrWhiteSpace(headerOrg)
                    ? headerOrg.ToString().Trim()
                    : null);

            if (!string.IsNullOrWhiteSpace(requestedOrgId) &&
                !string.Equals(requestedOrgId, user.OrganizationID, StringComparison.Ordinal))
            {
                if (user.IsServerAdmin || user.IsRootServerAdmin)
                {
                    targetOrgId = requestedOrgId;
                }
                else
                {
                    var targetOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
                    if (!targetOrgResult.IsSuccess ||
                        string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) ||
                        targetOrgResult.Value.ParentOrganizationId != user.OrganizationID)
                    {
                        return (user.UserName ?? userId, Result.Fail<string>("Forbidden"));
                    }
                    targetOrgId = requestedOrgId;
                }
            }

            if (string.IsNullOrWhiteSpace(targetOrgId))
            {
                return (user.UserName ?? userId, Result.Fail<string>("Forbidden"));
            }

            return (user.UserName ?? userId, Result.Ok(targetOrgId));
        }
    }
}
```

---

#### 3.2.3 `Server/Services/Domain/IUserDataService.cs` (Lines 30–38)
Add optional `string? targetOrganizationId = null` default parameter to `CreateApiToken`, `DeleteApiToken`, `GetAllApiTokens`, and `RenameApiToken` so existing callers with 1–4 arguments continue to compile without change, while `ApiKeysController` can pass the validated `targetOrganizationId`. Note that `RenameApiToken` already returns `Task<Result>`.

**BEFORE (`Server/Services/Domain/IUserDataService.cs`, lines 30–38)**:
```csharp
        Task<ApiToken?> GetApiToken(string apiToken);
        Task UpdateApiTokenLastUsed(string tokenId);
        Task<(string RawSecret, Result<ApiToken> Result)> CreateApiToken(string userName, string tokenName, string remoteIp);
        Task<Result> DeleteApiToken(string userName, string tokenId, string remoteIp);
        Task<IEnumerable<ApiToken>> GetAllApiTokens(string userId);
        Task<bool> ValidateApiToken(string keyId, string apiSecret, string requestPath, string remoteIp);
        Task<Result> RenameApiToken(string userName, string tokenId, string newTokenName, string remoteIp);
        Task<Result<ZepwireUser>> ResetPassword(string userName, string tempPassword);
    }
}
```

**AFTER (`Server/Services/Domain/IUserDataService.cs`, lines 30–38)**:
```csharp
        Task<ApiToken?> GetApiToken(string apiToken);
        Task UpdateApiTokenLastUsed(string tokenId);
        Task<(string RawSecret, Result<ApiToken> Result)> CreateApiToken(string userName, string tokenName, string remoteIp, string? targetOrganizationId = null);
        Task<Result> DeleteApiToken(string userName, string tokenId, string remoteIp, string? targetOrganizationId = null);
        Task<IEnumerable<ApiToken>> GetAllApiTokens(string userId, string? targetOrganizationId = null);
        Task<bool> ValidateApiToken(string keyId, string apiSecret, string requestPath, string remoteIp);
        Task<Result> RenameApiToken(string userName, string tokenId, string newTokenName, string remoteIp, string? targetOrganizationId = null);
        Task<Result<ZepwireUser>> ResetPassword(string userName, string tempPassword);
    }
}
```

---

#### 3.2.4 `Server/Services/DataService.cs` (Lines 666–686, 780–803, 1121–1137, 2053–2075, 2249–2275)
Key fixes in `Server/Services/DataService.cs`:
1. **No hallucinated `InputValidation.SanitizeString`**: Use `.Trim()` and explicit length checks (`<= 100` for `tokenName`, `<= 25` for `Product`, `<= 7` for `PrimaryColor` and `SecondaryColor` matching `[StringLength(7)]` in `Shared/Entities/BrandingInfo.cs:26-30`).
2. **User Lookup**: Match by `x => x.Id == userName || x.UserName == userName` (and `x => x.Id == userId || x.UserName == userId` in `GetAllApiTokens`) so callers passing either `ClaimTypes.NameIdentifier` (`Id`) or `User.Identity.Name` (`UserName`) always resolve the user record.
3. **Unified Admin Check & Child-Org Validation**: Use `PermissionResolver.IsOrganizationAdmin(user)` and validate any cross-organization `targetOrganizationId` via `dbContext.Organizations` (`targetOrg.ParentOrganizationId == user.OrganizationID` unless `user.IsServerAdmin || user.IsRootServerAdmin`).
4. **Strict Organization Scoping on All Token Queries**:
   - `GetAllApiTokens`: `.Where(x => x.OrganizationID == effectiveOrgId)`
   - `CreateApiToken`: `OrganizationID = effectiveOrgId`
   - `RenameApiToken`: `.FirstOrDefaultAsync(x => x.ID == tokenId && x.OrganizationID == effectiveOrgId)`
   - `DeleteApiToken`: `.FirstOrDefaultAsync(x => x.ID == tokenId && x.OrganizationID == effectiveOrgId)`

**BEFORE (`Server/Services/DataService.cs`, lines 666–686 — `CreateApiToken`)**:
```csharp
        public async Task<(string RawSecret, Result<ApiToken> Result)> CreateApiToken(string userName, string tokenName, string remoteIp)
        {
            using var dbContext = GetDbContext();

            var user = await dbContext.Users.FirstOrDefaultAsync(x => x.UserName == userName);
            if (user?.IsAdministrator != true)
            {
                return (string.Empty, Result.Fail<ApiToken>("Unauthorized."));
            }

            var secret = PasswordGenerator.GeneratePassword(36);
            var secretHash = new PasswordHasher<ZepwireUser>().HashPassword(null!, secret);

            var newToken = new ApiToken()
            {
                Name = tokenName,
                OrganizationID = user.OrganizationID,
                Secret = secretHash
            };
            dbContext.ApiTokens.Add(newToken);
            await dbContext.SaveChangesAsync();

            _logger.LogInformation("API token {tokenName} created by {userName} from {remoteIp}.", tokenName, userName, remoteIp);
            return (secret, Result.Ok(newToken));
        }
```

**AFTER (`Server/Services/DataService.cs`, lines 666–686 — `CreateApiToken`)**:
```csharp
        public async Task<(string RawSecret, Result<ApiToken> Result)> CreateApiToken(string userName, string tokenName, string remoteIp, string? targetOrganizationId = null)
        {
            using var dbContext = GetDbContext();

            var user = await dbContext.Users.FirstOrDefaultAsync(x => x.Id == userName || x.UserName == userName);
            if (!Zepwire.Server.Auth.PermissionResolver.IsOrganizationAdmin(user))
            {
                return (string.Empty, Result.Fail<ApiToken>("Unauthorized."));
            }

            var cleanName = (tokenName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanName) || cleanName.Length > 100)
            {
                return (string.Empty, Result.Fail<ApiToken>("Token name must be between 1 and 100 characters."));
            }

            var effectiveOrgId = user!.OrganizationID;
            if (!string.IsNullOrWhiteSpace(targetOrganizationId) &&
                !string.Equals(targetOrganizationId.Trim(), user.OrganizationID, StringComparison.Ordinal))
            {
                var requestedOrgId = targetOrganizationId.Trim();
                if (user.IsServerAdmin || user.IsRootServerAdmin)
                {
                    effectiveOrgId = requestedOrgId;
                }
                else
                {
                    var targetOrg = await dbContext.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.ID == requestedOrgId);
                    if (targetOrg is null || string.IsNullOrEmpty(targetOrg.ParentOrganizationId) || targetOrg.ParentOrganizationId != user.OrganizationID)
                    {
                        return (string.Empty, Result.Fail<ApiToken>("Forbidden: target organization is outside your scope."));
                    }
                    effectiveOrgId = requestedOrgId;
                }
            }

            var secret = PasswordGenerator.GeneratePassword(36);
            var secretHash = new PasswordHasher<ZepwireUser>().HashPassword(null!, secret);

            var newToken = new ApiToken()
            {
                Name = cleanName,
                OrganizationID = effectiveOrgId,
                Secret = secretHash
            };
            dbContext.ApiTokens.Add(newToken);
            await dbContext.SaveChangesAsync();

            _logger.LogInformation("API token {tokenName} created by {userName} for org {orgId} from {remoteIp}.", cleanName, userName, effectiveOrgId, remoteIp);
            return (secret, Result.Ok(newToken));
        }
```

**BEFORE (`Server/Services/DataService.cs`, lines 780–803 — `DeleteApiToken`)**:
```csharp
        public async Task<Result> DeleteApiToken(string userName, string tokenId, string remoteIp)
        {
            using var dbContext = GetDbContext();

            var user = await dbContext.Users
                .FirstOrDefaultAsync(x => x.UserName == userName);

            if (user?.IsAdministrator != true)
            {
                return Result.Fail("Unauthorized.");
            }

            var token = await dbContext.ApiTokens
                .FirstOrDefaultAsync(x => x.ID == tokenId);

            if (token is null)
            {
                return Result.Fail("Token ID not found.");
            }

            dbContext.ApiTokens.Remove(token);
            await dbContext.SaveChangesAsync();
            _logger.LogInformation("API token {tokenId} deleted by {userName} from {remoteIp}.", tokenId, userName, remoteIp);
            return Result.Ok();
        }
```

**AFTER (`Server/Services/DataService.cs`, lines 780–803 — `DeleteApiToken`)**:
```csharp
        public async Task<Result> DeleteApiToken(string userName, string tokenId, string remoteIp, string? targetOrganizationId = null)
        {
            using var dbContext = GetDbContext();

            var user = await dbContext.Users
                .FirstOrDefaultAsync(x => x.Id == userName || x.UserName == userName);

            if (!Zepwire.Server.Auth.PermissionResolver.IsOrganizationAdmin(user))
            {
                return Result.Fail("Unauthorized.");
            }

            var effectiveOrgId = user!.OrganizationID;
            if (!string.IsNullOrWhiteSpace(targetOrganizationId) &&
                !string.Equals(targetOrganizationId.Trim(), user.OrganizationID, StringComparison.Ordinal))
            {
                var requestedOrgId = targetOrganizationId.Trim();
                if (user.IsServerAdmin || user.IsRootServerAdmin)
                {
                    effectiveOrgId = requestedOrgId;
                }
                else
                {
                    var targetOrg = await dbContext.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.ID == requestedOrgId);
                    if (targetOrg is null || string.IsNullOrEmpty(targetOrg.ParentOrganizationId) || targetOrg.ParentOrganizationId != user.OrganizationID)
                    {
                        return Result.Fail("Forbidden: target organization is outside your scope.");
                    }
                    effectiveOrgId = requestedOrgId;
                }
            }

            var token = await dbContext.ApiTokens
                .FirstOrDefaultAsync(x => x.ID == tokenId && x.OrganizationID == effectiveOrgId);

            if (token is null)
            {
                return Result.Fail("Token ID not found in target organization.");
            }

            dbContext.ApiTokens.Remove(token);
            await dbContext.SaveChangesAsync();
            _logger.LogInformation("API token {tokenId} deleted by {userName} for org {orgId} from {remoteIp}.", tokenId, userName, effectiveOrgId, remoteIp);
            return Result.Ok();
        }
```

**BEFORE (`Server/Services/DataService.cs`, lines 1121–1137 — `GetAllApiTokens`)**:
```csharp
        public async Task<IEnumerable<ApiToken>> GetAllApiTokens(string userId)
        {
            using var dbContext = GetDbContext();

            var user = await dbContext.Users
                .FirstOrDefaultAsync(x => x.Id == userId);

            if (user?.IsAdministrator != true)
            {
                return Array.Empty<ApiToken>();
            }

            return await dbContext.ApiTokens
                .OrderByDescending(x => x.LastUsed)
                .ToListAsync();
        }
```

**AFTER (`Server/Services/DataService.cs`, lines 1121–1137 — `GetAllApiTokens`)**:
```csharp
        public async Task<IEnumerable<ApiToken>> GetAllApiTokens(string userId, string? targetOrganizationId = null)
        {
            using var dbContext = GetDbContext();

            var user = await dbContext.Users
                .FirstOrDefaultAsync(x => x.Id == userId || x.UserName == userId);

            if (!Zepwire.Server.Auth.PermissionResolver.IsOrganizationAdmin(user))
            {
                return Array.Empty<ApiToken>();
            }

            var effectiveOrgId = user!.OrganizationID;
            if (!string.IsNullOrWhiteSpace(targetOrganizationId) &&
                !string.Equals(targetOrganizationId.Trim(), user.OrganizationID, StringComparison.Ordinal))
            {
                var requestedOrgId = targetOrganizationId.Trim();
                if (user.IsServerAdmin || user.IsRootServerAdmin)
                {
                    effectiveOrgId = requestedOrgId;
                }
                else
                {
                    var targetOrg = await dbContext.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.ID == requestedOrgId);
                    if (targetOrg is null || string.IsNullOrEmpty(targetOrg.ParentOrganizationId) || targetOrg.ParentOrganizationId != user.OrganizationID)
                    {
                        return Array.Empty<ApiToken>();
                    }
                    effectiveOrgId = requestedOrgId;
                }
            }

            return await dbContext.ApiTokens
                .Where(x => x.OrganizationID == effectiveOrgId)
                .OrderByDescending(x => x.LastUsed)
                .ToListAsync();
        }
```

**BEFORE (`Server/Services/DataService.cs`, lines 2053–2075 — `RenameApiToken`)**:
```csharp
        public async Task<Result> RenameApiToken(string userName, string tokenId, string newTokenName, string remoteIp)
        {
            using var dbContext = GetDbContext();

            var user = await dbContext.Users
                .FirstOrDefaultAsync(x => x.UserName == userName);

            if (user?.IsAdministrator != true)
            {
                return Result.Fail<ApiToken>("Unauthorized.");
            }

            var token = await dbContext.ApiTokens
                .FirstOrDefaultAsync(x => x.ID == tokenId);

            if (token is null)
            {
                return Result.Fail("Token ID not found.");
            }

            token.Name = InputValidation.SanitizeInput(newTokenName);
            await dbContext.SaveChangesAsync();
            _logger.LogInformation("API token {tokenId} renamed to {newTokenName} by {userName} from {remoteIp}.", tokenId, newTokenName, userName, remoteIp);
            return Result.Ok();
        }
```

**AFTER (`Server/Services/DataService.cs`, lines 2053–2075 — `RenameApiToken`)**:
```csharp
        public async Task<Result> RenameApiToken(string userName, string tokenId, string newTokenName, string remoteIp, string? targetOrganizationId = null)
        {
            using var dbContext = GetDbContext();

            var user = await dbContext.Users
                .FirstOrDefaultAsync(x => x.Id == userName || x.UserName == userName);

            if (!Zepwire.Server.Auth.PermissionResolver.IsOrganizationAdmin(user))
            {
                return Result.Fail("Unauthorized.");
            }

            var cleanName = (newTokenName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanName) || cleanName.Length > 100)
            {
                return Result.Fail("Token name must be between 1 and 100 characters.");
            }

            var effectiveOrgId = user!.OrganizationID;
            if (!string.IsNullOrWhiteSpace(targetOrganizationId) &&
                !string.Equals(targetOrganizationId.Trim(), user.OrganizationID, StringComparison.Ordinal))
            {
                var requestedOrgId = targetOrganizationId.Trim();
                if (user.IsServerAdmin || user.IsRootServerAdmin)
                {
                    effectiveOrgId = requestedOrgId;
                }
                else
                {
                    var targetOrg = await dbContext.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.ID == requestedOrgId);
                    if (targetOrg is null || string.IsNullOrEmpty(targetOrg.ParentOrganizationId) || targetOrg.ParentOrganizationId != user.OrganizationID)
                    {
                        return Result.Fail("Forbidden: target organization is outside your scope.");
                    }
                    effectiveOrgId = requestedOrgId;
                }
            }

            var token = await dbContext.ApiTokens
                .FirstOrDefaultAsync(x => x.ID == tokenId && x.OrganizationID == effectiveOrgId);

            if (token is null)
            {
                return Result.Fail("Token ID not found in target organization.");
            }

            token.Name = InputValidation.SanitizeInput(cleanName);
            await dbContext.SaveChangesAsync();
            _logger.LogInformation("API token {tokenId} renamed to {newTokenName} by {userName} for org {orgId} from {remoteIp}.", tokenId, cleanName, userName, effectiveOrgId, remoteIp);
            return Result.Ok();
        }
```

**BEFORE (`Server/Services/DataService.cs`, lines 2249–2275 — `UpdateBrandingInfo`)**:
```csharp
        public async Task<Result<BrandingInfo>> UpdateBrandingInfo(string organizationId, string productName, byte[]? iconBytes, string? primaryColor = null, string? secondaryColor = null)
        {
            using var dbContext = GetDbContext();

            var organization = await dbContext.Organizations
                .Include(x => x.BrandingInfo)
                .FirstOrDefaultAsync(x => x.ID == organizationId);

            if (organization is null)
            {
                return Result.Fail<BrandingInfo>("Organization not found.");
            }

            if (organization.BrandingInfo is null)
            {
                organization.BrandingInfo = new BrandingInfo();
            }

            organization.BrandingInfo.Product = string.IsNullOrWhiteSpace(productName) ? "Zepwire" : productName.Trim();
            if (organization.BrandingInfo.Product.Length > 25)
            {
                organization.BrandingInfo.Product = organization.BrandingInfo.Product.Substring(0, 25);
            }

            if (iconBytes != null && iconBytes.Length > 0)
            {
                organization.BrandingInfo.Icon = iconBytes;
            }
            if (!string.IsNullOrWhiteSpace(primaryColor))
            {
                organization.BrandingInfo.PrimaryColor = primaryColor.Trim();
            }
            if (!string.IsNullOrWhiteSpace(secondaryColor))
            {
                organization.BrandingInfo.SecondaryColor = secondaryColor.Trim();
            }

            await dbContext.SaveChangesAsync();
            return Result.Ok(organization.BrandingInfo);
        }
```

**AFTER (`Server/Services/DataService.cs`, lines 2249–2275 — `UpdateBrandingInfo`)**:
```csharp
        public async Task<Result<BrandingInfo>> UpdateBrandingInfo(string organizationId, string productName, byte[]? iconBytes, string? primaryColor = null, string? secondaryColor = null)
        {
            using var dbContext = GetDbContext();

            var organization = await dbContext.Organizations
                .Include(x => x.BrandingInfo)
                .FirstOrDefaultAsync(x => x.ID == organizationId);

            if (organization is null)
            {
                return Result.Fail<BrandingInfo>("Organization not found.");
            }

            if (organization.BrandingInfo is null)
            {
                organization.BrandingInfo = new BrandingInfo();
            }

            var cleanProduct = string.IsNullOrWhiteSpace(productName) ? "Zepwire" : productName.Trim();
            if (cleanProduct.Length > 25)
            {
                cleanProduct = cleanProduct[..25];
            }
            organization.BrandingInfo.Product = cleanProduct;

            if (iconBytes != null && iconBytes.Length > 0)
            {
                organization.BrandingInfo.Icon = iconBytes;
            }
            if (!string.IsNullOrWhiteSpace(primaryColor))
            {
                var cleanPrimary = primaryColor.Trim();
                if (cleanPrimary.Length > 7) cleanPrimary = cleanPrimary[..7];
                organization.BrandingInfo.PrimaryColor = cleanPrimary;
            }
            if (!string.IsNullOrWhiteSpace(secondaryColor))
            {
                var cleanSecondary = secondaryColor.Trim();
                if (cleanSecondary.Length > 7) cleanSecondary = cleanSecondary[..7];
                organization.BrandingInfo.SecondaryColor = cleanSecondary;
            }

            await dbContext.SaveChangesAsync();
            return Result.Ok(organization.BrandingInfo);
        }
```
*(Note: Truncating `cleanPrimary` and `cleanSecondary` to `<= 7` characters matches `[StringLength(7)]` in `Shared/Entities/BrandingInfo.cs:26-30` and prevents EF Core `DbUpdateException`.)*

---

### 3.3 Phase 3 — Frontend Types, Permissions, Hooks & API Client (`types.ts`, `permissions.ts`, `usePermission.ts`, `api.ts`)

#### 3.3.1 `Zepwire.Web/src/types.ts` (Lines 93–108)
Add `isAdministrator?: boolean;` to `AdminUser` (`lines 93-108`) so the frontend can inspect the `IsAdministrator` boolean returned by `/api/Login/Me` alongside `role` and `isServerAdmin`.

**BEFORE (`Zepwire.Web/src/types.ts`, lines 93–108)**:
```ts
export interface AdminUser {
  id: string;
  userName: string;
  email: string;
  organizationId: string;
  organizationName?: string;
  isServerAdmin: boolean;
  isRootServerAdmin?: boolean;
  role?: string;
  allowedTabs?: string[];
  permissions?: string[];
  mfaEnforced?: boolean;
  twoFactorEnabled?: boolean;
  mfaSetupRequired?: boolean;
  sessionTimeoutMinutes?: number;
}
```

**AFTER (`Zepwire.Web/src/types.ts`, lines 93–109)**:
```ts
export interface AdminUser {
  id: string;
  userName: string;
  email: string;
  organizationId: string;
  organizationName?: string;
  isAdministrator?: boolean;
  isServerAdmin: boolean;
  isRootServerAdmin?: boolean;
  role?: string;
  allowedTabs?: string[];
  permissions?: string[];
  mfaEnforced?: boolean;
  twoFactorEnabled?: boolean;
  mfaSetupRequired?: boolean;
  sessionTimeoutMinutes?: number;
}
```

---

#### 3.3.2 `Zepwire.Web/src/lib/permissions.ts` (Lines 318–367)
In `Zepwire.Web/src/lib/permissions.ts`:
1. Remove `'api-keys': PERMISSIONS.API_KEYS_VIEW,` (line 329) and `'branding': PERMISSIONS.BRANDING_VIEW,` (line 330) from `TAB_PERMISSION_MAP` since `branding` and `api-keys` are no longer standalone top-level navigation tabs.
2. Remove `'branding'` and `'api-keys'` from the fallback array returned by `getAllowedTabsForRole` when `!role` (line 352).
3. Add and export `ADMIN_ROLES` and `isOrganizationAdmin(user)` so `OrganizationView`, `BrandingView`, and `ApiKeysView` share the exact same organization-admin check as `PermissionResolver.IsOrganizationAdmin` on the backend.

**BEFORE (`Zepwire.Web/src/lib/permissions.ts`, lines 318–367)**:
```ts
export const TAB_PERMISSION_MAP: Record<string, string> = {
  'dashboard': '',
  'devices': PERMISSIONS.DEVICES_VIEW,
  'device-groups': PERMISSIONS.DEVICES_VIEW,
  'remote-control': PERMISSIONS.REMOTE_VIEW,
  'scripts': PERMISSIONS.SCRIPTS_VIEW,
  'deployments': PERMISSIONS.DEPLOYMENTS_VIEW,
  'patch-management': PERMISSIONS.PATCH_VIEW,
  'users': PERMISSIONS.USERS_VIEW,
  'organization': PERMISSIONS.ORG_VIEW,
  'audit': PERMISSIONS.AUDIT_VIEW,
  'billing': PERMISSIONS.BILLING_VIEW,
  'api-keys': PERMISSIONS.API_KEYS_VIEW,
  'branding': PERMISSIONS.BRANDING_VIEW,
  'webhooks': PERMISSIONS.WEBHOOKS_VIEW,
  'reports': PERMISSIONS.REPORTS_VIEW,
  'compliance': PERMISSIONS.COMPLIANCE_VIEW,
  'alerts': PERMISSIONS.ALERTS_VIEW,
  'settings': PERMISSIONS.SETTINGS_VIEW,
  'account': '',
  'server-admin': PERMISSIONS.SERVER_ADMIN_VIEW,
};

/**
 * Derive allowed navigation tabs from a role name (and optional custom roles).
 */
export function getAllowedTabsForRole(
  role?: string | null,
  isServerAdmin?: boolean,
  customRoles?: CustomRoleDefinition[]
): string[] {
  if (!role) {
    return [
      'dashboard', 'devices', 'device-groups', 'remote-control', 'scripts', 'deployments',
      'patch-management', 'users', 'organization', 'branding', 'api-keys',
      'webhooks', 'reports', 'compliance', 'alerts', 'audit', 'billing',
      'settings', 'account',
      ...(isServerAdmin ? ['server-admin'] : []),
    ];
  }
  const perms = resolvePermissions(role, customRoles);
  const tabs: string[] = [];
  for (const [tab, reqPerm] of Object.entries(TAB_PERMISSION_MAP)) {
    if (!reqPerm || perms.has(reqPerm)) {
      tabs.push(tab);
    }
  }
  if (isServerAdmin && !tabs.includes('server-admin')) {
    tabs.push('server-admin');
  }
  return tabs;
}
```

**AFTER (`Zepwire.Web/src/lib/permissions.ts`, lines 318–385)**:
```ts
export const TAB_PERMISSION_MAP: Record<string, string> = {
  'dashboard': '',
  'devices': PERMISSIONS.DEVICES_VIEW,
  'device-groups': PERMISSIONS.DEVICES_VIEW,
  'remote-control': PERMISSIONS.REMOTE_VIEW,
  'scripts': PERMISSIONS.SCRIPTS_VIEW,
  'deployments': PERMISSIONS.DEPLOYMENTS_VIEW,
  'patch-management': PERMISSIONS.PATCH_VIEW,
  'users': PERMISSIONS.USERS_VIEW,
  'organization': PERMISSIONS.ORG_VIEW,
  'audit': PERMISSIONS.AUDIT_VIEW,
  'billing': PERMISSIONS.BILLING_VIEW,
  'webhooks': PERMISSIONS.WEBHOOKS_VIEW,
  'reports': PERMISSIONS.REPORTS_VIEW,
  'compliance': PERMISSIONS.COMPLIANCE_VIEW,
  'alerts': PERMISSIONS.ALERTS_VIEW,
  'settings': PERMISSIONS.SETTINGS_VIEW,
  'account': '',
  'server-admin': PERMISSIONS.SERVER_ADMIN_VIEW,
};

export const ADMIN_ROLES = new Set<string>([
  'IT Administrator',
  'MSP Administrator',
  'System Administrator',
  'Server Administrator',
  'Root Server Administrator',
]);

/**
 * Unified frontend check for whether the current user is an Organization Administrator
 * (or higher). Mirrors Server/Auth/PermissionResolver.IsOrganizationAdmin.
 */
export function isOrganizationAdmin(
  user?: {
    role?: string | null;
    isAdministrator?: boolean;
    isServerAdmin?: boolean;
    isRootServerAdmin?: boolean;
  } | null
): boolean {
  if (!user) return false;
  if (user.isServerAdmin || user.isRootServerAdmin || user.isAdministrator) {
    return true;
  }
  const normalizedRole = user.role?.trim();
  if (!normalizedRole) return false;
  for (const adminRole of ADMIN_ROLES) {
    if (adminRole.toLowerCase() === normalizedRole.toLowerCase()) {
      return true;
    }
  }
  return false;
}

/**
 * Derive allowed navigation tabs from a role name (and optional custom roles).
 */
export function getAllowedTabsForRole(
  role?: string | null,
  isServerAdmin?: boolean,
  customRoles?: CustomRoleDefinition[]
): string[] {
  if (!role) {
    return [
      'dashboard', 'devices', 'device-groups', 'remote-control', 'scripts', 'deployments',
      'patch-management', 'users', 'organization',
      'webhooks', 'reports', 'compliance', 'alerts', 'audit', 'billing',
      'settings', 'account',
      ...(isServerAdmin ? ['server-admin'] : []),
    ];
  }
  const perms = resolvePermissions(role, customRoles);
  const tabs: string[] = [];
  for (const [tab, reqPerm] of Object.entries(TAB_PERMISSION_MAP)) {
    if (!reqPerm || perms.has(reqPerm)) {
      tabs.push(tab);
    }
  }
  if (isServerAdmin && !tabs.includes('server-admin')) {
    tabs.push('server-admin');
  }
  return tabs;
}
```

---

#### 3.3.3 `Zepwire.Web/src/hooks/usePermission.ts` (Lines 1–47)
Preserve the exact existing signatures of `usePermission(permission: string): boolean` and `usePermissionProps(permission: string, reason?: string): { allowed: boolean; disabledProps: ... }`, and add `useIsOrganizationAdmin(): boolean` using `usePermissionContext()` and `isOrganizationAdmin`.

**BEFORE (`Zepwire.Web/src/hooks/usePermission.ts`, lines 1–47)**:
```ts
import { usePermissionContext } from '../contexts/PermissionContext';

/**
 * Returns `true` if the current user has the specified granular permission.
 * Example: `const canRunScript = usePermission('scripts:execute');`
 */
export function usePermission(permission: string): boolean {
  const { hasPermission } = usePermissionContext();
  return hasPermission(permission);
}

/**
 * Returns props for disabling an interactive element when the user lacks permission,
 * including a consistent tooltip explaining why the action is disabled.
 */
export function usePermissionProps(permission: string, reason?: string): {
  allowed: boolean;
  disabledProps: {
    disabled?: boolean;
    title?: string;
    'aria-disabled'?: boolean;
    className?: string;
  };
} {
  const { hasPermission, role } = usePermissionContext();
  const allowed = hasPermission(permission);

  if (allowed) {
    return {
      allowed: true,
      disabledProps: {},
    };
  }

  return {
    allowed: false,
    disabledProps: {
      disabled: true,
      'aria-disabled': true,
      title: reason || `Insufficient permissions (${role || 'Current role'} cannot perform '${permission}')`,
    },
  };
}
```

**AFTER (`Zepwire.Web/src/hooks/usePermission.ts`, lines 1–56)**:
```ts
import { usePermissionContext } from '../contexts/PermissionContext';
import { isOrganizationAdmin } from '../lib/permissions';

/**
 * Returns `true` if the current user has the specified granular permission.
 * Example: `const canRunScript = usePermission('scripts:execute');`
 */
export function usePermission(permission: string): boolean {
  const { hasPermission } = usePermissionContext();
  return hasPermission(permission);
}

/**
 * Returns `true` if the current user's role in PermissionContext is an Organization Administrator role.
 */
export function useIsOrganizationAdmin(): boolean {
  const { role } = usePermissionContext();
  return isOrganizationAdmin({ role });
}

/**
 * Returns props for disabling an interactive element when the user lacks permission,
 * including a consistent tooltip explaining why the action is disabled.
 */
export function usePermissionProps(permission: string, reason?: string): {
  allowed: boolean;
  disabledProps: {
    disabled?: boolean;
    title?: string;
    'aria-disabled'?: boolean;
    className?: string;
  };
} {
  const { hasPermission, role } = usePermissionContext();
  const allowed = hasPermission(permission);

  if (allowed) {
    return {
      allowed: true,
      disabledProps: {},
    };
  }

  return {
    allowed: false,
    disabledProps: {
      disabled: true,
      'aria-disabled': true,
      title: reason || `Insufficient permissions (${role || 'Current role'} cannot perform '${permission}')`,
    },
  };
}
```

---

#### 3.3.4 `Zepwire.Web/src/lib/api.ts` (Lines 10–28, 295–317, 1040–1057, 1155–1180)
In `Zepwire.Web/src/lib/api.ts`, note that `getFetchOptions` (`lines 10-28`) already reads `localStorage.getItem('activeOrgId')` and sets `headers['X-OrganizationId'] = activeOrgId`:
```ts
const getFetchOptions = (options: RequestInit = {}): RequestInit => {
  const headers: Record<string, string> = {
    ...(options.headers as Record<string, string> || {}),
  };

  if (!(options.body instanceof FormData) && !headers['Content-Type']) {
    headers['Content-Type'] = 'application/json';
  }

  const activeOrgId = localStorage.getItem('activeOrgId');
  if (activeOrgId) {
    headers['X-OrganizationId'] = activeOrgId;
  }

  return {
    ...options,
    credentials: 'include',
    headers,
  };
};
```
We make 3 targeted updates to `Zepwire.Web/src/lib/api.ts`:
1. In `getMe()` (`lines 295-317`), map `isAdministrator: !!(data.isAdministrator ?? data.IsAdministrator)`.
2. In `getBranding`, `updateBranding`, and `resetBranding` (`lines 1040-1057`), accept an optional `organizationId?: string` parameter (and optional `{ requireOrgAdmin?: boolean }` in `getBranding` so `BrandingView` can call `/api/Branding/organization`), passing `'X-OrganizationId': organizationId` in `headers` when `organizationId` is provided.
3. In `getApiKeys`, `createApiKey`, `renameApiKey`, and `deleteApiKey` (`lines 1155-1180`), accept an optional `organizationId?: string` parameter and pass `'X-OrganizationId': organizationId` in `headers` when `organizationId` is provided.

**BEFORE (`Zepwire.Web/src/lib/api.ts`, lines 295–317 — `getMe`)**:
```ts
    const data = await res.json();
    const role = data.role ?? data.Role ?? (data.isServerAdmin || data.IsServerAdmin ? 'Server Administrator' : 'IT Administrator');
    const isServerAdmin = !!(data.isServerAdmin ?? data.IsServerAdmin);
    const isRootServerAdmin = !!(data.isRootServerAdmin ?? data.IsRootServerAdmin);
    return {
      id: data.id ?? data.Id ?? '',
      userName: data.userName ?? data.UserName ?? '',
      email: data.email ?? data.Email ?? '',
      organizationId: data.organizationId ?? data.OrganizationId ?? '',
      organizationName: data.organizationName ?? data.OrganizationName ?? 'Default Organization',
      isServerAdmin,
      isRootServerAdmin,
      role,
      allowedTabs: data.allowedTabs ?? data.AllowedTabs ?? getAllowedTabsForRole(role, isServerAdmin),
      permissions: data.permissions ?? data.Permissions ?? Array.from(resolvePermissions(role)),
      mfaEnforced: !!(data.mfaEnforced ?? data.MfaEnforced),
      twoFactorEnabled: !!(data.twoFactorEnabled ?? data.TwoFactorEnabled),
      mfaSetupRequired: !!(data.mfaSetupRequired ?? data.MfaSetupRequired),
    };
```

**AFTER (`Zepwire.Web/src/lib/api.ts`, lines 295–318 — `getMe`)**:
```ts
    const data = await res.json();
    const isAdministrator = !!(data.isAdministrator ?? data.IsAdministrator);
    const role = data.role ?? data.Role ?? (data.isServerAdmin || data.IsServerAdmin ? 'Server Administrator' : 'IT Administrator');
    const isServerAdmin = !!(data.isServerAdmin ?? data.IsServerAdmin);
    const isRootServerAdmin = !!(data.isRootServerAdmin ?? data.IsRootServerAdmin);
    return {
      id: data.id ?? data.Id ?? '',
      userName: data.userName ?? data.UserName ?? '',
      email: data.email ?? data.Email ?? '',
      organizationId: data.organizationId ?? data.OrganizationId ?? '',
      organizationName: data.organizationName ?? data.OrganizationName ?? 'Default Organization',
      isAdministrator,
      isServerAdmin,
      isRootServerAdmin,
      role,
      allowedTabs: data.allowedTabs ?? data.AllowedTabs ?? getAllowedTabsForRole(role, isServerAdmin),
      permissions: data.permissions ?? data.Permissions ?? Array.from(resolvePermissions(role)),
      mfaEnforced: !!(data.mfaEnforced ?? data.MfaEnforced),
      twoFactorEnabled: !!(data.twoFactorEnabled ?? data.TwoFactorEnabled),
      mfaSetupRequired: !!(data.mfaSetupRequired ?? data.MfaSetupRequired),
    };
```

**BEFORE (`Zepwire.Web/src/lib/api.ts`, lines 1040–1057 — Branding API methods)**:
```ts
  getBranding: async (): Promise<BrandingInfo> => {
    const res = await fetch(`${API_BASE}/Branding`, getFetchOptions());
    if (!res.ok) throw new Error('Failed to fetch branding');
    return res.json();
  },

  updateBranding: async (formData: FormData): Promise<BrandingInfo> => {
    const res = await fetch(`${API_BASE}/Branding`, getFetchOptions({
      method: 'POST',
      body: formData,
    }));
    if (!res.ok) throw new Error('Failed to update branding');
    return res.json();
  },

  resetBranding: async (): Promise<BrandingInfo> => {
    const res = await fetch(`${API_BASE}/Branding/reset`, getFetchOptions({ method: 'POST' }));
    if (!res.ok) throw new Error('Failed to reset branding');
    return res.json();
  },
```

**AFTER (`Zepwire.Web/src/lib/api.ts`, lines 1040–1068 — Branding API methods)**:
```ts
  getBranding: async (organizationId?: string, options?: { requireOrgAdmin?: boolean }): Promise<BrandingInfo> => {
    const headers: Record<string, string> = {};
    if (organizationId) {
      headers['X-OrganizationId'] = organizationId;
    }
    const endpoint = options?.requireOrgAdmin ? `${API_BASE}/Branding/organization` : `${API_BASE}/Branding`;
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${endpoint}${query}`, getFetchOptions({ headers }));
    if (!res.ok) throw new Error('Failed to fetch branding');
    return res.json();
  },

  updateBranding: async (formData: FormData, organizationId?: string): Promise<BrandingInfo> => {
    const headers: Record<string, string> = {};
    if (organizationId) {
      headers['X-OrganizationId'] = organizationId;
      if (!formData.has('organizationId')) {
        formData.append('organizationId', organizationId);
      }
    }
    const res = await fetch(`${API_BASE}/Branding`, getFetchOptions({
      method: 'POST',
      headers,
      body: formData,
    }));
    if (!res.ok) throw new Error('Failed to update branding');
    return res.json();
  },

  resetBranding: async (organizationId?: string): Promise<BrandingInfo> => {
    const headers: Record<string, string> = {};
    if (organizationId) {
      headers['X-OrganizationId'] = organizationId;
    }
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_BASE}/Branding/reset${query}`, getFetchOptions({
      method: 'POST',
      headers,
    }));
    if (!res.ok) throw new Error('Failed to reset branding');
    return res.json();
  },
```

**BEFORE (`Zepwire.Web/src/lib/api.ts`, lines 1155–1180 — API Keys methods)**:
```ts
  // API Keys
  getApiKeys: async (): Promise<any[]> => {
    const res = await fetch(`${API_BASE}/ApiKeys`, getFetchOptions());
    if (!res.ok) throw new Error('Failed to fetch API keys');
    return res.json();
  },

  createApiKey: async (name: string): Promise<any> => {
    const res = await fetch(`${API_BASE}/ApiKeys`, getFetchOptions({
      method: 'POST',
      body: JSON.stringify({ name })
    }));
    if (!res.ok) throw new Error('Failed to create API key');
    return res.json();
  },

  renameApiKey: async (keyId: string, name: string): Promise<void> => {
    const res = await fetch(`${API_BASE}/ApiKeys/${encodeURIComponent(keyId)}/rename`, getFetchOptions({
      method: 'PUT',
      body: JSON.stringify({ name })
    }));
    if (!res.ok) throw new Error('Failed to rename API key');
  },

  deleteApiKey: async (keyId: string): Promise<void> => {
    const res = await fetch(`${API_BASE}/ApiKeys/${encodeURIComponent(keyId)}`, getFetchOptions({ method: 'DELETE' }));
    if (!res.ok) throw new Error('Failed to delete API key');
  },
```

**AFTER (`Zepwire.Web/src/lib/api.ts`, lines 1155–1195 — API Keys methods)**:
```ts
  // API Keys
  getApiKeys: async (organizationId?: string): Promise<any[]> => {
    const headers: Record<string, string> = {};
    if (organizationId) {
      headers['X-OrganizationId'] = organizationId;
    }
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_BASE}/ApiKeys${query}`, getFetchOptions({ headers }));
    if (!res.ok) throw new Error('Failed to fetch API keys');
    return res.json();
  },

  createApiKey: async (name: string, organizationId?: string): Promise<any> => {
    const headers: Record<string, string> = {};
    if (organizationId) {
      headers['X-OrganizationId'] = organizationId;
    }
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_BASE}/ApiKeys${query}`, getFetchOptions({
      method: 'POST',
      headers,
      body: JSON.stringify({ name })
    }));
    if (!res.ok) throw new Error('Failed to create API key');
    return res.json();
  },

  renameApiKey: async (keyId: string, name: string, organizationId?: string): Promise<void> => {
    const headers: Record<string, string> = {};
    if (organizationId) {
      headers['X-OrganizationId'] = organizationId;
    }
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_BASE}/ApiKeys/${encodeURIComponent(keyId)}/rename${query}`, getFetchOptions({
      method: 'PUT',
      headers,
      body: JSON.stringify({ name })
    }));
    if (!res.ok) throw new Error('Failed to rename API key');
  },

  deleteApiKey: async (keyId: string, organizationId?: string): Promise<void> => {
    const headers: Record<string, string> = {};
    if (organizationId) {
      headers['X-OrganizationId'] = organizationId;
    }
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_BASE}/ApiKeys/${encodeURIComponent(keyId)}${query}`, getFetchOptions({
      method: 'DELETE',
      headers,
    }));
    if (!res.ok) throw new Error('Failed to delete API key');
  },
```

---

### 3.4 Phase 4 — Frontend Navigation & Component Consolidation (`Sidebar.tsx`, `App.tsx`, `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`)

#### 3.4.1 `Zepwire.Web/src/components/Sidebar.tsx` (Lines 1–28, 103–123)
Remove the unused `Paintbrush` and `Key` icon imports (`lines 18-19`) and remove the `{ id: 'branding', label: 'Branding', icon: Paintbrush, group: 'MANAGEMENT' }` (`line 113`) and `{ id: 'api-keys', label: 'API Keys', icon: Key, group: 'MANAGEMENT' }` (`line 114`) items from `navItems`.

**BEFORE (`Zepwire.Web/src/components/Sidebar.tsx`, lines 1–28 and 103–123)**:
```tsx
import React, { useState, useRef, useEffect } from 'react';
import {
  Monitor,
  TerminalSquare,
  Users,
  Settings,
  ShieldAlert,
  LogOut,
  Layers,
  Home,
  FileText,
  CreditCard,
  UploadCloud,
  Server,
  CloudDownload,
  UserCircle,
  Briefcase,
  Paintbrush,
  Key,
  Webhook,
  BarChart,
  Bell,
  ShieldCheck,
  ChevronDown,
  Building2,
  Check
} from 'lucide-react';
```
```tsx
  const navItems: NavItem[] = [
    { id: 'dashboard', label: 'Dashboard', icon: Home, group: 'CORE' },
    { id: 'devices', label: 'Devices', icon: Monitor, group: 'CORE', badge: onlineCount !== undefined ? `${onlineCount}/${totalCount ?? 0}` : undefined },
    { id: 'device-groups', label: 'Device Groups', icon: Layers, group: 'CORE' },
    { id: 'scripts', label: 'Scripts & Automation', icon: TerminalSquare, group: 'AUTOMATION' },
    { id: 'deployments', label: 'Deployments', icon: UploadCloud, group: 'AUTOMATION' },
    { id: 'patch-management', label: 'Patch Management', icon: CloudDownload, group: 'AUTOMATION' },
    { id: 'users', label: 'Users & Roles', icon: Users, group: 'MANAGEMENT' },
    { id: 'organization', label: 'Organization', icon: Briefcase, group: 'MANAGEMENT' },
    { id: 'branding', label: 'Branding', icon: Paintbrush, group: 'MANAGEMENT' },
    { id: 'api-keys', label: 'API Keys', icon: Key, group: 'MANAGEMENT' },
    { id: 'webhooks', label: 'Webhooks', icon: Webhook, group: 'MANAGEMENT' },
    { id: 'reports', label: 'Reports & Analytics', icon: BarChart, group: 'REPORTS & SECURITY' },
    { id: 'compliance', label: 'Compliance & Security', icon: ShieldCheck, group: 'REPORTS & SECURITY' },
    { id: 'alerts', label: 'Alerts & Notifications', icon: Bell, group: 'REPORTS & SECURITY' },
    { id: 'audit', label: 'Audit Logs', icon: FileText, group: 'REPORTS & SECURITY' },
    { id: 'billing', label: 'Billing & Licensing', icon: CreditCard, group: 'SYSTEM' },
    { id: 'settings', label: 'System Settings', icon: Settings, group: 'SYSTEM' },
    { id: 'account', label: 'My Account', icon: UserCircle, group: 'SYSTEM' },
  ];
```

**AFTER (`Zepwire.Web/src/components/Sidebar.tsx`, lines 1–26 and 101–119)**:
```tsx
import React, { useState, useRef, useEffect } from 'react';
import {
  Monitor,
  TerminalSquare,
  Users,
  Settings,
  ShieldAlert,
  LogOut,
  Layers,
  Home,
  FileText,
  CreditCard,
  UploadCloud,
  Server,
  CloudDownload,
  UserCircle,
  Briefcase,
  Webhook,
  BarChart,
  Bell,
  ShieldCheck,
  ChevronDown,
  Building2,
  Check
} from 'lucide-react';
```
```tsx
  const navItems: NavItem[] = [
    { id: 'dashboard', label: 'Dashboard', icon: Home, group: 'CORE' },
    { id: 'devices', label: 'Devices', icon: Monitor, group: 'CORE', badge: onlineCount !== undefined ? `${onlineCount}/${totalCount ?? 0}` : undefined },
    { id: 'device-groups', label: 'Device Groups', icon: Layers, group: 'CORE' },
    { id: 'scripts', label: 'Scripts & Automation', icon: TerminalSquare, group: 'AUTOMATION' },
    { id: 'deployments', label: 'Deployments', icon: UploadCloud, group: 'AUTOMATION' },
    { id: 'patch-management', label: 'Patch Management', icon: CloudDownload, group: 'AUTOMATION' },
    { id: 'users', label: 'Users & Roles', icon: Users, group: 'MANAGEMENT' },
    { id: 'organization', label: 'Organization', icon: Briefcase, group: 'MANAGEMENT' },
    { id: 'webhooks', label: 'Webhooks', icon: Webhook, group: 'MANAGEMENT' },
    { id: 'reports', label: 'Reports & Analytics', icon: BarChart, group: 'REPORTS & SECURITY' },
    { id: 'compliance', label: 'Compliance & Security', icon: ShieldCheck, group: 'REPORTS & SECURITY' },
    { id: 'alerts', label: 'Alerts & Notifications', icon: Bell, group: 'REPORTS & SECURITY' },
    { id: 'audit', label: 'Audit Logs', icon: FileText, group: 'REPORTS & SECURITY' },
    { id: 'billing', label: 'Billing & Licensing', icon: CreditCard, group: 'SYSTEM' },
    { id: 'settings', label: 'System Settings', icon: Settings, group: 'SYSTEM' },
    { id: 'account', label: 'My Account', icon: UserCircle, group: 'SYSTEM' },
  ];
```

---

#### 3.4.2 `Zepwire.Web/src/App.tsx` (Lines 47–64, 127–136, 615–625, 879–899)
In `Zepwire.Web/src/App.tsx`:
1. Remove unused `const ApiKeysView = lazy(() => import('./components/ApiKeysView'));` (`line 57`) and `const BrandingView = lazy(() => import('./components/BrandingView'));` (`line 60`), since both views are now rendered inside `OrganizationView`.
2. Normalize `'branding'` and `'api-keys'` synchronously in the `currentTab` `useState` initializer (`lines 128-130`) AND track `orgInitialSubTab` (`'branding' | 'api-keys' | undefined`) so users with `localStorage.getItem('zepwire_active_tab')` set to `'branding'` or `'api-keys'` (or programmatic `setCurrentTab('branding' | 'api-keys')`) land directly on the corresponding sub-tab in `OrganizationView`.
3. Normalize `const effectiveTab = (currentTab === 'branding' || currentTab === 'api-keys') ? 'organization' : currentTab;` synchronously at the very top of `renderTabContent()` (`lines 615-623`) **before** `if (!allowedTabs.includes(effectiveTab))` so `<ForbiddenView />` never flashes on initial render or transition!
4. Pass `initialSubTab={orgInitialSubTab}` and `activeOrgId={activeOrgId}` to `<OrganizationView />` (`line 880`), and remove `case 'branding':` and `case 'api-keys':` from `switch (effectiveTab)` (`lines 892-895`).

**BEFORE (`Zepwire.Web/src/App.tsx`, lines 47–64)**:
```tsx
// Lazy-load secondary & administrative views for code-splitting
const UsersView = lazy(() => import('./components/UsersView'));
const OrganizationView = lazy(() => import('./components/OrganizationView'));
const AuditLogsView = lazy(() => import('./components/AuditLogsView'));
const BillingView = lazy(() => import('./components/BillingView'));
constSettingsView = lazy(() => import('./components/SettingsView'));
const DeploymentsView = lazy(() => import('./components/DeploymentsView'));
const ServerAdminView = lazy(() => import('./components/ServerAdminView'));
const PatchManagementView = lazy(() => import('./components/PatchManagementView'));
const AccountView = lazy(() => import('./components/AccountView'));
const ApiKeysView = lazy(() => import('./components/ApiKeysView'));
const WebhooksView = lazy(() => import('./components/WebhooksView'));
const ReportsView = lazy(() => import('./components/ReportsView'));
const BrandingView = lazy(() => import('./components/BrandingView'));
const AlertsView = lazy(() => import('./components/AlertsView'));
const ComplianceView = lazy(() => import('./components/ComplianceView'));
const RootAdminDashboard = lazy(() => import('./components/RootAdminDashboard'));
```

**AFTER (`Zepwire.Web/src/App.tsx`, lines 47–62)**:
```tsx
// Lazy-load secondary & administrative views for code-splitting
const UsersView = lazy(() => import('./components/UsersView'));
const OrganizationView = lazy(() => import('./components/OrganizationView'));
const AuditLogsView = lazy(() => import('./components/AuditLogsView'));
const BillingView = lazy(() => import('./components/BillingView'));
constSettingsView = lazy(() => import('./components/SettingsView'));
const DeploymentsView = lazy(() => import('./components/DeploymentsView'));
const ServerAdminView = lazy(() => import('./components/ServerAdminView'));
const PatchManagementView = lazy(() => import('./components/PatchManagementView'));
const AccountView = lazy(() => import('./components/AccountView'));
const WebhooksView = lazy(() => import('./components/WebhooksView'));
const ReportsView = lazy(() => import('./components/ReportsView'));
const AlertsView = lazy(() => import('./components/AlertsView'));
const ComplianceView = lazy(() => import('./components/ComplianceView'));
const RootAdminDashboard = lazy(() => import('./components/RootAdminDashboard'));
```

**BEFORE (`Zepwire.Web/src/App.tsx`, lines 127–136)**:
```tsx
  const [currentTab, setCurrentTab] = useState(() => {
    return localStorage.getItem('zepwire_active_tab') || 'dashboard';
  });

  useEffect(() => {
    if (currentTab) {
      localStorage.setItem('zepwire_active_tab', currentTab);
    }
  }, [currentTab]);
```

**AFTER (`Zepwire.Web/src/App.tsx`, lines 127–150)**:
```tsx
  const [orgInitialSubTab, setOrgInitialSubTab] = useState<'branding' | 'api-keys' | undefined>(() => {
    const saved = localStorage.getItem('zepwire_active_tab');
    return saved === 'branding' || saved === 'api-keys' ? saved : undefined;
  });

  const [currentTab, setCurrentTab] = useState(() => {
    const saved = localStorage.getItem('zepwire_active_tab') || 'dashboard';
    if (saved === 'branding' || saved === 'api-keys') {
      return 'organization';
    }
    return saved;
  });

  useEffect(() => {
    if (currentTab === 'branding' || currentTab === 'api-keys') {
      setOrgInitialSubTab(currentTab);
      setCurrentTab('organization');
      localStorage.setItem('zepwire_active_tab', 'organization');
    } else if (currentTab) {
      localStorage.setItem('zepwire_active_tab', currentTab);
    }
  }, [currentTab]);
```

**BEFORE (`Zepwire.Web/src/App.tsx`, lines 615–625 and 879–899)**:
```tsx
  const renderTabContent = () => {
    // Route-level RBAC guard: block access to tabs not in user's allowedTabs
    const allowedTabs = adminUser?.allowedTabs || getAllowedTabsForRole(adminUser?.role, adminUser?.isServerAdmin);
    if (!allowedTabs.includes(currentTab)) {
      return (
        <ForbiddenView
          requiredPermission={TAB_PERMISSION_MAP[currentTab] || currentTab}
          onReturnToDashboard={() => setCurrentTab('dashboard')}
        />
      );
    }

    switch (currentTab) {
```
```tsx
      case 'organization':
        return <OrganizationView adminUser={adminUser} onNavigate={(tab) => setCurrentTab(tab)} />;
      case 'audit':
        return <AuditLogsView />;
      case 'billing':
        return <BillingView />;
      case 'settings':
        return <SettingsView onBrandingChange={(name, color) => {
          setBrandName(name);
          setBrandColor(color);
        }} />;
      case 'account':
        return <AccountView adminUser={adminUser} />;
      case 'branding':
        return <BrandingView />;
      case 'api-keys':
        return <ApiKeysView />;
      case 'webhooks':
        return <WebhooksView />;
      default:
        return null;
    }
```

**AFTER (`Zepwire.Web/src/App.tsx`, lines 615–627 and 879–899)**:
```tsx
  const renderTabContent = () => {
    // Synchronously normalize legacy 'branding' and 'api-keys' tabs before RBAC guard to prevent ForbiddenView flash
    const effectiveTab = (currentTab === 'branding' || currentTab === 'api-keys') ? 'organization' : currentTab;

    // Route-level RBAC guard: block access to tabs not in user's allowedTabs
    const allowedTabs = adminUser?.allowedTabs || getAllowedTabsForRole(adminUser?.role, adminUser?.isServerAdmin);
    if (!allowedTabs.includes(effectiveTab)) {
      return (
        <ForbiddenView
          requiredPermission={TAB_PERMISSION_MAP[effectiveTab] || effectiveTab}
          onReturnToDashboard={() => setCurrentTab('dashboard')}
        />
      );
    }

    switch (effectiveTab) {
```
```tsx
      case 'organization':
        return (
          <OrganizationView
            adminUser={adminUser}
            activeOrgId={activeOrgId}
            initialSubTab={orgInitialSubTab}
            onNavigate={(tab) => setCurrentTab(tab)}
          />
        );
      case 'audit':
        return <AuditLogsView />;
      case 'billing':
        return <BillingView />;
      case 'settings':
        return <SettingsView onBrandingChange={(name, color) => {
          setBrandName(name);
          setBrandColor(color);
        }} />;
      case 'account':
        return <AccountView adminUser={adminUser} />;
      case 'webhooks':
        return <WebhooksView />;
      default:
        return null;
    }
```

---

#### 3.4.3 `Zepwire.Web/src/components/OrganizationView.tsx` (Lines 1–53, 87–149, 505–625, 650–665)
In `Zepwire.Web/src/components/OrganizationView.tsx`:
1. Keep `export default function OrganizationView(...)` (default export).
2. Import default exports `import BrandingView from './BrandingView';` and `import ApiKeysView from './ApiKeysView';` (not named imports).
3. Import `Key, Paintbrush` from `'lucide-react'`, `usePermission` from `'../hooks/usePermission'`, and `PERMISSIONS, isOrganizationAdmin` from `'../lib/permissions'`.
4. Extend `OrganizationViewProps` with `activeOrgId?: string;` and `initialSubTab?: 'branding' | 'api-keys';`.
5. Extend `activeSubTab` union type (`lines 89-99`) to include `'branding' | 'api-keys'`.
6. Use `usePermission(PERMISSIONS.BRANDING_VIEW)` and `usePermission(PERMISSIONS.API_KEYS_VIEW)` (remembering `usePermission` takes a required `permission: string` argument and returns `boolean`!) combined with `const isOrgAdmin = isOrganizationAdmin(adminUser);`:
   ```ts
   const hasBrandingPerm = usePermission(PERMISSIONS.BRANDING_VIEW);
   const hasApiKeysPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);
   const isOrgAdmin = isOrganizationAdmin(adminUser);
   const canAccessBranding = isOrgAdmin && hasBrandingPerm;
   const canAccessApiKeys = isOrgAdmin && hasApiKeysPerm;
   ```
7. Track `managedOrgId` (defaulting to `activeOrgId || adminUser?.organizationId || ''`) and provide an organization context selector when the current organization has child sub-organizations (`subOrgs.length > 0`) so an MSP / parent-org admin can switch between their own organization and child sub-organizations when configuring Branding or API Keys.
8. Add the `Branding` and `API Keys` sub-tab buttons in the tab bar (`lines 505-619`) when `canAccessBranding` / `canAccessApiKeys` are true, and render `<BrandingView adminUser={adminUser} activeOrgId={managedOrgId} />` and `<ApiKeysView adminUser={adminUser} activeOrgId={managedOrgId} />`.

**BEFORE (`Zepwire.Web/src/components/OrganizationView.tsx`, lines 1–53 and 87–105)**:
```tsx
import React, { useState, useEffect } from 'react';
import {
  Briefcase,
  Users,
  Shield,
  Plus,
  Trash2,
  Edit2,
  Check,
  X,
  Building2,
  Globe,
  Mail,
  Lock,
  AlertTriangle,
  RefreshCw,
  Copy,
  ExternalLink,
  ChevronRight,
  Search,
  Filter,
  Download,
  Upload,
  CheckCircle2,
  XCircle,
  Clock,
  Activity,
  Server,
  HardDrive,
  Cpu,
  Wifi,
  Terminal,
  FileText,
  CreditCard,
  Settings,
  UserCheck,
  KeyRound,
  Layers,
  ArrowUpRight,
  Sparkles,
  Info,
  HelpCircle,
  Eye,
  EyeOff
} from 'lucide-react';
import { api, OrganizationData, SubOrganization, SsoSettingsData } from '../lib/api';
import { AdminUser, Device, AuditLog } from '../types';

interface OrganizationViewProps {
  adminUser?: AdminUser | null;
  onNavigate?: (tab: string) => void;
}
```
```tsx
export default function OrganizationView({ adminUser, onNavigate }: OrganizationViewProps) {
  const [activeSubTab, setActiveSubTab] = useState<
    | 'overview'
    | 'departments'
    | 'sub-organizations'
    | 'authentication'
    | 'security'
    | 'quotas'
    | 'domains'
    | 'activity'
    | 'invitations'
  >('overview');
```

**AFTER (`Zepwire.Web/src/components/OrganizationView.tsx`, lines 1–60 and 87–135)**:
```tsx
import React, { useState, useEffect } from 'react';
import {
  Briefcase,
  Users,
  Shield,
  Plus,
  Trash2,
  Edit2,
  Check,
  X,
  Building2,
  Globe,
  Mail,
  Lock,
  AlertTriangle,
  RefreshCw,
  Copy,
  ExternalLink,
  ChevronRight,
  Search,
  Filter,
  Download,
  Upload,
  CheckCircle2,
  XCircle,
  Clock,
  Activity,
  Server,
  HardDrive,
  Cpu,
  Wifi,
  Terminal,
  FileText,
  CreditCard,
  Settings,
  UserCheck,
  KeyRound,
  Key,
  Paintbrush,
  Layers,
  ArrowUpRight,
  Sparkles,
  Info,
  HelpCircle,
  Eye,
  EyeOff
} from 'lucide-react';
import { api, OrganizationData, SubOrganization, SsoSettingsData } from '../lib/api';
import { AdminUser, Device, AuditLog } from '../types';
import { usePermission } from '../hooks/usePermission';
import { PERMISSIONS, isOrganizationAdmin } from '../lib/permissions';
import BrandingView from './BrandingView';
import ApiKeysView from './ApiKeysView';

interface OrganizationViewProps {
  adminUser?: AdminUser | null;
  activeOrgId?: string;
  initialSubTab?: 'branding' | 'api-keys';
  onNavigate?: (tab: string) => void;
}
```
```tsx
export default function OrganizationView({ adminUser, activeOrgId, initialSubTab, onNavigate }: OrganizationViewProps) {
  const hasBrandingPerm = usePermission(PERMISSIONS.BRANDING_VIEW);
  const hasApiKeysPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);
  const isOrgAdmin = isOrganizationAdmin(adminUser);
  const canAccessBranding = isOrgAdmin && hasBrandingPerm;
  const canAccessApiKeys = isOrgAdmin && hasApiKeysPerm;

  const [activeSubTab, setActiveSubTab] = useState<
    | 'overview'
    | 'departments'
    | 'sub-organizations'
    | 'authentication'
    | 'security'
    | 'quotas'
    | 'domains'
    | 'activity'
    | 'invitations'
    | 'branding'
    | 'api-keys'
  >(() => {
    if (initialSubTab === 'branding' && canAccessBranding) return 'branding';
    if (initialSubTab === 'api-keys' && canAccessApiKeys) return 'api-keys';
    return 'overview';
  });

  const [managedOrgId, setManagedOrgId] = useState<string>(
    activeOrgId || adminUser?.organizationId || ''
  );

  useEffect(() => {
    if (activeOrgId) {
      setManagedOrgId(activeOrgId);
    } else if (adminUser?.organizationId && !managedOrgId) {
      setManagedOrgId(adminUser.organizationId);
    }
  }, [activeOrgId, adminUser?.organizationId]);

  useEffect(() => {
    if (initialSubTab === 'branding' && canAccessBranding) {
      setActiveSubTab('branding');
    } else if (initialSubTab === 'api-keys' && canAccessApiKeys) {
      setActiveSubTab('api-keys');
    }
  }, [initialSubTab, canAccessBranding, canAccessApiKeys]);
```

**BEFORE (`Zepwire.Web/src/components/OrganizationView.tsx`, lines 605–625 — Sub-Tab Navigation Bar end & Content start)**:
```tsx
        <button
          onClick={() => setActiveSubTab('activity')}
          className={`flex items-center space-x-2 px-4 py-2.5 rounded-lg text-sm font-medium transition-all whitespace-nowrap ${
            activeSubTab === 'activity'
              ? 'bg-blue-600 text-white shadow-lg shadow-blue-500/20'
              : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white hover:bg-slate-200/60 dark:hover:bg-slate-800/60'
          }`}
        >
          <Activity className="w-4 h-4" />
          <span>Org Activity</span>
        </button>
      </div>

      {/* Content Area */}
```

**AFTER (`Zepwire.Web/src/components/OrganizationView.tsx`, lines 605–680 — Sub-Tab Navigation Bar end & Content start)**:
```tsx
        <button
          onClick={() => setActiveSubTab('activity')}
          className={`flex items-center space-x-2 px-4 py-2.5 rounded-lg text-sm font-medium transition-all whitespace-nowrap ${
            activeSubTab === 'activity'
              ? 'bg-blue-600 text-white shadow-lg shadow-blue-500/20'
              : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white hover:bg-slate-200/60 dark:hover:bg-slate-800/60'
          }`}
        >
          <Activity className="w-4 h-4" />
          <span>Org Activity</span>
        </button>

        {canAccessBranding && (
          <button
            onClick={() => setActiveSubTab('branding')}
            data-testid="org-subtab-branding"
            className={`flex items-center space-x-2 px-4 py-2.5 rounded-lg text-sm font-medium transition-all whitespace-nowrap ${
              activeSubTab === 'branding'
                ? 'bg-blue-600 text-white shadow-lg shadow-blue-500/20'
                : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white hover:bg-slate-200/60 dark:hover:bg-slate-800/60'
            }`}
          >
            <Paintbrush className="w-4 h-4" />
            <span>Branding</span>
          </button>
        )}

        {canAccessApiKeys && (
          <button
            onClick={() => setActiveSubTab('api-keys')}
            data-testid="org-subtab-api-keys"
            className={`flex items-center space-x-2 px-4 py-2.5 rounded-lg text-sm font-medium transition-all whitespace-nowrap ${
              activeSubTab === 'api-keys'
                ? 'bg-blue-600 text-white shadow-lg shadow-blue-500/20'
                : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white hover:bg-slate-200/60 dark:hover:bg-slate-800/60'
            }`}
          >
            <Key className="w-4 h-4" />
            <span>API Keys</span>
          </button>
        )}
      </div>

      {/* Sub-Organization Target Selector for Branding & API Keys when MSP/Parent Org has Child Orgs */}
      {(activeSubTab === 'branding' || activeSubTab === 'api-keys') && subOrgs.length > 0 && (
        <div className="flex items-center justify-between bg-slate-100/80 dark:bg-slate-900/60 border border-slate-200 dark:border-slate-800 rounded-xl px-4 py-3">
          <div className="flex items-center space-x-2 text-sm text-slate-700 dark:text-slate-300">
            <Building2 className="w-4 h-4 text-blue-500" />
            <span className="font-medium">Target Organization Scope:</span>
          </div>
          <select
            aria-label="Target Organization Scope"
            value={managedOrgId}
            onChange={(e) => setManagedOrgId(e.target.value)}
            className="bg-white dark:bg-slate-800 border border-slate-300 dark:border-slate-700 rounded-lg px-3 py-1.5 text-sm text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-blue-500"
          >
            <option value={adminUser?.organizationId || orgData?.id || ''}>
              {orgData?.name || adminUser?.organizationName || 'Primary Organization'} (Parent)
            </option>
            {subOrgs.map((sub) => (
              <option key={sub.id} value={sub.id}>
                {sub.name} (Sub-Organization)
              </option>
            ))}
          </select>
        </div>
      )}

      {/* Content Area */}
      {activeSubTab === 'branding' && canAccessBranding && (
        <BrandingView
          adminUser={adminUser}
          activeOrgId={managedOrgId || activeOrgId || adminUser?.organizationId}
        />
      )}

      {activeSubTab === 'api-keys' && canAccessApiKeys && (
        <ApiKeysView
          adminUser={adminUser}
          activeOrgId={managedOrgId || activeOrgId || adminUser?.organizationId}
        />
      )}
```

---

#### 3.4.4 `Zepwire.Web/src/components/BrandingView.tsx` (Lines 1–221)
In `Zepwire.Web/src/components/BrandingView.tsx`:
1. Preserve `export default function BrandingView({ adminUser, activeOrgId, readOnly = false }: BrandingViewProps = {})` (default export with optional props so `<BrandingView />` and `<BrandingView adminUser={adminUser} activeOrgId={managedOrgId} />` both compile).
2. Use `const { allowed: hasBrandingPerm, disabledProps: brandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_VIEW);` (correctly destructuring `{ allowed, disabledProps }` instead of accessing `.disabled` directly on `usePermissionProps`!).
3. Compute `const isOrgAdmin = adminUser ? isOrganizationAdmin(adminUser) : useIsOrganizationAdmin();` and `const canManageBranding = !readOnly && isOrgAdmin && hasBrandingPerm;`. If `!isOrgAdmin || !hasBrandingPerm`, render a clear defense-in-depth access-restricted state instead of firing unauthorized mutations.
4. Pass `effectiveOrgId` (`activeOrgId || adminUser?.organizationId`) to `api.getBranding(effectiveOrgId, { requireOrgAdmin: true })`, `api.updateBranding(formData, effectiveOrgId)`, and `api.resetBranding(effectiveOrgId)` and re-fetch whenever `effectiveOrgId` changes.

**BEFORE (`Zepwire.Web/src/components/BrandingView.tsx`, lines 1–80)**:
```tsx
import React, { useState, useEffect } from 'react';
import { Paintbrush, Upload, RotateCcw, Save, Check, AlertCircle, Image as ImageIcon } from 'lucide-react';
import { api, BrandingInfo } from '../lib/api';

export default function BrandingView() {
  const [branding, setBranding] = useState<BrandingInfo>({
    product: 'Zepwire',
    primaryColor: '#2563eb',
    secondaryColor: '#1e40af',
  });
  const [productName, setProductName] = useState('Zepwire');
  const [primaryColor, setPrimaryColor] = useState('#2563eb');
  const [secondaryColor, setSecondaryColor] = useState('#1e40af');
  const [iconFile, setIconFile] = useState<File | null>(null);
  const [iconPreview, setIconPreview] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  useEffect(() => {
    fetchBranding();
  }, []);

  const fetchBranding = async () => {
    try {
      setLoading(true);
      const data = await api.getBranding();
      setBranding(data);
      setProductName(data.product || 'Zepwire');
      setPrimaryColor(data.primaryColor || '#2563eb');
      setSecondaryColor(data.secondaryColor || '#1e40af');
      if (data.icon && data.icon.length > 0) {
        setIconPreview(`data:image/png;base64,${data.icon}`);
      } else {
        setIconPreview(null);
      }
    } catch (err: any) {
      setError(err.message || 'Failed to load branding settings');
    } finally {
      setLoading(false);
    }
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setError(null);
    setSuccess(null);

    try {
      const formData = new FormData();
      formData.append('productName', productName);
      formData.append('primaryColor', primaryColor);
      formData.append('secondaryColor', secondaryColor);
      if (iconFile) {
        formData.append('icon', iconFile);
      }

      const updated = await api.updateBranding(formData);
      setBranding(updated);
      setIconFile(null);
      if (updated.icon && updated.icon.length > 0) {
        setIconPreview(`data:image/png;base64,${updated.icon}`);
      }
      setSuccess('Branding updated successfully!');
      setTimeout(() => setSuccess(null), 3000);
    } catch (err: any) {
      setError(err.message || 'Failed to update branding');
    } finally {
      setSaving(false);
    }
  };

  const handleReset = async () => {
    if (!confirm('Reset all branding settings to Zepwire defaults?')) return;
    setSaving(true);
    setError(null);
    try {
      const reset = await api.resetBranding();
```

**AFTER (`Zepwire.Web/src/components/BrandingView.tsx`, lines 1–115 and 200–245)**:
```tsx
import React, { useState, useEffect } from 'react';
import { Paintbrush, Upload, RotateCcw, Save, Check, AlertCircle, Image as ImageIcon, ShieldAlert } from 'lucide-react';
import { api, BrandingInfo } from '../lib/api';
import { AdminUser } from '../types';
import { usePermissionProps, useIsOrganizationAdmin } from '../hooks/usePermission';
import { PERMISSIONS, isOrganizationAdmin } from '../lib/permissions';

export interface BrandingViewProps {
  adminUser?: AdminUser | null;
  activeOrgId?: string;
  readOnly?: boolean;
}

export default function BrandingView({ adminUser, activeOrgId, readOnly = false }: BrandingViewProps = {}) {
  const { allowed: hasBrandingPerm, disabledProps: brandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_VIEW);
  const contextIsOrgAdmin = useIsOrganizationAdmin();
  const isOrgAdmin = adminUser ? isOrganizationAdmin(adminUser) : contextIsOrgAdmin;
  const canManageBranding = !readOnly && isOrgAdmin && hasBrandingPerm;
  const effectiveOrgId = activeOrgId || adminUser?.organizationId;

  const [branding, setBranding] = useState<BrandingInfo>({
    product: 'Zepwire',
    primaryColor: '#2563eb',
    secondaryColor: '#1e40af',
  });
  const [productName, setProductName] = useState('Zepwire');
  const [primaryColor, setPrimaryColor] = useState('#2563eb');
  const [secondaryColor, setSecondaryColor] = useState('#1e40af');
  const [iconFile, setIconFile] = useState<File | null>(null);
  const [iconPreview, setIconPreview] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  useEffect(() => {
    if (!isOrgAdmin || !hasBrandingPerm) {
      setLoading(false);
      return;
    }
    fetchBranding();
  }, [effectiveOrgId, isOrgAdmin, hasBrandingPerm]);

  const fetchBranding = async () => {
    try {
      setLoading(true);
      setError(null);
      const data = await api.getBranding(effectiveOrgId, { requireOrgAdmin: true });
      setBranding(data);
      setProductName(data.product || 'Zepwire');
      setPrimaryColor(data.primaryColor || '#2563eb');
      setSecondaryColor(data.secondaryColor || '#1e40af');
      if (data.icon && data.icon.length > 0) {
        setIconPreview(`data:image/png;base64,${data.icon}`);
      } else {
        setIconPreview(null);
      }
    } catch (err: any) {
      setError(err.message || 'Failed to load branding settings');
    } finally {
      setLoading(false);
    }
  };

  if (!isOrgAdmin || !hasBrandingPerm) {
    return (
      <div className="p-6 bg-amber-50 dark:bg-amber-950/30 border border-amber-200 dark:border-amber-800/60 rounded-xl flex items-center space-x-3 text-amber-800 dark:text-amber-300">
        <ShieldAlert className="w-5 h-5 shrink-0" />
        <span className="text-sm font-medium">
          Organization Administrator privileges and Branding permissions are required to view or modify organization branding.
        </span>
      </div>
    );
  }

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canManageBranding) return;
    setSaving(true);
    setError(null);
    setSuccess(null);

    try {
      const formData = new FormData();
      formData.append('productName', productName.trim().slice(0, 25));
      formData.append('primaryColor', primaryColor.trim().slice(0, 7));
      formData.append('secondaryColor', secondaryColor.trim().slice(0, 7));
      if (iconFile) {
        formData.append('icon', iconFile);
      }

      const updated = await api.updateBranding(formData, effectiveOrgId);
      setBranding(updated);
      setIconFile(null);
      if (updated.icon && updated.icon.length > 0) {
        setIconPreview(`data:image/png;base64,${updated.icon}`);
      }
      setSuccess('Branding updated successfully!');
      setTimeout(() => setSuccess(null), 3000);
    } catch (err: any) {
      setError(err.message || 'Failed to update branding');
    } finally {
      setSaving(false);
    }
  };

  const handleReset = async () => {
    if (!canManageBranding) return;
    if (!confirm('Reset all branding settings to Zepwire defaults?')) return;
    setSaving(true);
    setError(null);
    try {
      const reset = await api.resetBranding(effectiveOrgId);
```
And on the Reset and Save buttons in `BrandingView.tsx` (`lines 195-217`):
```tsx
            <button
              type="button"
              onClick={handleReset}
              disabled={saving || !canManageBranding}
              {...brandingDisabledProps}
              className="flex items-center px-4 py-2 border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800 text-slate-600 dark:text-slate-300 rounded-lg text-sm font-medium transition-colors disabled:opacity-50"
            >
              <RotateCcw className="w-4 h-4 mr-2" />
              Reset to Default
            </button>
            <button
              type="submit"
              disabled={saving || !canManageBranding}
              {...brandingDisabledProps}
              className="flex items-center px-5 py-2 bg-blue-600 hover:bg-blue-500 text-white rounded-lg text-sm font-medium transition-colors disabled:opacity-50"
            >
              <Save className="w-4 h-4 mr-2" />
              {saving ? 'Saving...' : 'Save Branding'}
            </button>
```

---

#### 3.4.5 `Zepwire.Web/src/components/ApiKeysView.tsx` (Lines 1–140)
In `Zepwire.Web/src/components/ApiKeysView.tsx`:
1. Preserve `export default function ApiKeysView({ adminUser, activeOrgId, readOnly = false }: ApiKeysViewProps = {})` (default export with optional props).
2. Keep the existing destructured `usePermissionProps` calls (`const { allowed: canCreatePerm, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);` and `const { allowed: canDeletePerm, disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);`) and also check `usePermission(PERMISSIONS.API_KEYS_VIEW)` + `isOrganizationAdmin`.
3. Compute `const canCreate = !readOnly && isOrgAdmin && canCreatePerm;` and `const canDelete = !readOnly && isOrgAdmin && canDeletePerm;`.
4. Pass `effectiveOrgId` (`activeOrgId || adminUser?.organizationId`) to `api.getApiKeys(effectiveOrgId)`, `api.createApiKey(newKeyName, effectiveOrgId)`, `api.renameApiKey(keyId, editName.trim(), effectiveOrgId)`, and `api.deleteApiKey(id, effectiveOrgId)` and re-fetch whenever `effectiveOrgId` changes.

**BEFORE (`Zepwire.Web/src/components/ApiKeysView.tsx`, lines 1–138)**:
```tsx
import React, { useState, useEffect } from 'react';
import { Key, Plus, Trash2, Copy, Check, AlertCircle, ShieldAlert, Clock, Terminal, Edit2, X, BookOpen, Code, ChevronDown, ChevronRight, Lock, Zap, CheckCircle2 } from 'lucide-react';
import { api } from '../lib/api';
import { usePermissionProps } from '../hooks/usePermission';
import { PERMISSIONS } from '../lib/permissions';

interface ApiKey {
  id: string;
  name: string;
  keyPrefix: string;
  createdAt: string;
  lastUsedAt?: string;
}

export default function ApiKeysView() {
  const { allowed: canCreate, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
  const { allowed: canDelete, disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);
  const [keys, setKeys] = useState<ApiKey[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [newKeyName, setNewKeyName] = useState('');
  const [creating, setCreating] = useState(false);
  const [createdSecret, setCreatedSecret] = useState<{ name: string; secret: string } | null>(null);
  const [copied, setCopied] = useState(false);
  const [copiedSnippet, setCopiedSnippet] = useState<string | null>(null);
  const [editingKeyId, setEditingKeyId] = useState<string | null>(null);
  const [editName, setEditName] = useState('');
  const [renaming, setRenaming] = useState(false);
  const [activeDocSection, setActiveDocSection] = useState<'quickstart' | 'auth' | 'endpoints' | 'examples'>('quickstart');
  const [selectedLang, setSelectedLang] = useState<'curl' | 'powershell' | 'python' | 'javascript'>('curl');

  useEffect(() => {
    fetchKeys();
  }, []);

  const fetchKeys = async () => {
    try {
      setLoading(true);
      const data = await api.getApiKeys();
      setKeys(data);
      setError(null);
    } catch (err: any) {
      setError(err.message || 'Failed to load API keys');
    } finally {
      setLoading(false);
    }
  };

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newKeyName.trim()) return;
    setCreating(true);
    setError(null);
    try {
      const result = await api.createApiKey(newKeyName.trim());
      setCreatedSecret({ name: result.name, secret: result.secret });
      setNewKeyName('');
      await fetchKeys();
    } catch (err: any) {
      setError(err.message || 'Failed to create API key');
    } finally {
      setCreating(false);
    }
  };

  const handleDelete = async (id: string, name: string) => {
    if (!confirm(`Are you sure you want to revoke the API key "${name}"? Any integrations using this key will immediately stop working.`)) {
      return;
    }
    try {
      await api.deleteApiKey(id);
      setKeys(keys.filter(k => k.id !== id));
    } catch (err: any) {
      setError(err.message || 'Failed to revoke API key');
    }
  };

  const handleStartRename = (key: ApiKey) => {
    setEditingKeyId(key.id);
    setEditName(key.name);
  };

  const handleCancelRename = () => {
    setEditingKeyId(null);
    setEditName('');
  };

  const handleRename = async (keyId: string) => {
    if (!editName.trim()) return;
    setRenaming(true);
    setError(null);
    try {
      await api.renameApiKey(keyId, editName.trim());
      setKeys(keys.map(k => k.id === keyId ? { ...k, name: editName.trim() } : k));
      setEditingKeyId(null);
      setEditName('');
    } catch (err: any) {
      setError(err.message || 'Failed to rename API key');
    } finally {
      setRenaming(false);
    }
  };
```

**AFTER (`Zepwire.Web/src/components/ApiKeysView.tsx`, lines 1–160)**:
```tsx
import React, { useState, useEffect } from 'react';
import { Key, Plus, Trash2, Copy, Check, AlertCircle, ShieldAlert, Clock, Terminal, Edit2, X, BookOpen, Code, ChevronDown, ChevronRight, Lock, Zap, CheckCircle2 } from 'lucide-react';
import { api } from '../lib/api';
import { AdminUser } from '../types';
import { usePermission, usePermissionProps, useIsOrganizationAdmin } from '../hooks/usePermission';
import { PERMISSIONS, isOrganizationAdmin } from '../lib/permissions';

interface ApiKey {
  id: string;
  name: string;
  organizationId?: string;
  keyPrefix: string;
  createdAt: string;
  lastUsedAt?: string;
}

export interface ApiKeysViewProps {
  adminUser?: AdminUser | null;
  activeOrgId?: string;
  readOnly?: boolean;
}

export default function ApiKeysView({ adminUser, activeOrgId, readOnly = false }: ApiKeysViewProps = {}) {
  const hasViewPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);
  const { allowed: canCreatePerm, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
  const { allowed: canDeletePerm, disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);
  const contextIsOrgAdmin = useIsOrganizationAdmin();
  const isOrgAdmin = adminUser ? isOrganizationAdmin(adminUser) : contextIsOrgAdmin;
  const canCreate = !readOnly && isOrgAdmin && canCreatePerm;
  const canDelete = !readOnly && isOrgAdmin && canDeletePerm;
  const effectiveOrgId = activeOrgId || adminUser?.organizationId;

  const [keys, setKeys] = useState<ApiKey[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [newKeyName, setNewKeyName] = useState('');
  const [creating, setCreating] = useState(false);
  const [createdSecret, setCreatedSecret] = useState<{ name: string; secret: string } | null>(null);
  const [copied, setCopied] = useState(false);
  const [copiedSnippet, setCopiedSnippet] = useState<string | null>(null);
  const [editingKeyId, setEditingKeyId] = useState<string | null>(null);
  const [editName, setEditName] = useState('');
  const [renaming, setRenaming] = useState(false);
  const [activeDocSection, setActiveDocSection] = useState<'quickstart' | 'auth' | 'endpoints' | 'examples'>('quickstart');
  const [selectedLang, setSelectedLang] = useState<'curl' | 'powershell' | 'python' | 'javascript'>('curl');

  useEffect(() => {
    if (!isOrgAdmin || !hasViewPerm) {
      setLoading(false);
      return;
    }
    fetchKeys();
  }, [effectiveOrgId, isOrgAdmin, hasViewPerm]);

  const fetchKeys = async () => {
    try {
      setLoading(true);
      const data = await api.getApiKeys(effectiveOrgId);
      setKeys(data);
      setError(null);
    } catch (err: any) {
      setError(err.message || 'Failed to load API keys');
    } finally {
      setLoading(false);
    }
  };

  if (!isOrgAdmin || !hasViewPerm) {
    return (
      <div className="p-6 bg-amber-50 dark:bg-amber-950/30 border border-amber-200 dark:border-amber-800/60 rounded-xl flex items-center space-x-3 text-amber-800 dark:text-amber-300">
        <ShieldAlert className="w-5 h-5 shrink-0" />
        <span className="text-sm font-medium">
          Organization Administrator privileges and API Keys permissions are required to view or manage organization API keys.
        </span>
      </div>
    );
  }

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canCreate || !newKeyName.trim()) return;
    setCreating(true);
    setError(null);
    try {
      const result = await api.createApiKey(newKeyName.trim(), effectiveOrgId);
      setCreatedSecret({ name: result.name, secret: result.secret });
      setNewKeyName('');
      await fetchKeys();
    } catch (err: any) {
      setError(err.message || 'Failed to create API key');
    } finally {
      setCreating(false);
    }
  };

  const handleDelete = async (id: string, name: string) => {
    if (!canDelete) return;
    if (!confirm(`Are you sure you want to revoke the API key "${name}"? Any integrations using this key will immediately stop working.`)) {
      return;
    }
    try {
      await api.deleteApiKey(id, effectiveOrgId);
      setKeys(keys.filter(k => k.id !== id));
    } catch (err: any) {
      setError(err.message || 'Failed to revoke API key');
    }
  };

  const handleStartRename = (key: ApiKey) => {
    if (!canCreate) return;
    setEditingKeyId(key.id);
    setEditName(key.name);
  };

  const handleCancelRename = () => {
    setEditingKeyId(null);
    setEditName('');
  };

  const handleRename = async (keyId: string) => {
    if (!canCreate || !editName.trim()) return;
    setRenaming(true);
    setError(null);
    try {
      await api.renameApiKey(keyId, editName.trim(), effectiveOrgId);
      setKeys(keys.map(k => k.id === keyId ? { ...k, name: editName.trim() } : k));
      setEditingKeyId(null);
      setEditName('');
    } catch (err: any) {
      setError(err.message || 'Failed to rename API key');
    } finally {
      setRenaming(false);
    }
  };
```

---
