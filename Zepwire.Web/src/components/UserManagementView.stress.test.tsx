import React from 'react';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach, afterEach } from 'vitest';
import UserManagementView from './UserManagementView';
import { api } from '../lib/api';
import { Asset, AdminUser } from '../types';
import { PermissionProvider } from '../context/PermissionContext';

vi.mock('../lib/api', () => ({
  api: {
    getRolePermissions: vi.fn(),
    saveRolePermissions: vi.fn(),
    addActivity: vi.fn(),
    resetUserTwoFactor: vi.fn(),
  },
}));

describe('UserManagementView Empirical Stress & Contract Suite', () => {
  const mockAssets: Asset[] = [
    {
      id: 'LPT-1001',
      brandModel: 'Dell XPS 15 9520',
      specSummary: 'Core i7-12700H, 32GB RAM',
      serial: 'SN-XPS-1001',
      status: 'Assigned',
      assignedTo: 'alice@zepwire.test',
      category: 'Laptops',
      cpu: '14 Cores',
      ram: '32 GB',
      storage: '1000 GB',
    },
    {
      id: 'DSK-2002',
      brandModel: 'HP Z4 G4 Workstation',
      specSummary: 'Xeon W-2245, 64GB RAM',
      serial: 'SN-HPZ-2002',
      status: 'Assigned',
      assignedTo: 'Bob Technician',
      category: 'Desktops',
      cpu: '8 Cores',
      ram: '64 GB',
      storage: '2000 GB',
    },
  ];

  const mockUsers = [
    {
      id: 'usr-alice',
      name: 'Alice Admin',
      email: 'alice@zepwire.test',
      role: 'System Administrator',
      isServerAdmin: true,
      isRootServerAdmin: true,
      twoFactorEnabled: true,
    },
    {
      id: 'usr-bob',
      name: 'Bob Technician',
      email: 'bob@zepwire.test',
      role: 'Support Technician',
      isServerAdmin: false,
      isRootServerAdmin: false,
      twoFactorEnabled: true,
    },
    {
      id: 'usr-carol',
      name: 'Carol Analyst',
      email: 'carol@zepwire.test',
      role: 'IT Security Specialist',
      isServerAdmin: false,
      isRootServerAdmin: false,
      twoFactorEnabled: false,
    },
  ];

  const rootLoggedInUser: AdminUser = {
    id: 'usr-alice',
    name: 'Alice Admin',
    email: 'alice@zepwire.test',
    role: 'System Administrator',
    avatar: '',
    organizationId: 'org-test',
    isServerAdmin: true,
    isRootServerAdmin: true,
  };

  const restrictedLoggedInUser: AdminUser = {
    id: 'usr-bob',
    name: 'Bob Technician',
    email: 'bob@zepwire.test',
    role: 'Support Technician',
    avatar: '',
    organizationId: 'org-test',
    isServerAdmin: false,
    isRootServerAdmin: false,
  };

  const mockOnAddUserAccount = vi.fn();
  const mockOnDeleteUserAccount = vi.fn();
  const mockOnUpdateUserRole = vi.fn();
  const mockOnSelectAssetAndTab = vi.fn();
  const mockOnPermissionsChanged = vi.fn();

  beforeEach(() => {
    vi.clearAllMocks();

    vi.mocked(api.getRolePermissions).mockResolvedValue({
      roles: [
        'System Administrator',
        'IT Security Specialist',
        'IT Administrator',
        'Support Technician',
        'Network Engineer',
      ],
      permissions: {
        'System Administrator': ['dashboard', 'inventory', 'inventory:edit', 'users:view'],
        'Support Technician': ['dashboard', 'inventory'],
        'IT Security Specialist': ['dashboard', 'audit-logs'],
      },
    });

    vi.mocked(api.saveRolePermissions).mockResolvedValue({ success: true } as any);
    vi.mocked(api.addActivity).mockResolvedValue({} as any);
    vi.mocked(api.resetUserTwoFactor).mockResolvedValue({
      success: true,
      message: '2FA reset successfully',
    } as any);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  /* ────────────────────────────────────────────────────────────────────────
     1. 2FA Reset Confirmation Modal Stress & State Contracts
     ──────────────────────────────────────────────────────────────────────── */
  describe('2FA Reset Confirmation Modal', () => {
    test('opens modal from table quick reset button and cancels cleanly without API call', async () => {
      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser={null}
          loggedInUser={rootLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      // Multiple quick reset 2FA buttons in table
      const resetButtons = screen.getAllByTitle('Reset Two-Factor Authentication');
      expect(resetButtons.length).toBe(3);

      // Click quick reset for Bob
      fireEvent.click(resetButtons[1]);

      // Verify modal dialog is open
      const dialog = screen.getByRole('dialog');
      expect(dialog).toBeInTheDocument();
      expect(within(dialog).getByText('Reset Two-Factor Authentication?')).toBeInTheDocument();
      expect(within(dialog).getByText(/Bob Technician/)).toBeInTheDocument();

      // Click Cancel inside dialog
      const cancelBtn = within(dialog).getByRole('button', { name: /^Cancel$/i });
      fireEvent.click(cancelBtn);

      // Modal is dismissed and no API was called
      await waitFor(() => {
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      });
      expect(api.resetUserTwoFactor).not.toHaveBeenCalled();
    });

    test('opens modal from inside drawer and confirms 2FA reset with API invocation and UI state override', async () => {
      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser={null}
          loggedInUser={rootLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      // Open drawer for Bob
      fireEvent.click(screen.getByText('Bob Technician'));
      expect(screen.getByText('Member Details')).toBeInTheDocument();

      // In drawer: click Reset 2FA Secret
      const drawerResetBtn = screen.getByRole('button', {
        name: /Reset 2FA Secret/i,
      });
      fireEvent.click(drawerResetBtn);

      const dialog = screen.getByRole('dialog');
      expect(within(dialog).getByText('Reset Two-Factor Authentication?')).toBeInTheDocument();

      // Click Confirm Reset 2FA
      const confirmBtn = within(dialog).getByRole('button', { name: /Confirm Reset 2FA/i });
      fireEvent.click(confirmBtn);

      await waitFor(() => {
        expect(api.resetUserTwoFactor).toHaveBeenCalledWith('usr-bob');
        expect(api.addActivity).toHaveBeenCalledWith(
          expect.objectContaining({
            type: 'maintenance',
            text: expect.stringContaining('bob@zepwire.test'),
          })
        );
      });

      // Verify success banner appears
      expect(
        screen.getByText(/Two-Factor Authentication \(2FA\) successfully reset for bob@zepwire.test/i)
      ).toBeInTheDocument();
    });

    test('handles 2FA reset API error gracefully and displays error feedback', async () => {
      vi.mocked(api.resetUserTwoFactor).mockRejectedValueOnce(new Error('Network gateway timeout'));

      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser={null}
          loggedInUser={rootLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      const resetButtons = screen.getAllByTitle('Reset Two-Factor Authentication');
      fireEvent.click(resetButtons[1]);

      const dialog = screen.getByRole('dialog');
      const confirmBtn = within(dialog).getByRole('button', { name: /Confirm Reset 2FA/i });
      fireEvent.click(confirmBtn);

      await waitFor(() => {
        expect(screen.getByText('Network gateway timeout')).toBeInTheDocument();
      });
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     2. Member Inspector Drawer Split-Screen & Interactions
     ──────────────────────────────────────────────────────────────────────── */
  describe('Member Inspector Drawer', () => {
    test('renders split-screen layout and switches member when clicking table rows while open', async () => {
      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser={null}
          loggedInUser={rootLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      // Drawer is initially not rendered
      expect(screen.queryByText('Member Details')).not.toBeInTheDocument();

      // Click Alice row
      fireEvent.click(screen.getByText('Alice Admin'));

      // Drawer opens displaying Alice's details
      expect(screen.getByText('Member Details')).toBeInTheDocument();
      expect(screen.getAllByText('alice@zepwire.test').length).toBeGreaterThanOrEqual(2);
      expect(screen.getByText('Dell XPS 15 9520')).toBeInTheDocument();

      // Now click Bob row while drawer is already open
      fireEvent.click(screen.getByText('Bob Technician'));

      // Drawer should immediately switch to Bob's details
      await waitFor(() => {
        expect(screen.getAllByText('bob@zepwire.test').length).toBeGreaterThanOrEqual(2);
        expect(screen.getByText('HP Z4 G4 Workstation')).toBeInTheDocument();
      });

      // Now click Carol row (has no hardware assigned)
      fireEvent.click(screen.getByText('Carol Analyst'));

      await waitFor(() => {
        expect(screen.getAllByText('carol@zepwire.test').length).toBeGreaterThanOrEqual(2);
        expect(
          screen.getByText('No hardware assets currently assigned to this member.')
        ).toBeInTheDocument();
      });

      // Close drawer via header close button
      const drawerHeader = screen.getByText('Member Details').closest('div');
      const drawerCloseBtn = drawerHeader?.querySelector('button');
      expect(drawerCloseBtn).toBeTruthy();
      fireEvent.click(drawerCloseBtn!);

      await waitFor(() => {
        expect(screen.queryByText('Member Details')).not.toBeInTheDocument();
      });
    });

    test('clicking assigned endpoint in drawer triggers onSelectAssetAndTab jump callback', async () => {
      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser={null}
          loggedInUser={rootLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      fireEvent.click(screen.getByText('Alice Admin'));
      const assetCard = screen.getByText('Dell XPS 15 9520');
      fireEvent.click(assetCard);

      expect(mockOnSelectAssetAndTab).toHaveBeenCalledWith('LPT-1001', 'summary');
    });

    test('guards against self-revocation in drawer and allows revoking other members', async () => {
      render(
        <PermissionProvider user={rootLoggedInUser} permissionsConfig={null}>
          <UserManagementView
            assets={mockAssets}
            userAccounts={mockUsers}
            onAddUserAccount={mockOnAddUserAccount}
            onDeleteUserAccount={mockOnDeleteUserAccount}
            onUpdateUserRole={mockOnUpdateUserRole}
            onSelectAssetAndTab={mockOnSelectAssetAndTab}
            highlightedUser={null}
            loggedInUser={rootLoggedInUser}
            onPermissionsChanged={mockOnPermissionsChanged}
          />
        </PermissionProvider>
      );

      // Open drawer for Alice (who is loggedInUser)
      fireEvent.click(screen.getByText('Alice Admin'));

      // In drawer, self cannot be revoked: Revoke Member Access button is disabled
      const selfRevokeBtn = screen.getByRole('button', { name: /Revoke Member Access/i });
      expect(selfRevokeBtn).toBeDisabled();

      // Now switch to Bob
      fireEvent.click(screen.getByText('Bob Technician'));

      // "Revoke Member Access" button is enabled
      const bobRevokeBtn = screen.getByRole('button', { name: /Revoke Member Access/i });
      expect(bobRevokeBtn).not.toBeDisabled();
      fireEvent.click(bobRevokeBtn);

      expect(mockOnDeleteUserAccount).toHaveBeenCalledWith('bob@zepwire.test');
      expect(api.addActivity).toHaveBeenCalledWith(
        expect.objectContaining({
          type: 'error',
          text: expect.stringContaining('bob@zepwire.test'),
        })
      );
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     3. Add Member & Reset Password Modals
     ──────────────────────────────────────────────────────────────────────── */
  describe('Add Member & Reset Password Modals', () => {
    test('Add Member Modal opens, generates strong password, validates inputs, and submits', async () => {
      render(
        <PermissionProvider user={rootLoggedInUser} permissionsConfig={null}>
          <UserManagementView
            assets={mockAssets}
            userAccounts={mockUsers}
            onAddUserAccount={mockOnAddUserAccount}
            onDeleteUserAccount={mockOnDeleteUserAccount}
            onUpdateUserRole={mockOnUpdateUserRole}
            onSelectAssetAndTab={mockOnSelectAssetAndTab}
            highlightedUser={null}
            loggedInUser={rootLoggedInUser}
            onPermissionsChanged={mockOnPermissionsChanged}
          />
        </PermissionProvider>
      );

      // Open Add Member Modal
      const addMemberBtn = screen.getByRole('button', { name: /^Add Member$/i });
      fireEvent.click(addMemberBtn);

      const dialog = screen.getByRole('dialog');
      expect(within(dialog).getByText('Add Team Member')).toBeInTheDocument();

      // Fill in Name and Email
      const nameInput = within(dialog).getByPlaceholderText('e.g. Sam Miller');
      const emailInput = within(dialog).getByPlaceholderText('e.g. sam@company.com');
      fireEvent.change(nameInput, { target: { value: 'Dave Specialist' } });
      fireEvent.change(emailInput, { target: { value: 'dave@zepwire.test' } });

      // Click Generate Strong Password
      const genPassBtn = within(dialog).getByRole('button', { name: /Generate Strong Password/i });
      fireEvent.click(genPassBtn);

      const passInput = within(dialog).getByPlaceholderText('Min. 6 characters') as HTMLInputElement;
      expect(passInput.value.length).toBeGreaterThanOrEqual(14);

      // Submit form
      const submitBtn = within(dialog).getByRole('button', { name: /^Add Member$/i });
      fireEvent.click(submitBtn);

      expect(mockOnAddUserAccount).toHaveBeenCalledWith({
        name: 'Dave Specialist',
        email: 'dave@zepwire.test',
        password: passInput.value,
        role: expect.any(String),
      });

      // Modal closes
      await waitFor(() => {
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      });
    });

    test('Reset Password Modal handles validation errors (length < 6, mismatch) and successful update', async () => {
      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser={null}
          loggedInUser={rootLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      // Open drawer for Bob
      fireEvent.click(screen.getByText('Bob Technician'));

      // Open Reset Password Modal
      fireEvent.click(screen.getByRole('button', { name: /Reset Account Password/i }));
      
      const dialog = screen.getByRole('dialog');
      expect(within(dialog).getByText('Reset Password')).toBeInTheDocument();

      const newPassInput = within(dialog).getByPlaceholderText('Enter new password');
      const confirmPassInput = within(dialog).getByPlaceholderText('Confirm new password');
      const updateBtn = within(dialog).getByRole('button', { name: /Update Password/i });

      // Test 1: Short password (<6 chars)
      fireEvent.change(newPassInput, { target: { value: '12345' } });
      fireEvent.change(confirmPassInput, { target: { value: '12345' } });
      fireEvent.click(updateBtn);
      expect(within(dialog).getByText('Password must be at least 6 characters.')).toBeInTheDocument();

      // Test 2: Password mismatch
      fireEvent.change(newPassInput, { target: { value: 'ValidPass123!' } });
      fireEvent.change(confirmPassInput, { target: { value: 'DifferentPass123!' } });
      fireEvent.click(updateBtn);
      expect(within(dialog).getByText('Passwords do not match.')).toBeInTheDocument();

      // Test 3: Strong password generation sets matching passwords
      const genBtn = within(dialog).getByRole('button', { name: /Generate Strong Password/i });
      fireEvent.click(genBtn);
      expect((newPassInput as HTMLInputElement).value).toBe((confirmPassInput as HTMLInputElement).value);

      // Submit valid update
      fireEvent.click(updateBtn);

      await waitFor(() => {
        expect(api.addActivity).toHaveBeenCalledWith(
          expect.objectContaining({
            type: 'maintenance',
            text: expect.stringContaining('bob@zepwire.test'),
          })
        );
      });
    });
  });

  /* ────────────────────────────────────────────────────────────────────────
     4. RBAC Matrix & Hierarchy Enforcement
     ──────────────────────────────────────────────────────────────────────── */
  describe('RBAC Matrix & Hierarchy Enforcement', () => {
    test('switches to Roles & Matrix tab and toggles category permissions for administrators', async () => {
      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser={null}
          loggedInUser={rootLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      // Switch tab to Roles & Matrix
      fireEvent.click(screen.getByText('Roles & Matrix'));

      await waitFor(() => {
        expect(screen.getByText('Roles Architecture')).toBeInTheDocument();
      });

      // Switch role selector pill to "Support Technician"
      const supportTechRoleBtn = screen.getByRole('button', { name: /Support Technician/i });
      fireEvent.click(supportTechRoleBtn);

      // Find Inventory category card and toggle its switch
      const inventoryHeader = screen.getByText('Inventory');
      const inventoryCard = inventoryHeader.closest('.border');
      expect(inventoryCard).toBeTruthy();
      const switches = inventoryCard?.querySelectorAll('button') || [];
      expect(switches.length).toBeGreaterThan(0);

      // Toggle the Inventory switch
      fireEvent.click(switches[0]);

      // api.saveRolePermissions should be called on toggle
      await waitFor(() => {
        expect(api.saveRolePermissions).toHaveBeenCalled();
      });

      // Click "Save Changes" button
      const saveBtn = screen.getByRole('button', { name: /Save Changes/i });
      fireEvent.click(saveBtn);

      await waitFor(() => {
        expect(screen.getByText(/successfully published!/i)).toBeInTheDocument();
        expect(mockOnPermissionsChanged).toHaveBeenCalled();
      });
    });

    test('enforces RBAC tab hiding and action disabling for non-administrator accounts', async () => {
      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser={null}
          loggedInUser={restrictedLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      // Restricted technician does not have permission to manage permissions; RBAC tab is completely hidden
      expect(screen.queryByText('Roles & Matrix')).not.toBeInTheDocument();

      // Add Member button is disabled for restricted technician
      const addMemberBtn = screen.getByRole('button', { name: /Add Member/i });
      expect(addMemberBtn).toBeDisabled();
    });

    test('handles highlightedUser prop to pre-filter search and open member', async () => {
      render(
        <UserManagementView
          assets={mockAssets}
          userAccounts={mockUsers}
          onAddUserAccount={mockOnAddUserAccount}
          onDeleteUserAccount={mockOnDeleteUserAccount}
          onUpdateUserRole={mockOnUpdateUserRole}
          onSelectAssetAndTab={mockOnSelectAssetAndTab}
          highlightedUser="bob@zepwire.test"
          loggedInUser={rootLoggedInUser}
          onPermissionsChanged={mockOnPermissionsChanged}
        />
      );

      // Bob should be visible, others filtered out from directory table
      expect(screen.getAllByText('Bob Technician').length).toBeGreaterThanOrEqual(1);
      expect(screen.queryByText('Carol Analyst')).not.toBeInTheDocument();
    });
  });
});
