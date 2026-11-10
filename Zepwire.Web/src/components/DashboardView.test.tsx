import { render, screen, fireEvent } from '@testing-library/react';
import { describe, test, expect, vi } from 'vitest';
import DashboardView from './DashboardView';
import { Asset, RecentActivity } from '../types';

describe('DashboardView Redesigned Home Tab', () => {
  const mockAssets: Asset[] = [
    {
      id: 'LPT-101',
      brandModel: 'Dell XPS 15',
      hostname: 'PROD-DELL-XPS',
      serial: 'DELL-998822',
      status: 'Assigned',
      assignedTo: 'alice@zepwire.com',
      category: 'Laptops',
      cpu: 'i7-13700H',
      ram: '32GB',
      storage: '1TB NVMe',
      display: '15.6" 4K',
      macAddress: '00:1A:2B:3C:4D:5E',
      purchaseDate: '2024-01-15',
      warrantyExpiration: '2027-01-15',
      cost: 2100,
      lastSeen: new Date().toISOString(),
      cpuUtilization: 45,
      usedMemory: 16,
      os: 'Windows 11 Pro',
    },
    {
      id: 'DSK-202',
      brandModel: 'Apple Mac Studio M2 Ultra',
      hostname: 'DEV-STUDIO-01',
      serial: 'APL-STUDIO-01',
      status: 'Available',
      assignedTo: 'Unassigned',
      category: 'Desktops',
      cpu: 'M2 Ultra',
      ram: '64GB',
      storage: '2TB NVMe',
      display: 'Studio Display',
      macAddress: '11:22:33:44:55:66',
      purchaseDate: '2024-02-10',
      warrantyExpiration: '2027-02-10',
      cost: 3999,
      lastSeen: new Date(Date.now() - 3600000).toISOString(),
      cpuUtilization: 12,
      usedMemory: 24,
      os: 'macOS Sonoma',
    },
    {
      id: 'SRV-303',
      brandModel: 'Supermicro Edge Server',
      hostname: 'EDGE-GATEWAY-HOT',
      serial: 'SM-SERVER-03',
      status: 'Maintenance',
      assignedTo: 'Infra Team',
      category: 'Desktops',
      cpu: 'EPYC 7713P',
      ram: '128GB',
      storage: '4TB NVMe',
      display: 'Headless',
      macAddress: 'AA:BB:CC:DD:EE:FF',
      purchaseDate: '2023-11-05',
      warrantyExpiration: '2026-11-05',
      cost: 5400,
      lastSeen: new Date().toISOString(),
      cpuUtilization: 92,
      usedMemory: 110,
      os: 'Ubuntu 22.04 LTS',
    },
  ];

  const mockActivities: RecentActivity[] = [
    {
      id: 'act-1',
      type: 'addition',
      text: 'Enrolled new high-performance endpoint',
      entityName: 'PROD-DELL-XPS',
      timeAgo: '10m ago',
      createdAt: new Date().toISOString(),
      actorEmail: 'admin@zepwire.com',
    },
    {
      id: 'act-2',
      type: 'maintenance',
      text: 'Diagnostic check triggered on gateway',
      entityName: 'EDGE-GATEWAY-HOT',
      timeAgo: '1h ago',
      createdAt: new Date().toISOString(),
      actorEmail: 'tech@zepwire.com',
    },
  ];

  test('renders executive command center telemetry cards and header widgets', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();

    render(
      <DashboardView
        assets={mockAssets}
        activities={mockActivities}
        serverStats={{
          devicesOnline: 2,
          devicesOutdated: 0,
          devicesTotal: 3,
          activeUsers: 5,
        }}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
      />
    );

    expect(screen.getByText(/Command Dashboard/i)).toBeInTheDocument();
    expect(screen.getByText(/Total Fleet/i)).toBeInTheDocument();
    expect(screen.getByText(/Endpoints Online/i)).toBeInTheDocument();
    expect(screen.getByText(/Needs Attention/i)).toBeInTheDocument();
    expect(screen.getByText(/Active Users & Sessions/i)).toBeInTheDocument();
  });

  test('filters endpoints table by attention and triggers asset selection on click', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();

    render(
      <DashboardView
        assets={mockAssets}
        activities={mockActivities}
        serverStats={null}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
      />
    );

    // Attention tab button
    const attentionBtn = screen.getByRole('button', { name: /Attention/i });
    fireEvent.click(attentionBtn);

    // SRV-303 (CPU > 80% and Maintenance) should be in list
    const hotServers = screen.getAllByText('EDGE-GATEWAY-HOT');
    expect(hotServers.length).toBeGreaterThan(0);

    const deviceRow = hotServers[0].closest('.cursor-pointer')!;
    fireEvent.click(deviceRow);
    expect(onSelectAssetAndTab).toHaveBeenCalledWith('SRV-303', 'hardware');
  });

  test('triggers quick navigation buttons properly', () => {
    const onTabChange = vi.fn();
    const onSelectAssetAndTab = vi.fn();

    render(
      <DashboardView
        assets={mockAssets}
        activities={mockActivities}
        serverStats={null}
        onTabChange={onTabChange}
        onSelectAssetAndTab={onSelectAssetAndTab}
      />
    );

    const enrollBtn = screen.getByRole('button', { name: /Enroll Endpoint/i });
    fireEvent.click(enrollBtn);
    expect(onTabChange).toHaveBeenCalledWith('deploy');

    const scriptsQuickBtn = screen.getByRole('button', { name: /Run Scripts/i });
    fireEvent.click(scriptsQuickBtn);
    expect(onTabChange).toHaveBeenCalledWith('scripts');
  });
});
