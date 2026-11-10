import { describe, test, expect } from 'vitest';
import { resolvePermissions, deriveAllowedTabs, PERMISSIONS, isOrganizationAdmin } from './permissions';

describe('Permissions Tests', () => {
  test('Host Super Admin has all permissions', () => {
    const adminPerms = resolvePermissions('Support Technician', true, null);
    expect(adminPerms.has('server-config')).toBe(true);
    expect(adminPerms.has('server-logs')).toBe(true);
    expect(adminPerms.has(PERMISSIONS.INVENTORY_VIEW)).toBe(true);
    expect(adminPerms.has(PERMISSIONS.BRANDING_VIEW)).toBe(true);
    expect(adminPerms.has(PERMISSIONS.API_KEYS_VIEW)).toBe(true);
  });

  test('Tenant System Admin does not have server logs/config but has inventory, branding, and api-keys view', () => {
    const tenantPerms = resolvePermissions('System Administrator', false, null);
    expect(tenantPerms.has('server-config')).toBe(false);
    expect(tenantPerms.has('server-logs')).toBe(false);
    expect(tenantPerms.has(PERMISSIONS.INVENTORY_VIEW)).toBe(true);
    expect(tenantPerms.has(PERMISSIONS.BRANDING_VIEW)).toBe(true);
    expect(tenantPerms.has(PERMISSIONS.API_KEYS_VIEW)).toBe(true);
  });

  test('Support Technician allowed tabs are correct and lack branding/api-keys permissions', () => {
    const techPerms = resolvePermissions('Support Technician', false, null);
    const tabs = deriveAllowedTabs(techPerms);
    expect(tabs.includes('server-config')).toBe(false);
    expect(tabs.includes('server-logs')).toBe(false);
    expect(tabs.includes('dashboard')).toBe(true);
    expect(techPerms.has(PERMISSIONS.BRANDING_VIEW)).toBe(false);
    expect(techPerms.has(PERMISSIONS.API_KEYS_VIEW)).toBe(false);
  });

  test('deriveAllowedTabs centralizes branding and api-keys permissions into organization tab', () => {
    const adminPerms = resolvePermissions('MSP Administrator', false, null);
    const tabs = deriveAllowedTabs(adminPerms);
    expect(tabs).toContain('organization');
    expect(tabs).not.toContain('branding');
    expect(tabs).not.toContain('api-keys');

    const brandingOnlyTabs = deriveAllowedTabs(new Set([PERMISSIONS.BRANDING_VIEW]));
    expect(brandingOnlyTabs).toContain('organization');
    expect(brandingOnlyTabs).not.toContain('branding');

    const apiKeysOnlyTabs = deriveAllowedTabs(new Set([PERMISSIONS.API_KEYS_VIEW]));
    expect(apiKeysOnlyTabs).toContain('organization');
    expect(apiKeysOnlyTabs).not.toContain('api-keys');
  });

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
});
