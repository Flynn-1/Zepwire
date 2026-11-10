# Dispatch — teamwork_worker_r3_2 (Iteration 2 Implementation & Verification Worker)

## Identity & Workspace
- **Agent Name**: `teamwork_worker_r3_2`
- **Archetype**: `teamwork_worker`
- **Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_r3_2`
- **Parent Orchestrator Conversation ID**: `09aea20d-227d-4150-9dc5-7cb7893981ba`

## Mandatory Integrity Warning
> DO NOT CHEAT. All implementations must be genuine. DO NOT
> hardcode test results, create dummy/facade implementations, or
> circumvent the intended task. A teamwork_auditor will independently
> verify your work. Integrity violations WILL be detected and your
> work WILL be rejected.

## Required Reading (Read Before Making Changes)
1. Authoritative User Request: `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md`
2. Approved Implementation Plan: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_orchestrator_r2/implementation_plan.md`
3. Challenger 2 Feedback Report: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_challenger_r3_2/handoff.md`
4. Iteration 2 Explorer 1 Report (`DataService.ResetBranding` & `UpdateBrandingInfo`): `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_r3_iter2_1/handoff.md`
5. Iteration 2 Explorer 2 Report (`PermissionResolver.cs`, `permissions.ts`, `permissions.test.ts`, `ApiKeysView.tsx`): `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_r3_iter2_2/handoff.md`
6. Iteration 2 Explorer 3 Report (`Tier1_FeatureCoverageTests.cs`, `BrandingControllerTests.cs`): `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_r3_iter2_3/handoff.md`

## Write Ownership Boundaries (Exclusive Ownership)
You own the following files exclusively for Iteration 2 remediation:
1. `/Users/sam/Documents/zepwire/Server/Services/DataService.cs`
2. `/Users/sam/Documents/zepwire/Server/Auth/PermissionResolver.cs`
3. `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts`
4. `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.test.ts`
5. `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx`
6. `/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs`
7. `/Users/sam/Documents/zepwire/Tests/Server.Tests/BrandingControllerTests.cs`
8. `/Users/sam/Documents/zepwire/TEST_READY.md`

## Exact Remediation Tasks
1. **`/Users/sam/Documents/zepwire/Server/Services/DataService.cs`** (per `teamwork_explorer_r3_iter2_1/handoff.md` §4.1 & §4.2):
   - In `ResetBranding(string organizationId)` (around lines 2085–2101), reset `PrimaryColor` and `SecondaryColor` alongside `Product` and `Icon`:
     ```csharp
     organization.BrandingInfo.Product = "Zepwire";
     organization.BrandingInfo.Icon = Array.Empty<byte>();
     organization.BrandingInfo.PrimaryColor = "#2a80b9";
     organization.BrandingInfo.SecondaryColor = "#34495e";
     await dbContext.SaveChangesAsync();
     ```
   - In `UpdateBrandingInfo(string organizationId, string? productName, byte[]? iconBytes, string? primaryColor = null, string? secondaryColor = null)` (around lines 2265–2306), initialize `organization.BrandingInfo ??= new BrandingInfo { OrganizationId = organizationId };` and enforce `!string.IsNullOrWhiteSpace(...)`, `.Trim()`, and length truncation (`<= 25` for `Product`, `<= 7` for `PrimaryColor` and `SecondaryColor`).
2. **`/Users/sam/Documents/zepwire/Server/Auth/PermissionResolver.cs`** (per `teamwork_explorer_r3_iter2_2/handoff.md` §Fix 1):
   - Add `"Tenant Administrator"` to `OrganizationAdminRoles` (lines 14–21).
   - At lines 147–150, include `normalizedRole.Equals("Tenant Administrator", StringComparison.OrdinalIgnoreCase)` alongside `"IT Administrator"` for granting `"users:manage-permissions"`.
3. **`/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts` & `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.test.ts`** (per `teamwork_explorer_r3_iter2_2/handoff.md` §Fix 2):
   - Add `'Tenant Administrator': 80` to `ROLE_HIERARCHY`, `'tenant administrator'` to `ORG_ADMIN_ROLES`, `'Tenant Administrator': ALL_PERMISSION_IDS` to `DEFAULT_ROLE_PERMISSIONS`, and `lowerRole === 'tenant administrator'` in `resolvePermissions`.
   - Add `expect(isOrganizationAdmin({ role: 'Tenant Administrator', isAdministrator: false, isServerAdmin: false })).toBe(true);` to `permissions.test.ts`.
4. **`/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx`** (per `teamwork_explorer_r3_iter2_2/handoff.md` §Fix 3):
   - Call `setCreatedSecret(null);` inside the `useEffect` on `[effectiveOrgId]` and inside `handleOrgSwitch` so any displayed one-time API key secret banner is cleared on organization switch.
5. **`/Users/sam/Documents/zepwire/Tests/E2E.Tests/Tier1_FeatureCoverageTests.cs` & `/Users/sam/Documents/zepwire/Tests/Server.Tests/BrandingControllerTests.cs`** (per `teamwork_explorer_r3_iter2_3/handoff.md` §Prescription 1 & §Prescription 2):
   - In `Tier1_FeatureCoverageTests.cs` (`R3_Branding_Delete_ResetsOrganizationBrandingToDefaults`, lines 279–306), customize `Product`, `Icon`, `PrimaryColor` (`"#112233"`), and `SecondaryColor` (`"#445566"`), call `Delete`, and assert:
     ```csharp
     Assert.AreEqual("Zepwire", resetBranding.Product);
     Assert.AreEqual(0, resetBranding.Icon.Length);
     Assert.AreEqual("#2a80b9", resetBranding.PrimaryColor);
     Assert.AreEqual("#34495e", resetBranding.SecondaryColor);
     ```
   - In `BrandingControllerTests.cs` (`Post_And_Delete_AsOrgAdminForOwnOrg_UpdatesProductIconAndCustomColors`, lines 94–123), assert `Assert.AreEqual("#2a80b9", resetBranding.PrimaryColor);` and `Assert.AreEqual("#34495e", resetBranding.SecondaryColor);` after `Delete`.

## Mandatory Build & Test Verification
Run all 4 verification commands and ensure 0 errors and 0 failures:
1. `DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/Server.Tests/Server.Tests.csproj --no-restore -v normal`
2. `DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/E2E.Tests/E2E.Tests.csproj --no-restore -v normal`
3. `cd /Users/sam/Documents/zepwire/Zepwire.Web && npx vitest run`
4. `cd /Users/sam/Documents/zepwire/Zepwire.Web && npm run build`

Update `/Users/sam/Documents/zepwire/TEST_READY.md` if needed to reflect the latest verification timestamp/details, write your `handoff.md` in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_r3_2/handoff.md`, and notify `09aea20d-227d-4150-9dc5-7cb7893981ba` via `send_message`.


## 2026-11-02T21:42:14Z

You are `teamwork_worker_r3_2`, the Iteration 2 Implementation & Verification Worker for `teamwork_orchestrator_r3`.
Your working directory is `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_r3_2`.
Your parent orchestrator conversation ID is `09aea20d-227d-4150-9dc5-7cb7893981ba`.
