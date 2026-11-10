import { describe, test, expect } from 'vitest';
import { resolvePermissions, deriveAllowedTabs, PERMISSIONS } from '../lib/permissions';

describe('Permissions Security Gates', () => {
  test('Host Super Admin resolves all administrative permissions', () => {
    const adminPerms = resolvePermissions('Support Technician', true, null);
    expect(adminPerms.has('server-config')).toBe(true);
    expect(adminPerms.has('server-logs')).toBe(true);
    expect(adminPerms.has(PERMISSIONS.INVENTORY_VIEW)).toBe(true);
  });

  test('Tenant System Admin does NOT receive server logs or server config', () => {
    const tenantPerms = resolvePermissions('System Administrator', false, null);
    expect(tenantPerms.has('server-config')).toBe(false);
    expect(tenantPerms.has('server-logs')).toBe(false);
    expect(tenantPerms.has(PERMISSIONS.INVENTORY_VIEW)).toBe(true);
  });

  test('Support Technician receives dashboard and inventory tabs only', () => {
    const techPerms = resolvePermissions('Support Technician', false, null);
    const tabs = deriveAllowedTabs(techPerms);
    expect(tabs.includes('server-config')).toBe(false);
    expect(tabs.includes('server-logs')).toBe(false);
    expect(tabs.includes('dashboard')).toBe(true);
  });

  test('L1 Technician has restricted permissions matrix', () => {
    const l1Perms = resolvePermissions('L1 Technician', false, null);
    expect(l1Perms.has(PERMISSIONS.INVENTORY_VIEW)).toBe(true);
    expect(l1Perms.has('server-config')).toBe(false);
    expect(l1Perms.has(PERMISSIONS.BRANDING_VIEW)).toBe(false);
    expect(l1Perms.has(PERMISSIONS.API_KEYS_VIEW)).toBe(false);
  });

  test('Admin permissions map branding and api-keys to centralized organization tab', () => {
    const adminPerms = resolvePermissions('IT Administrator', false, null);
    const tabs = deriveAllowedTabs(adminPerms);
    expect(tabs).toContain('organization');
    expect(tabs).not.toContain('branding');
    expect(tabs).not.toContain('api-keys');
  });
});
