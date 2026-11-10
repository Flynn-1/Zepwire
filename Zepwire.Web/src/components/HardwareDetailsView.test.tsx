import React from 'react';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach } from 'vitest';
import HardwareDetailsView from './HardwareDetailsView';
import { ToastProvider } from './Toast';
import { PermissionProvider } from '../context/PermissionContext';
import { api } from '../lib/api';
import { Asset, MaintenanceLog, TeamMember, DevicePatch, AdminUser } from '../types';

// Mock the API module
vi.mock('../lib/api', () => ({
  api: {
    getCategories: vi.fn(),
    getGroups: vi.fn(),
    getDeviceGroupsForOrg: vi.fn(),
    getDevicePatches: vi.fn(),
    getPatchUpgradeProgress: vi.fn(),
    startTerminalSession: vi.fn(),
    joinTerminalSession: vi.fn(),
    leaveTerminalSession: vi.fn(),
    executeCommandSignalR: vi.fn(),
    triggerPatchUpgrade: vi.fn(),
    triggerSinglePatchUpgrade: vi.fn(),
    addActivity: vi.fn(),
    updateDeviceTags: vi.fn(),
    updateDeviceNotes: vi.fn(),
    startRemoteControl: vi.fn(),
    stopInteractiveTerminal: vi.fn(),
    resizeTerminal: vi.fn(),
    sendTerminalInput: vi.fn(),
  },
}));

// Mock InteractiveTerminal component to isolate terminal toggle logic & avoid xterm/canvas DOM issues in jsdom
vi.mock('./InteractiveTerminal', () => ({
  default: ({ deviceId, shellMode, onClose }: any) => (
    <div data-testid="interactive-terminal-mock">
      <span>Interactive Terminal Active [{deviceId} / {shellMode}]</span>
      <button onClick={onClose}>Close Interactive Mock</button>
    </div>
  ),
}));

describe('HardwareDetailsView Empirical Verification & Stress Suite', () => {
  const mockAdminUser: AdminUser = {
    id: 'usr-admin',
    name: 'Admin Tester',
    email: 'admin@zepwire.com',
    role: 'System Administrator',
    isServerAdmin: true,
  };

  const mockWindowsAsset: Asset = {
    id: 'ASSET-WIN-01',
    brandModel: 'Dell Latitude 7420',
    hostname: 'CORP-WIN-01',
    serial: 'DELL-WIN-001',
    status: 'Assigned',
    assignedTo: 'alice@zepwire.com',
    category: 'Laptops',
    group: 'Engineering',
    os: 'Windows 11 Pro',
    lastSeen: new Date().toISOString(), // online
    cpu: 'Intel i7-1185G7',
    ram: '32 GB',
    storage: '512 GB SSD',
    macAddress: '00:11:22:33:44:55',
    purchaseDate: '2023-01-01',
    warrantyExpiration: '2026-01-01',
    cost: 1500,
    netVersion: '.NET 8.0.2',
    activeServices: 142,
    tags: 'tier-1, critical',
    notes: 'Primary dev laptop',
  };

  const mockLinuxAsset: Asset = {
    id: 'ASSET-LNX-02',
    brandModel: 'Ubuntu Server Node',
    hostname: 'PROD-LNX-02',
    serial: 'SRV-LNX-002',
    status: 'Available',
    assignedTo: 'Unassigned',
    category: 'Desktops',
    group: 'Operations',
    os: 'Ubuntu 22.04 LTS',
    lastSeen: new Date().toISOString(), // online
    cpu: 'AMD EPYC 7002',
    ram: '64 GB',
    storage: '2 TB NVMe',
    macAddress: '00:22:33:44:55:66',
    purchaseDate: '2023-05-01',
    warrantyExpiration: '2026-05-01',
    cost: 3200,
    tags: 'server, docker',
    notes: 'Kubernetes worker',
  };

  const mockMacAsset: Asset = {
    id: 'ASSET-MAC-03',
    brandModel: 'MacBook Pro M2 Max',
    hostname: 'DEV-MAC-03',
    serial: 'APL-MAC-003',
    status: 'Assigned',
    assignedTo: 'bob@zepwire.com',
    category: 'Laptops',
    group: 'Design',
    os: 'macOS Sonoma 14.3',
    lastSeen: new Date().toISOString(), // online
    cpu: 'Apple M2 Max',
    ram: '32 GB',
    storage: '1 TB SSD',
    macAddress: '00:33:44:55:66:77',
    purchaseDate: '2023-08-01',
    warrantyExpiration: '2026-08-01',
    cost: 2800,
  };

  const mockOfflineAsset: Asset = {
    ...mockWindowsAsset,
    id: 'ASSET-OFFLINE-04',
    hostname: 'CORP-OFFLINE-04',
    lastSeen: new Date(Date.now() - 3600000).toISOString(), // 1 hour ago (offline)
  };

  const mockRetiredAsset: Asset = {
    ...mockWindowsAsset,
    id: 'ASSET-RETIRED-05',
    status: 'Retired',
  };

  const mockLogs: MaintenanceLog[] = [
    {
      id: 'log-1',
      assetId: 'ASSET-WIN-01',
      date: '2024-01-15',
      type: 'Repair',
      description: 'Replaced faulty trackpad under warranty',
      cost: 0,
      technician: 'Sam Tech',
    },
  ];

  const mockTeamMembers: TeamMember[] = [
    {
      id: 'tm-1',
      name: 'Alice Engineer',
      email: 'alice@zepwire.com',
      role: 'Staff Engineer',
      department: 'Engineering',
      joinedDate: '2022-01-01',
      status: 'Active',
    },
    {
      id: 'tm-2',
      name: 'Bob Designer',
      email: 'bob@zepwire.com',
      role: 'UI Designer',
      department: 'Design',
      joinedDate: '2023-03-01',
      status: 'Active',
    },
  ];

  const mockPatches: DevicePatch[] = [
    {
      id: 'patch-1',
      deviceId: 'ASSET-WIN-01',
      patchId: 'KB5034441',
      patchName: 'Security Update for Windows 11',
      patchType: 'OS',
      severity: 'Critical',
      currentVersion: '10.0.22631.3007',
      availableVersion: '10.0.22631.3085',
      isInstalled: false,
      status: 'Available',
      releaseDate: '2024-01-09',
    },
    {
      id: 'patch-2',
      deviceId: 'ASSET-WIN-01',
      patchId: 'Chrome-121',
      patchName: 'Google Chrome Enterprise Update',
      patchType: 'Application',
      severity: 'App Update',
      currentVersion: '120.0.6099.225',
      availableVersion: '121.0.6167.85',
      isInstalled: false,
      status: 'Available',
      releaseDate: '2024-01-23',
    },
    {
      id: 'patch-3',
      deviceId: 'ASSET-WIN-01',
      patchId: 'KB5034204',
      patchName: 'Cumulative Update Preview for Windows',
      patchType: 'OS',
      severity: 'Normal',
      currentVersion: '10.0.22631.3000',
      availableVersion: '10.0.22631.3007',
      isInstalled: true,
      status: 'Completed',
      releaseDate: '2023-12-15',
    },
  ];

  let mockConn: any;

  beforeEach(() => {
    vi.clearAllMocks();

    mockConn = {
      stop: vi.fn().mockResolvedValue(undefined),
      on: vi.fn(),
      onreconnected: vi.fn(),
      invoke: vi.fn().mockResolvedValue(undefined),
      state: 'Connected',
    };

    vi.mocked(api.getCategories).mockResolvedValue([
      { id: 'cat-1', name: 'Laptops' },
      { id: 'cat-2', name: 'Desktops' },
    ]);
    vi.mocked(api.getGroups).mockResolvedValue([
      { id: 'grp-1', name: 'Engineering' },
      { id: 'grp-2', name: 'Operations' },
    ]);
    vi.mocked(api.getDeviceGroupsForOrg).mockResolvedValue([
      { id: 'grp-3', name: 'Design' },
    ]);
    vi.mocked(api.getDevicePatches).mockResolvedValue(mockPatches);
    vi.mocked(api.startTerminalSession).mockResolvedValue(mockConn);
    vi.mocked(api.joinTerminalSession).mockResolvedValue(undefined);
    vi.mocked(api.leaveTerminalSession).mockResolvedValue(undefined);
    vi.mocked(api.executeCommandSignalR).mockResolvedValue({ output: 'Command executed successfully' } as any);
    vi.mocked(api.triggerPatchUpgrade).mockResolvedValue({ success: true } as any);
    vi.mocked(api.triggerSinglePatchUpgrade).mockResolvedValue({ success: true } as any);
    vi.mocked(api.addActivity).mockResolvedValue({} as any);
  });

  const renderView = (props: Partial<React.ComponentProps<typeof HardwareDetailsView>> = {}) => {
    const defaultProps = {
      selectedAssetId: 'ASSET-WIN-01',
      assets: [mockWindowsAsset, mockLinuxAsset, mockMacAsset, mockOfflineAsset, mockRetiredAsset],
      logs: mockLogs,
      teamMembers: mockTeamMembers,
      onDecommissionAsset: vi.fn(),
      onReassignAsset: vi.fn(),
      onUpdateSpecs: vi.fn(),
      onAddMaintenanceLog: vi.fn(),
      onTabChange: vi.fn(),
      onSearchChange: vi.fn(),
    };

    const mergedProps = { ...defaultProps, ...props };

    return {
      ...render(
        <ToastProvider>
          <PermissionProvider user={mockAdminUser} permissionsConfig={null}>
            <HardwareDetailsView {...mergedProps} />
          </PermissionProvider>
        </ToastProvider>
      ),
      props: mergedProps,
    };
  };

  describe('1. Telemetry Launchers & Diagnostics Navigation', () => {
    test('renders all 10 diagnostic launchers for Windows endpoint and verifies onTabChange triggers', async () => {
      const onTabChange = vi.fn();
      renderView({ selectedAssetId: 'ASSET-WIN-01', onTabChange });

      // 1. Services launcher
      const servicesBtn = screen.getByRole('button', { name: /services/i });
      expect(servicesBtn).toBeInTheDocument();
      fireEvent.click(servicesBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-services');

      // 2. Files launcher
      const filesBtn = screen.getByRole('button', { name: /^files$/i });
      expect(filesBtn).toBeInTheDocument();
      fireEvent.click(filesBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-files');

      // 3. Software launcher
      const softwareBtn = screen.getByRole('button', { name: /^software$/i });
      expect(softwareBtn).toBeInTheDocument();
      fireEvent.click(softwareBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-software');

      // 4. Processes launcher
      const processesBtn = screen.getByRole('button', { name: /^processes$/i });
      expect(processesBtn).toBeInTheDocument();
      fireEvent.click(processesBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-processes');

      // 5. Registry launcher (Windows only)
      const registryBtn = screen.getByRole('button', { name: /^registry$/i });
      expect(registryBtn).toBeInTheDocument();
      fireEvent.click(registryBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-registry');

      // 6. Event Viewer launcher (Windows: "Event Viewer", !isMac)
      const eventViewerBtn = screen.getByRole('button', { name: /event viewer/i });
      expect(eventViewerBtn).toBeInTheDocument();
      fireEvent.click(eventViewerBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-events');

      // 7. Scheduled Tasks launcher (Windows: "Scheduled Tasks", !isMac)
      const tasksBtn = screen.getByRole('button', { name: /scheduled tasks/i });
      expect(tasksBtn).toBeInTheDocument();
      fireEvent.click(tasksBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-tasks');

      // 8. Health launcher
      const healthBtn = screen.getByRole('button', { name: /^health$/i });
      expect(healthBtn).toBeInTheDocument();
      fireEvent.click(healthBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-health');

      // 9. Security launcher (Windows: "BitLocker & Keys")
      const securityBtn = screen.getByRole('button', { name: /bitlocker & keys/i });
      expect(securityBtn).toBeInTheDocument();
      fireEvent.click(securityBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-security');

      // 10. Network launcher
      const networkBtn = screen.getByRole('button', { name: /^network$/i });
      expect(networkBtn).toBeInTheDocument();
      fireEvent.click(networkBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-network');

      // Bonus telemetry link: Change Logs
      const changeLogsBtn = screen.getByRole('button', { name: /change logs/i });
      expect(changeLogsBtn).toBeInTheDocument();
      fireEvent.click(changeLogsBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-logs');

      expect(onTabChange).toHaveBeenCalledTimes(11);
    });

    test('verifies OS-specific launcher adaptations for Linux endpoint', async () => {
      const onTabChange = vi.fn();
      renderView({ selectedAssetId: 'ASSET-LNX-02', onTabChange });

      // Services and Registry should NOT exist on Linux
      expect(screen.queryByRole('button', { name: /services/i })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: /^registry$/i })).not.toBeInTheDocument();

      // Linux specific labels
      const sysLogsBtn = screen.getByRole('button', { name: /system logs/i });
      expect(sysLogsBtn).toBeInTheDocument();
      fireEvent.click(sysLogsBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-events');

      const cronBtn = screen.getByRole('button', { name: /cron jobs/i });
      expect(cronBtn).toBeInTheDocument();
      fireEvent.click(cronBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-tasks');

      const luksBtn = screen.getByRole('button', { name: /luks & keys/i });
      expect(luksBtn).toBeInTheDocument();
      fireEvent.click(luksBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-security');
    });

    test('verifies OS-specific launcher adaptations for macOS endpoint', async () => {
      const onTabChange = vi.fn();
      renderView({ selectedAssetId: 'ASSET-MAC-03', onTabChange });

      // Services, Registry, Events, Tasks are excluded on Mac
      expect(screen.queryByRole('button', { name: /services/i })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: /^registry$/i })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: /event viewer/i })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: /system logs/i })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: /scheduled tasks/i })).not.toBeInTheDocument();
      expect(screen.queryByRole('button', { name: /cron jobs/i })).not.toBeInTheDocument();

      // Mac specific label: "FileVault & Keys"
      const fileVaultBtn = screen.getByRole('button', { name: /filevault & keys/i });
      expect(fileVaultBtn).toBeInTheDocument();
      fireEvent.click(fileVaultBtn);
      expect(onTabChange).toHaveBeenCalledWith('device-security');
    });

    test('telemetry buttons do not crash when onTabChange callback is undefined', () => {
      expect(() => {
        renderView({ selectedAssetId: 'ASSET-WIN-01', onTabChange: undefined });
        const filesBtn = screen.getByRole('button', { name: /^files$/i });
        fireEvent.click(filesBtn);
      }).not.toThrow();
    });
  });

  describe('2. Terminal Power Toggle & Socket Lifecycle', () => {
    test('offline device locks terminal power switch to OFF and disables ON button', () => {
      renderView({ selectedAssetId: 'ASSET-OFFLINE-04' });

      const offBtn = screen.getByRole('button', { name: /^off$/i });
      const onBtn = screen.getByRole('button', { name: /^on$/i });

      expect(offBtn).toBeInTheDocument();
      expect(onBtn).toBeInTheDocument();

      // ON button must be disabled when device is offline
      expect(onBtn).toBeDisabled();
      expect(screen.getByText(/device is offline\. terminal is locked to off\./i)).toBeInTheDocument();
    });

    test('online device allows toggling terminal ON and triggers SignalR start & join handlers', async () => {
      renderView({ selectedAssetId: 'ASSET-WIN-01' });

      const onBtn = screen.getByRole('button', { name: /^on$/i });
      expect(onBtn).not.toBeDisabled();

      // Click ON
      fireEvent.click(onBtn);

      await waitFor(() => {
        expect(api.startTerminalSession).toHaveBeenCalledTimes(1);
        expect(api.joinTerminalSession).toHaveBeenCalledWith(mockConn, 'ASSET-WIN-01');
      });

      // Terminal status reflects ON with PSCore shell
      await waitFor(() => {
        expect(screen.getByText(/terminal is on - pscore/i)).toBeInTheDocument();
      });

      // Now OFF button is enabled, ON button is disabled
      const offBtn = screen.getByRole('button', { name: /^off$/i });
      expect(offBtn).not.toBeDisabled();
      expect(onBtn).toBeDisabled();

      // Click OFF
      fireEvent.click(offBtn);

      await waitFor(() => {
        expect(api.leaveTerminalSession).toHaveBeenCalledWith(mockConn, 'ASSET-WIN-01');
        expect(mockConn.stop).toHaveBeenCalled();
      });

      await waitFor(() => {
        expect(screen.getByText(/\[terminal is off - disconnected\]/i)).toBeInTheDocument();
      });
    });

    test('executes terminal command via input bar and sends SignalR executeCommand payload', async () => {
      renderView({ selectedAssetId: 'ASSET-WIN-01' });

      // First turn ON terminal
      const onBtn = screen.getByRole('button', { name: /^on$/i });
      fireEvent.click(onBtn);

      await waitFor(() => {
        expect(api.startTerminalSession).toHaveBeenCalledTimes(1);
      });

      const input = await screen.findByPlaceholderText(/enter a terminal command/i);
      expect(input).not.toBeDisabled();

      // Type command
      fireEvent.change(input, { target: { value: 'Get-Service' } });
      expect(input).toHaveValue('Get-Service');

      // Click Run button
      const runBtn = screen.getByRole('button', { name: /^run$/i });
      fireEvent.click(runBtn);

      await waitFor(() => {
        expect(api.executeCommandSignalR).toHaveBeenCalledWith(
          mockConn,
          'ASSET-WIN-01',
          'PSCore',
          'Get-Service'
        );
        expect(api.addActivity).toHaveBeenCalledWith(
          expect.objectContaining({
            text: expect.stringContaining("Executed terminal command 'Get-Service' via PSCore"),
          })
        );
      });

      // Input is cleared after execution dispatch
      expect(input).toHaveValue('');
    });

    test('connects interactive terminal modal and returns to standard terminal on exit', async () => {
      renderView({ selectedAssetId: 'ASSET-WIN-01' });

      const connectInteractiveBtn = screen.getByRole('button', { name: /connect interactive terminal/i });
      expect(connectInteractiveBtn).toBeInTheDocument();

      fireEvent.click(connectInteractiveBtn);

      await waitFor(() => {
        expect(api.startTerminalSession).toHaveBeenCalled();
        expect(screen.getByTestId('interactive-terminal-mock')).toBeInTheDocument();
        expect(screen.getByRole('button', { name: /exit interactive/i })).toBeInTheDocument();
      });

      // Click Exit Interactive
      const exitBtn = screen.getByRole('button', { name: /exit interactive/i });
      fireEvent.click(exitBtn);

      await waitFor(() => {
        expect(screen.queryByTestId('interactive-terminal-mock')).not.toBeInTheDocument();
      });
    });

    test('cleans up active SignalR session when component unmounts', async () => {
      const { unmount } = renderView({ selectedAssetId: 'ASSET-WIN-01' });

      // Turn ON terminal
      const onBtn = screen.getByRole('button', { name: /^on$/i });
      fireEvent.click(onBtn);

      await waitFor(() => {
        expect(api.startTerminalSession).toHaveBeenCalled();
      });

      // Unmount
      unmount();

      expect(api.leaveTerminalSession).toHaveBeenCalledWith(mockConn, 'ASSET-WIN-01');
      expect(mockConn.stop).toHaveBeenCalled();
    });
  });

  describe('3. Modals & Dialogs Interaction', () => {
    test('opens decommission confirmation modal, handles cancel, and executes decommission on confirm', async () => {
      const onDecommissionAsset = vi.fn();
      renderView({ selectedAssetId: 'ASSET-WIN-01', onDecommissionAsset });

      // Header decommission button
      const headerDecommissionBtn = screen.getByRole('button', { name: /^decommission$/i });
      expect(headerDecommissionBtn).toBeInTheDocument();

      // Click to open modal
      fireEvent.click(headerDecommissionBtn);
      expect(screen.getByText(/decommissioning this asset will clear assignment ownership/i)).toBeInTheDocument();

      // Test Cancel button inside modal
      const cancelBtn = screen.getByRole('button', { name: /^cancel$/i });
      fireEvent.click(cancelBtn);

      await waitFor(() => {
        expect(onDecommissionAsset).not.toHaveBeenCalled();
      });

      // Re-open and confirm
      fireEvent.click(headerDecommissionBtn);
      // Inside modal, the danger button has text "Decommission"
      const modalDecomButtons = screen.getAllByRole('button', { name: /^decommission$/i });
      const confirmDecomBtn = modalDecomButtons[modalDecomButtons.length - 1];
      fireEvent.click(confirmDecomBtn);

      expect(onDecommissionAsset).toHaveBeenCalledWith('ASSET-WIN-01');

      // Success modal displays
      await waitFor(() => {
        expect(screen.getByText('Hardware asset decommissioned.')).toBeInTheDocument();
      });

      // Dismiss success modal
      const closeSuccessBtn = screen.getByRole('button', { name: /^close$/i });
      fireEvent.click(closeSuccessBtn);

      await waitFor(() => {
        expect(screen.queryByText('Hardware asset decommissioned.')).not.toBeInTheDocument();
      });
    });

    test('hides decommission button when asset is already Retired', () => {
      renderView({ selectedAssetId: 'ASSET-RETIRED-05' });
      expect(screen.queryByRole('button', { name: /^decommission$/i })).not.toBeInTheDocument();
    });

    test('opens Move Group modal from dropdown menu, applies group move, and updates specs', async () => {
      const onUpdateSpecs = vi.fn();
      renderView({ selectedAssetId: 'ASSET-WIN-01', onUpdateSpecs });

      // Open group actions dropdown
      const groupActionsBtn = screen.getByTitle('Group Actions');
      expect(groupActionsBtn).toBeInTheDocument();
      fireEvent.click(groupActionsBtn);

      // Click "Move to Group..." option in dropdown
      const moveOption = screen.getByRole('button', { name: /move to group\.\.\./i });
      fireEvent.click(moveOption);

      // Verify Move Group modal is open
      expect(screen.getByText(/reassign dell latitude 7420 to another organization group\./i)).toBeInTheDocument();

      // Click Apply Move
      const applyBtn = screen.getByRole('button', { name: /apply move/i });
      fireEvent.click(applyBtn);

      await waitFor(() => {
        expect(onUpdateSpecs).toHaveBeenCalledWith('ASSET-WIN-01', { group: 'Engineering' });
      });
    });

    test('removes device from group directly from dropdown menu option', async () => {
      const onUpdateSpecs = vi.fn();
      renderView({ selectedAssetId: 'ASSET-WIN-01', onUpdateSpecs });

      const groupActionsBtn = screen.getByTitle('Group Actions');
      fireEvent.click(groupActionsBtn);

      const removeOption = screen.getByRole('button', { name: /remove from group/i });
      fireEvent.click(removeOption);

      await waitFor(() => {
        expect(onUpdateSpecs).toHaveBeenCalledWith('ASSET-WIN-01', { group: '' });
      });
    });
  });

  describe('4. Patch Management & Audit Pagination', () => {
    test('renders patch table with records, severity badges, and push all updates button', async () => {
      renderView({ selectedAssetId: 'ASSET-WIN-01' });

      await waitFor(() => {
        expect(screen.getByText('Security Update for Windows 11')).toBeInTheDocument();
        expect(screen.getByText('Google Chrome Enterprise Update')).toBeInTheDocument();
        expect(screen.getByText('Cumulative Update Preview for Windows')).toBeInTheDocument();
      });

      // Version transition indicator: 10.0.22631.3007 → 10.0.22631.3085
      expect(screen.getByText('10.0.22631.3007')).toBeInTheDocument();
      expect(screen.getByText('10.0.22631.3085')).toBeInTheDocument();

      // "Push All Updates" button is present since uninstalled patches exist
      const pushAllBtn = screen.getByRole('button', { name: /push all updates/i });
      expect(pushAllBtn).toBeInTheDocument();
      expect(pushAllBtn).not.toBeDisabled();

      fireEvent.click(pushAllBtn);

      await waitFor(() => {
        expect(api.triggerPatchUpgrade).toHaveBeenCalledWith('ASSET-WIN-01');
      });
    });

    test('clicking single patch PUSH PATCH triggers individual patch upgrade handler', async () => {
      renderView({ selectedAssetId: 'ASSET-WIN-01' });

      await waitFor(() => {
        expect(screen.getByText('Google Chrome Enterprise Update')).toBeInTheDocument();
      });

      // Due to comparePatchesLatestFirst, Chrome-121 (releaseDate 2024-01-23) is sorted first
      const pushPatchBtns = screen.getAllByRole('button', { name: /push patch/i });
      expect(pushPatchBtns.length).toBeGreaterThanOrEqual(1);

      fireEvent.click(pushPatchBtns[0]);

      await waitFor(() => {
        expect(api.triggerSinglePatchUpgrade).toHaveBeenCalledWith('ASSET-WIN-01', 'Chrome-121', 'Application');
      });
    });

    test('hides Push All Updates button when all patches are installed', async () => {
      const allInstalledPatches: DevicePatch[] = [
        {
          id: 'patch-inst-1',
          deviceId: 'ASSET-WIN-01',
          patchId: 'KB111',
          patchName: 'Installed Patch 1',
          patchType: 'OS',
          severity: 'Normal',
          isInstalled: true,
          status: 'Completed',
          releaseDate: '2024-01-01',
        },
      ];
      vi.mocked(api.getDevicePatches).mockResolvedValue(allInstalledPatches);

      renderView({ selectedAssetId: 'ASSET-WIN-01' });

      await waitFor(() => {
        expect(screen.getByText('Installed Patch 1')).toBeInTheDocument();
      });

      expect(screen.queryByRole('button', { name: /push all updates/i })).not.toBeInTheDocument();
    });

    test('paginates patches when patch list exceeds per-page limit and supports per-page change', async () => {
      // Generate 15 mock patches with decreasing timestamps so Item #01 is newest and Item #15 is oldest
      const baseTime = Date.now();
      const manyPatches: DevicePatch[] = Array.from({ length: 15 }, (_, i) => ({
        id: `patch-gen-${i + 1}`,
        deviceId: 'ASSET-WIN-01',
        patchId: `KB50000${i + 1}`,
        patchName: `Generated Patch Item #${String(i + 1).padStart(2, '0')}`,
        patchType: 'OS',
        severity: 'Normal',
        currentVersion: `1.${15 - i}.0`,
        availableVersion: `1.${15 - i}.1`,
        isInstalled: false,
        status: 'Available',
        updatedOn: new Date(baseTime - i * 3600000).toISOString(),
      }));

      vi.mocked(api.getDevicePatches).mockResolvedValue(manyPatches);

      renderView({ selectedAssetId: 'ASSET-WIN-01' });

      await waitFor(() => {
        expect(screen.getByText('Generated Patch Item #01')).toBeInTheDocument();
      });

      // Default is 10 per page -> item 10 visible, item 11 not visible on page 1
      expect(screen.getByText('Generated Patch Item #10')).toBeInTheDocument();
      expect(screen.queryByText('Generated Patch Item #11')).not.toBeInTheDocument();

      // Page indicator
      expect(screen.getByText(/page 1 of 2/i)).toBeInTheDocument();

      // Click Next page
      const nextBtn = screen.getByRole('button', { name: /next/i });
      expect(nextBtn).not.toBeDisabled();
      fireEvent.click(nextBtn);

      // Now item 11-15 should be visible, item 01 should not
      await waitFor(() => {
        expect(screen.getByText(/page 2 of 2/i)).toBeInTheDocument();
        expect(screen.getByText('Generated Patch Item #11')).toBeInTheDocument();
        expect(screen.queryByText('Generated Patch Item #01')).not.toBeInTheDocument();
      });

      // Previous button goes back to page 1
      const prevBtn = screen.getByRole('button', { name: /previous/i });
      fireEvent.click(prevBtn);

      await waitFor(() => {
        expect(screen.getByText(/page 1 of 2/i)).toBeInTheDocument();
        expect(screen.getByText('Generated Patch Item #01')).toBeInTheDocument();
      });

      // Change per-page selector to 25
      const showSelect = screen.getByRole('combobox');
      fireEvent.change(showSelect, { target: { value: '25' } });

      // All 15 should now be on page 1
      await waitFor(() => {
        expect(screen.getByText(/page 1 of 1/i)).toBeInTheDocument();
        expect(screen.getByText('Generated Patch Item #01')).toBeInTheDocument();
        expect(screen.getByText('Generated Patch Item #15')).toBeInTheDocument();
      });
    });

    test('displays empty state when zero patches recorded for asset', async () => {
      vi.mocked(api.getDevicePatches).mockResolvedValue([]);
      renderView({ selectedAssetId: 'ASSET-WIN-01' });

      await waitFor(() => {
        expect(screen.getByText(/no patches recorded for this device in the last 30 days\./i)).toBeInTheDocument();
      });
    });
  });

  describe('5. Empty Asset Fallback State', () => {
    test('renders fallback card when asset list is empty or selected asset not found', () => {
      renderView({ assets: [], selectedAssetId: null });

      expect(
        screen.getByText(/no asset available\. go back to inventory and add or select an asset\./i)
      ).toBeInTheDocument();
    });
  });
});
