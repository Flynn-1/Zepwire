/**
 * Zepwire RBAC — Centralised Permission ID Registry
 * All permission strings live here. Import from this file to avoid typos.
 */

// ─── Permission ID constants ───────────────────────────────────────────────
export const PERMISSIONS = {
  // Inventory
  INVENTORY_VIEW:            'inventory:view',
  INVENTORY_EDIT:            'inventory:edit',
  INVENTORY_DELETE:          'inventory:delete',
  INVENTORY_EXPORT:          'inventory:export',
  INVENTORY_IMPORT:          'inventory:import',
  INVENTORY_ADD:             'inventory:add',
  INVENTORY_REMOTE_CONTROL:  'inventory:remote-control',
  INVENTORY_WAKE:            'inventory:wake',
  INVENTORY_UNINSTALL_AGENT: 'inventory:uninstall-agent',

  // Groups
  GROUPS_VIEW:         'groups:view',
  GROUPS_CREATE:       'groups:create',
  GROUPS_DELETE:       'groups:delete',
  GROUPS_ASSIGN:       'groups:assign',
  GROUPS_BULK_ASSIGN:  'groups:bulk-assign',
  GROUPS_REMOVE_DEVICE:'groups:remove-device',

  // Scripts
  SCRIPTS_VIEW:     'scripts:view',
  SCRIPTS_RUN:      'scripts:run',
  SCRIPTS_CREATE:   'scripts:create',
  SCRIPTS_DELETE:   'scripts:delete',
  SCRIPTS_SCHEDULE: 'scripts:schedule',

  // Remote Control
  REMOTE_CONTROL_VIEW:          'remote-control:view',
  REMOTE_CONTROL_CONNECT:       'remote-control:connect',
  REMOTE_CONTROL_VIEW_ONLY:     'remote-control:view-only',
  REMOTE_CONTROL_FILE_TRANSFER: 'remote-control:file-transfer',
  REMOTE_CONTROL_TERMINAL:      'remote-control:terminal',

  // User Management
  USERS_VIEW:               'users:view',
  USERS_INVITE:             'users:invite',
  USERS_DELETE:             'users:delete',
  USERS_CHANGE_ROLE:        'users:change-role',
  USERS_MANAGE_PERMISSIONS: 'users:manage-permissions',

  // Management
  ORGANIZATION_VIEW:   'organization',
  BRANDING_VIEW:       'branding',
  WEBHOOKS_VIEW:       'webhooks',
  DEPLOY_VIEW:         'deploy',
  DOWNLOADS_VIEW:      'downloads',
  APPS_VIEW:           'self-service-apps',

  // API Keys
  API_KEYS_VIEW:   'api-keys:view',
  API_KEYS_CREATE: 'api-keys:create',
  API_KEYS_DELETE: 'api-keys:delete',

  // Audit Logs
  AUDIT_LOGS_VIEW:   'audit-logs:view',
  AUDIT_LOGS_EXPORT: 'audit-logs:export',

  // Patching
  PATCHING_VIEW:    'patching:view',
  PATCHING_APPROVE: 'patching:approve',

  // Remediation
  REMEDIATION_VIEW:   'remediation:view',
  REMEDIATION_EDIT:   'remediation:edit',
  REMEDIATION_DELETE: 'remediation:delete',

  // Personal Data & Account Deletion
  PERSONAL_DATA_MANAGE: 'personal-data',
} as const;

/** Role hierarchy ranks (higher number = higher authority) */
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

export function getRoleRank(roleName: string): number {
  if (!roleName) return 0;
  const normalized = roleName.trim();
  const match = Object.keys(ROLE_HIERARCHY).find(
    r => r.toLowerCase() === normalized.toLowerCase()
  );
  return match ? ROLE_HIERARCHY[match] : 30; // Custom roles default to rank 30
}

export const ORG_ADMIN_ROLES = [
  'server administrator',
  'system administrator',
  'msp administrator',
  'it administrator',
  'tenant administrator',
] as const;

/** Check whether a user holds organization-level or server-level administrator privileges */
export function isOrganizationAdmin(
  user?: { role?: string; isServerAdmin?: boolean; isAdministrator?: boolean } | null
): boolean {
  if (!user) return false;
  if (user.isServerAdmin || user.isAdministrator) return true;
  const normalizedRole = (user.role || '').trim().toLowerCase();
  return (ORG_ADMIN_ROLES as readonly string[]).includes(normalizedRole);
}

/** Check if caller is allowed to modify target user's role based on hierarchy */
export function canModifyUserRole(
  callerRole: string,
  isCallerServerAdmin: boolean,
  targetRole: string,
  newRole?: string
): { allowed: boolean; reason?: string } {
  if (isCallerServerAdmin || (callerRole && (callerRole.trim().toLowerCase() === 'server administrator' || callerRole.trim().toLowerCase() === 'system administrator' || callerRole.trim().toLowerCase() === 'msp administrator'))) {
    return { allowed: true };
  }

  const callerRank = getRoleRank(callerRole);
  const targetRank = getRoleRank(targetRole);

  // Lower level user cannot modify any user with equal or higher rank
  if (targetRank >= callerRank) {
    return {
      allowed: false,
      reason: `Hierarchy Restriction: Your role rank (${callerRole}) cannot modify a user with an equal or higher role rank (${targetRole}).`
    };
  }

  // Lower level user cannot assign a role with rank >= caller's rank
  if (newRole) {
    const newRank = getRoleRank(newRole);
    if (newRank >= callerRank) {
      return {
        allowed: false,
        reason: `Hierarchy Restriction: You cannot grant a role rank equal to or higher than your own.`
      };
    }
  }

  return { allowed: true };
}

export type PermissionId = typeof PERMISSIONS[keyof typeof PERMISSIONS];

/** All 39 permission IDs as a flat array */
export const ALL_PERMISSION_IDS: PermissionId[] = Object.values(PERMISSIONS);

// ─── Default permissions seeded per built-in role ─────────────────────────
export const DEFAULT_ROLE_PERMISSIONS: Record<string, PermissionId[]> = {
  'Server Administrator': ALL_PERMISSION_IDS,
  'System Administrator': ALL_PERMISSION_IDS,
  'MSP Administrator': ALL_PERMISSION_IDS,
  'IT Administrator': ALL_PERMISSION_IDS,
  'Tenant Administrator': ALL_PERMISSION_IDS,

  'Support Technician': [
    PERMISSIONS.INVENTORY_VIEW,
    PERMISSIONS.GROUPS_VIEW,
    PERMISSIONS.REMOTE_CONTROL_VIEW,
    PERMISSIONS.REMOTE_CONTROL_CONNECT,
    PERMISSIONS.REMOTE_CONTROL_VIEW_ONLY,
    PERMISSIONS.AUDIT_LOGS_VIEW,
  ],

  'Network Engineer': [
    PERMISSIONS.INVENTORY_VIEW,
    PERMISSIONS.INVENTORY_EDIT,
    PERMISSIONS.GROUPS_VIEW,
    PERMISSIONS.GROUPS_CREATE,
    PERMISSIONS.GROUPS_ASSIGN,
    PERMISSIONS.GROUPS_BULK_ASSIGN,
    PERMISSIONS.GROUPS_REMOVE_DEVICE,
    PERMISSIONS.SCRIPTS_VIEW,
    PERMISSIONS.SCRIPTS_RUN,
    PERMISSIONS.REMOTE_CONTROL_VIEW,
    PERMISSIONS.REMOTE_CONTROL_CONNECT,
    PERMISSIONS.REMOTE_CONTROL_VIEW_ONLY,
    PERMISSIONS.REMOTE_CONTROL_TERMINAL,
    PERMISSIONS.PATCHING_VIEW,
  ],

  'IT Security Specialist': [
    PERMISSIONS.INVENTORY_VIEW,
    PERMISSIONS.GROUPS_VIEW,
    PERMISSIONS.USERS_VIEW,
    PERMISSIONS.AUDIT_LOGS_VIEW,
    PERMISSIONS.AUDIT_LOGS_EXPORT,
    PERMISSIONS.REMEDIATION_VIEW,
    PERMISSIONS.REMEDIATION_EDIT,
    PERMISSIONS.PATCHING_VIEW,
    PERMISSIONS.PATCHING_APPROVE,
  ],
};

/** Legacy tab string mapping to grant full category permissions for backwards compatibility */
const LEGACY_TAB_MAP: Record<string, PermissionId[]> = {
  'inventory': [
    PERMISSIONS.INVENTORY_VIEW,
    PERMISSIONS.INVENTORY_EDIT,
    PERMISSIONS.INVENTORY_DELETE,
    PERMISSIONS.INVENTORY_EXPORT,
    PERMISSIONS.INVENTORY_IMPORT,
    PERMISSIONS.INVENTORY_ADD,
    PERMISSIONS.INVENTORY_REMOTE_CONTROL,
    PERMISSIONS.INVENTORY_WAKE,
    PERMISSIONS.INVENTORY_UNINSTALL_AGENT,
  ],
  'groups': [
    PERMISSIONS.GROUPS_VIEW,
    PERMISSIONS.GROUPS_CREATE,
    PERMISSIONS.GROUPS_DELETE,
    PERMISSIONS.GROUPS_ASSIGN,
    PERMISSIONS.GROUPS_BULK_ASSIGN,
    PERMISSIONS.GROUPS_REMOVE_DEVICE,
  ],
  'scripts': [
    PERMISSIONS.SCRIPTS_VIEW,
    PERMISSIONS.SCRIPTS_RUN,
    PERMISSIONS.SCRIPTS_CREATE,
    PERMISSIONS.SCRIPTS_DELETE,
    PERMISSIONS.SCRIPTS_SCHEDULE,
  ],
  'remote-control': [
    PERMISSIONS.REMOTE_CONTROL_VIEW,
    PERMISSIONS.REMOTE_CONTROL_CONNECT,
    PERMISSIONS.REMOTE_CONTROL_FILE_TRANSFER,
    PERMISSIONS.REMOTE_CONTROL_TERMINAL,
  ],
  'user-management': [
    PERMISSIONS.USERS_VIEW,
    PERMISSIONS.USERS_INVITE,
    PERMISSIONS.USERS_DELETE,
    PERMISSIONS.USERS_CHANGE_ROLE,
  ],
  'api-keys': [
    PERMISSIONS.API_KEYS_VIEW,
    PERMISSIONS.API_KEYS_CREATE,
    PERMISSIONS.API_KEYS_DELETE,
  ],
  'audit-logs': [
    PERMISSIONS.AUDIT_LOGS_VIEW,
    PERMISSIONS.AUDIT_LOGS_EXPORT,
  ],
  'patching': [
    PERMISSIONS.PATCHING_VIEW,
    PERMISSIONS.PATCHING_APPROVE,
  ],
  'remediation': [
    PERMISSIONS.REMEDIATION_VIEW,
    PERMISSIONS.REMEDIATION_EDIT,
    PERMISSIONS.REMEDIATION_DELETE,
  ],
};

/**
 * Resolve the full permission set for a given role, expanding any legacy tab IDs
 * into sub-permissions and falling back to DEFAULT_ROLE_PERMISSIONS.
 */
export function resolvePermissions(
  role: string,
  isServerAdmin: boolean,
  permissionsConfig: { permissions: Record<string, string[]> } | null
): Set<string> {
  const normalizedRole = (role || '').trim();
  const lowerRole = normalizedRole.toLowerCase();

  // Only an actual host/server admin should receive host infrastructure permissions.
  // Tenant roles such as "System Administrator" must not implicitly get
  // server-config/server-logs access unless explicitly granted via isServerAdmin.
  if (isServerAdmin) {
    const all = new Set<string>(ALL_PERMISSION_IDS);
    all.add('server-config');
    all.add('server-logs');
    all.add('server-tenants');
    return all;
  }

  // 1. Try exact or case-insensitive match in permissionsConfig
  let configPerms = permissionsConfig?.permissions?.[normalizedRole];

  if (!configPerms && permissionsConfig?.permissions) {
    const matchingKey = Object.keys(permissionsConfig.permissions).find(
      k => k.trim().toLowerCase() === lowerRole
    );
    if (matchingKey) {
      configPerms = permissionsConfig.permissions[matchingKey];
    }
  }

  const resultSet = new Set<string>();

  if (configPerms && Array.isArray(configPerms)) {
    for (const item of configPerms) {
      if (LEGACY_TAB_MAP[item]) {
        LEGACY_TAB_MAP[item].forEach(p => resultSet.add(p));
      } else {
        resultSet.add(item);
      }
    }
  } else {
    // 2. Fallback to DEFAULT_ROLE_PERMISSIONS (case-insensitive)
    const defaultKey = Object.keys(DEFAULT_ROLE_PERMISSIONS).find(
      k => k.trim().toLowerCase() === lowerRole
    );
    const defaults = defaultKey ? DEFAULT_ROLE_PERMISSIONS[defaultKey] : (DEFAULT_ROLE_PERMISSIONS['Support Technician'] ?? [PERMISSIONS.INVENTORY_VIEW]);
    defaults.forEach(p => resultSet.add(p));
  }

  // IT Administrator / Tenant Administrator always has USERS_MANAGE_PERMISSIONS to manage their org's RBAC
  if (lowerRole === 'it administrator' || lowerRole === 'tenant administrator') {
    resultSet.add(PERMISSIONS.USERS_MANAGE_PERMISSIONS);
  }

  if (!isServerAdmin) {
    resultSet.delete('server-config');
    resultSet.delete('server-logs');
    resultSet.delete('server-tenants');
  }

  return resultSet;
}

/**
 * Derive the list of allowed top-level tab IDs from a resolved permission set.
 */
export function deriveAllowedTabs(permissionSet: Set<string>): string[] {
  const tabs = new Set<string>();
  tabs.add('dashboard');
  tabs.add('account');
  tabs.add('about');

  // 1. Inventory & Device Detail tabs (requires inventory:view or legacy inventory)
  if (permissionSet.has(PERMISSIONS.INVENTORY_VIEW) || permissionSet.has('inventory')) {
    tabs.add('inventory');
    tabs.add('mdm');
    tabs.add('software-management');
    tabs.add('hardware-details');
    tabs.add('device-services');
    tabs.add('device-files');
    tabs.add('device-software');
    tabs.add('device-processes');
    tabs.add('device-registry');
    tabs.add('device-logs');
    tabs.add('device-events');
    tabs.add('device-tasks');
    tabs.add('device-health');
    tabs.add('device-security');
    tabs.add('device-network');
  }

  // 2. Category tabs (strictly required view permission)
  if (permissionSet.has(PERMISSIONS.GROUPS_VIEW) || permissionSet.has('groups')) tabs.add('groups');
  if (permissionSet.has(PERMISSIONS.SCRIPTS_VIEW) || permissionSet.has('scripts')) tabs.add('scripts');
  if (permissionSet.has(PERMISSIONS.REMOTE_CONTROL_VIEW) || permissionSet.has('remote-control')) tabs.add('remote-control');
  if (permissionSet.has(PERMISSIONS.USERS_VIEW) || permissionSet.has('user-management')) tabs.add('user-management');
  if (permissionSet.has(PERMISSIONS.AUDIT_LOGS_VIEW) || permissionSet.has('audit-logs')) tabs.add('audit-logs');
  if (permissionSet.has(PERMISSIONS.PATCHING_VIEW) || permissionSet.has('patching')) tabs.add('patching');
  if (permissionSet.has(PERMISSIONS.REMEDIATION_VIEW) || permissionSet.has('remediation')) tabs.add('remediation');

  // 3. Single-toggle Management tabs (Branding and API Keys are centralized inside Organization)
  if (
    permissionSet.has(PERMISSIONS.ORGANIZATION_VIEW) ||
    permissionSet.has('organization') ||
    permissionSet.has(PERMISSIONS.BRANDING_VIEW) ||
    permissionSet.has('branding') ||
    permissionSet.has(PERMISSIONS.API_KEYS_VIEW) ||
    permissionSet.has('api-keys')
  ) {
    tabs.add('organization');
  }
  if (permissionSet.has(PERMISSIONS.WEBHOOKS_VIEW) || permissionSet.has('webhooks')) tabs.add('webhooks');
  if (permissionSet.has(PERMISSIONS.DEPLOY_VIEW) || permissionSet.has('deploy')) tabs.add('deploy');
  if (permissionSet.has(PERMISSIONS.DOWNLOADS_VIEW) || permissionSet.has('downloads')) tabs.add('downloads');
  if (permissionSet.has(PERMISSIONS.APPS_VIEW) || permissionSet.has('self-service-apps')) tabs.add('self-service-apps');

  // 4. Host Infrastructure tabs
  if (permissionSet.has('server-config')) tabs.add('server-config');
  if (permissionSet.has('server-logs')) tabs.add('server-logs');
  if (permissionSet.has('server-tenants')) tabs.add('server-tenants');

  return Array.from(tabs);
}
