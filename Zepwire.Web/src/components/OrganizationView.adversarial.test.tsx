/* eslint-disable @typescript-eslint/no-explicit-any */
import React from 'react';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach, afterEach } from 'vitest';
import OrganizationView from './OrganizationView';
import ApiKeysView from './ApiKeysView';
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

const mockAdminUser: AdminUser = {
  id: 'admin-adversarial',
  name: 'Empirical Challenger Admin',
  email: 'challenger@zepwire.test',
  role: 'MSP Administrator',
  avatar: '',
  organizationId: 'org-emp-1',
  isServerAdmin: false,
  isAdministrator: true,
  isMspAccount: true,
  allowedTabs: ['dashboard', 'organization'],
  allowedPermissions: ['organization', 'branding', 'api-keys:view', 'api-keys:create', 'api-keys:delete'],
};

describe('Empirical Adversarial Challenge Suite: OrganizationView & Subviews', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();

    Object.assign(navigator, {
      clipboard: {
        writeText: vi.fn().mockResolvedValue(undefined),
      },
    });

    vi.mocked(api.getOrganization).mockImplementation(async (orgId?: string) => ({
      id: orgId || 'org-emp-1',
      name: 'Empirical Root Org',
      isDefault: true,
    }));

    vi.mocked(api.getOrgConfig).mockImplementation(async () => ({
      allowApiLogin: false,
      require2FA: false,
      enforceAttendedAccess: false,
      remoteControlRequiresAuthentication: true,
      remoteControlNotifyUser: true,
      enableRemoteControlRecording: false,
      recordingRetentionDays: 60,
      bannedDevices: [],
    }));

    vi.mocked(api.getOrgAgentStats).mockImplementation(async () => ({
      totalDevices: 10,
      onlineDevices: 8,
      outdatedDevices: 2,
      currentVersion: '1.0.0',
    }));

    vi.mocked(api.getDeviceGroupsForOrg).mockResolvedValue([]);
    vi.mocked(api.getOrgUsers).mockResolvedValue([]);
    vi.mocked(api.getOrgInvites).mockResolvedValue([]);
    vi.mocked(api.getAllOrganizations).mockResolvedValue({
      activeOrganizationId: 'org-emp-1',
      maxOrgCount: 5,
      currentOrgCount: 1,
      isMultiOrgEnabled: true,
      organizations: [
        { id: 'org-emp-1', name: 'Empirical Root Org', isDefault: true, deviceCount: 10, userCount: 1 },
      ],
    });

    vi.mocked(api.getBranding).mockImplementation(async () => ({
      product: 'Empirical Brand',
      icon: null,
      primaryColor: '#0284c7',
      secondaryColor: '#0f172a',
    }));

    vi.mocked(api.getApiKeys).mockImplementation(async () => [
      {
        id: 'key-emp-1',
        name: 'Automated CI Key',
        lastUsed: '2026-11-03T10:00:00Z',
      },
    ]);

    vi.mocked(api.saveOrgConfig).mockResolvedValue({} as any);
    vi.mocked(api.updateOrgOutdatedAgents).mockResolvedValue({ updatedCount: 2 } as any);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  // 1. Subtab Switching
  test('Subtab switching: cycles through all 4 tabs and verifies active styling and tab visibility', async () => {
    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockAdminUser} />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.queryByText(/Loading organization/i)).not.toBeInTheDocument();
      expect(screen.getByTestId('org-subtab-general')).toBeInTheDocument();
    });

    const generalTab = screen.getByTestId('org-subtab-general');
    const membersTab = screen.getByTestId('org-subtab-members');
    const brandingTab = screen.getByTestId('org-subtab-branding');
    const apiKeysTab = screen.getByTestId('org-subtab-api-keys');

    // Initially General is active
    expect(generalTab).toHaveAttribute('aria-selected', 'true');
    expect(generalTab.className).toContain('bg-[var(--accent)]');
    expect(screen.getByText('Organization Details')).toBeInTheDocument();

    // Switch to Members
    fireEvent.click(membersTab);
    expect(membersTab).toHaveAttribute('aria-selected', 'true');
    expect(generalTab).toHaveAttribute('aria-selected', 'false');
    expect(membersTab.className).toContain('bg-[var(--accent)]');
    expect(generalTab.className).toContain('hover:bg-[var(--bg-hover)]');
    expect(screen.getByText('Invitations')).toBeInTheDocument();

    // Switch to Branding
    fireEvent.click(brandingTab);
    expect(brandingTab).toHaveAttribute('aria-selected', 'true');
    await waitFor(() => {
      expect(screen.getByDisplayValue('Empirical Brand')).toBeInTheDocument();
    });

    // Switch to API Keys
    fireEvent.click(apiKeysTab);
    expect(apiKeysTab).toHaveAttribute('aria-selected', 'true');
    await waitFor(() => {
      expect(screen.getByText('Automated CI Key')).toBeInTheDocument();
    });

    // Return to General
    fireEvent.click(generalTab);
    expect(generalTab).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByText('Organization Details')).toBeInTheDocument();
  });

  // 2. OTA Agent Update Progress Bar Lifecycle & Color Transition
  test('OTA agent update progress bar: triggers OTA update, verifies progress bar appearance and style width', async () => {
    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockAdminUser} />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.queryByText(/Loading organization/i)).not.toBeInTheDocument();
      expect(screen.getByRole('button', { name: /Update 2 Agents/i })).toBeInTheDocument();
    });

    const updateBtn = screen.getByRole('button', { name: /Update 2 Agents/i });
    expect(updateBtn).toBeInTheDocument();

    // Trigger update
    fireEvent.click(updateBtn);

    // In-flight progress step (40% after updateOrgOutdatedAgents resolves)
    await waitFor(() => {
      expect(screen.getByText(/Downloading package/i)).toBeInTheDocument();
      expect(screen.getByText('40%')).toBeInTheDocument();
    });

    const inFlightBar = document.querySelector('.h-full.rounded-full');
    expect(inFlightBar).toBeInTheDocument();
    expect(inFlightBar).toHaveStyle({ width: '40%' });
    expect(inFlightBar?.className).toContain('bg-[var(--accent)]');
    expect(inFlightBar?.className).not.toContain('bg-gradient');

    // Next polling call returns 0 outdated
    vi.mocked(api.getOrgAgentStats).mockResolvedValue({
      totalDevices: 10,
      onlineDevices: 10,
      outdatedDevices: 0,
      currentVersion: '1.0.0',
    });

    // Wait for the simulated update sequence and poll to hit 100%
    await waitFor(() => {
      expect(screen.getByText('100%')).toBeInTheDocument();
      expect(screen.getAllByText('All agents updated and verified up-to-date!').length).toBeGreaterThanOrEqual(1);
    }, { timeout: 6000 });

    const completedBar = document.querySelector('.h-full.rounded-full');
    expect(completedBar).toHaveStyle({ width: '100%' });
    expect(completedBar?.className).toContain('bg-emerald-500');
    expect(completedBar?.className).not.toContain('bg-[var(--accent)]');
    expect(completedBar?.className).not.toContain('bg-gradient');
  }, 10000);

  // 3. ApiKeysView Warning Banner Accessibility & Contrast
  test('ApiKeysView warning banner: verifies alert styling, contrast classes, copy to clipboard, and dismissal', async () => {
    vi.mocked(api.createApiKey).mockResolvedValueOnce({
      secret: 'zw_empirical_secret_999999',
      Key: { id: 'k-emp-new', name: 'Secure Webhook' },
    });

    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <ApiKeysView adminUser={mockAdminUser} activeOrgId="org-emp-1" />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('Automated CI Key')).toBeInTheDocument();
    });

    const nameInput = screen.getByPlaceholderText('e.g. Monitoring Integration');
    fireEvent.change(nameInput, { target: { value: 'Secure Webhook' } });
    fireEvent.click(screen.getByRole('button', { name: /Create Token/i }));

    await waitFor(() => {
      expect(screen.getByText('Warning: Save your API Key Secret now!')).toBeInTheDocument();
    });

    const bannerHeading = screen.getByText('Warning: Save your API Key Secret now!').parentElement;
    expect(bannerHeading?.className).toContain('text-amber-800');
    expect(bannerHeading?.className).toContain('dark:text-amber-300');

    // Verify secret input value
    const secretInput = screen.getByDisplayValue('zw_empirical_secret_999999');
    expect(secretInput).toBeInTheDocument();
    expect(secretInput).toHaveAttribute('readOnly');

    // Test copy button
    const copyBtn = screen.getByTitle('Copy secret');
    fireEvent.click(copyBtn);
    expect(navigator.clipboard.writeText).toHaveBeenCalledWith('zw_empirical_secret_999999');

    // Test dismiss button styling & dismissal
    const dismissBtn = screen.getByRole('button', { name: 'I have saved the secret' });
    expect(dismissBtn.className).toContain('bg-amber-600');
    expect(dismissBtn.className).toContain('text-white');
    fireEvent.click(dismissBtn);

    expect(screen.queryByText('Warning: Save your API Key Secret now!')).not.toBeInTheDocument();
  });

  // 4. Checkbox Interactions in OrganizationView
  test('Checkbox interactions: all 6 checkboxes update state and call saveOrgConfig with expected payloads', async () => {
    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockAdminUser} />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.queryByText(/Loading organization/i)).not.toBeInTheDocument();
      expect(screen.getByText('Organization Details')).toBeInTheDocument();
    });

    // 1. Allow API Login (initially false)
    const allowApiLoginLabel = screen.getByText('Allow API Login').closest('label');
    const allowApiLoginCheckbox = allowApiLoginLabel?.querySelector('input[type="checkbox"]') as HTMLInputElement;
    expect(allowApiLoginCheckbox).not.toBeChecked();
    fireEvent.click(allowApiLoginCheckbox);
    expect(allowApiLoginCheckbox).toBeChecked();
    await waitFor(() => {
      expect(api.saveOrgConfig).toHaveBeenCalledWith(
        expect.objectContaining({ allowApiLogin: true }),
        'org-emp-1'
      );
    });

    // 2. Enforce Attended Access (initially false)
    const attendedLabel = screen.getByText('Enforce Attended Access').closest('label');
    const attendedCheckbox = attendedLabel?.querySelector('input[type="checkbox"]') as HTMLInputElement;
    expect(attendedCheckbox).not.toBeChecked();
    fireEvent.click(attendedCheckbox);
    expect(attendedCheckbox).toBeChecked();
    await waitFor(() => {
      expect(api.saveOrgConfig).toHaveBeenCalledWith(
        expect.objectContaining({ enforceAttendedAccess: true }),
        'org-emp-1'
      );
    });

    // 3. Notify User on RC (initially true)
    const notifyLabel = screen.getByText('Notify User on RC').closest('label');
    const notifyCheckbox = notifyLabel?.querySelector('input[type="checkbox"]') as HTMLInputElement;
    expect(notifyCheckbox).toBeChecked();
    fireEvent.click(notifyCheckbox);
    expect(notifyCheckbox).not.toBeChecked();
    await waitFor(() => {
      expect(api.saveOrgConfig).toHaveBeenCalledWith(
        expect.objectContaining({ remoteControlNotifyUser: false }),
        'org-emp-1'
      );
    });

    // 4. Require Auth on RC Page (initially true)
    const authLabel = screen.getByText('Require Auth on RC Page').closest('label');
    const authCheckbox = authLabel?.querySelector('input[type="checkbox"]') as HTMLInputElement;
    expect(authCheckbox).toBeChecked();
    fireEvent.click(authCheckbox);
    expect(authCheckbox).not.toBeChecked();
    await waitFor(() => {
      expect(api.saveOrgConfig).toHaveBeenCalledWith(
        expect.objectContaining({ remoteControlRequiresAuthentication: false }),
        'org-emp-1'
      );
    });

    // 5. Enable RC Recording (initially false) - when checked, reveals Recording Retention Period
    expect(screen.queryByText('Recording Retention Period')).not.toBeInTheDocument();
    const recordingLabel = screen.getByText('Enable RC Recording').closest('label');
    const recordingCheckbox = recordingLabel?.querySelector('input[type="checkbox"]') as HTMLInputElement;
    expect(recordingCheckbox).not.toBeChecked();
    fireEvent.click(recordingCheckbox);
    expect(recordingCheckbox).toBeChecked();
    await waitFor(() => {
      expect(api.saveOrgConfig).toHaveBeenCalledWith(
        expect.objectContaining({ enableRemoteControlRecording: true }),
        'org-emp-1'
      );
    });
    // Now retention select is visible
    expect(screen.getByText('Recording Retention Period')).toBeInTheDocument();

    // 6. Require 2FA (initially false)
    const tfaLabel = screen.getByText('Require 2FA').closest('label');
    const tfaCheckbox = tfaLabel?.querySelector('input[type="checkbox"]') as HTMLInputElement;
    expect(tfaCheckbox).not.toBeChecked();
    fireEvent.click(tfaCheckbox);
    expect(tfaCheckbox).toBeChecked();
    await waitFor(() => {
      expect(api.saveOrgConfig).toHaveBeenCalledWith(
        expect.objectContaining({ require2FA: true }),
        'org-emp-1'
      );
    });
  });

  // 5. Checkbox API Error & Resilience
  test('Checkbox error handling: displays error toast when saveOrgConfig fails', async () => {
    vi.mocked(api.saveOrgConfig).mockRejectedValueOnce(new Error('Network policy rejection'));

    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockAdminUser} />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.queryByText(/Loading organization/i)).not.toBeInTheDocument();
      expect(screen.getByText('Organization Details')).toBeInTheDocument();
    });

    const allowApiLoginLabel = screen.getByText('Allow API Login').closest('label');
    const allowApiLoginCheckbox = allowApiLoginLabel?.querySelector('input[type="checkbox"]') as HTMLInputElement;
    fireEvent.click(allowApiLoginCheckbox);

    await waitFor(() => {
      expect(screen.getByText('Network policy rejection')).toBeInTheDocument();
    });
  });

  // 6. Rapid Subtab Switching Stress Test
  test('Rapid subtab switching: 20 consecutive rapid tab clicks without state corruption or crashes', async () => {
    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockAdminUser} />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.queryByText(/Loading organization/i)).not.toBeInTheDocument();
      expect(screen.getByTestId('org-subtab-general')).toBeInTheDocument();
    });

    const tabs = [
      screen.getByTestId('org-subtab-general'),
      screen.getByTestId('org-subtab-members'),
      screen.getByTestId('org-subtab-branding'),
      screen.getByTestId('org-subtab-api-keys'),
    ];

    // Rapid sequential fire
    for (let i = 0; i < 20; i++) {
      fireEvent.click(tabs[i % tabs.length]);
    }

    // End on API Keys
    fireEvent.click(screen.getByTestId('org-subtab-api-keys'));

    await waitFor(() => {
      expect(screen.getByTestId('org-subtab-api-keys')).toHaveAttribute('aria-selected', 'true');
      expect(screen.getByText('Automated CI Key')).toBeInTheDocument();
    });
  });

  // 7. BrandingView Color Inputs and Reset Flow
  test('BrandingView: product name modification and reset confirmation modal workflow', async () => {
    render(
      <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
        <OrganizationView adminUser={mockAdminUser} initialSubTab="branding" />
      </PermissionProvider>
    );

    await waitFor(() => {
      expect(screen.queryByText(/Loading organization/i)).not.toBeInTheDocument();
      expect(screen.getByDisplayValue('Empirical Brand')).toBeInTheDocument();
    });

    // Change product name
    const input = screen.getByDisplayValue('Empirical Brand');
    fireEvent.change(input, { target: { value: 'CyberSec Enterprise' } });
    expect(screen.getByDisplayValue('CyberSec Enterprise')).toBeInTheDocument();

    // Click Reset
    const resetBtn = screen.getByRole('button', { name: /Reset/i });
    fireEvent.click(resetBtn);

    // Modal appears
    expect(screen.getByText('Reset Branding?')).toBeInTheDocument();
    const modalResetConfirm = screen.getByRole('button', { name: 'Reset to Default' });
    fireEvent.click(modalResetConfirm);

    await waitFor(() => {
      expect(api.resetBranding).toHaveBeenCalledWith('org-emp-1');
      expect(screen.getByDisplayValue('Zepwire')).toBeInTheDocument();
    });
  });
});
