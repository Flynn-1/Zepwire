import React from 'react';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach } from 'vitest';
import OrganizationView from './OrganizationView';
import Sidebar from './Sidebar';
import { PermissionProvider } from '../context/PermissionContext';
import { AdminUser } from '../types';
import { api } from '../lib/api';

vi.mock('../lib/api', () => ({
  api: {
    getOrganization: vi.fn(),
    getOrgConfig: vi.fn(),
    getOrgAgentStats: vi.fn(),
    getDeviceGroupsForOrg: vi.fn(),
    getOrgUsers: vi.fn(),
    getOrgInvites: vi.fn(),
    getAllOrganizations: vi.fn(),
    getBranding: vi.fn(),
    updateBranding: vi.fn(),
    resetBranding: vi.fn(),
    getApiKeys: vi.fn(),
    createApiKey: vi.fn(),
    renameApiKey: vi.fn(),
    deleteApiKey: vi.fn(),
    addActivity: vi.fn(),
  },
}));

const mockAdminUser: AdminUser = {
  id: 'admin-1',
  name: 'MSP Admin',
  email: 'admin@org1.test',
  role: 'MSP Administrator',
  avatar: '',
  organizationId: 'org-1',
  isServerAdmin: false,
  isAdministrator: true,
  isMspAccount: true,
  allowedTabs: ['dashboard', 'organization'],
  allowedPermissions: ['organization:view', 'branding:view', 'api-keys:view'],
};

const mockTechUser: AdminUser = {
  id: 'tech-1',
  name: 'Support Tech',
  email: 'tech@org1.test',
  role: 'Support Technician',
  avatar: '',
  organizationId: 'org-1',
  isServerAdmin: false,
  isAdministrator: false,
  isMspAccount: false,
  allowedTabs: ['dashboard', 'organization'],
  allowedPermissions: ['organization:view'],
};

describe('OrganizationView Centralized Sub-Tabs & RBAC', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();

    vi.mocked(api.getOrganization).mockImplementation(async (orgId?: string) => ({
      id: orgId || 'org-1',
      name: orgId === 'org-child-2' ? 'Client Beta Org' : 'Primary Alpha Org',
      isDefault: orgId !== 'org-child-2',
    }));
    vi.mocked(api.getOrgConfig).mockResolvedValue({
      allowApiLogin: true,
      require2FA: false,
      enforceAttendedAccess: false,
      remoteControlRequiresAuthentication: true,
      remoteControlNotifyUser: true,
      enableRemoteControlRecording: false,
      recordingRetentionDays: 60,
      bannedDevices: [],
    });
    vi.mocked(api.getOrgAgentStats).mockResolvedValue({
      totalDevices: 4,
      onlineDevices: 3,
      outdatedDevices: 0,
      currentVersion: '1.0.0',
    });
    vi.mocked(api.getDeviceGroupsForOrg).mockResolvedValue([]);
    vi.mocked(api.getOrgUsers).mockResolvedValue([
      { id: 'admin-1', userName: 'admin@org1.test', email: 'admin@org1.test', isAdmin: true },
    ]);
    vi.mocked(api.getOrgInvites).mockResolvedValue([]);
    vi.mocked(api.getAllOrganizations).mockResolvedValue({
      activeOrganizationId: 'org-1',
      organizations: [
        { id: 'org-1', name: 'Primary Alpha Org', isDefault: true, deviceCount: 4, userCount: 1 },
        { id: 'org-child-2', name: 'Client Beta Org', isDefault: false, deviceCount: 2, userCount: 1 },
      ],
    });
    vi.mocked(api.getBranding).mockImplementation(async (orgId: string) => ({
      product: orgId === 'org-child-2' ? 'Beta Custom Brand' : 'Alpha Custom Brand',
      icon: null,
      primaryColor: '#0284c7',
      secondaryColor: '#0f172a',
    }));
    vi.mocked(api.getApiKeys).mockImplementation(async (orgId?: string) => [
      {
        id: `key-${orgId || 'org-1'}`,
        name: orgId === 'org-child-2' ? 'Beta Automation Key' : 'Alpha Automation Key',
        organizationID: orgId || 'org-1',
        lastUsed: undefined,
      },
    ]);
    vi.mocked(api.createApiKey).mockResolvedValue({
      Secret: 'zw_live_secret_token_value_123456',
      Key: { id: 'new-key-1', name: 'CI Pipeline Key' },
    });
  });

  test('Sidebar does not render top-level Branding or API Keys navigation buttons', () => {
    render(
      <Sidebar
        currentTab="organization"
        onTabChange={vi.fn()}
        adminUser={mockAdminUser}
        mobileMenuOpen={false}
        setMobileMenuOpen={vi.fn()}
        allowedTabs={['dashboard', 'organization', 'branding', 'api-keys']}
      />
    );

    expect(screen.getByText('Organization')).toBeInTheDocument();
    expect(screen.queryByText('Branding')).not.toBeInTheDocument();
    expect(screen.queryByText('API Keys')).not.toBeInTheDocument();
  });

  test('renders General, Members, Branding, and API Keys sub-tabs for Organization Admin and switches between them', async () => {
    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockAdminUser} />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.queryByText(/Loading organization/i)).not.toBeInTheDocument();
    });

    const generalTab = screen.getByTestId('org-subtab-general');
    const membersTab = screen.getByTestId('org-subtab-members');
    const brandingTab = screen.getByTestId('org-subtab-branding');
    const apiKeysTab = screen.getByTestId('org-subtab-api-keys');

    expect(generalTab).toBeInTheDocument();
    expect(membersTab).toBeInTheDocument();
    expect(brandingTab).toBeInTheDocument();
    expect(apiKeysTab).toBeInTheDocument();

    // Default tab is 'general' -> shows Organization Details
    expect(screen.getByText('Organization Details')).toBeInTheDocument();

    // Switch to Members & Invites
    fireEvent.click(membersTab);
    expect(screen.getByText('Invitations')).toBeInTheDocument();

    // Switch to Branding
    fireEvent.click(brandingTab);
    await waitFor(() => {
      expect(api.getBranding).toHaveBeenCalledWith('org-1');
    });
    expect(screen.getByDisplayValue('Alpha Custom Brand')).toBeInTheDocument();

    // Switch to API Keys
    fireEvent.click(apiKeysTab);
    await waitFor(() => {
      expect(api.getApiKeys).toHaveBeenCalledWith('org-1');
    });
    expect(screen.getByText('Alpha Automation Key')).toBeInTheDocument();
  });

  test('hides Branding and API Keys sub-tabs for non-admin Support Technician', async () => {
    render(
      <PermissionProvider user={mockTechUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockTechUser} initialSubTab="branding" />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.queryByText(/Loading organization/i)).not.toBeInTheDocument();
    });

    expect(screen.getByTestId('org-subtab-general')).toBeInTheDocument();
    expect(screen.getByTestId('org-subtab-members')).toBeInTheDocument();
    expect(screen.queryByTestId('org-subtab-branding')).not.toBeInTheDocument();
    expect(screen.queryByTestId('org-subtab-api-keys')).not.toBeInTheDocument();

    // Falls back safely to 'general' even when initialSubTab="branding" was passed
    expect(screen.getByText('Organization Details')).toBeInTheDocument();
  });

  test('propagates workspace switch (zepwire_org_switched) to embedded BrandingView and ApiKeysView', async () => {
    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockAdminUser} initialSubTab="api-keys" />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('Alpha Automation Key')).toBeInTheDocument();
    });
    expect(api.getApiKeys).toHaveBeenCalledWith('org-1');

    // Switch active organization via zepwire_org_switched event
    localStorage.setItem('activeOrgId', 'org-child-2');
    fireEvent(window, new CustomEvent('zepwire_org_switched', { detail: { orgId: 'org-child-2' } }));

    await waitFor(() => {
      expect(api.getApiKeys).toHaveBeenCalledWith('org-child-2');
      expect(screen.getByText('Beta Automation Key')).toBeInTheDocument();
    });

    // Switch to Branding sub-tab and verify it also uses org-child-2
    fireEvent.click(screen.getByTestId('org-subtab-branding'));
    await waitFor(() => {
      expect(api.getBranding).toHaveBeenCalledWith('org-child-2');
      expect(screen.getByDisplayValue('Beta Custom Brand')).toBeInTheDocument();
    });
  });
});
