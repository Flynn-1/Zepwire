/* eslint-disable @typescript-eslint/no-explicit-any */

import { useState, useEffect, useMemo, useCallback } from 'react';
import {
  Package,
  RefreshCw,
  Search,
  Trash2,
  ShieldAlert,
  Layers,
  Monitor,
  Download,
  ArrowUp,
  ArrowDown,
  ArrowUpDown,
} from 'lucide-react';
import { Asset } from '../types';
import { api } from '../lib/api';
import TablePagination from './TablePagination';
import { getOnlineStatus } from '../lib/telemetry';
import { getOsDisplay, OsPlatformIcon } from './InventoryView';
import { useToast } from './Toast';
import { usePermissionProps } from '../hooks/usePermission';
import { PERMISSIONS } from '../lib/permissions';

interface SoftwareManagementViewProps {
  assets: Asset[];
  onTabChange: (tab: string) => void;
  onSelectAssetAndTab: (assetId: string, tab: string) => void;
}

interface RawFleetSoftwareRecord {
  deviceId: string;
  name: string;
  version: string;
  publisher: string;
  installDate: string;
  uninstallString: string;
  architecture: string;
  lastSynced?: string;
}

interface SoftwareDeviceInstance {
  deviceId: string;
  asset?: Asset;
  hostname: string;
  osCategory: 'Windows' | 'macOS' | 'Linux';
  osDetail: string;
  rawName: string;
  version: string;
  publisher: string;
  installDate: string;
  uninstallString: string;
  architecture: string;
  isOnline: boolean;
}

interface VersionSummary {
  version: string;
  instances: SoftwareDeviceInstance[];
  deviceCount: number;
  osCounts: Record<'Windows' | 'macOS' | 'Linux', number>;
  architectures: string[];
  isLatest: boolean;
}

interface OsSummary {
  osCategory: 'Windows' | 'macOS' | 'Linux';
  instances: SoftwareDeviceInstance[];
  deviceCount: number;
  onlineCount: number;
  versions: string[];
}

interface AggregatedSoftwareGroup {
  key: string;
  displayName: string;
  publisher: string;
  instances: SoftwareDeviceInstance[];
  deviceCount: number;
  versionCount: number;
  latestVersion: string;
  osCounts: Record<'Windows' | 'macOS' | 'Linux', number>;
  versions: VersionSummary[];
  osBreakdown: OsSummary[];
}

type TopSortField = 'name' | 'publisher' | 'versionCount' | 'deviceCount';
type DetailTabMode = 'versions' | 'os' | 'devices';
type OsFilterType = 'All' | 'Windows' | 'macOS' | 'Linux';

const textCollator = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });

/**
 * Normalizes software names so variants with trailing architectures or embedded versions
 * roll up cleanly under a single product title (e.g. "Google Chrome").
 */
function normalizeSoftwareTitle(rawName: string, version?: string): string {
  let cleaned = (rawName || '').trim();
  if (!cleaned) return '';

  cleaned = cleaned.replace(/\s*\((?:x64|x86|64-bit|32-bit|arm64|amd64)(?:\s+[a-z]{2}(?:-[A-Z]{2})?)?\)\s*$/i, '').trim();

  if (version && version.trim().length > 0) {
    const escapedVer = version.trim().replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    const verRegex = new RegExp(`(?:\\s+v?|\\s+-\\s+)${escapedVer}\\s*$`, 'i');
    cleaned = cleaned.replace(verRegex, '').trim();
  }

  cleaned = cleaned.replace(/\s*\((?:x64|x86|64-bit|32-bit|arm64|amd64)\)\s*$/i, '').trim();

  return cleaned || rawName.trim();
}

/**
 * Compares two version strings semantically (newest/highest first).
 */
function compareVersionsDesc(a: string, b: string): number {
  const cleanA = (a || '').trim();
  const cleanB = (b || '').trim();
  if (cleanA === cleanB) return 0;
  if (!cleanA || cleanA === 'Unknown') return 1;
  if (!cleanB || cleanB === 'Unknown') return -1;

  const partsA = cleanA.split(/[^0-9]+/).filter(Boolean).map(n => parseInt(n, 10));
  const partsB = cleanB.split(/[^0-9]+/).filter(Boolean).map(n => parseInt(n, 10));

  const maxLen = Math.max(partsA.length, partsB.length);
  for (let i = 0; i < maxLen; i++) {
    const numA = partsA[i] ?? 0;
    const numB = partsB[i] ?? 0;
    if (numA !== numB) {
      return numB - numA;
    }
  }
  return textCollator.compare(cleanB, cleanA);
}

function SortIcon({ active, order }: { active: boolean; order: 'asc' | 'desc' }) {
  if (!active) {
    return <ArrowUpDown size={13} strokeWidth={1.5} className="opacity-50 shrink-0" aria-hidden="true" />;
  }
  return order === 'asc' ? (
    <ArrowUp size={13} strokeWidth={1.5} className="shrink-0" aria-hidden="true" />
  ) : (
    <ArrowDown size={13} strokeWidth={1.5} className="shrink-0" aria-hidden="true" />
  );
}

export default function SoftwareManagementView({
  assets,
  onSelectAssetAndTab,
}: SoftwareManagementViewProps) {
  const { addToast } = useToast();
  const { disabledProps: uninstallPermProps } = usePermissionProps(PERMISSIONS.INVENTORY_EDIT);

  const [records, setRecords] = useState<RawFleetSoftwareRecord[]>([]);
  const [loading, setLoading] = useState(true);

  // Navigation / Drill-down state
  const [selectedSoftwareKey, setSelectedSoftwareKey] = useState<string | null>(null);
  const [detailMode, setDetailMode] = useState<DetailTabMode>('versions');
  const [selectedVersionFilter, setSelectedVersionFilter] = useState<string | null>(null);
  const [selectedOsDrillFilter, setSelectedOsDrillFilter] = useState<OsFilterType>('All');

  // Top-level filters & sorting
  const [topViewMode, setTopViewMode] = useState<'software' | 'os'>('software');
  const [osFilter, setOsFilter] = useState<OsFilterType>('All');
  const [searchQuery, setSearchQuery] = useState('');
  const [detailSearchQuery, setDetailSearchQuery] = useState('');
  const [sortField, setSortField] = useState<TopSortField>('deviceCount');
  const [sortOrder, setSortOrder] = useState<'asc' | 'desc'>('desc');

  // Pagination state
  const [currentPage, setCurrentPage] = useState(1);
  const [pageSize, setPageSize] = useState(25);
  const [detailPage, setDetailPage] = useState(1);
  const [detailPageSize, setDetailPageSize] = useState(25);

  // Uninstall confirmation modal state
  const [uninstallTarget, setUninstallTarget] = useState<SoftwareDeviceInstance | null>(null);
  const [isUninstalling, setIsUninstalling] = useState(false);

  const loadFleetSoftware = useCallback(async (forceRefresh: boolean = false) => {
    setLoading(true);
    try {
      const data = await api.getFleetSoftware(forceRefresh);
      const rawList = Array.isArray(data) ? data : [];
      const normalized: RawFleetSoftwareRecord[] = rawList.map((item: any) => ({
        deviceId: item.DeviceId || item.deviceId || item.DeviceID || '',
        name: item.Name || item.name || '',
        version: item.Version || item.version || '',
        publisher: item.Publisher || item.publisher || '',
        installDate: item.InstallDate || item.installDate || '',
        uninstallString: item.UninstallString || item.uninstallString || '',
        architecture: item.Architecture || item.architecture || '',
        lastSynced: item.LastSynced || item.lastSynced || '',
      })).filter(r => r.deviceId && r.name);
      setRecords(normalized);
      if (forceRefresh) {
        addToast({ message: 'Fleet software inventory synchronized', type: 'success' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to load fleet software inventory', type: 'error' });
    } finally {
      setLoading(false);
    }
  }, [addToast]);

  useEffect(() => {
    loadFleetSoftware(false);
  }, [loadFleetSoftware]);

  useEffect(() => {
    const handleOrgSwitch = () => {
      setSelectedSoftwareKey(null);
      setSelectedVersionFilter(null);
      setSelectedOsDrillFilter('All');
      loadFleetSoftware(false);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [loadFleetSoftware]);

  // Map deviceId -> Asset
  const assetMap = useMemo(() => {
    const map = new Map<string, Asset>();
    assets.forEach(a => map.set(a.id, a));
    return map;
  }, [assets]);

  // Aggregate fleet software into normalized software groups
  const softwareGroups = useMemo<AggregatedSoftwareGroup[]>(() => {
    const groupMap = new Map<string, {
      displayNameCounts: Map<string, number>;
      publisherCounts: Map<string, number>;
      deviceInstanceMap: Map<string, SoftwareDeviceInstance>;
    }>();

    for (const rec of records) {
      const asset = assetMap.get(rec.deviceId);
      const osInfo = asset ? getOsDisplay(asset) : { osType: 'Windows' as const, detail: 'Windows' };
      const osCat: 'Windows' | 'macOS' | 'Linux' =
        osInfo.osType === 'macOS' ? 'macOS' : osInfo.osType === 'Linux' ? 'Linux' : 'Windows';

      if (osFilter !== 'All' && osCat !== osFilter) {
        continue;
      }

      const normTitle = normalizeSoftwareTitle(rec.name, rec.version);
      if (!normTitle) continue;
      const key = normTitle.toLowerCase();

      let entry = groupMap.get(key);
      if (!entry) {
        entry = {
          displayNameCounts: new Map(),
          publisherCounts: new Map(),
          deviceInstanceMap: new Map(),
        };
        groupMap.set(key, entry);
      }

      entry.displayNameCounts.set(normTitle, (entry.displayNameCounts.get(normTitle) || 0) + 1);
      if (rec.publisher && rec.publisher.trim()) {
        const pub = rec.publisher.trim();
        entry.publisherCounts.set(pub, (entry.publisherCounts.get(pub) || 0) + 1);
      }

      const versionLabel = rec.version && rec.version.trim() ? rec.version.trim() : 'Unknown';
      const instanceKey = `${rec.deviceId}::${versionLabel}`;
      if (!entry.deviceInstanceMap.has(instanceKey)) {
        entry.deviceInstanceMap.set(instanceKey, {
          deviceId: rec.deviceId,
          asset,
          hostname: asset?.hostname || asset?.brandModel || rec.deviceId,
          osCategory: osCat,
          osDetail: osInfo.detail,
          rawName: rec.name,
          version: versionLabel,
          publisher: rec.publisher?.trim() || '—',
          installDate: rec.installDate?.trim() || '—',
          uninstallString: rec.uninstallString || '',
          architecture: rec.architecture?.trim() || '—',
          isOnline: asset ? getOnlineStatus(asset.lastSeen) === 'Online' : false,
        });
      }
    }

    const result: AggregatedSoftwareGroup[] = [];

    groupMap.forEach((entry, key) => {
      let bestDisplayName = key;
      let maxNameCount = 0;
      entry.displayNameCounts.forEach((cnt, name) => {
        if (cnt > maxNameCount) {
          maxNameCount = cnt;
          bestDisplayName = name;
        }
      });

      let bestPublisher = '—';
      let maxPubCount = 0;
      entry.publisherCounts.forEach((cnt, pub) => {
        if (cnt > maxPubCount) {
          maxPubCount = cnt;
          bestPublisher = pub;
        }
      });

      const instances = Array.from(entry.deviceInstanceMap.values());
      const uniqueDeviceIds = new Set(instances.map(i => i.deviceId));

      const osDeviceSets: Record<'Windows' | 'macOS' | 'Linux', Set<string>> = {
        Windows: new Set(),
        macOS: new Set(),
        Linux: new Set(),
      };
      instances.forEach(inst => {
        osDeviceSets[inst.osCategory].add(inst.deviceId);
      });

      const verMap = new Map<string, SoftwareDeviceInstance[]>();
      instances.forEach(inst => {
        const list = verMap.get(inst.version) || [];
        list.push(inst);
        verMap.set(inst.version, list);
      });

      const sortedVersionStrings = Array.from(verMap.keys()).sort(compareVersionsDesc);
      const latestVersion = sortedVersionStrings[0] || 'Unknown';

      const versions: VersionSummary[] = sortedVersionStrings.map((ver, idx) => {
        const verInstances = verMap.get(ver) || [];
        const verDevices = new Set(verInstances.map(i => i.deviceId));
        const verOsSets: Record<'Windows' | 'macOS' | 'Linux', Set<string>> = {
          Windows: new Set(),
          macOS: new Set(),
          Linux: new Set(),
        };
        const archSet = new Set<string>();
        verInstances.forEach(i => {
          verOsSets[i.osCategory].add(i.deviceId);
          if (i.architecture && i.architecture !== '—') archSet.add(i.architecture);
        });

        return {
          version: ver,
          instances: verInstances,
          deviceCount: verDevices.size,
          osCounts: {
            Windows: verOsSets.Windows.size,
            macOS: verOsSets.macOS.size,
            Linux: verOsSets.Linux.size,
          },
          architectures: Array.from(archSet),
          isLatest: idx === 0,
        };
      });

      const osCategories: Array<'Windows' | 'macOS' | 'Linux'> = ['Windows', 'macOS', 'Linux'];
      const osBreakdown: OsSummary[] = osCategories
        .map(osCat => {
          const osInstances = instances.filter(i => i.osCategory === osCat);
          const uniqueDevs = new Map<string, boolean>();
          const verSet = new Set<string>();
          osInstances.forEach(i => {
            uniqueDevs.set(i.deviceId, i.isOnline);
            verSet.add(i.version);
          });
          let onlineCount = 0;
          uniqueDevs.forEach(online => {
            if (online) onlineCount++;
          });
          return {
            osCategory: osCat,
            instances: osInstances,
            deviceCount: uniqueDevs.size,
            onlineCount,
            versions: Array.from(verSet).sort(compareVersionsDesc),
          };
        })
        .filter(o => o.deviceCount > 0);

      result.push({
        key,
        displayName: bestDisplayName,
        publisher: bestPublisher,
        instances,
        deviceCount: uniqueDeviceIds.size,
        versionCount: versions.length,
        latestVersion,
        osCounts: {
          Windows: osDeviceSets.Windows.size,
          macOS: osDeviceSets.macOS.size,
          Linux: osDeviceSets.Linux.size,
        },
        versions,
        osBreakdown,
      });
    });

    return result;
  }, [records, assetMap, osFilter]);

  // Fleet-wide OS overview summary (when topViewMode === 'os')
  const fleetOsSummary = useMemo(() => {
    const categories: Array<'Windows' | 'macOS' | 'Linux'> = ['Windows', 'macOS', 'Linux'];
    return categories.map(osCat => {
      const matchingAssets = assets.filter(a => getOsDisplay(a).osType === osCat);
      const deviceIdsOnOs = new Set(matchingAssets.map(a => a.id));
      const osRecords = records.filter(r => {
        const a = assetMap.get(r.deviceId);
        const cat = a ? getOsDisplay(a).osType : 'Windows';
        return cat === osCat;
      });
      const distinctTitles = new Set(osRecords.map(r => normalizeSoftwareTitle(r.name, r.version).toLowerCase()));
      const scannedDevices = new Set(osRecords.map(r => r.deviceId));
      return {
        osCategory: osCat,
        totalDevices: deviceIdsOnOs.size,
        scannedDevices: scannedDevices.size,
        distinctSoftwareCount: distinctTitles.size,
        totalInstallations: osRecords.length,
      };
    });
  }, [assets, records, assetMap]);

  // Filtered & sorted top-level software list using Intl.Collator
  const filteredAndSortedSoftware = useMemo(() => {
    let list = [...softwareGroups];

    if (searchQuery.trim()) {
      const q = searchQuery.toLowerCase().trim();
      list = list.filter(item =>
        item.displayName.toLowerCase().includes(q) ||
        item.publisher.toLowerCase().includes(q) ||
        item.versions.some(v => v.version.toLowerCase().includes(q))
      );
    }

    const factor = sortOrder === 'asc' ? 1 : -1;
    list.sort((a, b) => {
      if (sortField === 'deviceCount') {
        const diff = a.deviceCount - b.deviceCount;
        if (diff !== 0) return factor * diff;
        return textCollator.compare(a.displayName, b.displayName);
      }
      if (sortField === 'versionCount') {
        const diff = a.versionCount - b.versionCount;
        if (diff !== 0) return factor * diff;
        return b.deviceCount - a.deviceCount;
      }
      if (sortField === 'publisher') {
        return factor * textCollator.compare(a.publisher, b.publisher);
      }
      return factor * textCollator.compare(a.displayName, b.displayName);
    });

    return list;
  }, [softwareGroups, searchQuery, sortField, sortOrder]);

  const paginatedSoftware = useMemo(() => {
    const start = (currentPage - 1) * pageSize;
    return filteredAndSortedSoftware.slice(start, start + pageSize);
  }, [filteredAndSortedSoftware, currentPage, pageSize]);

  const selectedSoftware = useMemo(() => {
    if (!selectedSoftwareKey) return null;
    return softwareGroups.find(s => s.key === selectedSoftwareKey) || null;
  }, [softwareGroups, selectedSoftwareKey]);

  const filteredDetailVersions = useMemo(() => {
    if (!selectedSoftware) return [];
    let list = selectedSoftware.versions;
    if (selectedOsDrillFilter !== 'All') {
      list = list.filter(v => v.osCounts[selectedOsDrillFilter] > 0);
    }
    if (detailSearchQuery.trim()) {
      const q = detailSearchQuery.toLowerCase().trim();
      list = list.filter(v =>
        v.version.toLowerCase().includes(q) ||
        v.architectures.some(arch => arch.toLowerCase().includes(q)) ||
        v.instances.some(i => i.hostname.toLowerCase().includes(q))
      );
    }
    return list;
  }, [selectedSoftware, selectedOsDrillFilter, detailSearchQuery]);

  const filteredDetailOs = useMemo(() => {
    if (!selectedSoftware) return [];
    let list = selectedSoftware.osBreakdown;
    if (detailSearchQuery.trim()) {
      const q = detailSearchQuery.toLowerCase().trim();
      list = list.filter(o =>
        o.osCategory.toLowerCase().includes(q) ||
        o.versions.some(v => v.toLowerCase().includes(q))
      );
    }
    return list;
  }, [selectedSoftware, detailSearchQuery]);

  const filteredDetailDevices = useMemo(() => {
    if (!selectedSoftware) return [];
    let list = selectedSoftware.instances;
    if (selectedVersionFilter) {
      list = list.filter(i => i.version === selectedVersionFilter);
    }
    if (selectedOsDrillFilter !== 'All') {
      list = list.filter(i => i.osCategory === selectedOsDrillFilter);
    }
    if (detailSearchQuery.trim()) {
      const q = detailSearchQuery.toLowerCase().trim();
      list = list.filter(i =>
        i.hostname.toLowerCase().includes(q) ||
        i.version.toLowerCase().includes(q) ||
        i.osCategory.toLowerCase().includes(q) ||
        i.osDetail.toLowerCase().includes(q) ||
        i.architecture.toLowerCase().includes(q)
      );
    }
    return list;
  }, [selectedSoftware, selectedVersionFilter, selectedOsDrillFilter, detailSearchQuery]);

  const paginatedDetailItems = useMemo(() => {
    const start = (detailPage - 1) * detailPageSize;
    if (detailMode === 'versions') return filteredDetailVersions.slice(start, start + detailPageSize);
    if (detailMode === 'os') return filteredDetailOs.slice(start, start + detailPageSize);
    return filteredDetailDevices.slice(start, start + detailPageSize);
  }, [detailMode, filteredDetailVersions, filteredDetailOs, filteredDetailDevices, detailPage, detailPageSize]);

  const totalDetailCount =
    detailMode === 'versions'
      ? filteredDetailVersions.length
      : detailMode === 'os'
        ? filteredDetailOs.length
        : filteredDetailDevices.length;

  const scannedDevicesCount = useMemo(() => {
    return new Set(records.map(r => r.deviceId)).size;
  }, [records]);

  const handleSort = (field: TopSortField) => {
    if (sortField === field) {
      setSortOrder(prev => (prev === 'asc' ? 'desc' : 'asc'));
    } else {
      setSortField(field);
      setSortOrder(field === 'deviceCount' || field === 'versionCount' ? 'desc' : 'asc');
    }
    setCurrentPage(1);
  };

  const openSoftwareGroup = (groupKey: string, initialMode: DetailTabMode = 'versions', initialOs: OsFilterType = 'All') => {
    setSelectedSoftwareKey(groupKey);
    setDetailMode(initialMode);
    setSelectedVersionFilter(null);
    setSelectedOsDrillFilter(initialOs);
    setDetailSearchQuery('');
    setDetailPage(1);
  };

  const resetToOverview = () => {
    setSelectedSoftwareKey(null);
    setSelectedVersionFilter(null);
    setSelectedOsDrillFilter('All');
    setDetailSearchQuery('');
    setDetailPage(1);
  };

  const handleConfirmUninstall = async () => {
    if (!uninstallTarget) return;
    setIsUninstalling(true);
    try {
      const res = await api.uninstallSoftware(
        uninstallTarget.deviceId,
        uninstallTarget.rawName,
        uninstallTarget.uninstallString
      );
      if (res.success) {
        addToast({
          message: `Uninstallation dispatched for ${uninstallTarget.rawName} on ${uninstallTarget.hostname}`,
          type: 'success',
        });
        setRecords(prev =>
          prev.filter(
            r => !(r.deviceId === uninstallTarget.deviceId && r.name === uninstallTarget.rawName)
          )
        );
      } else {
        addToast({ message: res.message || 'Failed to uninstall software', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Error triggering uninstallation', type: 'error' });
    } finally {
      setIsUninstalling(false);
      setUninstallTarget(null);
    }
  };

  const handleExportCSV = () => {
    const rows: string[][] = [];
    if (selectedSoftware) {
      rows.push(['Software', 'Publisher', 'Device', 'OS', 'Version', 'Architecture', 'Install Date', 'Status']);
      selectedSoftware.instances.forEach(inst => {
        rows.push([
          selectedSoftware.displayName,
          inst.publisher,
          inst.hostname,
          inst.osCategory,
          inst.version,
          inst.architecture,
          inst.installDate,
          inst.isOnline ? 'Online' : 'Offline',
        ]);
      });
    } else {
      rows.push(['Software Name', 'Publisher', 'Latest Version', 'Distinct Versions', 'Total Devices', 'Windows Devices', 'macOS Devices', 'Linux Devices']);
      filteredAndSortedSoftware.forEach(s => {
        rows.push([
          s.displayName,
          s.publisher,
          s.latestVersion,
          String(s.versionCount),
          String(s.deviceCount),
          String(s.osCounts.Windows),
          String(s.osCounts.macOS),
          String(s.osCounts.Linux),
        ]);
      });
    }

    const csvContent = rows
      .map(r => r.map(cell => `"${String(cell ?? '').replace(/"/g, '""')}"`).join(','))
      .join('\n');
    const blob = new Blob([csvContent], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = selectedSoftware
      ? `zepwire-software-${selectedSoftware.key.replace(/[^a-z0-9]+/gi, '-')}.csv`
      : 'zepwire-fleet-software.csv';
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <div className="w-full flex flex-col gap-4 h-[calc(100dvh-6.25rem)] overflow-hidden" style={{ color: 'var(--text-primary)' }}>
      {/* ========================================================================= */}
      {/* UNIFIED TOP BAR: BREADCRUMB & ACTIONS                                     */}
      {/* ========================================================================= */}
      <div className="min-h-9 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2 text-xs font-medium select-none flex-wrap" style={{ color: 'var(--text-muted)' }}>
          <button
            type="button"
            onClick={resetToOverview}
            className="hover:text-[var(--text-primary)] hover:underline transition-colors cursor-pointer"
          >
            Software
          </button>

          {osFilter !== 'All' && !selectedSoftware && (
            <>
              <span className="font-mono text-[11px]" aria-hidden="true">\</span>
              <button
                type="button"
                onClick={() => setOsFilter('All')}
                className="hover:text-[var(--text-primary)] hover:underline transition-colors cursor-pointer"
              >
                {osFilter}
              </button>
            </>
          )}

          <span className="font-mono text-[11px]" aria-hidden="true">\</span>
          {selectedSoftware ? (
            <>
              <button
                type="button"
                onClick={() => {
                  setSelectedVersionFilter(null);
                  setSelectedOsDrillFilter('All');
                  setDetailMode('versions');
                }}
                className="hover:text-[var(--text-primary)] hover:underline transition-colors cursor-pointer"
                style={{
                  color:
                    selectedVersionFilter || selectedOsDrillFilter !== 'All'
                      ? 'var(--text-muted)'
                      : 'var(--text-primary)',
                }}
              >
                {selectedSoftware.displayName}
              </button>

              {selectedOsDrillFilter !== 'All' && (
                <>
                  <span className="font-mono text-[11px]" aria-hidden="true">\</span>
                  <span style={{ color: 'var(--text-primary)' }}>
                    {selectedOsDrillFilter}
                  </span>
                </>
              )}

              {selectedVersionFilter && (
                <>
                  <span className="font-mono text-[11px]" aria-hidden="true">\</span>
                  <span className="font-mono tabular-nums" style={{ color: 'var(--text-primary)' }}>
                    v{selectedVersionFilter}
                  </span>
                </>
              )}
            </>
          ) : (
            <span style={{ color: 'var(--text-primary)' }}>
              {topViewMode === 'os' ? 'By operating system' : 'All'}
            </span>
          )}
        </div>

        <div className="flex items-center gap-2 shrink-0 flex-wrap">
          {!selectedSoftware && (
            <div
              className="h-9 p-1 rounded-lg border flex items-center gap-1"
              style={{ backgroundColor: 'var(--input-bg)', borderColor: 'var(--border)' }}
              role="group"
              aria-label="View mode"
            >
              <button
                type="button"
                onClick={() => setTopViewMode('software')}
                className={`h-7 px-2.5 rounded-md text-xs font-medium transition-colors cursor-pointer flex items-center gap-1.5 ${
                  topViewMode === 'software'
                    ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                    : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                }`}
              >
                <Package size={14} strokeWidth={1.5} aria-hidden="true" />
                <span>By software</span>
              </button>
              <button
                type="button"
                onClick={() => setTopViewMode('os')}
                className={`h-7 px-2.5 rounded-md text-xs font-medium transition-colors cursor-pointer flex items-center gap-1.5 ${
                  topViewMode === 'os'
                    ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                    : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                }`}
              >
                <Monitor size={14} strokeWidth={1.5} aria-hidden="true" />
                <span>By OS</span>
              </button>
            </div>
          )}

          <button
            type="button"
            onClick={handleExportCSV}
            className="h-9 px-3.5 flex items-center gap-2 border rounded-lg text-xs font-medium transition-colors cursor-pointer hover:bg-[var(--bg-hover)]"
            style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)', color: 'var(--text-primary)' }}
          >
            <Download size={14} strokeWidth={1.5} className="text-[var(--text-muted)]" aria-hidden="true" />
            <span>Export CSV</span>
          </button>

          <button
            type="button"
            onClick={() => loadFleetSoftware(true)}
            disabled={loading}
            className="h-9 px-4 flex items-center gap-2 bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 font-sans text-xs font-medium rounded-lg transition-opacity cursor-pointer disabled:opacity-50"
          >
            <RefreshCw size={14} strokeWidth={1.5} className={loading ? 'animate-spin' : ''} aria-hidden="true" />
            <span>Sync fleet</span>
          </button>
        </div>
      </div>

      {/* ========================================================================= */}
      {/* UNIFIED MAIN CONTENT CARD CONTAINER (OVERVIEW & DRILL-DOWN)               */}
      {/* ========================================================================= */}
      <div
        className="rounded-xl overflow-hidden flex flex-col flex-1 min-h-0 transition-colors"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
      >
        {/* Filter / Search Bar */}
        <div
          className="p-4 flex flex-wrap items-center justify-between gap-3 shrink-0"
          style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)' }}
        >
          <div className="flex flex-wrap items-center gap-2 flex-1 min-w-[260px]">
            <div className="relative flex-1 max-w-md min-w-[220px]">
              <Search size={14} strokeWidth={1.5} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" aria-hidden="true" />
              {selectedSoftware ? (
                <input
                  type="text"
                  placeholder="Search versions, OS, or devices"
                  aria-label={`Search within ${selectedSoftware.displayName}`}
                  value={detailSearchQuery}
                  onChange={e => {
                    setDetailSearchQuery(e.target.value);
                    setDetailPage(1);
                  }}
                  className="w-full h-9 bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg pl-9 pr-3 text-xs outline-none focus:border-[var(--input-focus-border)] text-[var(--text-primary)]"
                />
              ) : (
                <input
                  type="text"
                  placeholder="Search software, publisher, or version"
                  aria-label="Search fleet software"
                  value={searchQuery}
                  onChange={e => {
                    setSearchQuery(e.target.value);
                    setCurrentPage(1);
                  }}
                  className="w-full h-9 bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg pl-9 pr-3 text-xs outline-none focus:border-[var(--input-focus-border)] text-[var(--text-primary)]"
                />
              )}
            </div>

            {/* Contextual Segmented Controls (4px grid: h-9 outer, p-1 padding, h-7 inner buttons) */}
            {selectedSoftware ? (
              <div className="flex flex-wrap items-center gap-2">
                <div
                  className="h-9 p-1 rounded-lg border flex items-center gap-1"
                  style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
                  role="tablist"
                  aria-label="Software breakdown view"
                >
                  <button
                    type="button"
                    role="tab"
                    aria-selected={detailMode === 'versions'}
                    onClick={() => {
                      setDetailMode('versions');
                      setSelectedVersionFilter(null);
                      setDetailPage(1);
                    }}
                    className={`h-7 px-2.5 rounded-md text-xs font-medium transition-colors cursor-pointer ${
                      detailMode === 'versions'
                        ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                        : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                    }`}
                  >
                    Versions (<span className="font-mono tabular-nums">{selectedSoftware.versionCount}</span>)
                  </button>
                  <button
                    type="button"
                    role="tab"
                    aria-selected={detailMode === 'os'}
                    onClick={() => {
                      setDetailMode('os');
                      setSelectedVersionFilter(null);
                      setSelectedOsDrillFilter('All');
                      setDetailPage(1);
                    }}
                    className={`h-7 px-2.5 rounded-md text-xs font-medium transition-colors cursor-pointer ${
                      detailMode === 'os'
                        ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                        : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                    }`}
                  >
                    OS (<span className="font-mono tabular-nums">{selectedSoftware.osBreakdown.length}</span>)
                  </button>
                  <button
                    type="button"
                    role="tab"
                    aria-selected={detailMode === 'devices'}
                    onClick={() => {
                      setDetailMode('devices');
                      setDetailPage(1);
                    }}
                    className={`h-7 px-2.5 rounded-md text-xs font-medium transition-colors cursor-pointer ${
                      detailMode === 'devices'
                        ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                        : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                    }`}
                  >
                    Devices (<span className="font-mono tabular-nums">{selectedSoftware.deviceCount}</span>)
                  </button>
                </div>

                {selectedOsDrillFilter !== 'All' && (
                  <button
                    type="button"
                    onClick={() => {
                      setSelectedOsDrillFilter('All');
                      setDetailPage(1);
                    }}
                    className="h-9 px-2.5 rounded-lg text-xs font-medium border flex items-center gap-1.5 cursor-pointer hover:bg-[var(--bg-hover)]"
                    style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                    aria-label={`Remove ${selectedOsDrillFilter} filter`}
                  >
                    <OsPlatformIcon osType={selectedOsDrillFilter} size={13} />
                    <span>{selectedOsDrillFilter}</span>
                    <span className="text-[var(--text-muted)]" aria-hidden="true">×</span>
                  </button>
                )}

                {selectedVersionFilter && (
                  <button
                    type="button"
                    onClick={() => {
                      setSelectedVersionFilter(null);
                      setDetailPage(1);
                    }}
                    className="h-9 px-2.5 rounded-lg text-xs font-mono tabular-nums font-medium border flex items-center gap-1.5 cursor-pointer hover:bg-[var(--bg-hover)]"
                    style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                    aria-label={`Remove version ${selectedVersionFilter} filter`}
                  >
                    <span>v{selectedVersionFilter}</span>
                    <span className="text-[var(--text-muted)]" aria-hidden="true">×</span>
                  </button>
                )}
              </div>
            ) : (
              topViewMode === 'software' && (
                <div
                  className="h-9 p-1 rounded-lg border flex items-center gap-1"
                  style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
                  role="group"
                  aria-label="Filter by operating system"
                >
                  {(['All', 'Windows', 'macOS', 'Linux'] as OsFilterType[]).map(os => (
                    <button
                      key={os}
                      type="button"
                      onClick={() => {
                        setOsFilter(os);
                        setCurrentPage(1);
                      }}
                      className={`h-7 px-2.5 rounded-md text-xs font-medium transition-colors cursor-pointer flex items-center gap-1.5 ${
                        osFilter === os
                          ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                          : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                      }`}
                    >
                      {os !== 'All' && <OsPlatformIcon osType={os} size={13} />}
                      <span>{os === 'All' ? 'All OS' : os}</span>
                    </button>
                  ))}
                </div>
              )
            )}
          </div>

          {/* Right-side Summary Metrics */}
          {selectedSoftware ? (
            <div className="flex items-center gap-4 text-xs font-medium" style={{ color: 'var(--text-muted)' }}>
              <span>Publisher: <strong className="font-medium" style={{ color: 'var(--text-primary)' }}>{selectedSoftware.publisher}</strong></span>
              <span>Versions: <strong className="font-mono tabular-nums font-medium" style={{ color: 'var(--text-primary)' }}>{selectedSoftware.versionCount}</strong></span>
              <span>Devices: <strong className="font-mono tabular-nums font-medium" style={{ color: 'var(--text-primary)' }}>{selectedSoftware.deviceCount}</strong></span>
            </div>
          ) : (
            <div className="flex items-center gap-4 text-xs font-medium" style={{ color: 'var(--text-muted)' }}>
              <span>Titles: <strong className="font-mono tabular-nums font-medium" style={{ color: 'var(--text-primary)' }}>{softwareGroups.length}</strong></span>
              <span>Installations: <strong className="font-mono tabular-nums font-medium" style={{ color: 'var(--text-primary)' }}>{records.length}</strong></span>
              <span>Scanned: <strong className="font-mono tabular-nums font-medium" style={{ color: 'var(--text-primary)' }}>{scannedDevicesCount} / {assets.length}</strong></span>
            </div>
          )}
        </div>

        {/* ===================================================================== */}
        {/* TABLE BODY: LEVEL 2 (INSIDE A SOFTWARE) OR LEVEL 1 (FLEET OVERVIEW)   */}
        {/* ===================================================================== */}
        {selectedSoftware ? (
          <>
            <div
              className="flex-1 min-h-0 overflow-y-auto overflow-x-auto scroll-edge-y [--fade-y-top:41px]"
              role="region"
              aria-label={`${selectedSoftware.displayName} breakdown`}
              tabIndex={0}
            >
              {detailMode === 'versions' && (
                <table className="w-full text-left border-collapse text-xs">
                  <thead className="sticky top-0 z-10 apple-glass-chrome">
                    <tr
                      className="font-mono tabular-nums text-xs font-medium select-none"
                      style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                    >
                      <th scope="col" className="px-4 py-3 font-medium">Version</th>
                      <th scope="col" className="px-4 py-3 font-medium">Status</th>
                      <th scope="col" className="px-4 py-3 font-medium">OS platforms</th>
                      <th scope="col" className="px-4 py-3 font-medium">Architecture</th>
                      <th scope="col" className="px-4 py-3 font-medium">Installed devices</th>
                      <th scope="col" className="px-4 py-3 text-right w-28 font-medium">Actions</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)]">
                    {(paginatedDetailItems as VersionSummary[]).length === 0 ? (
                      <tr>
                        <td colSpan={6} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                          No versions match your filter criteria
                        </td>
                      </tr>
                    ) : (
                      (paginatedDetailItems as VersionSummary[]).map(ver => {
                        const sharePct = selectedSoftware.deviceCount > 0
                          ? Math.round((ver.deviceCount / selectedSoftware.deviceCount) * 100)
                          : 0;
                        return (
                          <tr key={ver.version} className="hover:bg-[var(--bg-hover)] transition-colors">
                            <td className="px-4 py-3">
                              <button
                                type="button"
                                onClick={() => {
                                  setSelectedVersionFilter(ver.version);
                                  setDetailMode('devices');
                                  setDetailPage(1);
                                }}
                                className="font-mono tabular-nums text-xs font-medium text-[var(--text-primary)] hover:underline cursor-pointer flex items-center gap-2 text-left"
                              >
                                <Layers size={15} strokeWidth={1.5} className="text-[var(--text-muted)] shrink-0" aria-hidden="true" />
                                <span>{ver.version}</span>
                              </button>
                            </td>
                            <td className="px-4 py-3">
                              {ver.isLatest ? (
                                <span className="inline-flex items-center px-2 py-0.5 rounded-md text-xs font-medium bg-emerald-500/10 text-emerald-500 border border-emerald-500/20">
                                  Latest
                                </span>
                              ) : (
                                <span className="inline-flex items-center px-2 py-0.5 rounded-md text-xs font-medium bg-amber-500/10 text-amber-500 border border-amber-500/20">
                                  Older
                                </span>
                              )}
                            </td>
                            <td className="px-4 py-3">
                              <div className="flex items-center gap-2 flex-wrap">
                                {(['Windows', 'macOS', 'Linux'] as const).map(os => {
                                  const cnt = ver.osCounts[os];
                                  if (!cnt) return null;
                                  return (
                                    <button
                                      key={os}
                                      type="button"
                                      onClick={() => {
                                        setSelectedVersionFilter(ver.version);
                                        setSelectedOsDrillFilter(os);
                                        setDetailMode('devices');
                                        setDetailPage(1);
                                      }}
                                      className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded-md border text-xs font-mono tabular-nums hover:bg-[var(--bg-hover)] cursor-pointer"
                                      style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                                      aria-label={`View ${cnt} ${os} devices on version ${ver.version}`}
                                    >
                                      <OsPlatformIcon osType={os} size={13} />
                                      <span>{cnt}</span>
                                    </button>
                                  );
                                })}
                              </div>
                            </td>
                            <td className="px-4 py-3 font-mono text-xs" style={{ color: 'var(--text-muted)' }}>
                              {ver.architectures.length > 0 ? ver.architectures.join(', ') : '—'}
                            </td>
                            <td className="px-4 py-3">
                              <div className="flex items-center gap-3 max-w-[200px]">
                                <span className="font-mono tabular-nums font-medium w-8" style={{ color: 'var(--text-primary)' }}>
                                  {ver.deviceCount}
                                </span>
                                <div className="flex-1 h-1.5 rounded-full overflow-hidden" style={{ backgroundColor: 'var(--border)' }}>
                                  <div
                                    className="h-full rounded-full origin-left transition-transform duration-300"
                                    style={{
                                      backgroundColor: 'var(--accent)',
                                      transform: `scaleX(${Math.max(0.04, sharePct / 100)})`,
                                    }}
                                  />
                                </div>
                                <span className="font-mono tabular-nums text-[11px] w-9 text-right" style={{ color: 'var(--text-muted)' }}>
                                  {sharePct}%
                                </span>
                              </div>
                            </td>
                            <td className="px-4 py-3 text-right">
                              <button
                                type="button"
                                onClick={() => {
                                  setSelectedVersionFilter(ver.version);
                                  setDetailMode('devices');
                                  setDetailPage(1);
                                }}
                                className="px-2.5 py-1 rounded-md border text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                              >
                                View devices
                              </button>
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              )}

              {detailMode === 'os' && (
                <table className="w-full text-left border-collapse text-xs">
                  <thead className="sticky top-0 z-10 apple-glass-chrome">
                    <tr
                      className="font-mono tabular-nums text-xs font-medium select-none"
                      style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                    >
                      <th scope="col" className="px-4 py-3 font-medium">Operating system</th>
                      <th scope="col" className="px-4 py-3 font-medium">Installed versions</th>
                      <th scope="col" className="px-4 py-3 font-medium">Device status</th>
                      <th scope="col" className="px-4 py-3 font-medium">Installed devices</th>
                      <th scope="col" className="px-4 py-3 text-right w-36 font-medium">Actions</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)]">
                    {(paginatedDetailItems as OsSummary[]).length === 0 ? (
                      <tr>
                        <td colSpan={5} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                          No operating system records match your search
                        </td>
                      </tr>
                    ) : (
                      (paginatedDetailItems as OsSummary[]).map(osRow => {
                        const sharePct = selectedSoftware.deviceCount > 0
                          ? Math.round((osRow.deviceCount / selectedSoftware.deviceCount) * 100)
                          : 0;
                        return (
                          <tr key={osRow.osCategory} className="hover:bg-[var(--bg-hover)] transition-colors">
                            <td className="px-4 py-3">
                              <button
                                type="button"
                                onClick={() => {
                                  setSelectedOsDrillFilter(osRow.osCategory);
                                  setDetailMode('versions');
                                  setDetailPage(1);
                                }}
                                className="font-sans text-xs font-medium text-[var(--text-primary)] hover:underline cursor-pointer flex items-center gap-2.5 text-left"
                              >
                                <OsPlatformIcon osType={osRow.osCategory} size={15} />
                                <span>{osRow.osCategory}</span>
                              </button>
                            </td>
                            <td className="px-4 py-3">
                              <div className="flex items-center gap-1.5 flex-wrap">
                                <span
                                  className="px-2 py-0.5 rounded-md border font-mono tabular-nums text-xs font-medium"
                                  style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                                >
                                  {osRow.versions.length} {osRow.versions.length === 1 ? 'version' : 'versions'}
                                </span>
                                {osRow.versions.slice(0, 3).map(v => (
                                  <button
                                    key={v}
                                    type="button"
                                    onClick={() => {
                                      setSelectedOsDrillFilter(osRow.osCategory);
                                      setSelectedVersionFilter(v);
                                      setDetailMode('devices');
                                      setDetailPage(1);
                                    }}
                                    className="px-2 py-0.5 rounded-md border font-mono tabular-nums text-[11px] hover:underline cursor-pointer"
                                    style={{ borderColor: 'var(--border)', color: 'var(--text-muted)' }}
                                  >
                                    v{v}
                                  </button>
                                ))}
                                {osRow.versions.length > 3 && (
                                  <span className="font-mono tabular-nums text-[11px]" style={{ color: 'var(--text-muted)' }}>
                                    +{osRow.versions.length - 3} more
                                  </span>
                                )}
                              </div>
                            </td>
                            <td className="px-4 py-3 font-mono tabular-nums text-xs">
                              <span className="text-emerald-400">{osRow.onlineCount} online</span>
                              <span className="mx-1.5" style={{ color: 'var(--text-muted)' }}>•</span>
                              <span style={{ color: 'var(--text-muted)' }}>{osRow.deviceCount - osRow.onlineCount} offline</span>
                            </td>
                            <td className="px-4 py-3">
                              <div className="flex items-center gap-3 max-w-[200px]">
                                <span className="font-mono tabular-nums font-medium w-8" style={{ color: 'var(--text-primary)' }}>
                                  {osRow.deviceCount}
                                </span>
                                <div className="flex-1 h-1.5 rounded-full overflow-hidden" style={{ backgroundColor: 'var(--border)' }}>
                                  <div
                                    className="h-full rounded-full origin-left transition-transform duration-300"
                                    style={{
                                      backgroundColor: 'var(--accent)',
                                      transform: `scaleX(${Math.max(0.04, sharePct / 100)})`,
                                    }}
                                  />
                                </div>
                                <span className="font-mono tabular-nums text-[11px] w-9 text-right" style={{ color: 'var(--text-muted)' }}>
                                  {sharePct}%
                                </span>
                              </div>
                            </td>
                            <td className="px-4 py-3 text-right">
                              <div className="flex items-center justify-end gap-1.5">
                                <button
                                  type="button"
                                  onClick={() => {
                                    setSelectedOsDrillFilter(osRow.osCategory);
                                    setDetailMode('versions');
                                    setDetailPage(1);
                                  }}
                                  className="px-2.5 py-1 rounded-md border text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                  style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                                >
                                  Versions
                                </button>
                                <button
                                  type="button"
                                  onClick={() => {
                                    setSelectedOsDrillFilter(osRow.osCategory);
                                    setDetailMode('devices');
                                    setDetailPage(1);
                                  }}
                                  className="px-2.5 py-1 rounded-md border text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                  style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                                >
                                  Devices
                                </button>
                              </div>
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              )}

              {detailMode === 'devices' && (
                <table className="w-full text-left border-collapse text-xs">
                  <thead className="sticky top-0 z-10 apple-glass-chrome">
                    <tr
                      className="font-mono tabular-nums text-xs font-medium select-none"
                      style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                    >
                      <th scope="col" className="px-4 py-3 font-medium">Device</th>
                      <th scope="col" className="px-4 py-3 font-medium">OS</th>
                      <th scope="col" className="px-4 py-3 font-medium">Installed version</th>
                      <th scope="col" className="px-4 py-3 font-medium">Architecture</th>
                      <th scope="col" className="px-4 py-3 font-medium">Install date</th>
                      <th scope="col" className="px-4 py-3 font-medium">Status</th>
                      <th scope="col" className="px-4 py-3 text-right w-24 font-medium">Actions</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)]">
                    {(paginatedDetailItems as SoftwareDeviceInstance[]).length === 0 ? (
                      <tr>
                        <td colSpan={7} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                          No devices match the selected filters
                        </td>
                      </tr>
                    ) : (
                      (paginatedDetailItems as SoftwareDeviceInstance[]).map(inst => {
                        const isLatestVer = inst.version === selectedSoftware.latestVersion;
                        return (
                          <tr key={`${inst.deviceId}-${inst.version}`} className="hover:bg-[var(--bg-hover)] transition-colors">
                            <td className="px-4 py-3">
                              <button
                                type="button"
                                onClick={() => onSelectAssetAndTab(inst.deviceId, 'hardware-details')}
                                className="font-sans text-xs font-medium text-[var(--text-primary)] hover:underline transition-colors text-left cursor-pointer"
                              >
                                {inst.hostname}
                              </button>
                            </td>
                            <td className="px-4 py-3 align-middle">
                              <span
                                className="inline-flex items-center gap-2 text-xs"
                                style={{ color: 'var(--text-primary)' }}
                                title={`${inst.osCategory} — ${inst.osDetail}`}
                              >
                                <OsPlatformIcon osType={inst.osCategory} size={15} />
                                <span>{inst.osCategory}</span>
                              </span>
                            </td>
                            <td className="px-4 py-3">
                              <div className="flex items-center gap-2">
                                <span className="font-mono tabular-nums text-xs font-medium" style={{ color: 'var(--text-primary)' }}>
                                  {inst.version}
                                </span>
                                {selectedSoftware.versionCount > 1 && (
                                  <span
                                    className={`px-1.5 py-0.5 rounded-md text-[11px] font-medium border ${
                                      isLatestVer
                                        ? 'bg-emerald-500/10 text-emerald-500 border-emerald-500/20'
                                        : 'bg-amber-500/10 text-amber-500 border-amber-500/20'
                                    }`}
                                  >
                                    {isLatestVer ? 'Latest' : 'Older'}
                                  </span>
                                )}
                              </div>
                            </td>
                            <td className="px-4 py-3 font-mono text-xs" style={{ color: 'var(--text-muted)' }}>
                              {inst.architecture}
                            </td>
                            <td className="px-4 py-3 font-mono tabular-nums text-xs" style={{ color: 'var(--text-muted)' }}>
                              {inst.installDate}
                            </td>
                            <td className="px-4 py-3">
                              <span
                                className={`text-xs font-medium ${
                                  inst.isOnline ? 'text-emerald-400' : 'text-[var(--text-muted)]'
                                }`}
                              >
                                {inst.isOnline ? 'Online' : 'Offline'}
                              </span>
                            </td>
                            <td className="px-4 py-3 text-right">
                              <div className="flex items-center justify-end gap-1.5">
                                <button
                                  type="button"
                                  disabled={!inst.isOnline || !!uninstallPermProps.disabled}
                                  onClick={() => setUninstallTarget(inst)}
                                  className="p-1 rounded-md hover:bg-rose-500/10 text-[var(--text-muted)] hover:text-rose-500 transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed"
                                  title={inst.isOnline ? `Uninstall ${selectedSoftware.displayName} from ${inst.hostname}` : 'Device must be online to uninstall'}
                                  aria-label={`Uninstall ${selectedSoftware.displayName} from ${inst.hostname}`}
                                  {...uninstallPermProps}
                                >
                                  <Trash2 size={15} strokeWidth={1.5} aria-hidden="true" />
                                </button>
                              </div>
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              )}
            </div>

            <TablePagination
              currentPage={detailPage}
              totalItems={totalDetailCount}
              pageSize={detailPageSize}
              onPageChange={setDetailPage}
              onPageSizeChange={setDetailPageSize}
              pageSizeOptions={[10, 25, 50, 100]}
              itemLabel={detailMode === 'versions' ? 'versions' : detailMode === 'os' ? 'platforms' : 'devices'}
              singularLabel={detailMode === 'versions' ? 'version' : detailMode === 'os' ? 'platform' : 'device'}
            />
          </>
        ) : topViewMode === 'os' ? (
          /* ===================================================================== */
          /* LEVEL 1B: FLEET OS-WISE SOFTWARE BREAKDOWN                            */
          /* ===================================================================== */
          <div className="flex-1 min-h-0 overflow-y-auto overflow-x-auto scroll-edge-y [--fade-y-top:41px]" role="region" aria-label="Software by operating system" tabIndex={0}>
            <table className="w-full text-left border-collapse text-xs">
              <thead className="sticky top-0 z-10 apple-glass-chrome">
                <tr
                  className="font-mono tabular-nums text-xs font-medium select-none"
                  style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                >
                  <th scope="col" className="px-4 py-3 font-medium">Operating system</th>
                  <th scope="col" className="px-4 py-3 font-medium">Software titles</th>
                  <th scope="col" className="px-4 py-3 font-medium">Total installations</th>
                  <th scope="col" className="px-4 py-3 font-medium">Scanned devices</th>
                  <th scope="col" className="px-4 py-3 text-right w-32 font-medium">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)]">
                {fleetOsSummary.map(row => (
                  <tr key={row.osCategory} className="hover:bg-[var(--bg-hover)] transition-colors">
                    <td className="px-4 py-3">
                      <button
                        type="button"
                        onClick={() => {
                          setOsFilter(row.osCategory);
                          setTopViewMode('software');
                          setCurrentPage(1);
                        }}
                        className="font-sans text-xs font-medium text-[var(--text-primary)] hover:underline cursor-pointer flex items-center gap-2.5 text-left"
                      >
                        <OsPlatformIcon osType={row.osCategory} size={15} />
                        <span>{row.osCategory}</span>
                      </button>
                    </td>
                    <td className="px-4 py-3 font-mono tabular-nums text-xs font-medium" style={{ color: 'var(--text-primary)' }}>
                      {row.distinctSoftwareCount}
                    </td>
                    <td className="px-4 py-3 font-mono tabular-nums text-xs" style={{ color: 'var(--text-muted)' }}>
                      {row.totalInstallations}
                    </td>
                    <td className="px-4 py-3 font-mono tabular-nums text-xs" style={{ color: 'var(--text-primary)' }}>
                      {row.scannedDevices} / {row.totalDevices}
                    </td>
                    <td className="px-4 py-3 text-right">
                      <button
                        type="button"
                        onClick={() => {
                          setOsFilter(row.osCategory);
                          setTopViewMode('software');
                          setCurrentPage(1);
                        }}
                        className="px-2.5 py-1 rounded-md border text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                        style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                      >
                        View software
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : (
          /* ===================================================================== */
          /* LEVEL 1A: FLEET SOFTWARE-WISE OVERVIEW (GROUPED BY APPLICATION)       */
          /* ===================================================================== */
          <>
            <div className="flex-1 min-h-0 overflow-y-auto overflow-x-auto scroll-edge-y [--fade-y-top:41px]" role="region" aria-label="Fleet software inventory" tabIndex={0}>
              <table className="w-full text-left border-collapse text-xs">
                <thead className="sticky top-0 z-10 apple-glass-chrome">
                  <tr
                    className="font-mono tabular-nums text-xs font-medium select-none"
                    style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                  >
                    <th
                      scope="col"
                      aria-sort={sortField === 'name' ? (sortOrder === 'asc' ? 'ascending' : 'descending') : undefined}
                      className="p-0 font-medium"
                    >
                      <button
                        type="button"
                        onClick={() => handleSort('name')}
                        className="w-full px-4 py-3 flex items-center gap-1.5 text-left font-mono text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                      >
                        <span>Software</span>
                        <SortIcon active={sortField === 'name'} order={sortOrder} />
                      </button>
                    </th>
                    <th
                      scope="col"
                      aria-sort={sortField === 'publisher' ? (sortOrder === 'asc' ? 'ascending' : 'descending') : undefined}
                      className="p-0 font-medium"
                    >
                      <button
                        type="button"
                        onClick={() => handleSort('publisher')}
                        className="w-full px-4 py-3 flex items-center gap-1.5 text-left font-mono text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                      >
                        <span>Publisher</span>
                        <SortIcon active={sortField === 'publisher'} order={sortOrder} />
                      </button>
                    </th>
                    <th scope="col" className="px-4 py-3 font-medium">
                      OS distribution
                    </th>
                    <th
                      scope="col"
                      aria-sort={sortField === 'versionCount' ? (sortOrder === 'asc' ? 'ascending' : 'descending') : undefined}
                      className="p-0 font-medium"
                    >
                      <button
                        type="button"
                        onClick={() => handleSort('versionCount')}
                        className="w-full px-4 py-3 flex items-center gap-1.5 text-left font-mono text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                      >
                        <span>Versions</span>
                        <SortIcon active={sortField === 'versionCount'} order={sortOrder} />
                      </button>
                    </th>
                    <th
                      scope="col"
                      aria-sort={sortField === 'deviceCount' ? (sortOrder === 'asc' ? 'ascending' : 'descending') : undefined}
                      className="p-0 font-medium"
                    >
                      <button
                        type="button"
                        onClick={() => handleSort('deviceCount')}
                        className="w-full px-4 py-3 flex items-center gap-1.5 text-left font-mono text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                      >
                        <span>Devices</span>
                        <SortIcon active={sortField === 'deviceCount'} order={sortOrder} />
                      </button>
                    </th>
                    <th scope="col" className="px-4 py-3 text-right w-32 font-medium">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {loading ? (
                    <tr>
                      <td colSpan={6} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                        <RefreshCw size={20} strokeWidth={1.5} className="animate-spin mx-auto mb-2 text-[var(--text-muted)]" aria-hidden="true" />
                        Loading fleet software inventory
                      </td>
                    </tr>
                  ) : paginatedSoftware.length === 0 ? (
                    <tr>
                      <td colSpan={6} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                        No software found matching your criteria
                      </td>
                    </tr>
                  ) : (
                    paginatedSoftware.map(group => (
                      <tr key={group.key} className="hover:bg-[var(--bg-hover)] transition-colors">
                        <td className="px-4 py-3">
                          <button
                            type="button"
                            onClick={() => openSoftwareGroup(group.key, 'versions')}
                            className="font-sans text-xs font-medium text-[var(--text-primary)] hover:underline cursor-pointer flex items-center gap-2.5 text-left"
                          >
                            <Package size={15} strokeWidth={1.5} className="text-[var(--text-muted)] shrink-0" aria-hidden="true" />
                            <span>{group.displayName}</span>
                          </button>
                        </td>
                        <td className="px-4 py-3 font-sans text-xs max-w-xs truncate" style={{ color: 'var(--text-muted)' }}>
                          {group.publisher}
                        </td>
                        <td className="px-4 py-3">
                          <div className="flex items-center gap-2 flex-wrap">
                            {(['Windows', 'macOS', 'Linux'] as const).map(os => {
                              const cnt = group.osCounts[os];
                              if (!cnt) return null;
                              return (
                                <button
                                  key={os}
                                  type="button"
                                  onClick={() => openSoftwareGroup(group.key, 'versions', os)}
                                  className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded-md border text-xs font-mono tabular-nums hover:bg-[var(--bg-hover)] cursor-pointer"
                                  style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                                  aria-label={`View ${group.displayName} on ${os} (${cnt} devices)`}
                                >
                                  <OsPlatformIcon osType={os} size={13} />
                                  <span>{cnt}</span>
                                </button>
                              );
                            })}
                          </div>
                        </td>
                        <td className="px-4 py-3">
                          <div className="flex items-center gap-2 flex-wrap">
                            <button
                              type="button"
                              onClick={() => openSoftwareGroup(group.key, 'versions')}
                              className={`inline-flex items-center px-2 py-0.5 rounded-md text-xs font-mono tabular-nums font-medium border cursor-pointer ${
                                group.versionCount > 1
                                  ? 'bg-amber-500/10 text-amber-500 border-amber-500/20'
                                  : 'bg-slate-500/10 text-[var(--text-muted)] border-[var(--border)]'
                              }`}
                            >
                              {group.versionCount} {group.versionCount === 1 ? 'version' : 'versions'}
                            </button>
                            <span className="font-mono tabular-nums text-[11px]" style={{ color: 'var(--text-muted)' }}>
                              v{group.latestVersion}
                            </span>
                          </div>
                        </td>
                        <td className="px-4 py-3 font-mono tabular-nums text-xs font-medium" style={{ color: 'var(--text-primary)' }}>
                          {group.deviceCount}
                        </td>
                        <td className="px-4 py-3 text-right">
                          <div className="flex items-center justify-end gap-1.5">
                            <button
                              type="button"
                              onClick={() => openSoftwareGroup(group.key, 'versions')}
                              className="px-2.5 py-1 rounded-md border text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                              style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                            >
                              Versions
                            </button>
                            <button
                              type="button"
                              onClick={() => openSoftwareGroup(group.key, 'os')}
                              className="px-2.5 py-1 rounded-md border text-xs font-medium hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                              style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}
                            >
                              OS
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>

            <TablePagination
              currentPage={currentPage}
              totalItems={filteredAndSortedSoftware.length}
              pageSize={pageSize}
              onPageChange={setCurrentPage}
              onPageSizeChange={setPageSize}
              pageSizeOptions={[10, 25, 50, 100]}
              itemLabel="software titles"
              singularLabel="software title"
            />
          </>
        )}
      </div>

      {/* UNINSTALL CONFIRMATION MODAL */}
      {uninstallTarget && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4">
          <div
            role="dialog"
            aria-modal="true"
            aria-labelledby="uninstall-software-modal-title"
            className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-6 w-full max-w-sm space-y-4"
          >
            <div className="flex items-center gap-3 text-rose-500">
              <ShieldAlert size={20} strokeWidth={1.5} aria-hidden="true" />
              <h2 id="uninstall-software-modal-title" className="font-sans text-base font-medium text-[var(--text-primary)] m-0">
                Uninstall software
              </h2>
            </div>

            <p className="text-xs text-[var(--text-muted)] leading-relaxed m-0">
              Are you sure you want to uninstall{' '}
              <strong className="font-medium text-[var(--text-primary)]">&ldquo;{uninstallTarget.rawName}&rdquo;</strong>{' '}
              (v{uninstallTarget.version}) from{' '}
              <strong className="font-medium text-[var(--text-primary)]">{uninstallTarget.hostname}</strong>?
            </p>

            <div className="flex justify-end gap-2 pt-2">
              <button
                type="button"
                autoFocus
                onClick={() => setUninstallTarget(null)}
                className="h-9 px-4 rounded-lg text-xs font-medium border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleConfirmUninstall}
                disabled={isUninstalling}
                className="h-9 px-4 rounded-lg text-xs font-medium bg-rose-600 text-white hover:bg-rose-500 transition-colors disabled:opacity-50 cursor-pointer"
              >
                {isUninstalling ? 'Uninstalling…' : 'Uninstall'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
