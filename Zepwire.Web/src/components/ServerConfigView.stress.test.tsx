import React from 'react';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach, afterEach } from 'vitest';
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

describe('ServerConfigView Empirical Stress & Contract Suite', () => {
  const mockConfig = {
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
  };

  const mockAdmins = [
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
    {
      id: 'approved-admin-3',
      userName: 'devops@zepwire.com',
      email: 'devops@zepwire.com',
      isRootServerAdmin: false,
      isServerAdminApproved: true,
      hasAttemptedFirstLogin: true,
    },
  ];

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
      devicesOutdated: 3,
    });

    vi.mocked(api.getServerAdmins).mockResolvedValue(mockAdmins);
    vi.mocked(api.getServerConfig).mockResolvedValue(mockConfig);
    vi.mocked(api.saveServerConfig).mockResolvedValue(undefined as any);
    vi.mocked(api.updateAllOutdatedDevices).mockResolvedValue(undefined as any);
    vi.mocked(api.testSmtpSettings).mockResolvedValue(undefined as any);
    vi.mocked(api.deleteServerAdmin).mockResolvedValue(undefined as any);
    vi.mocked(api.createServerAdmin).mockResolvedValue({
      email: 'newadmin@zepwire.com',
      name: 'New Admin',
      temporaryPassword: 'OTP-SEC-9988-XYZ',
      expiresAt: '2026-11-04T12:00:00Z',
    } as any);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  /* ────────────────────────────────────────────────────────────────────────
     1. Sub-Tabs Switching Across All 5 Sections
     ──────────────────────────────────────────────────────────────────────── */
  describe('Sub-Tab Switching across all 5 sections', () => {
    test('switches across overview, security, admins, smtp, and packages seamlessly', async () => {
      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.queryByText(/Loading server configuration/i)).not.toBeInTheDocument();
      });

      // Sub-tab buttons
      const overviewTab = screen.getByTestId('server-config-subtab-overview');
      const securityTab = screen.getByTestId('server-config-subtab-security');
      const adminsTab = screen.getByTestId('server-config-subtab-admins');
      const smtpTab = screen.getByTestId('server-config-subtab-smtp');
      const packagesTab = screen.getByTestId('server-config-subtab-packages');

      // 1. Overview (Default)
      expect(screen.getByText('General Server Settings')).toBeInTheDocument();

      // 2. Security Tab
      fireEvent.click(securityTab);
      expect(screen.getByText(/Global Security & Transport Policies/i)).toBeInTheDocument();
      expect(screen.getByText('198.51.100.24')).toBeInTheDocument();

      // 3. Admins Tab
      fireEvent.click(adminsTab);
      expect(screen.getByText('admin@zepwire.com')).toBeInTheDocument();
      expect(screen.getByText('secops@zepwire.com')).toBeInTheDocument();

      // 4. SMTP Tab
      fireEvent.click(smtpTab);
      expect(screen.getByText('Global SMTP Relay Settings')).toBeInTheDocument();
      expect(screen.getByDisplayValue('smtp.zepwire.test')).toBeInTheDocument();

      // 5. Packages Tab
      fireEvent.click(packagesTab);
      expect(screen.getByText(/Agent Distribution Packages & Raw Payloads/i)).toBeInTheDocument();
      expect(screen.getByText('Zepwire-Win-x64.zip')).toBeInTheDocument();

      // Return to Overview
      fireEvent.click(overviewTab);
      expect(screen.getByText('General Server Settings')).toBeInTheDocument();
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     2. Save Persistence & Error Feedback Workflow
     ──────────────────────────────────────────────────────────────────────── */
  describe('Configuration Persistence Workflow', () => {
    test('submits modified configuration via save button and displays success feedback banner', async () => {
      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByText('General Server Settings')).toBeInTheDocument();
      });

      const motdInput = screen.getByDisplayValue('Scheduled maintenance tonight at 23:00 UTC');
      fireEvent.change(motdInput, {
        target: { name: 'messageOfTheDay', value: 'Fleet patch maintenance tonight at midnight' },
      });

      const saveBtn = screen.getByTestId('server-config-save-btn');
      fireEvent.click(saveBtn);

      await waitFor(() => {
        expect(api.saveServerConfig).toHaveBeenCalledWith(
          expect.objectContaining({
            messageOfTheDay: 'Fleet patch maintenance tonight at midnight',
          })
        );
        expect(screen.getByText('Server configuration saved successfully.')).toBeInTheDocument();
      });
    });

    test('displays error banner when save configuration API call fails', async () => {
      vi.mocked(api.saveServerConfig).mockRejectedValueOnce(
        new Error('Database write constraint violation')
      );

      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByText('General Server Settings')).toBeInTheDocument();
      });

      const saveBtn = screen.getByTestId('server-config-save-btn');
      fireEvent.click(saveBtn);

      await waitFor(() => {
        expect(screen.getByText('Database write constraint violation')).toBeInTheDocument();
      });
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     3. Root Admin Permission Gating
     ──────────────────────────────────────────────────────────────────────── */
  describe('Root Admin Permission Gating', () => {
    test('enables invite button for Root Server Administrator', async () => {
      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByTestId('server-config-subtab-admins')).toBeInTheDocument();
      });

      fireEvent.click(screen.getByTestId('server-config-subtab-admins'));

      // Root admin sees active Invite button
      const inviteBtn = screen.getByRole('button', { name: /Invite Server Admin$/i });
      expect(inviteBtn).toBeEnabled();
    });

    test('disables invite button for non-root Server Administrator', async () => {
      vi.mocked(api.getMe).mockResolvedValueOnce({
        id: 'non-root-1',
        name: 'Regular Admin',
        email: 'regular@zepwire.com',
        role: 'Server Administrator',
        avatar: '',
        organizationId: 'org-1',
        isServerAdmin: true,
        isRootServerAdmin: false,
      } as any);

      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByTestId('server-config-subtab-admins')).toBeInTheDocument();
      });

      fireEvent.click(screen.getByTestId('server-config-subtab-admins'));

      // Non-root admin sees disabled Root Only button
      const disabledBtn = screen.getByRole('button', {
        name: /Invite Server Admin \(Root Only\)/i,
      });
      expect(disabledBtn).toBeDisabled();
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     4. Admin Invite OTP Generation Modal
     ──────────────────────────────────────────────────────────────────────── */
  describe('Admin Invite OTP Generation Modal', () => {
    test('opens invite modal, submits new admin, displays generated OTP and expiration notice, and closes cleanly', async () => {
      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByTestId('server-config-subtab-admins')).toBeInTheDocument();
      });

      fireEvent.click(screen.getByTestId('server-config-subtab-admins'));

      // Click Invite Server Admin
      const inviteBtn = screen.getByRole('button', { name: /Invite Server Admin$/i });
      fireEvent.click(inviteBtn);

      // Verify modal is open
      const dialog = screen.getByRole('dialog');
      expect(dialog).toBeInTheDocument();
      expect(within(dialog).getByText('Invite Server Administrator (Root Only)')).toBeInTheDocument();

      // Fill in email and name
      const emailInput = within(dialog).getByPlaceholderText('secadmin@company.com');
      const nameInput = within(dialog).getByPlaceholderText('Jane Doe');
      fireEvent.change(emailInput, { target: { value: 'newadmin@zepwire.com' } });
      fireEvent.change(nameInput, { target: { value: 'New Admin' } });

      // Click Generate OTP & Invite
      const submitBtn = within(dialog).getByRole('button', { name: /Generate OTP & Invite/i });
      fireEvent.click(submitBtn);

      await waitFor(() => {
        expect(api.createServerAdmin).toHaveBeenCalledWith('newadmin@zepwire.com', 'New Admin');
      });

      // Verify OTP result view in modal
      await waitFor(() => {
        expect(within(dialog).getByText('1-Time Password Generated')).toBeInTheDocument();
        expect(within(dialog).getByText('OTP-SEC-9988-XYZ')).toBeInTheDocument();
        expect(within(dialog).getByText(/expires in/i)).toBeInTheDocument();
        expect(within(dialog).getByText(/24 hours/i)).toBeInTheDocument();
      });

      // Click Done to dismiss modal
      const doneBtn = within(dialog).getByRole('button', { name: /Done/i });
      fireEvent.click(doneBtn);

      await waitFor(() => {
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      });
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     5. Revoke Server Admin Confirmation Modal
     ──────────────────────────────────────────────────────────────────────── */
  describe('Revoke Server Administrator Custom Modal', () => {
    test('opens revoke confirmation dialog, cancels without deletion, then confirms and deletes admin', async () => {
      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByTestId('server-config-subtab-admins')).toBeInTheDocument();
      });

      fireEvent.click(screen.getByTestId('server-config-subtab-admins'));

      // Root admin is protected
      expect(screen.getByTitle('Protected Root Administrator')).toBeInTheDocument();

      // Find revoke buttons in the table
      const revokeButtons = screen.getAllByTitle('Revoke and delete administrator');
      expect(revokeButtons.length).toBeGreaterThanOrEqual(1);

      // Click revoke for the first target (secops@zepwire.com)
      fireEvent.click(revokeButtons[0]);

      // Verify custom confirmation modal appears
      const dialog = screen.getByRole('dialog');
      expect(within(dialog).getByText('Revoke Server Administrator Access')).toBeInTheDocument();
      expect(within(dialog).getByText(/secops@zepwire.com/)).toBeInTheDocument();

      // Click Cancel in modal
      const cancelBtn = within(dialog).getByRole('button', { name: /Cancel/i });
      fireEvent.click(cancelBtn);

      await waitFor(() => {
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      });
      expect(api.deleteServerAdmin).not.toHaveBeenCalled();

      // Open modal again and confirm revocation
      fireEvent.click(revokeButtons[0]);
      const dialogConfirm = screen.getByRole('dialog');
      const confirmRevokeBtn = within(dialogConfirm).getByRole('button', { name: /Revoke Access/i });
      fireEvent.click(confirmRevokeBtn);

      await waitFor(() => {
        expect(api.deleteServerAdmin).toHaveBeenCalledWith('pending-admin-2');
        expect(screen.getByText(/Revoked Server Administrator secops@zepwire.com/i)).toBeInTheDocument();
      });
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     6. SMTP Connection Test Trigger & Banner Feedback
     ──────────────────────────────────────────────────────────────────────── */
  describe('SMTP Email Relay Test Trigger', () => {
    test('triggers test SMTP connection and displays success banner', async () => {
      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByTestId('server-config-subtab-smtp')).toBeInTheDocument();
      });

      fireEvent.click(screen.getByTestId('server-config-subtab-smtp'));

      const testSmtpBtn = screen.getByRole('button', { name: /Test SMTP/i });
      fireEvent.click(testSmtpBtn);

      await waitFor(() => {
        expect(api.testSmtpSettings).toHaveBeenCalledWith(
          expect.objectContaining({
            smtpHost: 'smtp.zepwire.test',
            smtpPort: 587,
          })
        );
        expect(
          screen.getByText('SMTP connection test succeeded! Test email sent.')
        ).toBeInTheDocument();
      });
    });

    test('handles test SMTP connection failure and displays error banner', async () => {
      vi.mocked(api.testSmtpSettings).mockRejectedValueOnce(
        new Error('SMTP STARTTLS handshake timed out on port 587')
      );

      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByTestId('server-config-subtab-smtp')).toBeInTheDocument();
      });

      fireEvent.click(screen.getByTestId('server-config-subtab-smtp'));

      const testSmtpBtn = screen.getByRole('button', { name: /Test SMTP/i });
      fireEvent.click(testSmtpBtn);

      await waitFor(() => {
        expect(
          screen.getByText('SMTP STARTTLS handshake timed out on port 587')
        ).toBeInTheDocument();
      });
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     7. Telemetry & Update All Outdated Devices
     ──────────────────────────────────────────────────────────────────────── */
  describe('Telemetry Strip Actions', () => {
    test('clicking Update All sends batch update command to outdated devices', async () => {
      render(<ServerConfigView />);

      await waitFor(() => {
        expect(screen.getByText('General Server Settings')).toBeInTheDocument();
      });

      const updateAllBtn = screen.getByRole('button', { name: /Update All/i });
      fireEvent.click(updateAllBtn);

      await waitFor(() => {
        expect(api.updateAllOutdatedDevices).toHaveBeenCalled();
        expect(
          screen.getByText('Update request sent to all outdated devices.')
        ).toBeInTheDocument();
      });
    });
  });
});
