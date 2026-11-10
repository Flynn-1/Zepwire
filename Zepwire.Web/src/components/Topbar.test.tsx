import React from 'react';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach, afterEach } from 'vitest';
import Topbar from './Topbar';
import { applyTheme } from '../lib/theme';
import { api } from '../lib/api';
import { Asset, AdminUser } from '../types';

vi.mock('../lib/api', () => ({
  api: {
    getAllOrganizations: vi.fn(),
    getDeviceGroupsForOrg: vi.fn(),
    createOrganization: vi.fn(),
    deleteOrganization: vi.fn(),
  },
}));

const mockAssets: Asset[] = [
  {
    id: 'AST-101',
    hostname: 'DESKTOP-ALPHA',
    serial: 'SN-112233',
    group: 'Engineering',
    lastUser: 'alice@zepwire.com',
    status: 'Online',
    lastSeen: new Date().toISOString(),
  },
  {
    id: 'AST-102',
    hostname: 'MACBOOK-BETA',
    serial: 'SN-445566',
    group: 'Design',
    lastUser: 'bob@zepwire.com',
    status: 'Offline',
    lastSeen: new Date(Date.now() - 86400000).toISOString(),
  },
];

const mockMspAdmin: AdminUser = {
  id: 'usr-msp-1',
  name: 'Sarah Connor',
  email: 'sarah@skynet-defense.com',
  role: 'MSP Lead Partner',
  organizationId: 'org-1',
  isServerAdmin: false,
  isAdministrator: true,
  isMspAccount: true,
  allowedTabs: ['dashboard', 'inventory', 'organization'],
};

const mockStandardUser: AdminUser = {
  id: 'usr-std-2',
  name: 'John Doe',
  email: 'john@acme.com',
  role: 'Technician',
  organizationId: 'org-2',
  isServerAdmin: false,
  isAdministrator: false,
  isMspAccount: false,
  allowedTabs: ['dashboard', 'inventory'],
};

const mockMultiOrgData = {
  isMultiOrgEnabled: true,
  currentOrgCount: 2,
  maxOrgCount: 5,
  organizations: [
    { id: 'org-1', name: 'Cyberdyne Systems', isDefault: true, deviceCount: 42, userCount: 8 },
    { id: 'org-2', name: 'Acme Corp', isDefault: false, deviceCount: 15, userCount: 3 },
  ],
};

describe('Topbar Empirical Verification & Stress Suite', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();
    vi.mocked(api.getAllOrganizations).mockResolvedValue(mockMultiOrgData);
    vi.mocked(api.getDeviceGroupsForOrg).mockResolvedValue([
      { id: 'grp-1', name: 'Engineering' },
      { id: 'grp-2', name: 'Design' },
    ]);
  });

  afterEach(() => {
    document.documentElement.className = '';
  });

  // ──────────────────────────────────────────────────────────────────────────
  // 1. Theme Toggle & Runtime applyTheme Contract Verification
  // ──────────────────────────────────────────────────────────────────────────
  describe('Theme Toggle & applyTheme Runtime Contracts', () => {
    test('renders quick theme toggle and toggles between light and dark', () => {
      const onThemeChange = vi.fn();
      applyTheme('light');
      expect(document.documentElement.classList.contains('light')).toBe(true);
      expect(document.documentElement.classList.contains('dark')).toBe(false);

      const { rerender } = render(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          activeThemeId="light"
          onThemeChange={onThemeChange}
        />
      );

      const toggleBtn = screen.getByLabelText('Toggle dark/light theme');
      expect(toggleBtn).toBeInTheDocument();

      // Click toggle from light mode -> should trigger 'dark'
      fireEvent.click(toggleBtn);
      expect(onThemeChange).toHaveBeenCalledWith('dark');

      // Now apply 'dark' theme and verify DOM mutation
      applyTheme('dark');
      expect(document.documentElement.classList.contains('dark')).toBe(true);
      expect(document.documentElement.classList.contains('light')).toBe(false);
      expect(document.documentElement.style.getPropertyValue('--bg-app')).toBe('#0f172a');
      expect(document.documentElement.style.getPropertyValue('--bg-surface')).toBe('#1e293b');
      expect(document.documentElement.style.getPropertyValue('--text-primary')).toBe('#f1f5f9');
      expect(document.documentElement.style.getPropertyValue('--text-muted')).toBe('#94a3b8');

      // Rerender with activeThemeId="dark"
      rerender(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          activeThemeId="dark"
          onThemeChange={onThemeChange}
        />
      );

      // Click toggle from dark mode -> should trigger 'light'
      fireEvent.click(toggleBtn);
      expect(onThemeChange).toHaveBeenCalledWith('light');

      // Re-apply light theme and check variables
      applyTheme('light');
      expect(document.documentElement.classList.contains('light')).toBe(true);
      expect(document.documentElement.classList.contains('dark')).toBe(false);
      expect(document.documentElement.style.getPropertyValue('--bg-app')).toBe('#f1f5f9');
      expect(document.documentElement.style.getPropertyValue('--bg-surface')).toBe('#ffffff');
      expect(document.documentElement.style.getPropertyValue('--text-primary')).toBe('#0f172a');
      expect(document.documentElement.style.getPropertyValue('--text-muted')).toBe('#64748b');
    });

    test('theme toggle works cleanly when initialized from extreme themes (e.g. matrix, paper)', () => {
      const onThemeChange = vi.fn();

      // 1. Matrix theme (dark)
      applyTheme('matrix');
      expect(document.documentElement.classList.contains('dark')).toBe(true);
      const { rerender } = render(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          activeThemeId="matrix"
          onThemeChange={onThemeChange}
        />
      );
      fireEvent.click(screen.getByLabelText('Toggle dark/light theme'));
      expect(onThemeChange).toHaveBeenCalledWith('light');

      // 2. Paper theme (light)
      applyTheme('paper');
      expect(document.documentElement.classList.contains('light')).toBe(true);
      rerender(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          activeThemeId="paper"
          onThemeChange={onThemeChange}
        />
      );
      fireEvent.click(screen.getByLabelText('Toggle dark/light theme'));
      expect(onThemeChange).toHaveBeenCalledWith('dark');
    });
  });

  // ──────────────────────────────────────────────────────────────────────────
  // 2. Search Hotkeys & Asset / Group Filtering
  // ──────────────────────────────────────────────────────────────────────────
  describe('Search Global Shortcuts & Filtering', () => {
    test('Cmd+K / Ctrl+K focuses search input and Escape closes/blurs it', () => {
      render(<Topbar onTabChange={vi.fn()} assets={mockAssets} />);
      const searchInput = screen.getByPlaceholderText('Search by Hostname…') as HTMLInputElement;

      expect(document.activeElement).not.toBe(searchInput);

      // Press Meta+K
      fireEvent.keyDown(window, { key: 'k', metaKey: true });
      expect(document.activeElement).toBe(searchInput);

      // Type search term
      fireEvent.change(searchInput, { target: { value: 'ALPHA' } });
      expect(screen.getByText('ALPHA')).toBeInTheDocument();

      // Press Escape
      fireEvent.keyDown(window, { key: 'Escape' });
      expect(searchInput.value).toBe('');
      expect(screen.queryByText('ALPHA')).not.toBeInTheDocument();
      expect(document.activeElement).not.toBe(searchInput);

      // Press Ctrl+K
      fireEvent.keyDown(window, { key: 'k', ctrlKey: true });
      expect(document.activeElement).toBe(searchInput);
    });

    test('selecting an asset result triggers onSelectAsset callback', () => {
      const onSelectAsset = vi.fn();
      render(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          onSelectAsset={onSelectAsset}
        />
      );

      const searchInput = screen.getByPlaceholderText('Search by Hostname…');
      fireEvent.change(searchInput, { target: { value: 'ALPHA' } });

      const assetRow = screen.getByText('ALPHA');
      expect(assetRow).toBeInTheDocument();

      fireEvent.mouseDown(assetRow);
      expect(onSelectAsset).toHaveBeenCalledWith('AST-101', 'hardware-details');
    });

    test('switching search mode from Hostname to Serial updates search filter and results', () => {
      render(<Topbar onTabChange={vi.fn()} assets={mockAssets} />);

      // Open field picker
      fireEvent.click(screen.getByText('Hostname'));
      expect(screen.getByText('Serial No.')).toBeInTheDocument();

      // Switch to Serial No.
      fireEvent.mouseDown(screen.getByText('Serial No.'));
      const searchInput = screen.getByPlaceholderText('Search by Serial No.…');
      expect(searchInput).toBeInTheDocument();

      // Search by serial
      fireEvent.change(searchInput, { target: { value: '445566' } });
      expect(screen.getByText('445566')).toBeInTheDocument();
    });

    test('pressing Enter when exactly 1 match exists immediately navigates to it', () => {
      const onSelectAsset = vi.fn();
      render(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          onSelectAsset={onSelectAsset}
        />
      );

      const searchInput = screen.getByPlaceholderText('Search by Hostname…');
      fireEvent.change(searchInput, { target: { value: 'BETA' } });
      fireEvent.keyDown(searchInput, { key: 'Enter' });

      expect(onSelectAsset).toHaveBeenCalledWith('AST-102', 'hardware-details');
    });
  });

  // ──────────────────────────────────────────────────────────────────────────
  // 3. MSP Multi-Org Switcher Contracts
  // ──────────────────────────────────────────────────────────────────────────
  describe('MSP Multi-Organization Switcher Contracts', () => {
    test('MSP switcher is NOT displayed for standard non-MSP users', () => {
      render(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          loggedInUser={mockStandardUser}
        />
      );

      expect(screen.queryByText('MSP')).not.toBeInTheDocument();
      expect(screen.queryByText('Cyberdyne Systems')).not.toBeInTheDocument();
    });

    test('MSP switcher displays current org name and toggles dropdown on click', async () => {
      render(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          loggedInUser={mockMspAdmin}
        />
      );

      await waitFor(() => {
        expect(screen.getByText('Cyberdyne Systems')).toBeInTheDocument();
      });

      expect(screen.getByText('MSP')).toBeInTheDocument();

      // Dropdown menu initially closed
      expect(screen.queryByText(/Client Workspaces/)).not.toBeInTheDocument();

      // Open dropdown
      fireEvent.click(screen.getByText('Cyberdyne Systems'));
      expect(screen.getByText(/Client Workspaces \(2\/5\)/)).toBeInTheDocument();
      expect(screen.getByText('Acme Corp')).toBeInTheDocument();
    });

    test('switching org updates activeOrgId, dispatches event, and refreshes data', async () => {
      const onRefreshAllData = vi.fn();
      const eventSpy = vi.fn();
      window.addEventListener('zepwire_org_switched', eventSpy);

      render(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          loggedInUser={mockMspAdmin}
          onRefreshAllData={onRefreshAllData}
        />
      );

      await waitFor(() => {
        expect(screen.getByText('Cyberdyne Systems')).toBeInTheDocument();
      });

      // Open dropdown
      fireEvent.click(screen.getByText('Cyberdyne Systems'));

      // Click second org
      fireEvent.click(screen.getByText('Acme Corp'));

      expect(localStorage.getItem('activeOrgId')).toBe('org-2');
      expect(eventSpy).toHaveBeenCalled();
      expect(onRefreshAllData).toHaveBeenCalled();

      window.removeEventListener('zepwire_org_switched', eventSpy);
    });

    test('clicking delete workspace button triggers confirmation modal', async () => {
      render(
        <Topbar
          onTabChange={vi.fn()}
          assets={mockAssets}
          loggedInUser={mockMspAdmin}
        />
      );

      await waitFor(() => {
        expect(screen.getByText('Cyberdyne Systems')).toBeInTheDocument();
      });

      fireEvent.click(screen.getByText('Cyberdyne Systems'));

      // Acme Corp is not default, has a delete button
      const deleteBtn = screen.getByTitle('Delete Acme Corp');
      fireEvent.click(deleteBtn);

      expect(screen.getByText('Delete Client Workspace')).toBeInTheDocument();
      expect(screen.getByText(/Are you sure you want to permanently delete/)).toBeInTheDocument();
    });
  });

  // ──────────────────────────────────────────────────────────────────────────
  // 4. User Profile Menu Contracts
  // ──────────────────────────────────────────────────────────────────────────
  describe('User Profile Pill & Menu Contracts', () => {
    test('renders user avatar initial and name, opens menu on click', () => {
      const onTabChange = vi.fn();
      const onLogout = vi.fn();

      render(
        <Topbar
          onTabChange={onTabChange}
          assets={mockAssets}
          loggedInUser={mockMspAdmin}
          onLogout={onLogout}
        />
      );

      const userPill = screen.getByLabelText('User profile menu');
      expect(userPill).toBeInTheDocument();
      expect(screen.getByText('S')).toBeInTheDocument(); // Initial of Sarah
      expect(screen.getByText('Sarah Connor')).toBeInTheDocument();

      // Open user menu
      fireEvent.click(userPill);
      expect(screen.getByText('sarah@skynet-defense.com')).toBeInTheDocument();
      expect(screen.getByText('MSP Lead Partner')).toBeInTheDocument();

      // Test navigation to Settings
      fireEvent.click(screen.getByText('Settings'));
      expect(onTabChange).toHaveBeenCalledWith('account');

      // Re-open and test navigation to About
      fireEvent.click(userPill);
      fireEvent.click(screen.getByText('About Zepwire'));
      expect(onTabChange).toHaveBeenCalledWith('about');

      // Re-open and test Sign Out
      fireEvent.click(userPill);
      fireEvent.click(screen.getByText('Sign Out'));
      expect(onLogout).toHaveBeenCalled();
    });
  });
});
