import React from 'react';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach } from 'vitest';
import ServerConfigView from './ServerConfigView';
import { api } from '../lib/api';

vi.mock('../lib/api', () => ({
  api: {
    getServerConfig: vi.fn(),
    saveServerConfig: vi.fn(),
    getServerStats: vi.fn(),
    updateAllOutdatedDevices: vi.fn(),
    getServerAdmins: vi.fn(),
    createServerAdmin: vi.fn(),
    regenerateAdminOtp: vi.fn(),
    approveServerAdmin: vi.fn(),
    deleteServerAdmin: vi.fn(),
    testSmtpSettings: vi.fn(),
    getMe: vi.fn(),
  },
}));

describe('ServerConfigView Reorganized Sub-Tabs & Controls', () => {
  beforeEach(() => {
    vi.clearAllMocks();

    vi.mocked(api.getMe).mockResolvedValue({
      id: 'root-admin-1',
      name: 'Root Admin',
      email: 'admin@zepwire.com',
      role: 'IT Administrator',
      avatar: '',
      organizationId: 'org-1',
      isServerAdmin: true,
      isRootServerAdmin: true,
    } as any);

    vi.mocked(api.getServerStats).mockResolvedValue({
      devicesOnline: 12,
      devicesTotal: 15,
      activeUsers: 4,
      devicesOutdated: 2,
    });

    vi.mocked(api.getServerAdmins).mockResolvedValue([
      {
        id: 'root-admin-1',
        userName: 'admin@zepwire.com',
        email: 'admin@zepwire.com',
        isRootServerAdmin: true,
        isServerAdminApproved: true,
        hasAttemptedFirstLogin: true,
      },
      {
        id: 'pending-admin-2',
        userName: 'secops@zepwire.com',
        email: 'secops@zepwire.com',
        isRootServerAdmin: false,
        isServerAdminApproved: false,
        hasAttemptedFirstLogin: true,
      },
    ]);

    vi.mocked(api.getServerConfig).mockResolvedValue({
      dataRetentionInDays: 30,
      maxConcurrentUpdates: 5,
      maxOrganizationCount: 25,
      theme: 'Dark',
      enableMspFeatures: true,
      messageOfTheDay: 'Scheduled maintenance tonight at 23:00 UTC',
      require2FA: true,
      forceClientHttps: true,
      redirectToHttps: false,
      useHsts: false,
      enableWindowsEventLog: false,
      useHttpLogging: true,
      bannedDevices: ['198.51.100.24'],
      knownProxies: ['10.0.0.1'],
      trustedCorsOrigins: ['https://portal.zepwire.test'],
      smtpDisplayName: 'Zepwire Alerts',
      smtpEmail: 'alerts@zepwire.test',
      smtpHost: 'smtp.zepwire.test',
      smtpPort: 587,
      smtpUserName: 'smtp-user',
      smtpPassword: 'secret',
      smtpLocalDomain: 'zepwire.test',
      smtpCheckCertificateRevocation: true,
    });
  });

  test('renders live fleet telemetry strip and all 5 organized sub-tabs, switching cleanly between sections', async () => {
    render(<ServerConfigView />);

    await waitFor(() => {
      expect(screen.queryByText(/Loading server configuration/i)).not.toBeInTheDocument();
    });

    // Live telemetry strip is always visible
    expect(screen.getByText('Devices Online')).toBeInTheDocument();
    expect(screen.getByText('12')).toBeInTheDocument();
    expect(screen.getByText('Update All')).toBeInTheDocument();

    // Sub-tab buttons
    const overviewTab = screen.getByTestId('server-config-subtab-overview');
    const securityTab = screen.getByTestId('server-config-subtab-security');
    const adminsTab = screen.getByTestId('server-config-subtab-admins');
    const smtpTab = screen.getByTestId('server-config-subtab-smtp');
    const packagesTab = screen.getByTestId('server-config-subtab-packages');

    expect(overviewTab).toBeInTheDocument();
    expect(securityTab).toBeInTheDocument();
    expect(adminsTab).toBeInTheDocument();
    expect(smtpTab).toBeInTheDocument();
    expect(packagesTab).toBeInTheDocument();

    // Default tab: General & Multi-Tenancy
    expect(screen.getByText('General Server Settings')).toBeInTheDocument();
    expect(screen.getByDisplayValue('Scheduled maintenance tonight at 23:00 UTC')).toBeInTheDocument();

    // Switch to Security & Network Access
    fireEvent.click(securityTab);
    expect(screen.getByText(/Global Security & Transport Policies/i)).toBeInTheDocument();
    expect(screen.getByText('198.51.100.24')).toBeInTheDocument();
    expect(screen.getByText('10.0.0.1')).toBeInTheDocument();
    expect(screen.getByText('https://portal.zepwire.test')).toBeInTheDocument();

    // Switch to Server Administrators
    fireEvent.click(adminsTab);
    expect(screen.getByText('admin@zepwire.com')).toBeInTheDocument();
    expect(screen.getByText('secops@zepwire.com')).toBeInTheDocument();
    expect(screen.getByText('Approve')).toBeInTheDocument();

    // Switch to SMTP Email Relay
    fireEvent.click(smtpTab);
    expect(screen.getByText('Global SMTP Relay Settings')).toBeInTheDocument();
    expect(screen.getByDisplayValue('smtp.zepwire.test')).toBeInTheDocument();

    // Switch to Agent Distribution Packages
    fireEvent.click(packagesTab);
    expect(screen.getByText(/Agent Distribution Packages & Raw Payloads/i)).toBeInTheDocument();
    expect(screen.getByText('Zepwire-Win-x64.zip')).toBeInTheDocument();
  });

  test('saves updated server configuration across tabs', async () => {
    vi.mocked(api.saveServerConfig).mockResolvedValue(undefined as any);
    render(<ServerConfigView />);

    await waitFor(() => {
      expect(screen.getByText('General Server Settings')).toBeInTheDocument();
    });

    const motdInput = screen.getByDisplayValue('Scheduled maintenance tonight at 23:00 UTC');
    fireEvent.change(motdInput, { target: { name: 'messageOfTheDay', value: 'All systems operational' } });

    const saveBtn = screen.getByTestId('server-config-save-btn');
    fireEvent.click(saveBtn);

    await waitFor(() => {
      expect(api.saveServerConfig).toHaveBeenCalledWith(
        expect.objectContaining({
          messageOfTheDay: 'All systems operational',
        })
      );
      expect(screen.getByText('Server configuration saved successfully.')).toBeInTheDocument();
    });
  });
});

