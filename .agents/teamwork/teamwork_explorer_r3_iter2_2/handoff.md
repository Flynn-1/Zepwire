# Explorer Handoff Report — `teamwork_explorer_r3_iter2_2`

**Core Summary**: Adding `"Tenant Administrator"` to `PermissionResolver.OrganizationAdminRoles` (`Server/Auth/PermissionResolver.cs:14-21`) and `'tenant administrator'` to `ORG_ADMIN_ROLES` (plus `'Tenant Administrator'` in `DEFAULT_ROLE_PERMISSIONS` / `ROLE_HIERARCHY`) in `Zepwire.Web/src/lib/permissions.ts:79-163` eliminates the split-brain RBAC discrepancy identified in Challenge 2 (`teamwork_challenger_r3_2/handoff.md`). Adding `setCreatedSecret(null)` inside the `effectiveOrgId` and `zepwire_org_switched` `useEffect` hooks in `Zepwire.Web/src/components/ApiKeysView.tsx:62-75` resolves Observation 1 (`teamwork_reviewer_r3_1/handoff.md`).

---

## 1. Observation

### 1.1 `Server/Auth/PermissionResolver.cs` (Lines 14–38 and 125–156)
- **Exact File Path**: `/Users/sam/Documents/zepwire/Server/Auth/PermissionResolver.cs`
- **Lines 14–28 (`OrganizationAdminRoles` & `IsOrganizationAdmin`)**:
  ```csharp
  14:     private static readonly HashSet<string> OrganizationAdminRoles = new(StringComparer.OrdinalIgnoreCase)
  15:     {
  16:         "Server Administrator",
  17:         "System Administrator",
  18:         "MSP Administrator",
  19:         "IT Administrator"
  20:     };
  21: 
  22:     public static bool IsOrganizationAdmin(ZepwireUser? user)
  23:     {
  24:         if (user is null) return false;
  25:         if (user.IsServerAdmin || user.IsRootServerAdmin || user.IsAdministrator) return true;
  26:         var role = user.UserOptions?.Role?.Trim();
  27:         return !string.IsNullOrEmpty(role) && OrganizationAdminRoles.Contains(role);
  28:     }
  ```
- **Lines 125–133 (`ResolvePermissions`)**:
  ```csharp
  125:         var raw = LookupPermissions(normalizedRole, config);
  126:         if (raw is null)
  127:         {
  128:             var defaults = new RolePermissionConfig();
  129:             raw = LookupPermissions(normalizedRole, defaults)
  130:                  ?? (normalizedRole.IndexOf("Admin", StringComparison.OrdinalIgnoreCase) >= 0
  131:                      ? defaults.Permissions["MSP Administrator"]
  132:                      : defaults.Permissions["Support Technician"]);
  133:         }
  ```
- **Lines 147–150 (`ResolvePermissions` role-specific permission grant)**:
  ```csharp
  147:         if (normalizedRole.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase))
  148:         {
  149:             result.Add("users:manage-permissions");
  150:         }
  ```

### 1.2 `Zepwire.Web/src/lib/permissions.ts` (Lines 79–114, 157–162, 308–320)
- **Exact File Path**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts`
- **Lines 79–87 (`ROLE_HIERARCHY`)**:
  ```ts
  79: export const ROLE_HIERARCHY: Record<string, number> = {
  80:   'Server Administrator': 110,
  81:   'System Administrator': 100,
  82:   'MSP Administrator': 90,
  83:   'IT Administrator': 80,
  84:   'IT Security Specialist': 60,
  85:   'Network Engineer': 40,
  86:   'Support Technician': 20,
  87: };
  ```
- **Lines 98–113 (`ORG_ADMIN_ROLES` & `isOrganizationAdmin`)**:
  ```ts
  98: export const ORG_ADMIN_ROLES = [
  99:   'server administrator',
  100:   'system administrator',
  101:   'msp administrator',
  102:   'it administrator',
  103: ] as const;
  104: 
  105: /** Check whether a user holds organization-level or server-level administrator privileges */
  106: export function isOrganizationAdmin(
  107:   user?: { role?: string; isServerAdmin?: boolean; isAdministrator?: boolean } | null
  108: ): boolean {
  109:   if (!user) return false;
  110:   if (user.isServerAdmin || user.isAdministrator) return true;
  111:   const normalizedRole = (user.role || '').trim().toLowerCase();
  112:   return (ORG_ADMIN_ROLES as readonly string[]).includes(normalizedRole);
  113: }
  ```
- **Lines 157–162 (`DEFAULT_ROLE_PERMISSIONS`) & Lines 308–319 (`resolvePermissions`)**:
  ```ts
  157: export const DEFAULT_ROLE_PERMISSIONS: Record<string, PermissionId[]> = {
  158:   'Server Administrator': ALL_PERMISSION_IDS,
  159:   'System Administrator': ALL_PERMISSION_IDS,
  160:   'MSP Administrator': ALL_PERMISSION_IDS,
  161:   'IT Administrator': ALL_PERMISSION_IDS,
  ```
  ```ts
  308:     // 2. Fallback to DEFAULT_ROLE_PERMISSIONS (case-insensitive)
  309:     const defaultKey = Object.keys(DEFAULT_ROLE_PERMISSIONS).find(
  310:       k => k.trim().toLowerCase() === lowerRole
  311:     );
  312:     const defaults = defaultKey ? DEFAULT_ROLE_PERMISSIONS[defaultKey] : (DEFAULT_ROLE_PERMISSIONS['Support Technician'] ?? [PERMISSIONS.INVENTORY_VIEW]);
  313:     defaults.forEach(p => resultSet.add(p));
  314:   }
  315: 
  316:   // IT Administrator always has USERS_MANAGE_PERMISSIONS to manage their org's RBAC
  317:   if (lowerRole === 'it administrator') {
  318:     resultSet.add(PERMISSIONS.USERS_MANAGE_PERMISSIONS);
  319:   }
  ```

### 1.3 `Zepwire.Web/src/components/ApiKeysView.tsx` (Lines 56–75)
- **Exact File Path**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx`
- **Lines 56–75**:
  ```tsx
  56:   useEffect(() => {
  57:     if (propActiveOrgId && propActiveOrgId !== effectiveOrgId) {
  58:       setEffectiveOrgId(propActiveOrgId);
  59:     }
  60:   }, [propActiveOrgId]);
  61: 
  62:   useEffect(() => {
  63:     fetchKeys(effectiveOrgId);
  64:   }, [effectiveOrgId]);
  65: 
  66:   useEffect(() => {
  67:     const handleOrgSwitch = (e: Event) => {
  68:       const customEvent = e as CustomEvent<{ orgId?: string }>;
  69:       const nextOrg = customEvent.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
  70:       setEffectiveOrgId(nextOrg);
  71:       fetchKeys(nextOrg);
  72:     };
  73:     window.addEventListener('zepwire_org_switched', handleOrgSwitch);
  74:     return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  75:   }, [adminUser?.organizationId]);
  ```

### 1.4 Frontend Unit Test Suites (`permissions.test.ts` & `security.test.ts`)
- **`/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.test.ts` (lines 49–57)**:
  ```ts
  49:   test('isOrganizationAdmin accurately identifies organization and server admins', () => {
  50:     expect(isOrganizationAdmin(null)).toBe(false);
  51:     expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: false, isServerAdmin: false })).toBe(false);
  52:     expect(isOrganizationAdmin({ role: 'L1 Technician', isAdministrator: false, isServerAdmin: false })).toBe(false);
  53:     expect(isOrganizationAdmin({ role: 'MSP Administrator', isAdministrator: false, isServerAdmin: false })).toBe(true);
  54:     expect(isOrganizationAdmin({ role: 'IT Administrator', isAdministrator: false, isServerAdmin: false })).toBe(true);
  55:     expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: true, isServerAdmin: false })).toBe(true);
  56:     expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: false, isServerAdmin: true })).toBe(true);
  57:   });
  ```
- **`/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/security.test.ts` (lines 35–41)**:
  ```ts
  35:   test('Admin permissions map branding and api-keys to centralized organization tab', () => {
  36:     const adminPerms = resolvePermissions('IT Administrator', false, null);
  37:     const tabs = deriveAllowedTabs(adminPerms);
  38:     expect(tabs).toContain('organization');
  39:     expect(tabs).not.toContain('branding');
  40:     expect(tabs).not.toContain('api-keys');
  41:   });
  ```

---

## 2. Logic Chain

### 2.1 Aligning `"Tenant Administrator"` Across Backend (`PermissionResolver.cs`) and Frontend (`permissions.ts`)
1. In `Server/Auth/PermissionResolver.cs:130-132`, when `ResolvePermissions` is called with `role = "Tenant Administrator"`, `LookupPermissions` returns `null` and falls back to `defaults.Permissions["MSP Administrator"]` because `"Tenant Administrator"` contains `"Admin"`.
2. However, in `Server/Auth/PermissionResolver.cs:14-20`, `OrganizationAdminRoles` only lists `"Server Administrator"`, `"System Administrator"`, `"MSP Administrator"`, and `"IT Administrator"`. Consequently, if a user has `UserOptions.Role = "Tenant Administrator"` and `IsAdministrator = false`, `ResolvePermissions` grants full organization admin permissions (`"branding"`, `"api-keys:view"`, `"api-keys:create"`, `"api-keys:delete"`), whereas `PermissionResolver.IsOrganizationAdmin(user)` (`lines 22-28`) returns `false` — causing `ApiKeysController` and `BrandingController` to reject the user with `403 Forbid`.
3. Adding `"Tenant Administrator"` to `OrganizationAdminRoles` (`Server/Auth/PermissionResolver.cs:14-21`) and including `normalizedRole.Equals("Tenant Administrator", StringComparison.OrdinalIgnoreCase)` at `line 147` makes `IsOrganizationAdmin` and `ResolvePermissions` 100% consistent.
4. On the frontend (`Zepwire.Web/src/lib/permissions.ts`), adding `'tenant administrator'` to `ORG_ADMIN_ROLES` (`lines 98-104`), `'Tenant Administrator': ALL_PERMISSION_IDS` to `DEFAULT_ROLE_PERMISSIONS` (`lines 157-163`), and `'Tenant Administrator': 80` to `ROLE_HIERARCHY` (`lines 79-88`) ensures `isOrganizationAdmin({ role: 'Tenant Administrator', isAdministrator: false, isServerAdmin: false })` returns `true` and `resolvePermissions('Tenant Administrator', false, null)` grants the same permissions as `'IT Administrator'`.
5. None of the existing assertions in `permissions.test.ts` (`lines 1-59`) or `security.test.ts` (`lines 1-43`) conflict with adding `'tenant administrator'`; all existing non-admin negative cases (`'Support Technician'`, `'L1 Technician'`) remain `false`, and a new assertion for `'Tenant Administrator'` can be added to `permissions.test.ts:55`.

### 2.2 Clearing `createdSecret` on Organization Switch in `Zepwire.Web/src/components/ApiKeysView.tsx`
1. In `Zepwire.Web/src/components/ApiKeysView.tsx:35`, `createdSecret` holds the one-time API key secret banner (`lines 197-228`) after a key is generated in the current organization.
2. In `Zepwire.Web/src/components/ApiKeysView.tsx:62-64`, when `effectiveOrgId` changes (either via the `activeOrgId` prop from `OrganizationView` at lines 56–60 or via `zepwire_org_switched` at lines 66–75), `fetchKeys(effectiveOrgId)` is called, but `setCreatedSecret(null)` is not called (unlike `implementation_plan.md:439, 446`).
3. Calling `setCreatedSecret(null);` at the start of the `useEffect` on `[effectiveOrgId]` (`line 63`) and inside `handleOrgSwitch` (`line 70`, along with `setRenamingKeyId(null); setDeleteTargetId(null);` if desired, or directly `setCreatedSecret(null);`) guarantees that switching organizations immediately dismisses any displayed secret banner from the previous organization.

---

## 3. Caveats

- `Server/Auth/OrganizationAdminRequirementHandler.cs:33-36` is an older policy handler not used by `BrandingController` or `ApiKeysController` (which use `PermissionResolver.IsOrganizationAdmin(user)`), though if touched in the future it could also delegate to `PermissionResolver.IsOrganizationAdmin(user)`. Within our assigned scope (`Server/Auth/PermissionResolver.cs`, `Zepwire.Web/src/lib/permissions.ts`, and `Zepwire.Web/src/components/ApiKeysView.tsx`), only those three files (plus optional test assertions in `permissions.test.ts`) are needed.

---

## 4. Conclusion & Exact Line-by-Line Prescriptions

### Fix 1: `Server/Auth/PermissionResolver.cs` (Lines 14–21 and 147–151)
**Target File**: `/Users/sam/Documents/zepwire/Server/Auth/PermissionResolver.cs`

```csharp
// BEFORE (lines 14-21):
    private static readonly HashSet<string> OrganizationAdminRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Server Administrator",
        "System Administrator",
        "MSP Administrator",
        "IT Administrator"
    };

// AFTER (lines 14-22):
    private static readonly HashSet<string> OrganizationAdminRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Server Administrator",
        "System Administrator",
        "MSP Administrator",
        "IT Administrator",
        "Tenant Administrator"
    };
```

And at lines 147–151 of `/Users/sam/Documents/zepwire/Server/Auth/PermissionResolver.cs`:
```csharp
// BEFORE (lines 147-150):
        if (normalizedRole.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase))
        {
            result.Add("users:manage-permissions");
        }

// AFTER (lines 148-152):
        if (normalizedRole.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase) ||
            normalizedRole.Equals("Tenant Administrator", StringComparison.OrdinalIgnoreCase))
        {
            result.Add("users:manage-permissions");
        }
```

---

### Fix 2: `Zepwire.Web/src/lib/permissions.ts` (Lines 79–87, 98–103, 157–162, 316–319)
**Target File**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts`

```ts
// BEFORE (lines 79-87):
export const ROLE_HIERARCHY: Record<string, number> = {
  'Server Administrator': 110,
  'System Administrator': 100,
  'MSP Administrator': 90,
  'IT Administrator': 80,
  'IT Security Specialist': 60,
  'Network Engineer': 40,
  'Support Technician': 20,
};

// AFTER:
export const ROLE_HIERARCHY: Record<string, number> = {
  'Server Administrator': 110,
  'System Administrator': 100,
  'MSP Administrator': 90,
  'IT Administrator': 80,
  'Tenant Administrator': 80,
  'IT Security Specialist': 60,
  'Network Engineer': 40,
  'Support Technician': 20,
};
```

```ts
// BEFORE (lines 98-103):
export const ORG_ADMIN_ROLES = [
  'server administrator',
  'system administrator',
  'msp administrator',
  'it administrator',
] as const;

// AFTER:
export const ORG_ADMIN_ROLES = [
  'server administrator',
  'system administrator',
  'msp administrator',
  'it administrator',
  'tenant administrator',
] as const;
```

```ts
// BEFORE (lines 157-162):
export const DEFAULT_ROLE_PERMISSIONS: Record<string, PermissionId[]> = {
  'Server Administrator': ALL_PERMISSION_IDS,
  'System Administrator': ALL_PERMISSION_IDS,
  'MSP Administrator': ALL_PERMISSION_IDS,
  'IT Administrator': ALL_PERMISSION_IDS,

// AFTER:
export const DEFAULT_ROLE_PERMISSIONS: Record<string, PermissionId[]> = {
  'Server Administrator': ALL_PERMISSION_IDS,
  'System Administrator': ALL_PERMISSION_IDS,
  'MSP Administrator': ALL_PERMISSION_IDS,
  'IT Administrator': ALL_PERMISSION_IDS,
  'Tenant Administrator': ALL_PERMISSION_IDS,
```

```ts
// BEFORE (lines 316-319):
  // IT Administrator always has USERS_MANAGE_PERMISSIONS to manage their org's RBAC
  if (lowerRole === 'it administrator') {
    resultSet.add(PERMISSIONS.USERS_MANAGE_PERMISSIONS);
  }

// AFTER:
  // IT Administrator / Tenant Administrator always has USERS_MANAGE_PERMISSIONS to manage their org's RBAC
  if (lowerRole === 'it administrator' || lowerRole === 'tenant administrator') {
    resultSet.add(PERMISSIONS.USERS_MANAGE_PERMISSIONS);
  }
```

**Corresponding Unit Test Addition in `/Users/sam/Documents/zepwire/Zepwire.Web/src/lib/permissions.test.ts` (lines 49–57)**:
```ts
// BEFORE (lines 49-57):
  test('isOrganizationAdmin accurately identifies organization and server admins', () => {
    expect(isOrganizationAdmin(null)).toBe(false);
    expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: false, isServerAdmin: false })).toBe(false);
    expect(isOrganizationAdmin({ role: 'L1 Technician', isAdministrator: false, isServerAdmin: false })).toBe(false);
    expect(isOrganizationAdmin({ role: 'MSP Administrator', isAdministrator: false, isServerAdmin: false })).toBe(true);
    expect(isOrganizationAdmin({ role: 'IT Administrator', isAdministrator: false, isServerAdmin: false })).toBe(true);
    expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: true, isServerAdmin: false })).toBe(true);
    expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: false, isServerAdmin: true })).toBe(true);
  });

// AFTER:
  test('isOrganizationAdmin accurately identifies organization and server admins', () => {
    expect(isOrganizationAdmin(null)).toBe(false);
    expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: false, isServerAdmin: false })).toBe(false);
    expect(isOrganizationAdmin({ role: 'L1 Technician', isAdministrator: false, isServerAdmin: false })).toBe(false);
    expect(isOrganizationAdmin({ role: 'MSP Administrator', isAdministrator: false, isServerAdmin: false })).toBe(true);
    expect(isOrganizationAdmin({ role: 'IT Administrator', isAdministrator: false, isServerAdmin: false })).toBe(true);
    expect(isOrganizationAdmin({ role: 'Tenant Administrator', isAdministrator: false, isServerAdmin: false })).toBe(true);
    expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: true, isServerAdmin: false })).toBe(true);
    expect(isOrganizationAdmin({ role: 'Support Technician', isAdministrator: false, isServerAdmin: true })).toBe(true);
  });
```

---

### Fix 3: `Zepwire.Web/src/components/ApiKeysView.tsx` (Lines 56–75)
**Target File**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx`

```tsx
// BEFORE (lines 56-75):
  useEffect(() => {
    if (propActiveOrgId && propActiveOrgId !== effectiveOrgId) {
      setEffectiveOrgId(propActiveOrgId);
    }
  }, [propActiveOrgId]);

  useEffect(() => {
    fetchKeys(effectiveOrgId);
  }, [effectiveOrgId]);

  useEffect(() => {
    const handleOrgSwitch = (e: Event) => {
      const customEvent = e as CustomEvent<{ orgId?: string }>;
      const nextOrg = customEvent.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setEffectiveOrgId(nextOrg);
      fetchKeys(nextOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

// AFTER (lines 56-77):
  useEffect(() => {
    if (propActiveOrgId && propActiveOrgId !== effectiveOrgId) {
      setEffectiveOrgId(propActiveOrgId);
    }
  }, [propActiveOrgId]);

  useEffect(() => {
    setCreatedSecret(null);
    fetchKeys(effectiveOrgId);
  }, [effectiveOrgId]);

  useEffect(() => {
    const handleOrgSwitch = (e: Event) => {
      const customEvent = e as CustomEvent<{ orgId?: string }>;
      const nextOrg = customEvent.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setCreatedSecret(null);
      setEffectiveOrgId(nextOrg);
      fetchKeys(nextOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);
```

---

## 5. Verification Method

After the worker applies the above changes:
1. Run Frontend Vitest unit and component tests:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web && npx vitest run
   ```
   *(Verify `permissions.test.ts`, `security.test.ts`, and `OrganizationView.test.tsx` all pass with 0 failures.)*
2. Run Frontend production build:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web && npm run build
   ```
   *(Verify 0 TypeScript or Vite build errors.)*
3. Run Backend unit and E2E tests:
   ```bash
   DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/Server.Tests/Server.Tests.csproj --no-restore -v normal
   DOTNET_CLI_HOME=/tmp HOME=/Users/sam dotnet test /Users/sam/Documents/zepwire/Tests/E2E.Tests/E2E.Tests.csproj --no-restore -v normal
   ```
   *(Verify 0 failures across `Server.Tests` and `E2E.Tests`.)*
