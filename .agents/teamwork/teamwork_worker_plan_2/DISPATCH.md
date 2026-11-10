## 2026-11-02T18:00:30Z

### Task Assignment: `teamwork_worker_plan_2` (Iteration 2 — Implementation Plan Remediation Worker)

- **Identity**: `teamwork_worker_plan_2` (`teamwork_worker`)
- **Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_2/`
- **Parent Orchestrator Conversation ID**: `a64da5a8-4b31-4ae0-8c71-f244f8c2696b`
- **Original Request Path**: `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md`

#### Mandatory Integrity Warning
> DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

#### Objective
Produce the revised, 100% compilation-accurate and codebase-aligned `implementation_plan.md` at `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_2/implementation_plan.md` that resolves every single finding from Gate 1 (`teamwork_reviewer_plan_2` and `teamwork_challenger_plan_2`, plus the minor refinements noted by `teamwork_reviewer_plan_1` and `teamwork_challenger_plan_1`), while strictly maintaining **R3 (zero modifications to any application codebase files outside `.agents/teamwork/`)**.

#### Mandatory Inputs to Read First
1. `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md`
2. `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md` (the Iteration 1 plan to revise)
3. `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_challenger_plan_2/handoff.md` (contains 6 critical C#/TS compilation/hook bugs and 4 high-severity `BEFORE` context mismatches with exact drop-in fixes)
4. `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_plan_2/handoff.md` (contains 2 critical and 2 major findings, including the `UserOptions.Role` vs `IsAdministrator` split across backend controllers/services/filters and `LoginController.cs`)
5. `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_plan_1/handoff.md` and `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_challenger_plan_1/handoff.md`

#### Exact Remediation Checklist (ALL Must Be Fixed in `implementation_plan.md`)
1. **[Backend Compile Fix #1 — `IsChildOrganizationAsync` vs `GetOrganizationById`]**:
   - In `BrandingController.cs` and `ApiKeysController.cs`, do NOT call a non-existent `_dataService.IsChildOrganizationAsync(...)` unless it is explicitly defined in `IOrganizationDataService.cs` and `DataService.cs`. Instead, use the existing `_dataService.GetOrganizationById(targetOrgId)` pattern (matching `ApiAuthorizationFilter.cs:82-86` and `DataService.cs`):
     ```csharp
     var targetOrgResult = _dataService.GetOrganizationById(targetOrgId);
     if (targetOrgResult.IsSuccess &&
         !string.IsNullOrEmpty(targetOrgResult.Value.ParentOrganizationId) &&
         targetOrgResult.Value.ParentOrganizationId == user.OrganizationID)
     ```
2. **[Backend Compile Fix #2 — Remove non-existent `InputValidation.SanitizeString`]**:
   - `InputValidation` in `Shared/Helpers/InputValidation.cs` only has `IsValidOrganizationName`, `IsValidUserName`, `IsValidHostUrl`, `SanitizeDeviceName`, and `IsValidScriptContent` — it does NOT have `SanitizeString`.
   - In `DataService.cs` (`CreateApiToken`, `RenameApiToken`, `UpdateBrandingInfo`), replace all `InputValidation.SanitizeString(...)` calls with standard C# `.Trim()` and length validation:
     - Token name: `var cleanName = (tokenName ?? string.Empty).Trim(); if (string.IsNullOrWhiteSpace(cleanName) || cleanName.Length > 100) return Result.Fail<ApiToken>("Token name must be between 1 and 100 characters.");`
     - Product name: `var cleanProduct = string.IsNullOrWhiteSpace(productName) ? "Zepwire" : productName.Trim(); if (cleanProduct.Length > 25) cleanProduct = cleanProduct[..25];` (matching `[StringLength(25)]` in `BrandingInfo.cs:16`)
     - PrimaryColor / SecondaryColor: `Shared/Entities/BrandingInfo.cs:26-30` has `[StringLength(7)]` on `PrimaryColor` and `SecondaryColor`! Validate/truncate to max length `7` (e.g., `var cleanPrimary = string.IsNullOrWhiteSpace(primaryColor) ? null : primaryColor.Trim(); if (cleanPrimary != null && cleanPrimary.Length > 7) cleanPrimary = cleanPrimary[..7];`), NEVER 20!
3. **[Backend Compile Fix #3 — Remove non-existent `FileUploadSecurity.AllowedBrandingIconExtensions`]**:
   - `Server/Services/FileUploadSecurity.cs` does NOT have `AllowedBrandingIconExtensions`.
   - In `BrandingController.cs` `Post`, preserve the exact existing extension validation from `BrandingController.cs:66-74`:
     ```csharp
     var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
     if (ext == ".svg")
     {
         return BadRequest("SVG is not supported for branding icons (XSS risk).");
     }
     var allowedImageExts = new[] { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp" };
     if (!allowedImageExts.Contains(ext))
     {
         return BadRequest("Invalid image format.");
     }
     ```
     (Required by `T2_InvalidInput_BrandingDisallowedExtensionUpload_ReturnsBadRequest` in `Tests/E2E.Tests/Tier2_BoundaryAndCornerCasesTests.cs:319-341`!)
4. **[Backend RBAC Fix #4 — Unify `IsOrganizationAdmin(ZepwireUser? user)` Across `PermissionResolver.cs`, `BrandingController.cs`, `ApiKeysController.cs`, `DataService.cs`, `ApiAuthorizationFilter.cs`, `RequiresPermissionAttribute.cs`, and `LoginController.cs`]**:
   - In Zepwire, self-registered MSP/IT Admins (`LoginController.cs:155`) and users assigned `"MSP Administrator"` or `"System Administrator"` (`OrganizationManagementController.cs:135, 222`) have `user.IsAdministrator == false` and store their role in `user.UserOptions.Role`. Conversely, test fixtures (`E2ETestBase.cs:134-142`) set `IsAdministrator = true` with `UserOptions = null`.
   - Add a static helper `PermissionResolver.IsOrganizationAdmin(ZepwireUser? user)` in `Server/Auth/PermissionResolver.cs` (matching `OrganizationAdminRequirementHandler.cs:33-40` plus `"MSP Administrator"`):
     ```csharp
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
     ```
   - Also add `PermissionResolver.ResolveEffectiveRole(ZepwireUser? user)`:
     ```csharp
     public static string ResolveEffectiveRole(ZepwireUser? user)
     {
         if (user is null) return "Support Technician";
         if (user.IsRootServerAdmin) return "Root Server Administrator";
         if (user.IsServerAdmin) return "Server Administrator";
         if (!string.IsNullOrWhiteSpace(user.UserOptions?.Role)) return user.UserOptions.Role.Trim();
         return user.IsAdministrator ? "IT Administrator" : "Support Technician";
     }
     ```
   - Use `PermissionResolver.IsOrganizationAdmin(user)` in `BrandingController.AuthorizeOrganizationBrandingAdminAsync`, `ApiKeysController.ResolveEffectiveOrganizationIdAsync`, `DataService` (`CreateApiToken`, `DeleteApiToken`, `RenameApiToken`, `GetAllApiTokens`), and `ApiAuthorizationFilter.cs` (lines 76, 105, 116, 144).
   - Use `PermissionResolver.ResolveEffectiveRole(userResult.Value)` in `RequiresPermissionAttribute.cs:51` and `ApiAuthorizationFilter.cs:124`.
   - Add `Server/API/LoginController.cs` (lines 240–296, `Me()`) to the plan's modified file table (making **14 existing files to modify** + **5 `[NEW FILE]` test files** = **19 total files**):
     - In `LoginController.Me()`, remove `"branding"` and `"api-keys"` from the server-computed `allowedTabs` list (`lines 247, 253, 273-274`) and include `IsAdministrator = userResult.Value.IsAdministrator` in the anonymous object returned by `Ok(new { ... })` (`lines 283-296`) so `api.getMe()` (`data.isAdministrator`) receives the database flag!
5. **[Frontend Compile & Runtime Fix #5 — `usePermission` and `usePermissionProps` in `OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx`]**:
   - In `Zepwire.Web/src/hooks/usePermission.ts`:
     - `usePermission(permissionId: string): boolean` takes 1 string argument and returns `boolean`.
     - `usePermissionProps(permissionId: string)` returns `{ allowed: boolean; disabledProps: { disabled?: boolean; title?: string; style?: React.CSSProperties; 'aria-disabled'?: boolean } }`.
   - In `OrganizationView.tsx`, do NOT write `const { hasPermission } = usePermission();`. Instead write:
     ```ts
     const hasBrandingPerm = usePermission(PERMISSIONS.BRANDING_VIEW);
     const hasApiKeysPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);
     ```
     (or `const { hasPermission } = usePermissionContext();`).
   - In `BrandingView.tsx` and `ApiKeysView.tsx`, do NOT write `brandingPermProps.disabled` or `createPermProps.disabled`. Instead destructure `{ allowed, disabledProps }` (matching existing `ApiKeysView.tsx:32-33`):
     ```ts
     const { allowed: hasBrandingPerm, disabledProps: brandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_VIEW);
     const canManageBranding = !readOnly && hasBrandingPerm;
     ```
     and in `ApiKeysView.tsx`:
     ```ts
     const { allowed: canCreatePerm, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
     const { allowed: canDeletePerm, disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);
     ```
6. **[Frontend Compile Fix #6 — Default Exports, `BrandingViewProps`, and `api.ts` Exact Context]**:
   - `OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx` are all **default exports** (`export default function ...`). Use `import BrandingView from './BrandingView';` and `import ApiKeysView from './ApiKeysView';` in `OrganizationView.tsx`, and keep `export default function OrganizationView()`, `export default function BrandingView({ activeOrgId, readOnly = false }: BrandingViewProps = {})`, and `export default function ApiKeysView({ activeOrgId, readOnly = false }: ApiKeysViewProps = {})`.
   - In `Zepwire.Web/src/lib/api.ts`, remove any reference to non-existent `saveLocalApiKeys`, `getLocalApiKeys`, or `ApiKeyToken`. Show the actual `api.ts:28-31` (`getFetchOptions` already injects `X-OrganizationId` from `localStorage.getItem('activeOrgId')`), `api.ts:911-943` (`getBranding`, `updateBranding`), and `api.ts:1156-1180` (`getApiKeys`, `createApiKey`, `renameApiKey`, `revokeApiKey`), and show the exact addition of `resetBranding(orgId: string)` and optional `orgId?: string` override support if needed, plus `getMe()` (`api.ts:815-835`).
7. **[Frontend Context & UX Fix #7 — Exact `Sidebar.tsx`, `App.tsx`, and `DataService.cs` `BEFORE` Blocks]**:
   - In `Sidebar.tsx` (`lines 18-19, 103-123`), show the exact actual imports (`Paintbrush`, `Key` at lines 18–19) and the exact 19-item `allNavItems` array (`lines 103-123`, where `organization` uses `Briefcase` at line 112, `branding` is at line 113, `api-keys` is at line 114).
   - In `App.tsx` (`lines 57, 60, 120-122, 615-625, 879-899`), show the actual `const ApiKeysView = lazy(() => import('./components/ApiKeysView'));` and `const BrandingView = lazy(() => import('./components/BrandingView'));` lines, the actual `if (!allowedTabs.includes(currentTab))` guard at line 618, and the actual `switch (currentTab)` cases at lines 879–899. Normalize `'branding'` and `'api-keys'` to `'organization'` synchronously in `currentTab` state initialization AND at the top of `renderTabContent()` (before `if (!allowedTabs.includes(effectiveTab))`) so there is never a `<ForbiddenView />` render flash when redirecting legacy `#branding` / `#api-keys` or `localStorage.getItem('zepwire_current_tab')`!
   - In `IUserDataService.cs` (`line 36`) and `DataService.cs` (`lines 666-705, 780-803, 1121-1129, 2053-2075, 2077-2093, 2249-2275`), note that `RenameApiToken` already returns `Task<Result>` (only optional `string? organizationId = null` is added), and in `CreateApiToken`, `DeleteApiToken`, `RenameApiToken`, and `GetAllApiTokens`, look up the user with `x.Id == userNameOrId || x.UserName == userNameOrId` so both `User.Identity.Name` (`userName`) and `userId` callers work seamlessly.

#### Output Requirements
1. Write the complete, self-contained revised implementation plan to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_2/implementation_plan.md`.
2. Write `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_2/progress.md` and `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_plan_2/handoff.md`.
3. Send a message via `send_message` to `a64da5a8-4b31-4ae0-8c71-f244f8c2696b` when finished.

