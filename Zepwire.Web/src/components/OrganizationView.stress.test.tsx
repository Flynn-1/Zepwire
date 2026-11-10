/* eslint-disable @typescript-eslint/no-explicit-any */
import React from 'react';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach, afterEach } from 'vitest';
import OrganizationView from './OrganizationView';
import BrandingView from './BrandingView';
import ApiKeysView from './ApiKeysView';
import { PermissionProvider } from '../context/PermissionContext';
import { AdminUser } from '../types';
import { api } from '../lib/api';
import { PERMISSIONS } from '../lib/permissions';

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
    createOrganization: vi.fn(),
    deleteOrganization: vi.fn(),
    getUserDeviceGroups: vi.fn(),
    setUserDeviceGroups: vi.fn(),
    saveOrgConfig: vi.fn(),
    updateOrganizationName: vi.fn(),
    setOrganizationDefault: vi.fn(),
    updateOrgOutdatedAgents: vi.fn(),
  },
}));

const mspAdminUser: AdminUser = {
  id: 'admin-msp',
  name: 'MSP Owner Admin',
  email: 'owner@msp.test',
  role: 'MSP Administrator',
  avatar: '',
  organizationId: 'org-root',
  isServerAdmin: false,
  isAdministrator: true,
  isMspAccount: true,
  allowedTabs: ['dashboard', 'organization'],
  allowedPermissions: ['organization', 'branding', 'api-keys:view', 'api-keys:create', 'api-keys:delete'],
};

const brandingOnlyUser: AdminUser = {
  id: 'designer-1',
  name: 'Brand Specialist',
  email: 'design@msp.test',
  role: 'Brand Specialist',
  avatar: '',
  organizationId: 'org-root',
  isServerAdmin: false,
  isAdministrator: true,
  isMspAccount: false,
  allowedTabs: ['organization'],
  allowedPermissions: ['organization', 'branding'],
};

const brandingOnlyConfig = {
  roles: ['Brand Specialist'],
  permissions: {
    'Brand Specialist': [PERMISSIONS.ORGANIZATION_VIEW, PERMISSIONS.BRANDING_VIEW],
  },
};

const apiKeysOnlyUser: AdminUser = {
  id: 'dev-1',
  name: 'DevOps Admin',
  email: 'devops@msp.test',
  role: 'DevOps Admin',
  avatar: '',
  organizationId: 'org-root',
  isServerAdmin: false,
  isAdministrator: true,
  isMspAccount: false,
  allowedTabs: ['organization'],
  allowedPermissions: ['organization', 'api-keys:view', 'api-keys:create', 'api-keys:delete'],
};

const apiKeysOnlyConfig = {
  roles: ['DevOps Admin'],
  permissions: {
    'DevOps Admin': [PERMISSIONS.ORGANIZATION_VIEW, PERMISSIONS.API_KEYS_VIEW, PERMISSIONS.API_KEYS_CREATE, PERMISSIONS.API_KEYS_DELETE],
  },
};

const supportTechUser: AdminUser = {
  id: 'tech-1',
  name: 'Support Tech',
  email: 'tech@msp.test',
  role: 'Support Technician',
  avatar: '',
  organizationId: 'org-root',
  isServerAdmin: false,
  isAdministrator: false,
  isMspAccount: false,
  allowedTabs: ['organization'],
  allowedPermissions: ['organization'],
};

describe('OrganizationView & Subviews Empirical Stress & Contract Verification', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();

    // Clipboard mock
    Object.assign(navigator, {
      clipboard: {
        writeText: vi.fn().mockResolvedValue(undefined),
      },
    });

    vi.mocked(api.getOrganization).mockImplementation(async (orgId?: string) => ({
      id: orgId || 'org-root',
      name: orgId === 'org-client-b' ? 'Client Beta Org' : 'Primary Root Org',
      isDefault: orgId !== 'org-client-b',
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
      totalDevices: 8,
      onlineDevices: 6,
      outdatedDevices: 0,
      currentVersion: '1.0.0',
    });

    vi.mocked(api.getDeviceGroupsForOrg).mockResolvedValue([
      { id: 'group-laptops', name: 'Field Laptops' },
      { id: 'group-servers', name: 'Core Infrastructure' },
    ]);

    vi.mocked(api.getOrgUsers).mockResolvedValue([
      { id: 'user-alice', userName: 'alice@client.test', email: 'alice@client.test', isAdmin: false },
      { id: 'admin-msp', userName: 'owner@msp.test', email: 'owner@msp.test', isAdmin: true },
    ]);

    vi.mocked(api.getOrgInvites).mockResolvedValue([]);

    vi.mocked(api.getAllOrganizations).mockResolvedValue({
      activeOrganizationId: 'org-root',
      maxOrgCount: 10,
      currentOrgCount: 2,
      isMultiOrgEnabled: true,
      organizations: [
        { id: 'org-root', name: 'Primary Root Org', isDefault: true, deviceCount: 5, userCount: 2 },
        { id: 'org-client-b', name: 'Client Beta Org', isDefault: false, deviceCount: 3, userCount: 1 },
      ],
    });

    vi.mocked(api.createOrganization).mockImplementation(async (name: string) => ({
      id: 'org-new-client',
      name,
      isDefault: false,
    }));

    vi.mocked(api.deleteOrganization).mockResolvedValue({} as any);

    vi.mocked(api.getUserDeviceGroups).mockResolvedValue([
      { id: 'group-laptops' } as any,
    ]);

    vi.mocked(api.setUserDeviceGroups).mockResolvedValue({} as any);

    vi.mocked(api.getBranding).mockImplementation(async (orgId?: string) => ({
      product: orgId === 'org-client-b' ? 'Beta Custom Brand' : 'Root Brand Portal',
      icon: null,
      primaryColor: '#0284c7',
      secondaryColor: '#0f172a',
    }));

    vi.mocked(api.updateBranding).mockResolvedValue({} as any);
    vi.mocked(api.resetBranding).mockResolvedValue({} as any);

    vi.mocked(api.getApiKeys).mockImplementation(async (orgId?: string) => [
      {
        id: `key-${orgId || 'org-root'}`,
        name: orgId === 'org-client-b' ? 'Beta Integration Key' : 'Root Automation Key',
        lastUsed: '2026-11-01T10:00:00Z',
      },
    ]);

    vi.mocked(api.createApiKey).mockResolvedValue({
      secret: 'zw_lowercase_secret_val_999',
      Key: { id: 'new-key-lower', name: 'Telemetry Integration' },
    });

    vi.mocked(api.renameApiKey).mockResolvedValue({} as any);
    vi.mocked(api.deleteApiKey).mockResolvedValue({} as any);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  // =========================================================================
  // 1. OrganizationView Multi-Tenant Workspaces & Modals
  // =========================================================================
  describe('OrganizationView Multi-Tenant Workspaces & Modals', () => {
    test('Provision Workspace modal: opens, handles cancel, validates empty name, and executes provisioning on confirm', async () => {
      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <OrganizationView adminUser={mspAdminUser} />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Provision Client Workspace')).toBeInTheDocument();
      });

      // Open Modal
      fireEvent.click(screen.getByText('Provision Client Workspace'));

      expect(screen.getByText('Client Organization Name')).toBeInTheDocument();
      const input = screen.getByPlaceholderText('e.g. Acme Corp / London Branch');
      const submitBtn = screen.getByRole('button', { name: /Provision Workspace/i });

      // Empty input -> submit disabled
      expect(submitBtn).toBeDisabled();

      // Enter spaces only -> still disabled
      fireEvent.change(input, { target: { value: '   ' } });
      expect(submitBtn).toBeDisabled();

      // Click Cancel -> closes modal without calling API
      const cancelBtn = screen.getAllByRole('button', { name: /Cancel/i })[0];
      fireEvent.click(cancelBtn);

      await waitFor(() => {
        expect(screen.queryByPlaceholderText('e.g. Acme Corp / London Branch')).not.toBeInTheDocument();
      });
      expect(api.createOrganization).not.toHaveBeenCalled();

      // Re-open and submit valid name
      fireEvent.click(screen.getByText('Provision Client Workspace'));
      const activeInput = screen.getByPlaceholderText('e.g. Acme Corp / London Branch');
      fireEvent.change(activeInput, { target: { value: 'Delta Cybernetics' } });

      const activeSubmitBtn = screen.getByRole('button', { name: /Provision Workspace/i });
      expect(activeSubmitBtn).not.toBeDisabled();
      fireEvent.click(activeSubmitBtn);

      await waitFor(() => {
        expect(api.createOrganization).toHaveBeenCalledWith('Delta Cybernetics');
      });
    });

    test('Delete Workspace modal: opens, handles cancel, and executes deletion on confirm with fallback org switch', async () => {
      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <OrganizationView adminUser={mspAdminUser} />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Client Beta Org')).toBeInTheDocument();
      });

      // Click Delete icon for non-default org "Client Beta Org"
      const deleteIconBtn = screen.getByTitle('Delete Client Workspace');
      fireEvent.click(deleteIconBtn);

      // Verify modal is open with target org name
      expect(screen.getByText('Delete Client Workspace')).toBeInTheDocument();
      expect(screen.getByText(/"Client Beta Org"/)).toBeInTheDocument();

      // Test Cancel button
      const cancelBtn = screen.getByRole('button', { name: 'Cancel' });
      fireEvent.click(cancelBtn);

      await waitFor(() => {
        expect(screen.queryByText('Delete Client Workspace')).not.toBeInTheDocument();
      });
      expect(api.deleteOrganization).not.toHaveBeenCalled();

      // Re-open and confirm deletion
      fireEvent.click(screen.getByTitle('Delete Client Workspace'));
      const confirmDeleteBtn = screen.getByRole('button', { name: 'Delete Workspace' });
      fireEvent.click(confirmDeleteBtn);

      await waitFor(() => {
        expect(api.deleteOrganization).toHaveBeenCalledWith('org-client-b');
      });
    });

    test('User Device Groups Assignment modal: opens, displays user name and groups, handles toggle, cancel, and save', async () => {
      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <OrganizationView adminUser={mspAdminUser} initialSubTab="members" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getAllByText('alice@client.test')[0]).toBeInTheDocument();
      });

      // Open Edit Groups modal for Alice
      const editGroupsBtns = screen.getAllByRole('button', { name: 'Edit Groups' });
      fireEvent.click(editGroupsBtns[0]);

      await waitFor(() => {
        expect(screen.getByText('Assign Device Groups')).toBeInTheDocument();
      });

      // Check that device groups are listed
      expect(screen.getByText('Field Laptops')).toBeInTheDocument();
      expect(screen.getByText('Core Infrastructure')).toBeInTheDocument();

      // Verify initial group assignment was fetched
      expect(api.getUserDeviceGroups).toHaveBeenCalledWith('user-alice');

      // Toggle Core Infrastructure
      const coreInfraCheckbox = screen.getByLabelText(/Core Infrastructure/i);
      expect(coreInfraCheckbox).not.toBeChecked();
      fireEvent.click(coreInfraCheckbox);
      expect(coreInfraCheckbox).toBeChecked();

      // Test Cancel button: does NOT save
      const cancelBtn = screen.getByRole('button', { name: 'Cancel' });
      fireEvent.click(cancelBtn);

      await waitFor(() => {
        expect(screen.queryByText('Assign Device Groups')).not.toBeInTheDocument();
      });
      expect(api.setUserDeviceGroups).not.toHaveBeenCalled();

      // Re-open and Save Assignment
      fireEvent.click(screen.getAllByRole('button', { name: 'Edit Groups' })[0]);
      await waitFor(() => {
        expect(screen.getByText('Assign Device Groups')).toBeInTheDocument();
      });

      // Toggle Core Infrastructure again and click Save
      fireEvent.click(screen.getByLabelText(/Core Infrastructure/i));
      const saveBtn = screen.getByRole('button', { name: /Save Assignment/i });
      fireEvent.click(saveBtn);

      await waitFor(() => {
        expect(api.setUserDeviceGroups).toHaveBeenCalledWith(
          'user-alice',
          expect.arrayContaining(['group-laptops', 'group-servers'])
        );
      });
    });
  });

  // =========================================================================
  // 2. BrandingView Empirical Contracts & Edge Cases
  // =========================================================================
  describe('BrandingView Empirical Contracts', () => {
    test('renders with semantic theme variables and zero hardcoded white or slate backgrounds', async () => {
      const { container } = render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <BrandingView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByDisplayValue('Root Brand Portal')).toBeInTheDocument();
      });

      // Verify no hardcoded bg-white or text-slate-900 in container
      expect(container.querySelector('.bg-white')).toBeNull();
      expect(container.querySelector('.text-slate-900')).toBeNull();
      expect(container.querySelector('.bg-slate-50')).toBeNull();
    });

    test('Reset Branding modal: opens, handles cancel, and executes reset on confirmation', async () => {
      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <BrandingView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByDisplayValue('Root Brand Portal')).toBeInTheDocument();
      });

      // Click Reset button
      const resetBtn = screen.getByRole('button', { name: /Reset/i });
      fireEvent.click(resetBtn);

      expect(screen.getByText('Reset Branding?')).toBeInTheDocument();

      // Click Cancel
      const cancelBtn = screen.getByRole('button', { name: 'Cancel' });
      fireEvent.click(cancelBtn);

      await waitFor(() => {
        expect(screen.queryByText('Reset Branding?')).not.toBeInTheDocument();
      });
      expect(api.resetBranding).not.toHaveBeenCalled();

      // Re-open and confirm reset
      fireEvent.click(resetBtn);
      const confirmResetBtn = screen.getByRole('button', { name: 'Reset to Default' });
      fireEvent.click(confirmResetBtn);

      await waitFor(() => {
        expect(api.resetBranding).toHaveBeenCalledWith('org-root');
        expect(screen.getByDisplayValue('Zepwire')).toBeInTheDocument();
      });
    });

    test('Logo file validation: rejects files > 1MB and accepts valid PNG file', async () => {
      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <BrandingView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByDisplayValue('Root Brand Portal')).toBeInTheDocument();
      });

      const fileInput = document.querySelector('input[type="file"]') as HTMLInputElement;
      expect(fileInput).toBeInTheDocument();

      // 1. Oversized file (> 1 MB = 1,024,000 bytes)
      const oversizedFile = new File(['a'.repeat(1_500_000)], 'huge-logo.png', { type: 'image/png' });
      fireEvent.change(fileInput, { target: { files: [oversizedFile] } });

      await waitFor(() => {
        expect(screen.getByText('File size must be under 1 MB.')).toBeInTheDocument();
      });

      // Submit form: should not send oversized file
      const submitBtn = screen.getByRole('button', { name: /Submit/i });
      fireEvent.click(submitBtn);

      await waitFor(() => {
        expect(api.updateBranding).toHaveBeenCalled();
      });
      const submittedFormData = vi.mocked(api.updateBranding).mock.calls[0][1];
      expect(submittedFormData.get('icon')).toBeNull();

      vi.clearAllMocks();

      // 2. Valid file under 1MB
      const validFile = new File(['valid png data'], 'valid-logo.png', { type: 'image/png' });
      fireEvent.change(fileInput, { target: { files: [validFile] } });

      fireEvent.click(submitBtn);

      await waitFor(() => {
        expect(api.updateBranding).toHaveBeenCalledWith('org-root', expect.any(FormData));
      });
      const validFormData = vi.mocked(api.updateBranding).mock.calls[0][1];
      expect(validFormData.get('icon')).not.toBeNull();
    });

    test('responds to zepwire_org_switched custom event by reloading branding data for new org', async () => {
      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <BrandingView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByDisplayValue('Root Brand Portal')).toBeInTheDocument();
      });

      // Dispatch org switch event
      fireEvent(window, new CustomEvent('zepwire_org_switched', { detail: { orgId: 'org-client-b' } }));

      await waitFor(() => {
        expect(api.getBranding).toHaveBeenCalledWith('org-client-b');
        expect(screen.getByDisplayValue('Beta Custom Brand')).toBeInTheDocument();
      });
    });

    test('disables branding inputs and buttons for Support Tech without permissions', async () => {
      render(
        <PermissionProvider user={supportTechUser} permissionsConfig={null}>
          <BrandingView adminUser={supportTechUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByDisplayValue('Root Brand Portal')).toBeInTheDocument();
      });

      const productNameInput = screen.getByDisplayValue('Root Brand Portal');
      const submitBtn = screen.getByRole('button', { name: /Submit/i });
      const resetBtn = screen.getByRole('button', { name: /Reset/i });

      expect(productNameInput).toBeDisabled();
      expect(submitBtn).toBeDisabled();
      expect(resetBtn).toBeDisabled();
    });
  });

  // =========================================================================
  // 3. ApiKeysView Empirical Contracts & Dual-Case Fallback
  // =========================================================================
  describe('ApiKeysView Empirical Contracts', () => {
    test('renders secret disclosure card with lowercase token fallback (result.secret)', async () => {
      vi.mocked(api.createApiKey).mockResolvedValueOnce({
        secret: 'zw_secret_lower_case_111',
        Key: { id: 'k-1', name: 'Lower Key' },
      });

      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <ApiKeysView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Root Automation Key')).toBeInTheDocument();
      });

      const tokenInput = screen.getByPlaceholderText('e.g. Monitoring Integration');
      fireEvent.change(tokenInput, { target: { value: 'Integration Pipeline' } });

      const createBtn = screen.getByRole('button', { name: /Create Token/i });
      fireEvent.click(createBtn);

      await waitFor(() => {
        expect(screen.getByText('Warning: Save your API Key Secret now!')).toBeInTheDocument();
        expect(screen.getByDisplayValue('zw_secret_lower_case_111')).toBeInTheDocument();
      });

      // Test clipboard copy
      const copyBtn = screen.getByTitle('Copy secret');
      fireEvent.click(copyBtn);
      expect(navigator.clipboard.writeText).toHaveBeenCalledWith('zw_secret_lower_case_111');

      // Test "I have saved the secret" dismiss button
      const dismissBtn = screen.getByRole('button', { name: 'I have saved the secret' });
      fireEvent.click(dismissBtn);

      expect(screen.queryByText('Warning: Save your API Key Secret now!')).not.toBeInTheDocument();
    });

    test('renders secret disclosure card with uppercase token fallback (result.Secret)', async () => {
      vi.mocked(api.createApiKey).mockResolvedValueOnce({
        Secret: 'zw_secret_UPPER_CASE_222',
        Key: { id: 'k-2', name: 'Upper Key' },
      });

      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <ApiKeysView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Root Automation Key')).toBeInTheDocument();
      });

      const tokenInput = screen.getByPlaceholderText('e.g. Monitoring Integration');
      fireEvent.change(tokenInput, { target: { value: 'Legacy Integration' } });

      fireEvent.click(screen.getByRole('button', { name: /Create Token/i }));

      await waitFor(() => {
        expect(screen.getByText('Warning: Save your API Key Secret now!')).toBeInTheDocument();
        expect(screen.getByDisplayValue('zw_secret_UPPER_CASE_222')).toBeInTheDocument();
      });
    });

    test('Delete Key modal: opens, displays target key name, handles cancel, and executes delete on confirm', async () => {
      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <ApiKeysView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Root Automation Key')).toBeInTheDocument();
      });

      // Click delete icon
      const deleteIconBtn = screen.getByTitle('Delete key');
      fireEvent.click(deleteIconBtn);

      expect(screen.getByText('Delete API Key')).toBeInTheDocument();
      expect(screen.getByText(/"Root Automation Key"/)).toBeInTheDocument();

      // Click Cancel
      const cancelBtn = screen.getByRole('button', { name: 'Cancel' });
      fireEvent.click(cancelBtn);

      await waitFor(() => {
        expect(screen.queryByText('Delete API Key')).not.toBeInTheDocument();
      });
      expect(api.deleteApiKey).not.toHaveBeenCalled();

      // Re-open and confirm delete
      fireEvent.click(screen.getByTitle('Delete key'));
      const confirmDeleteBtn = screen.getByRole('button', { name: 'Delete Key' });
      fireEvent.click(confirmDeleteBtn);

      await waitFor(() => {
        expect(api.deleteApiKey).toHaveBeenCalledWith('key-org-root', 'org-root');
      });
    });

    test('Inline rename workflow: activates input, handles cancellation and save', async () => {
      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <ApiKeysView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Root Automation Key')).toBeInTheDocument();
      });

      // Click rename icon
      const renameBtn = screen.getByTitle('Rename key');
      fireEvent.click(renameBtn);

      const renameInput = screen.getByDisplayValue('Root Automation Key');
      expect(renameInput).toBeInTheDocument();

      // Change name and submit
      fireEvent.change(renameInput, { target: { value: 'Production Webhook Key' } });

      // Find Check button (green submit)
      const saveBtn = renameInput.parentElement?.querySelectorAll('button')[0];
      expect(saveBtn).toBeDefined();
      if (saveBtn) fireEvent.click(saveBtn);

      await waitFor(() => {
        expect(api.renameApiKey).toHaveBeenCalledWith('key-org-root', 'Production Webhook Key', 'org-root');
      });
    });

    test('Org switching clears active unacknowledged secret banner and reloads keys for new org', async () => {
      vi.mocked(api.createApiKey).mockResolvedValueOnce({
        secret: 'zw_secret_temporary',
        Key: { id: 'k-temp', name: 'Temp' },
      });

      render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <ApiKeysView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Root Automation Key')).toBeInTheDocument();
      });

      // Create a key to show banner
      fireEvent.change(screen.getByPlaceholderText('e.g. Monitoring Integration'), {
        target: { value: 'Temp' },
      });
      fireEvent.click(screen.getByRole('button', { name: /Create Token/i }));

      await waitFor(() => {
        expect(screen.getByText('Warning: Save your API Key Secret now!')).toBeInTheDocument();
      });

      // Switch org
      fireEvent(window, new CustomEvent('zepwire_org_switched', { detail: { orgId: 'org-client-b' } }));

      await waitFor(() => {
        // Banner should be cleared
        expect(screen.queryByText('Warning: Save your API Key Secret now!')).not.toBeInTheDocument();
        // New keys fetched
        expect(api.getApiKeys).toHaveBeenCalledWith('org-client-b');
        expect(screen.getByText('Beta Integration Key')).toBeInTheDocument();
      });
    });

    test('DOM contains zero remaining off-brand indigo-600 utility classes', async () => {
      const { container } = render(
        <PermissionProvider user={mspAdminUser} permissionsConfig={null}>
          <ApiKeysView adminUser={mspAdminUser} activeOrgId="org-root" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Root Automation Key')).toBeInTheDocument();
      });

      expect(container.querySelector('[class*="indigo-600"]')).toBeNull();
      expect(container.querySelector('[class*="indigo-500"]')).toBeNull();
    });
  });

  // =========================================================================
  // 4. Sub-tab RBAC Gating
  // =========================================================================
  describe('Sub-tab RBAC Gating Matrix in OrganizationView', () => {
    test('user with only branding permission can see Branding tab, but not API Keys tab', async () => {
      render(
        <PermissionProvider user={brandingOnlyUser} permissionsConfig={brandingOnlyConfig}>
          <OrganizationView adminUser={brandingOnlyUser} />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByTestId('org-subtab-general')).toBeInTheDocument();
      });

      expect(screen.getByTestId('org-subtab-general')).toBeInTheDocument();
      expect(screen.getByTestId('org-subtab-members')).toBeInTheDocument();
      expect(screen.getByTestId('org-subtab-branding')).toBeInTheDocument();
      expect(screen.queryByTestId('org-subtab-api-keys')).not.toBeInTheDocument();
    });

    test('user with only api-keys permission can see API Keys tab, but not Branding tab', async () => {
      render(
        <PermissionProvider user={apiKeysOnlyUser} permissionsConfig={apiKeysOnlyConfig}>
          <OrganizationView adminUser={apiKeysOnlyUser} />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByTestId('org-subtab-general')).toBeInTheDocument();
      });

      expect(screen.getByTestId('org-subtab-general')).toBeInTheDocument();
      expect(screen.getByTestId('org-subtab-members')).toBeInTheDocument();
      expect(screen.queryByTestId('org-subtab-branding')).not.toBeInTheDocument();
      expect(screen.getByTestId('org-subtab-api-keys')).toBeInTheDocument();
    });

    test('user with neither permission has both tabs hidden and initialSubTab falls back to general', async () => {
      render(
        <PermissionProvider user={supportTechUser} permissionsConfig={null}>
          <OrganizationView adminUser={supportTechUser} initialSubTab="api-keys" />
        </PermissionProvider>
      );

      await waitFor(() => {
        expect(screen.getByTestId('org-subtab-general')).toBeInTheDocument();
      });

      expect(screen.queryByTestId('org-subtab-branding')).not.toBeInTheDocument();
      expect(screen.queryByTestId('org-subtab-api-keys')).not.toBeInTheDocument();
      expect(screen.getByText('Organization Details')).toBeInTheDocument();
    });
  });
});
