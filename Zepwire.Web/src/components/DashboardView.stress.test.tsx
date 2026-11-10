import { render, screen, fireEvent } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach, afterEach } from 'vitest';
import DashboardView from './DashboardView';
import { Asset, RecentActivity, AdminUser } from '../types';

describe('DashboardView Adversarial Stress & Edge Cases', () => {
  beforeEach(() => {
    // Mock URL.createObjectURL / revokeObjectURL for report export tests
    if (typeof window.URL.createObjectURL === 'undefined') {
      window.URL.createObjectURL = vi.fn(() => 'blob:mock-url');
    } else {
      vi.spyOn(window.URL, 'createObjectURL').mockImplementation(() => 'blob:mock-url');
    }
    if (typeof window.URL.revokeObjectURL === 'undefined') {
      window.URL.revokeObjectURL = vi.fn();
    } else {
      vi.spyOn(window.URL, 'revokeObjectURL').mockImplementation(() => {});
    }
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  const generateExtremeAssets = (): Asset[] => [
    {
      id: 'EDGE-NULL-001',
      brandModel: 'Dell Precision 7560',
      hostname: 'PRECISION-NULL',
      serial: 'SN-001',
      status: 'Assigned',
      assignedTo: 'admin@zepwire.com',
      category: 'Laptops',
      cpu: 'Xeon W-11955M',
      ram: undefined as unknown as string,
      storage: '2TB NVMe',
      display: '15.6" UHD',
      macAddress: '00:11:22:33:44:55',
      purchaseDate: '2023-01-01',
      warrantyExpiration: '2026-01-01',
      cost: 3200,
      lastSeen: new Date().toISOString(),
      cpuUtilization: 0,
      usedMemory: 0,
      os: 'Windows 11 Pro',
    },
    {
      id: 'EDGE-HOT-002',
      brandModel: 'Custom Rig',
      hostname: 'HOT-BOX-MAX',
      serial: 'SN-002',
      status: 'Maintenance',
      assignedTo: 'lab@zepwire.com',
      category: 'Servers',
      cpu: 'Ryzen 9 7950X',
      ram: '64GB DDR5',
      storage: '4TB NVMe',
      display: 'Headless',
      macAddress: 'AA:BB:CC:DD:EE:FF',
      purchaseDate: '2023-05-10',
      warrantyExpiration: '2026-05-10',
      cost: 4500,
      lastSeen: new Date().toISOString(),
      cpuUtilization: 100,
      usedMemory: 60, // 60/64 = 93.75% > 85%
      os: 'Ubuntu 24.04 LTS',
    },
    {
      id: 'EDGE-SPECIAL-003',
      brandModel: 'Lenovo ThinkPad X1 Carbon Gen 11',
      hostname: 'THINKPAD-SPEC-!@#$%',
      serial: 'SN-SPEC-^&*()',
      status: 'Available',
      assignedTo: 'specialist@zepwire.com',
      category: 'Laptops',
      cpu: 'i7-1365U',
      ram: '0GB', // edge case 0GB RAM
      storage: '512GB',
      display: '14" OLED',
      macAddress: '22:33:44:55:66:77',
      purchaseDate: '2024-03-01',
      warrantyExpiration: '2027-03-01',
      cost: 1800,
      lastSeen: new Date(Date.now() - 7200000).toISOString(), // offline
      cpuUtilization: 85, // CPU >= 80% -> attention device
      usedMemory: 4,
      os: 'Fedora Linux 40',
    },
    {
      id: 'EDGE-RETIRED-004',
      brandModel: 'Legacy HP ProDesk',
      hostname: 'OLD-HP-DECOM',
      serial: 'SN-HP-004',
      status: 'Retired',
      assignedTo: undefined as unknown as string,
      category: undefined as unknown as string,
      cpu: 'i5-4590',
      ram: 'NonNumericRAM',
      storage: '256GB SSD',
      display: 'VGA',
      macAddress: '33:44:55:66:77:88',
      purchaseDate: '2015-06-01',
      warrantyExpiration: '2018-06-01',
      cost: 600,
      lastSeen: new Date(Date.now() - 86400000).toISOString(),
      cpuUtilization: undefined as unknown as number,
      usedMemory: undefined as unknown as number,
      os: undefined as unknown as string,
    },
  ];

  test('survives empty asset list and zero telemetry without NaN or division by zero', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();

    const { container } = render(
      <DashboardView
        assets={[]}
        activities={[]}
        serverStats={null}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
      />
    );

    // Verify header and metrics render
    expect(screen.getByText('Command Dashboard')).toBeInTheDocument();
    expect(screen.getByText('Total Fleet')).toBeInTheDocument();

    // Verify donut gauge does not render NaN attributes
    const svgs = container.querySelectorAll('svg');
    expect(svgs.length).toBeGreaterThan(0);
    svgs.forEach((svg) => {
      const html = svg.outerHTML;
      expect(html).not.toContain('NaN');
    });

    // Verify table shows empty state message
    expect(screen.getByText('No endpoints matched current filter criteria.')).toBeInTheDocument();
  });

  test('stress-tests search filtering with special characters, whitespace, and undefined fields', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();
    const assets = generateExtremeAssets();

    render(
      <DashboardView
        assets={assets}
        activities={[]}
        serverStats={null}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
      />
    );

    const searchInput = screen.getByPlaceholderText(/Quick filter endpoints/i);

    // 1. Whitespace only should trim and show all (or up to 8)
    fireEvent.change(searchInput, { target: { value: '    ' } });
    expect(screen.getByText('PRECISION-NULL')).toBeInTheDocument();
    expect(screen.getByText('HOT-BOX-MAX')).toBeInTheDocument();

    // 2. Special characters search
    fireEvent.change(searchInput, { target: { value: '!@#$%' } });
    expect(screen.getByText('THINKPAD-SPEC-!@#$%')).toBeInTheDocument();
    expect(screen.queryByText('HOT-BOX-MAX')).not.toBeInTheDocument();

    // 3. Regex characters search (should not throw regex error)
    fireEvent.change(searchInput, { target: { value: '.*+?^${}()|[]\\' } });
    expect(screen.getByText('No endpoints matched current filter criteria.')).toBeInTheDocument();

    // 4. Case-insensitive search
    fireEvent.change(searchInput, { target: { value: 'precision-null' } });
    expect(screen.getByText('PRECISION-NULL')).toBeInTheDocument();

    // 5. Search by ID
    fireEvent.change(searchInput, { target: { value: 'EDGE-RETIRED-004' } });
    expect(screen.getByText('OLD-HP-DECOM')).toBeInTheDocument();
  });

  test('verifies attention filter regex matching (/Attention/i) and device counts', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();
    const assets = generateExtremeAssets();

    render(
      <DashboardView
        assets={assets}
        activities={[]}
        serverStats={null}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
      />
    );

    // Button must match /Attention/i
    const attentionBtn = screen.getByRole('button', { name: /Attention/i });
    expect(attentionBtn).toBeInTheDocument();

    // Click Attention filter
    fireEvent.click(attentionBtn);

    // Both EDGE-HOT-002 (CPU 100%, RAM 93%, Maintenance) and EDGE-SPECIAL-003 (CPU 85%) should appear
    expect(screen.getByText('HOT-BOX-MAX')).toBeInTheDocument();
    expect(screen.getByText('THINKPAD-SPEC-!@#$%')).toBeInTheDocument();
    // Non-attention items should NOT appear
    expect(screen.queryByText('PRECISION-NULL')).not.toBeInTheDocument();
    expect(screen.queryByText('OLD-HP-DECOM')).not.toBeInTheDocument();
  });

  test('verifies all quick navigation buttons and DOM contracts', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();
    const assets = generateExtremeAssets();

    render(
      <DashboardView
        assets={assets}
        activities={[]}
        serverStats={null}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
      />
    );

    // 1. Report export button
    const reportBtn = document.getElementById('dashboard-btn-report');
    expect(reportBtn).toBeInTheDocument();
    fireEvent.click(reportBtn!);
    expect(window.URL.createObjectURL).toHaveBeenCalled();

    // 2. Add asset button
    const addAssetBtn = document.getElementById('dashboard-btn-add-asset');
    expect(addAssetBtn).toBeInTheDocument();
    fireEvent.click(addAssetBtn!);
    expect(onTabChange).toHaveBeenCalledWith('deploy');

    // 3. Quick command hub buttons
    const quickScripts = document.getElementById('dashboard-quick-scripts');
    expect(quickScripts).toBeInTheDocument();
    fireEvent.click(quickScripts!);
    expect(onTabChange).toHaveBeenCalledWith('scripts');

    const quickDeploy = document.getElementById('dashboard-quick-deploy');
    expect(quickDeploy).toBeInTheDocument();
    fireEvent.click(quickDeploy!);
    expect(onTabChange).toHaveBeenCalledWith('deploy');

    const quickDownloads = document.getElementById('dashboard-quick-downloads');
    expect(quickDownloads).toBeInTheDocument();
    fireEvent.click(quickDownloads!);
    expect(onTabChange).toHaveBeenCalledWith('downloads');

    const quickInventory = document.getElementById('dashboard-quick-inventory');
    expect(quickInventory).toBeInTheDocument();
    fireEvent.click(quickInventory!);
    expect(onTabChange).toHaveBeenCalledWith('inventory');

    // 4. Hero card tile navigation
    fireEvent.click(screen.getByText('Total Fleet').closest('.cursor-pointer')!);
    expect(onTabChange).toHaveBeenCalledWith('inventory');

    fireEvent.click(screen.getByText('Active Users & Sessions').closest('.cursor-pointer')!);
    expect(onTabChange).toHaveBeenCalledWith('user-management');

    // 5. Inventory Matrix and Full Fleet Directory links
    fireEvent.click(screen.getByRole('button', { name: /Inventory Matrix/i }));
    expect(onTabChange).toHaveBeenCalledWith('inventory');

    fireEvent.click(screen.getByRole('button', { name: /Full Fleet Directory/i }));
    expect(onTabChange).toHaveBeenCalledWith('inventory');

    // 6. Log Archive link
    fireEvent.click(screen.getByRole('button', { name: /Log Archive/i }));
    expect(onTabChange).toHaveBeenCalledWith('audit-logs');
  });

  test('audits disputed button IDs: dashboard-btn-inventory, dashboard-btn-config, dashboard-btn-users', () => {
    render(
      <DashboardView
        assets={generateExtremeAssets()}
        activities={[]}
        serverStats={null}
        onTabChange={vi.fn()}
        onSelectAssetAndTab={vi.fn()}
      />
    );

    // Probe for IDs mentioned in dispatch vs actual component
    const btnInventory = document.getElementById('dashboard-btn-inventory');
    const btnConfig = document.getElementById('dashboard-btn-config');
    const btnUsers = document.getElementById('dashboard-btn-users');

    // Record whether they exist in DOM
    expect(btnInventory).toBeNull();
    expect(btnConfig).toBeNull();
    expect(btnUsers).toBeNull();
  });

  test('verifies asset row click event dispatch (onSelectAssetAndTab)', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();
    const assets = generateExtremeAssets();

    render(
      <DashboardView
        assets={assets}
        activities={[]}
        serverStats={null}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
      />
    );

    const deviceRow = screen.getByText('HOT-BOX-MAX').closest('.cursor-pointer')!;
    fireEvent.click(deviceRow);
    expect(onSelectAssetAndTab).toHaveBeenCalledWith('EDGE-HOT-002', 'hardware');
  });

  test('stress-tests activity feed filtering by activeOrgId and unknown activity types', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();
    const mockUser: AdminUser = {
      id: 'usr-1',
      email: 'admin@org-a.com',
      role: 'SuperAdmin',
      createdAt: '2024-01-01',
    };

    const activities: RecentActivity[] = [
      {
        id: 'act-org-a',
        organizationID: 'org-a',
        type: 'addition',
        text: 'Device added in Org A',
        timeAgo: '2m ago',
        createdAt: '2024-01-01T00:00:00Z',
      },
      {
        id: 'act-org-b',
        organizationID: 'org-b',
        type: 'unknown_type_edge_case',
        text: 'Device added in Org B',
        timeAgo: '5m ago',
        createdAt: '2024-01-01T00:00:00Z',
      },
    ];

    render(
      <DashboardView
        assets={generateExtremeAssets()}
        activities={activities}
        serverStats={null}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
        currentUser={mockUser}
        activeOrgId="org-a"
      />
    );

    // Should render Org A activity
    expect(screen.getByText(/Device added in Org A/i)).toBeInTheDocument();
    // Should filter out Org B activity
    expect(screen.queryByText(/Device added in Org B/i)).not.toBeInTheDocument();
  });
});
