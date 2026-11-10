import React from 'react';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach } from 'vitest';
import UserManagementView from './UserManagementView';
import { api } from '../lib/api';
import { Asset, AdminUser } from '../types';

vi.mock('../lib/api', () => ({
  api: {
    getRolePermissions: vi.fn(),
    saveRolePermissions: vi.fn(),
    addActivity: vi.fn(),
    resetUserTwoFactor: vi.fn(),
  },
}));

describe('UserManagementView Redesigned UI & 2FA Reset Functionality', () => {
  const mockAssets: Asset[] = [
    {
      id: 'LPT-2041',
      brandModel: 'Apple MacBook Pro 16"',
      specSummary: 'M3 Max, 64GB RAM',
      serial: 'SN-MBP-9011',
      status: 'Assigned',
      assignedTo: 'Sam Admin',
      category: 'Laptops',
      cpu: '16 Cores',
      ram: '64 GB',
      storage: '2000 GB',
    },
    {
      id: 'DSK-1002',
      brandModel: 'Dell Precision 3660',
      specSummary: 'i9-13900, 32GB RAM',
      serial: 'SN-DELL-4421',
      status: 'Assigned',
      assignedTo: 'John Tech',
      category: 'Desktops',
      cpu: '24 Cores',
      ram: '32 GB',
      storage: '1000 GB',
    },
  ];

  const mockUsers = [
    {
      id: 'usr-1',
      name: 'Sam Admin',
      email: 'sam@zepwire.com',
      role: 'System Administrator',
      isServerAdmin: true,
      isRootServerAdmin: false,
      twoFactorEnabled: true,
    },
    {
      id: 'usr-2',
      name: 'John Tech',
      email: 'john@zepwire.com',
      role: 'Support Technician',
      isServerAdmin: false,
      isRootServerAdmin: false,
      twoFactorEnabled: false,
    },
  ];

  const mockLoggedInUser: AdminUser = {
    id: 'usr-1',
    name: 'Sam Admin',
    email: 'sam@zepwire.com',
    role: 'System Administrator',
    avatar: '',
    organizationId: 'org-1',
    isServerAdmin: true,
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
        'System Administrator': ['dashboard', 'inventory', 'inventory:edit'],
        'Support Technician': ['dashboard', 'inventory'],
      },
    });

    vi.mocked(api.saveRolePermissions).mockResolvedValue({ success: true } as any);
    vi.mocked(api.addActivity).mockResolvedValue({} as any);
    vi.mocked(api.resetUserTwoFactor).mockResolvedValue({ success: true, message: '2FA reset successfully' } as any);
  });

  test('renders Users & Access header, directory table, and 2FA status indicators', async () => {
    render(
      <UserManagementView
        assets={mockAssets}
        userAccounts={mockUsers}
        onAddUserAccount={mockOnAddUserAccount}
        onDeleteUserAccount={mockOnDeleteUserAccount}
        onUpdateUserRole={mockOnUpdateUserRole}
        onSelectAssetAndTab={mockOnSelectAssetAndTab}
        highlightedUser={null}
        loggedInUser={mockLoggedInUser}
        onPermissionsChanged={mockOnPermissionsChanged}
      />
    );

    // Check header and tabs
    expect(screen.getByText('Users & Access')).toBeInTheDocument();
    expect(screen.getByText('Members')).toBeInTheDocument();
    expect(screen.getByText('Roles & Matrix')).toBeInTheDocument();

    // Check members in table
    expect(screen.getByText('Sam Admin')).toBeInTheDocument();
    expect(screen.getByText('John Tech')).toBeInTheDocument();
    expect(screen.getByText('sam@zepwire.com')).toBeInTheDocument();
    expect(screen.getByText('john@zepwire.com')).toBeInTheDocument();

    // Check 2FA statuses: Sam has active 2FA, John has not configured
    expect(screen.getByText('Active')).toBeInTheDocument();
    expect(screen.getByText('Not configured')).toBeInTheDocument();
  });

  test('opening user drawer displays assigned hardware and clicking it jumps to asset view', async () => {
    render(
      <UserManagementView
        assets={mockAssets}
        userAccounts={mockUsers}
        onAddUserAccount={mockOnAddUserAccount}
        onDeleteUserAccount={mockOnDeleteUserAccount}
        onUpdateUserRole={mockOnUpdateUserRole}
        onSelectAssetAndTab={mockOnSelectAssetAndTab}
        highlightedUser={null}
        loggedInUser={mockLoggedInUser}
        onPermissionsChanged={mockOnPermissionsChanged}
      />
    );

    // Click Sam Admin row to open detail drawer
    const samRow = screen.getByText('Sam Admin');
    fireEvent.click(samRow);

    // Drawer should open and display Sam's hardware
    expect(screen.getByText('Member Details')).toBeInTheDocument();
    const assetItem = screen.getByText('Apple MacBook Pro 16"');
    expect(assetItem).toBeInTheDocument();

    // Clicking asset should trigger jump
    fireEvent.click(assetItem);
    expect(mockOnSelectAssetAndTab).toHaveBeenCalledWith('LPT-2041', 'summary');
  });

  test('switching to another member in drawer updates details and hardware', async () => {
    render(
      <UserManagementView
        assets={mockAssets}
        userAccounts={mockUsers}
        onAddUserAccount={mockOnAddUserAccount}
        onDeleteUserAccount={mockOnDeleteUserAccount}
        onUpdateUserRole={mockOnUpdateUserRole}
        onSelectAssetAndTab={mockOnSelectAssetAndTab}
        highlightedUser={null}
        loggedInUser={mockLoggedInUser}
        onPermissionsChanged={mockOnPermissionsChanged}
      />
    );

    // Click John Tech row
    const johnRow = screen.getByText('John Tech');
    fireEvent.click(johnRow);

    // Drawer should show John's device
    await waitFor(() => {
      expect(screen.getByText('Dell Precision 3660')).toBeInTheDocument();
    });
  });

  test('opens 2FA Reset modal and successfully resets 2FA for technician', async () => {
    render(
      <UserManagementView
        assets={mockAssets}
        userAccounts={mockUsers}
        onAddUserAccount={mockOnAddUserAccount}
        onDeleteUserAccount={mockOnDeleteUserAccount}
        onUpdateUserRole={mockOnUpdateUserRole}
        onSelectAssetAndTab={mockOnSelectAssetAndTab}
        highlightedUser={null}
        loggedInUser={mockLoggedInUser}
        onPermissionsChanged={mockOnPermissionsChanged}
      />
    );

    // Quick reset 2FA buttons in the table
    const reset2FABtns = screen.getAllByTitle('Reset Two-Factor Authentication');
    expect(reset2FABtns.length).toBe(2);

    // Click quick reset for Sam Admin (first row)
    fireEvent.click(reset2FABtns[0]);

    // Modal should appear
    expect(screen.getByText('Reset Two-Factor Authentication?')).toBeInTheDocument();
    expect(screen.getByText(/You are about to reset 2FA for/i)).toBeInTheDocument();

    // Click confirm reset button
    const confirmBtn = screen.getByRole('button', { name: /Confirm Reset 2FA/i });
    fireEvent.click(confirmBtn);

    await waitFor(() => {
      expect(api.resetUserTwoFactor).toHaveBeenCalledWith('usr-1');
      expect(api.addActivity).toHaveBeenCalledWith(
        expect.objectContaining({
          type: 'maintenance',
          text: expect.stringContaining('sam@zepwire.com'),
        })
      );
    });
  });

  test('opens Reset Password modal and handles validation', async () => {
    render(
      <UserManagementView
        assets={mockAssets}
        userAccounts={mockUsers}
        onAddUserAccount={mockOnAddUserAccount}
        onDeleteUserAccount={mockOnDeleteUserAccount}
        onUpdateUserRole={mockOnUpdateUserRole}
        onSelectAssetAndTab={mockOnSelectAssetAndTab}
        highlightedUser={null}
        loggedInUser={mockLoggedInUser}
        onPermissionsChanged={mockOnPermissionsChanged}
      />
    );

    // Open drawer for Sam
    fireEvent.click(screen.getByText('Sam Admin'));

    // Click Reset Password button in drawer
    const resetPasswordBtn = screen.getByText('Reset Account Password');
    fireEvent.click(resetPasswordBtn);

    // Modal title should appear
    const modalHeaders = screen.getAllByText('Reset Password');
    expect(modalHeaders.length).toBeGreaterThanOrEqual(1);

    // Click generate strong password
    const generateBtn = screen.getByText('Generate Strong Password');
    fireEvent.click(generateBtn);

    // Submit password update
    const submitBtn = screen.getByText('Update Password');
    fireEvent.click(submitBtn);

    await waitFor(() => {
      expect(api.addActivity).toHaveBeenCalledWith(
        expect.objectContaining({
          type: 'maintenance',
          text: expect.stringContaining('sam@zepwire.com'),
        })
      );
    });
  });

  test('switches to Roles & Permissions tab and renders permission matrix', async () => {
    render(
      <UserManagementView
        assets={mockAssets}
        userAccounts={mockUsers}
        onAddUserAccount={mockOnAddUserAccount}
        onDeleteUserAccount={mockOnDeleteUserAccount}
        onUpdateUserRole={mockOnUpdateUserRole}
        onSelectAssetAndTab={mockOnSelectAssetAndTab}
        highlightedUser={null}
        loggedInUser={mockLoggedInUser}
        onPermissionsChanged={mockOnPermissionsChanged}
      />
    );

    // Click Roles & Matrix tab
    const rbacTab = screen.getByText('Roles & Matrix');
    fireEvent.click(rbacTab);

    // Roles and categories should be rendered
    await waitFor(() => {
      expect(screen.getByText('Roles Architecture')).toBeInTheDocument();
      expect(screen.getAllByText('System Administrator').length).toBeGreaterThanOrEqual(1);
      expect(screen.getByText('Inventory')).toBeInTheDocument();
      expect(screen.getByText('Audit Logs')).toBeInTheDocument();
    });
  });
});
