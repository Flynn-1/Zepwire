/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/immutability */
 
/* eslint-disable react-hooks/exhaustive-deps */
 
 

import React, { useState, useEffect, useMemo } from 'react';
import { 
  Layers, 
  Plus, 
  Trash2, 
  Monitor, 
  RefreshCw, 
  Search, 
  FolderInput, 
  Check, 
  X, 
  AlertCircle, 
  ShieldAlert,
  ChevronLeft,
  ChevronRight,
  ArrowUp,
  ArrowDown,
  ArrowUpDown
} from 'lucide-react';
import { Asset, AdminUser } from '../types';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';
import TablePagination from './TablePagination';
import { getOnlineStatus } from '../lib/telemetry';
import { getOsDisplay, OsPlatformIcon } from './InventoryView';
import { useToast } from './Toast';
import { usePermissionProps } from '../hooks/usePermission';
import { PERMISSIONS } from '../lib/permissions';

interface DeviceGroupsViewProps {
  assets: Asset[];
  onTabChange: (tab: string) => void;
  onSelectAssetAndTab: (assetId: string, tab: string) => void;
  onRefreshData?: () => void;
  adminUser: AdminUser;
}

interface DeviceGroupItem {
  id: string;
  name: string;
  description?: string;
  type?: string;
  createdDate?: string;
  isUnassignedPool?: boolean;
}

type SortField = 'name' | 'description' | 'deviceCount' | 'type';

const textCollator = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });
const UNASSIGNED_POOL_ID = 'unassigned-pool-virtual-id';

export default function DeviceGroupsView({
  assets,
  onTabChange,
  onSelectAssetAndTab,
  onRefreshData,
  adminUser
}: DeviceGroupsViewProps) {
  const { addToast } = useToast();

  // Permission guards
  const { disabledProps: createGroupProps }    = usePermissionProps(PERMISSIONS.GROUPS_CREATE);
  const { disabledProps: deleteGroupProps }    = usePermissionProps(PERMISSIONS.GROUPS_DELETE);
  const { disabledProps: assignProps }         = usePermissionProps(PERMISSIONS.GROUPS_ASSIGN);
  const { disabledProps: bulkAssignProps }     = usePermissionProps(PERMISSIONS.GROUPS_BULK_ASSIGN);
  const { disabledProps: removeDeviceProps }   = usePermissionProps(PERMISSIONS.GROUPS_REMOVE_DEVICE);
  const [groups, setGroups] = useState<DeviceGroupItem[]>([]);
  const [loading, setLoading] = useState(true);

  // Selected Group for drill-down view ("Inside the Group")
  const [selectedGroup, setSelectedGroup] = useState<DeviceGroupItem | null>(null);

  // Checkbox row selection
  const [selectedGroupIds, setSelectedGroupIds] = useState<Set<string>>(new Set());

  // Sorting & Pagination state
  const [sortField, setSortField] = useState<SortField>('name');
  const [sortOrder, setSortOrder] = useState<'asc' | 'desc'>('asc');
  const [currentPage, setCurrentPage] = useState(1);
  const [pageSize, setPageSize] = useState(25);

  // Modals & Forms
  const [isCreateModalOpen, setIsCreateModalOpen] = useState(false);
  const [newGroupName, setNewGroupName] = useState('');
  const [newGroupDesc, setNewGroupDesc] = useState('');
  const [isCreating, setIsCreating] = useState(false);

  const [deleteTarget, setDeleteTarget] = useState<DeviceGroupItem | null>(null);
  const [isDeleting, setIsDeleting] = useState(false);

  const [assignModalTargetGroup, setAssignModalTargetGroup] = useState<DeviceGroupItem | null>(null);
  const [selectedAssetIdToAssign, setSelectedAssetIdToAssign] = useState('');

  // Search
  const [searchQuery, setSearchQuery] = useState('');
  const [deviceSearchQuery, setDeviceSearchQuery] = useState('');

  // Unassigned pool: bulk device selection
  const [selectedDeviceIds, setSelectedDeviceIds] = useState<Set<string>>(new Set());
  const [bulkAssignLoading, setBulkAssignLoading] = useState(false);
  const [bulkGroupTarget, setBulkGroupTarget] = useState<string>('');

  // Unassigned pool: pagination
  const [poolPage, setPoolPage] = useState(1);
  const [poolPageSize, setPoolPageSize] = useState(25);

  useEffect(() => {
    loadGroups();
  }, []);

  useEffect(() => {
    const handleOrgSwitch = () => {
      loadGroups();
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, []);

  // Listen for targeted group focus requests from global topbar search
  useEffect(() => {
    const checkTargetGroup = () => {
      const targetGroup = localStorage.getItem('zepwire_target_group');
      if (targetGroup) {
        localStorage.removeItem('zepwire_target_group');
        if (targetGroup === 'Unassigned' || targetGroup === 'Unassigned Devices Pool') {
          setSelectedGroup({
            id: UNASSIGNED_POOL_ID,
            name: 'Unassigned Devices Pool',
            description: 'Workstations not currently assigned to any device group.',
            type: 'System Pool',
            isUnassignedPool: true
          });
        } else {
          const found = groups.find(g => g.name.toLowerCase() === targetGroup.toLowerCase());
          if (found) {
            setSelectedGroup(found);
          } else {
            setSelectedGroup({ id: targetGroup, name: targetGroup });
          }
        }
      }
    };
    checkTargetGroup();
  }, [groups]);

  const loadGroups = async () => {
    setLoading(true);
    try {
      const data = await api.getDeviceGroupsForOrg();
      setGroups(data || []);

      const targetGroup = localStorage.getItem('zepwire_target_group');
      if (targetGroup) {
        localStorage.removeItem('zepwire_target_group');
        if (targetGroup === 'Unassigned' || targetGroup === 'Unassigned Devices Pool') {
          setSelectedGroup({
            id: UNASSIGNED_POOL_ID,
            name: 'Unassigned Devices Pool',
            description: 'Workstations not currently assigned to any device group.',
            type: 'System Pool',
            isUnassignedPool: true
          });
        } else {
          const found = (data || []).find(g => g.name.toLowerCase() === targetGroup.toLowerCase());
          if (found) {
            setSelectedGroup(found);
          } else {
            setSelectedGroup({ id: targetGroup, name: targetGroup });
          }
        }
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to load device groups', type: 'error' });
    } finally {
      setLoading(false);
    }
  };

  const handleCreateGroup = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newGroupName.trim()) return;
    setIsCreating(true);
    try {
      await api.createDeviceGroup(newGroupName.trim());
      setNewGroupName('');
      setNewGroupDesc('');
      setIsCreateModalOpen(false);
      addToast({ message: 'Device group created successfully.', type: 'success' });
      loadGroups();
      if (onRefreshData) onRefreshData();
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to create group', type: 'error' });
    } finally {
      setIsCreating(false);
    }
  };

  const handleDeleteGroup = async () => {
    if (!deleteTarget || deleteTarget.isUnassignedPool) return;
    setIsDeleting(true);
    try {
      await api.deleteDeviceGroup(deleteTarget.id);
      if (selectedGroup && selectedGroup.id === deleteTarget.id) {
        setSelectedGroup(null);
      }
      setDeleteTarget(null);
      addToast({ message: `Group "${deleteTarget.name}" deleted.`, type: 'success' });
      loadGroups();
      if (onRefreshData) onRefreshData();
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to delete group', type: 'error' });
    } finally {
      setIsDeleting(false);
    }
  };

  const handleRemoveDeviceFromGroup = async (assetId: string) => {
    try {
      await api.updateAsset(assetId, { group: '' });
      addToast({ message: 'Device removed from group.', type: 'success' });
      if (onRefreshData) onRefreshData();
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to remove device from group', type: 'error' });
    }
  };

  const handleAssignDeviceToGroup = async () => {
    if (!assignModalTargetGroup || !selectedAssetIdToAssign) return;
    try {
      await api.updateAsset(selectedAssetIdToAssign, { group: assignModalTargetGroup.name });
      addToast({ message: `Device assigned to ${assignModalTargetGroup.name}.`, type: 'success' });
      setAssignModalTargetGroup(null);
      setSelectedAssetIdToAssign('');
      if (onRefreshData) onRefreshData();
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to assign device', type: 'error' });
    }
  };

  const handleBulkAssignGroup = async (groupName: string) => {
    if (!groupName || selectedDeviceIds.size === 0) return;
    setBulkAssignLoading(true);
    try {
      await Promise.all(
        Array.from(selectedDeviceIds).map(id => api.updateAsset(id, { group: groupName }))
      );
      addToast({ message: `${selectedDeviceIds.size} device${selectedDeviceIds.size !== 1 ? 's' : ''} assigned to "${groupName}"`, type: 'success' });
      setSelectedDeviceIds(new Set());
      setBulkGroupTarget('');
      if (onRefreshData) onRefreshData();
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to bulk assign devices', type: 'error' });
    } finally {
      setBulkAssignLoading(false);
    }
  };

  // Group devices mapping
  const groupedAssets = useMemo(() => {
    const map: { [groupName: string]: Asset[] } = {};
    groups.forEach(g => {
      map[g.name] = [];
    });

    assets.forEach(asset => {
      if (asset.group && map[asset.group]) {
        map[asset.group].push(asset);
      }
    });
    return map;
  }, [groups, assets]);

  const unassignedAssets = useMemo(() => {
    return assets.filter(a => !a.group || !groups.some(g => g.name === a.group));
  }, [assets, groups]);

  const totalGroupedCount = useMemo(() => {
    return assets.filter(a => a.group && groups.some(g => g.name === a.group)).length;
  }, [assets, groups]);

  // Custom groups list for table (includes Unassigned Devices Pool row when unassigned devices exist)
  const allGroupsList = useMemo(() => {
    const list: DeviceGroupItem[] = [...groups];
    if (unassignedAssets.length > 0) {
      list.unshift({
        id: UNASSIGNED_POOL_ID,
        name: 'Unassigned Devices Pool',
        description: 'Workstations not currently assigned to any device group.',
        type: 'System Pool',
        isUnassignedPool: true,
      });
    }
    return list;
  }, [groups, unassignedAssets.length]);

  // Filtering & Sorting
  const filteredAndSortedGroups = useMemo(() => {
    let result = [...allGroupsList];

    if (searchQuery.trim().length > 0) {
      const q = searchQuery.toLowerCase().trim();
      result = result.filter(g => 
        g.name.toLowerCase().includes(q) ||
        (g.description && g.description.toLowerCase().includes(q)) ||
        (g.isUnassignedPool 
          ? unassignedAssets.some(a => (a.hostname || a.brandModel).toLowerCase().includes(q) || a.id.toLowerCase().includes(q))
          : (groupedAssets[g.name] && groupedAssets[g.name].some(a => (a.hostname || a.brandModel).toLowerCase().includes(q) || a.id.toLowerCase().includes(q)))
        )
      );
    }

    result.sort((a, b) => {
      if (a.isUnassignedPool && !b.isUnassignedPool) return -1;
      if (!a.isUnassignedPool && b.isUnassignedPool) return 1;

      let valA: any = a[sortField === 'deviceCount' ? 'name' : sortField] || '';
      let valB: any = b[sortField === 'deviceCount' ? 'name' : sortField] || '';

      if (sortField === 'deviceCount') {
        valA = a.isUnassignedPool ? unassignedAssets.length : (groupedAssets[a.name] || []).length;
        valB = b.isUnassignedPool ? unassignedAssets.length : (groupedAssets[b.name] || []).length;
        return sortOrder === 'asc' ? valA - valB : valB - valA;
      }

      if (typeof valA === 'string' && typeof valB === 'string') {
        const cmp = textCollator.compare(valA, valB);
        return sortOrder === 'asc' ? cmp : -cmp;
      }
      return 0;
    });

    return result;
  }, [allGroupsList, searchQuery, sortField, sortOrder, groupedAssets, unassignedAssets]);

  // Pagination
  const paginatedGroups = useMemo(() => {
    const startIndex = (currentPage - 1) * pageSize;
    return filteredAndSortedGroups.slice(startIndex, startIndex + pageSize);
  }, [filteredAndSortedGroups, currentPage, pageSize]);

  const totalPages = Math.max(1, Math.ceil(filteredAndSortedGroups.length / pageSize));

  // Selection handlers
  const handleSelectAll = (checked: boolean) => {
    if (checked) {
      const ids = paginatedGroups.map(g => g.id);
      setSelectedGroupIds(new Set(ids));
    } else {
      setSelectedGroupIds(new Set());
    }
  };

  const handleSelectRow = (groupId: string, checked: boolean) => {
    const nextSet = new Set(selectedGroupIds);
    if (checked) nextSet.add(groupId);
    else nextSet.delete(groupId);
    setSelectedGroupIds(nextSet);
  };

  const isAllSelected = paginatedGroups.length > 0 && paginatedGroups.every(g => selectedGroupIds.has(g.id));

  const handleSort = (field: SortField) => {
    if (sortField === field) {
      setSortOrder(sortOrder === 'asc' ? 'desc' : 'asc');
    } else {
      setSortField(field);
      setSortOrder('asc');
    }
    setCurrentPage(1);
  };

  // Devices inside currently selected group for drill-down view
  const currentGroupDevices = useMemo(() => {
    if (!selectedGroup) return [];
    if (selectedGroup.isUnassignedPool) {
      return unassignedAssets;
    }
    return groupedAssets[selectedGroup.name] || [];
  }, [selectedGroup, groupedAssets, unassignedAssets]);

  const filteredGroupDevices = useMemo(() => {
    if (!deviceSearchQuery.trim()) return currentGroupDevices;
    const q = deviceSearchQuery.toLowerCase().trim();
    return currentGroupDevices.filter(a =>
      (a.hostname || a.brandModel || '').toLowerCase().includes(q) ||
      (a.serial || '').toLowerCase().includes(q) ||
      (a.assignedTo || '').toLowerCase().includes(q) ||
      (a.os || '').toLowerCase().includes(q) ||
      a.id.toLowerCase().includes(q)
    );
  }, [currentGroupDevices, deviceSearchQuery]);

  const isSelectedUnassignedPool = selectedGroup?.isUnassignedPool ?? false;

  // Group devices pagination derived values
  const paginatedPoolDevices = useMemo(() => {
    const start = (poolPage - 1) * poolPageSize;
    return filteredGroupDevices.slice(start, start + poolPageSize);
  }, [filteredGroupDevices, poolPage, poolPageSize]);

  const onlineGroupCount = useMemo(
    () => currentGroupDevices.filter(d => getOnlineStatus(d.lastSeen) === 'Online').length,
    [currentGroupDevices]
  );

  const openGroup = (group: DeviceGroupItem | null) => {
    setSelectedGroup(group);
    setDeviceSearchQuery('');
    setSelectedDeviceIds(new Set());
    setPoolPage(1);
  };

  return (
    <div className="w-full space-y-4" style={{ color: 'var(--text-primary)' }}>
      {/* ========================================================================= */}
      {/* UNIFIED TOP BAR: BREADCRUMB & ACTIONS                                     */}
      {/* ========================================================================= */}
      <div className="min-h-9 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2 text-xs font-medium select-none" style={{ color: 'var(--text-muted)' }}>
          <button
            type="button"
            onClick={() => openGroup(null)}
            className="hover:underline transition-colors cursor-pointer text-[var(--text-muted)] hover:text-[var(--text-primary)] font-medium"
          >
            Groups
          </button>
          <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>/</span>
          <span className="font-semibold" style={{ color: 'var(--text-primary)' }}>
            {selectedGroup ? selectedGroup.name : 'All'}
          </span>
        </div>

        <div className="flex items-center gap-2.5 shrink-0 flex-wrap">
          <button
            type="button"
            onClick={() => {
              loadGroups();
              if (onRefreshData) onRefreshData();
            }}
            disabled={loading}
            className="h-9 px-3.5 flex items-center gap-2 border rounded-lg text-xs font-medium transition-colors cursor-pointer active:scale-95 disabled:opacity-50"
            style={{ backgroundColor: 'var(--input-bg)', borderColor: 'var(--border)', color: 'var(--text-primary)' }}
          >
            <RefreshCw size={14} className={loading ? 'animate-spin' : ''} aria-hidden="true" />
            <span>Refresh</span>
          </button>

          {selectedGroup ? (
            !isSelectedUnassignedPool && (
              <>
                <button
                  type="button"
                  onClick={() => {
                    setAssignModalTargetGroup(selectedGroup);
                    setSelectedAssetIdToAssign('');
                  }}
                  className="h-9 px-4 flex items-center gap-2 bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 font-sans text-xs font-medium rounded-lg transition-opacity shadow-2xs cursor-pointer active:scale-95"
                >
                  <Plus size={15} aria-hidden="true" />
                  <span>Add device</span>
                </button>

                <button
                  type="button"
                  onClick={() => setDeleteTarget(selectedGroup)}
                  className="h-9 px-3.5 rounded-lg text-rose-400 hover:text-rose-300 hover:bg-rose-500/10 border border-rose-500/20 transition-colors cursor-pointer flex items-center gap-1.5 text-xs font-medium"
                  title="Delete group"
                  {...deleteGroupProps}
                >
                  <Trash2 size={15} aria-hidden="true" />
                  <span>Delete group</span>
                </button>
              </>
            )
          ) : (
            <button
              type="button"
              onClick={() => setIsCreateModalOpen(true)}
              className="h-9 px-4 flex items-center gap-2 bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 font-sans text-xs font-medium rounded-lg transition-opacity shadow-2xs cursor-pointer active:scale-95"
              {...createGroupProps}
            >
              <Plus size={15} aria-hidden="true" />
              <span>Create group</span>
            </button>
          )}
        </div>
      </div>

      {/* ========================================================================= */}
      {/* UNIFIED MAIN CONTENT CARD CONTAINER (LEVEL 1 & LEVEL 2)                   */}
      {/* ========================================================================= */}
      <div
        className="rounded-xl shadow-3xs overflow-hidden flex flex-col transition-colors"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
      >
        {/* Filter / Search Bar */}
        <div
          className="p-4 flex flex-wrap items-center justify-between gap-3 shrink-0"
          style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)' }}
        >
          <div className="relative flex-1 max-w-md">
            <Search size={14} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" aria-hidden="true" />
            {selectedGroup ? (
              <input
                type="text"
                placeholder={`Search devices in ${selectedGroup.name}`}
                value={deviceSearchQuery}
                onChange={e => {
                  setDeviceSearchQuery(e.target.value);
                  setPoolPage(1);
                }}
                className="w-full h-9 bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg pl-9 pr-3 text-xs outline-none focus:border-[var(--input-focus-border)] text-[var(--text-primary)]"
              />
            ) : (
              <input
                type="text"
                placeholder="Search groups or descriptions"
                value={searchQuery}
                onChange={e => {
                  setSearchQuery(e.target.value);
                  setCurrentPage(1);
                }}
                className="w-full h-9 bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg pl-9 pr-3 text-xs outline-none focus:border-[var(--input-focus-border)] text-[var(--text-primary)]"
              />
            )}
          </div>

          {selectedGroup ? (
            isSelectedUnassignedPool && selectedDeviceIds.size > 0 ? (
              <div className="flex items-center gap-3">
                <span className="font-mono tabular-nums text-[11px] font-medium" style={{ color: 'var(--accent)' }}>
                  {selectedDeviceIds.size} selected
                </span>
                <div className="w-44">
                  <CustomSelect
                    value={bulkGroupTarget}
                    options={[
                      { value: '', label: 'Assign to group...' },
                      ...groups.map(g => ({ value: g.name, label: g.name }))
                    ]}
                    onChange={val => setBulkGroupTarget(val)}
                    buttonClassName="h-7 text-xs px-2"
                  />
                </div>
                <button
                  type="button"
                  disabled={!bulkGroupTarget || bulkAssignLoading || !!bulkAssignProps.disabled}
                  onClick={() => handleBulkAssignGroup(bulkGroupTarget)}
                  className="h-7 px-3 rounded-lg text-[11px] font-medium bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 transition-opacity disabled:opacity-50 cursor-pointer flex items-center gap-1.5"
                  {...bulkAssignProps}
                >
                  {bulkAssignLoading ? <RefreshCw size={11} className="animate-spin" aria-hidden="true" /> : <Check size={11} aria-hidden="true" />}
                  {bulkAssignLoading ? 'Assigning…' : 'Assign'}
                </button>
                <button
                  type="button"
                  onClick={() => setSelectedDeviceIds(new Set())}
                  className="h-7 px-2 rounded-lg text-[11px] font-medium cursor-pointer hover:opacity-80"
                  style={{ color: 'var(--text-muted)' }}
                >
                  Clear
                </button>
              </div>
            ) : (
              <div className="flex items-center gap-4 text-xs font-medium tabular-nums" style={{ color: 'var(--text-muted)' }}>
                <span>Devices: <strong style={{ color: 'var(--text-primary)' }}>{currentGroupDevices.length}</strong></span>
                <span>Online: <strong style={{ color: 'var(--text-primary)' }}>{onlineGroupCount}</strong></span>
                <span>Offline: <strong style={{ color: 'var(--text-primary)' }}>{currentGroupDevices.length - onlineGroupCount}</strong></span>
              </div>
            )
          ) : (
            <div className="flex items-center gap-4 text-xs font-medium tabular-nums" style={{ color: 'var(--text-muted)' }}>
              <span>Groups: <strong style={{ color: 'var(--text-primary)' }}>{groups.length}</strong></span>
              <span>Grouped: <strong style={{ color: 'var(--text-primary)' }}>{totalGroupedCount}</strong></span>
              <span>Unassigned: <strong style={{ color: 'var(--text-primary)' }}>{unassignedAssets.length}</strong></span>
            </div>
          )}
        </div>

        {/* Table Content */}
        {selectedGroup ? (
          <>
            <div className="overflow-x-auto" role="region" aria-label={`Devices in ${selectedGroup.name}`} tabIndex={0}>
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr
                    className="font-mono tabular-nums text-xs font-medium select-none"
                    style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                  >
                    <th scope="col" className="px-4 py-3 w-10">
                      <input
                        type="checkbox"
                        aria-label="Select all devices on page"
                        className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] cursor-pointer"
                        checked={paginatedPoolDevices.length > 0 && paginatedPoolDevices.every(a => selectedDeviceIds.has(a.id))}
                        onChange={e => {
                          if (e.target.checked) {
                            setSelectedDeviceIds(new Set(paginatedPoolDevices.map(a => a.id)));
                          } else {
                            setSelectedDeviceIds(new Set());
                          }
                        }}
                      />
                    </th>
                    <th scope="col" className="px-4 py-3">Device</th>
                    <th scope="col" className="px-4 py-3">OS</th>
                    <th scope="col" className="px-4 py-3">Serial number</th>
                    <th scope="col" className="px-4 py-3">Assigned user</th>
                    <th scope="col" className="px-4 py-3">Status</th>
                    <th scope="col" className={`px-4 py-3 text-right ${isSelectedUnassignedPool ? 'w-36' : 'w-24'}`}>
                      {isSelectedUnassignedPool ? 'Assign group' : 'Actions'}
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {paginatedPoolDevices.length === 0 ? (
                    <tr>
                      <td colSpan={7} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                        {currentGroupDevices.length === 0 ? (
                          <div className="space-y-3">
                            <p className="font-semibold text-xs m-0" style={{ color: 'var(--text-primary)' }}>
                              No devices in this {isSelectedUnassignedPool ? 'pool' : 'group'}
                            </p>
                            <p className="max-w-md mx-auto m-0">
                              {isSelectedUnassignedPool
                                ? 'All workstations in your organization are assigned to device groups.'
                                : `Add workstations or servers to "${selectedGroup.name}" to manage them together.`}
                            </p>
                            {!isSelectedUnassignedPool && (
                              <button
                                type="button"
                                onClick={() => {
                                  setAssignModalTargetGroup(selectedGroup);
                                  setSelectedAssetIdToAssign('');
                                }}
                                className="px-4 py-2 bg-[var(--accent)] text-[var(--accent-fg)] rounded-lg text-xs font-medium hover:opacity-90 transition-opacity inline-flex items-center gap-2 cursor-pointer shadow-2xs"
                              >
                                <Plus size={14} />
                                <span>Add First Device</span>
                              </button>
                            )}
                          </div>
                        ) : (
                          'No devices match your search query.'
                        )}
                      </td>
                    </tr>
                  ) : (
                    paginatedPoolDevices.map(asset => {
                      const isOnline = getOnlineStatus(asset.lastSeen) === 'Online';
                      const isRowSelected = selectedDeviceIds.has(asset.id);
                      return (
                        <tr
                          key={asset.id}
                          className={`hover:bg-[var(--bg-hover)] transition-colors ${
                            isRowSelected ? 'bg-[var(--sidebar-active-bg)]/40' : ''
                          }`}
                        >
                          <td className="px-4 py-3 w-10" onClick={e => e.stopPropagation()}>
                            <input
                              type="checkbox"
                              className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] cursor-pointer"
                              checked={isRowSelected}
                              onChange={e => {
                                const next = new Set(selectedDeviceIds);
                                if (e.target.checked) next.add(asset.id);
                                else next.delete(asset.id);
                                setSelectedDeviceIds(next);
                              }}
                            />
                          </td>
                          <td className="px-4 py-3 font-semibold">
                            <button
                              type="button"
                              onClick={() => onSelectAssetAndTab(asset.id, 'hardware-details')}
                              className="font-sans text-xs font-medium text-[var(--text-primary)] hover:underline transition-colors text-left cursor-pointer"
                            >
                              {asset.hostname || asset.brandModel}
                            </button>
                          </td>
                          <td className="px-4 py-3 align-middle" style={{ color: 'var(--text-primary)' }}>
                            <span
                              className="inline-flex items-center text-[var(--text-primary)]"
                              title={`${getOsDisplay(asset).osType} — ${getOsDisplay(asset).detail}`}
                            >
                              <OsPlatformIcon osType={getOsDisplay(asset).osType} size={16} />
                            </span>
                          </td>
                          <td className="px-4 py-3 font-mono tabular-nums text-[11px]" style={{ color: 'var(--text-muted)' }}>
                            {asset.serial}
                          </td>
                          <td className="px-4 py-3" style={{ color: 'var(--text-primary)' }}>
                            {asset.assignedTo || 'Unassigned'}
                          </td>
                          <td className="px-4 py-3">
                            <span
                              className={`text-xs font-medium ${
                                isOnline ? 'text-emerald-400' : 'text-[var(--text-muted)]'
                              }`}
                            >
                              {isOnline ? 'Online' : 'Offline'}
                            </span>
                          </td>
                          <td className="px-4 py-3 text-right">
                            {isSelectedUnassignedPool ? (
                              groups.length > 0 ? (
                                <div className="w-36 ml-auto">
                                  <CustomSelect
                                    value=""
                                    options={[
                                      { value: '', label: '+ Assign Group...' },
                                      ...groups.map(g => ({ value: g.name, label: g.name }))
                                    ]}
                                    onChange={async (val) => {
                                      if (!val) return;
                                      try {
                                        await api.updateAsset(asset.id, { group: val });
                                        addToast({ message: `Assigned to ${val}`, type: 'success' });
                                        if (onRefreshData) onRefreshData();
                                      } catch (err: any) {
                                        addToast({ message: err.message || 'Failed to assign device', type: 'error' });
                                      }
                                    }}
                                    buttonClassName="h-7 text-xs px-2"
                                  />
                                </div>
                              ) : (
                                <span className="text-[11px]" style={{ color: 'var(--text-muted)' }}>No groups defined</span>
                              )
                            ) : (
                              <div className="flex items-center justify-end gap-1.5">
                                <button
                                  type="button"
                                  onClick={() => handleRemoveDeviceFromGroup(asset.id)}
                                  className="p-1 rounded hover:bg-rose-500/10 text-[var(--text-muted)] hover:text-rose-500 transition-colors cursor-pointer"
                                  title="Remove from group"
                                  aria-label={`Remove ${asset.hostname || asset.brandModel} from group`}
                                  {...removeDeviceProps}
                                >
                                  <Trash2 size={14} aria-hidden="true" />
                                </button>
                              </div>
                            )}
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>

            <TablePagination
              currentPage={poolPage}
              totalItems={filteredGroupDevices.length}
              pageSize={poolPageSize}
              onPageChange={setPoolPage}
              onPageSizeChange={setPoolPageSize}
              pageSizeOptions={[10, 25, 50, 100]}
              itemLabel="devices"
              singularLabel="device"
            />
          </>
        ) : (
          <>
            <div className="overflow-x-auto" role="region" aria-label="Device groups" tabIndex={0}>
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr
                    className="font-mono tabular-nums text-xs font-medium select-none"
                    style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                  >
                    <th scope="col" className="px-4 py-3 w-10">
                      <input
                        type="checkbox"
                        aria-label="Select all groups on page"
                        checked={isAllSelected}
                        onChange={e => handleSelectAll(e.target.checked)}
                        className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] cursor-pointer"
                      />
                    </th>

                    {/* Name Header */}
                    <th
                      scope="col"
                      aria-sort={sortField === 'name' ? (sortOrder === 'asc' ? 'ascending' : 'descending') : 'none'}
                      className="p-0"
                    >
                      <button
                        type="button"
                        onClick={() => handleSort('name')}
                        className="w-full px-4 py-3 flex items-center gap-1.5 text-left font-medium hover:bg-[var(--bg-hover)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
                      >
                        <span>Name</span>
                        {sortField === 'name' ? (
                          sortOrder === 'asc' ? <ArrowUp size={12} className="text-[var(--text-primary)] shrink-0" aria-hidden="true" /> : <ArrowDown size={12} className="text-[var(--text-primary)] shrink-0" aria-hidden="true" />
                        ) : (
                          <ArrowUpDown size={12} className="opacity-40 shrink-0" aria-hidden="true" />
                        )}
                      </button>
                    </th>

                    {/* Description Header */}
                    <th
                      scope="col"
                      aria-sort={sortField === 'description' ? (sortOrder === 'asc' ? 'ascending' : 'descending') : 'none'}
                      className="p-0"
                    >
                      <button
                        type="button"
                        onClick={() => handleSort('description')}
                        className="w-full px-4 py-3 flex items-center gap-1.5 text-left font-medium hover:bg-[var(--bg-hover)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
                      >
                        <span>Description</span>
                        {sortField === 'description' ? (
                          sortOrder === 'asc' ? <ArrowUp size={12} className="text-[var(--text-primary)] shrink-0" aria-hidden="true" /> : <ArrowDown size={12} className="text-[var(--text-primary)] shrink-0" aria-hidden="true" />
                        ) : (
                          <ArrowUpDown size={12} className="opacity-40 shrink-0" aria-hidden="true" />
                        )}
                      </button>
                    </th>

                    {/* Devices Count Header */}
                    <th
                      scope="col"
                      aria-sort={sortField === 'deviceCount' ? (sortOrder === 'asc' ? 'ascending' : 'descending') : 'none'}
                      className="p-0"
                    >
                      <button
                        type="button"
                        onClick={() => handleSort('deviceCount')}
                        className="w-full px-4 py-3 flex items-center gap-1.5 text-left font-medium hover:bg-[var(--bg-hover)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
                      >
                        <span>Devices</span>
                        {sortField === 'deviceCount' ? (
                          sortOrder === 'asc' ? <ArrowUp size={12} className="text-[var(--text-primary)] shrink-0" aria-hidden="true" /> : <ArrowDown size={12} className="text-[var(--text-primary)] shrink-0" aria-hidden="true" />
                        ) : (
                          <ArrowUpDown size={12} className="opacity-40 shrink-0" aria-hidden="true" />
                        )}
                      </button>
                    </th>

                    {/* Type Header */}
                    <th scope="col" className="px-4 py-3">
                      <span>Type</span>
                    </th>

                    <th scope="col" className="px-4 py-3 text-right w-24">Actions</th>
                  </tr>
                </thead>

                <tbody className="divide-y divide-[var(--border)]">
                  {loading ? (
                    <tr>
                      <td colSpan={6} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                        <RefreshCw size={20} className="animate-spin mx-auto mb-2 text-[var(--accent)]" aria-hidden="true" />
                        Loading device groups...
                      </td>
                    </tr>
                  ) : paginatedGroups.length === 0 ? (
                    <tr>
                      <td colSpan={6} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                        No device groups match your search.
                      </td>
                    </tr>
                  ) : (
                    paginatedGroups.map(group => {
                      const isUnassignedPool = group.isUnassignedPool;
                      const memberDevices = isUnassignedPool ? unassignedAssets : (groupedAssets[group.name] || []);
                      const isRowSelected = selectedGroupIds.has(group.id);

                      return (
                        <tr
                          key={group.id}
                          className={`hover:bg-[var(--bg-hover)] transition-colors ${
                            isRowSelected ? 'bg-[var(--sidebar-active-bg)]/40' : ''
                          }`}
                        >
                          <td className="px-4 py-3 w-10">
                            <input
                              type="checkbox"
                              aria-label={`Select ${group.name}`}
                              checked={isRowSelected}
                              onChange={e => handleSelectRow(group.id, e.target.checked)}
                              className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] cursor-pointer"
                            />
                          </td>

                          {/* Group Name Link */}
                          <td className="px-4 py-3 font-medium">
                            <button
                              type="button"
                              onClick={() => openGroup(group)}
                              className={`font-sans text-xs font-medium flex items-center gap-2 hover:underline cursor-pointer text-left ${
                                isUnassignedPool ? 'text-amber-500 hover:text-amber-400' : 'text-[var(--text-primary)]'
                              }`}
                            >
                              {isUnassignedPool ? (
                                <FolderInput size={14} className="text-amber-500 shrink-0" aria-hidden="true" />
                              ) : (
                                <Layers size={14} className="text-[var(--text-muted)] shrink-0" aria-hidden="true" />
                              )}
                              <span>{group.name}</span>
                            </button>
                          </td>

                          {/* Description */}
                          <td className="px-4 py-3 font-sans text-xs max-w-md truncate" style={{ color: 'var(--text-muted)' }}>
                            {group.description || (
                              <span className="opacity-70">
                                {group.name === 'Unassigned' ? 'Default group for unassigned managed devices' : 'Organization device group'}
                              </span>
                            )}
                          </td>

                          {/* Devices Count */}
                          <td className="px-4 py-3 font-mono tabular-nums text-xs font-medium" style={{ color: 'var(--text-primary)' }}>
                            {memberDevices.length}
                          </td>

                          {/* Type */}
                          <td className="px-4 py-3">
                            <span className={`inline-flex items-center px-2 py-0.5 rounded text-xs font-medium border ${
                              isUnassignedPool 
                                ? 'bg-amber-500/10 text-amber-500 border-amber-500/20' 
                                : 'bg-slate-500/10 text-[var(--text-muted)] border-[var(--border)]'
                            }`}>
                              {group.type || 'Managed'}
                            </span>
                          </td>

                          {/* Actions */}
                          <td className="px-4 py-3 text-right">
                            {!isUnassignedPool && (
                              <div className="flex items-center justify-end gap-1.5">
                                <button
                                  type="button"
                                  onClick={() => {
                                    setAssignModalTargetGroup(group);
                                    setSelectedAssetIdToAssign('');
                                  }}
                                  className="p-1 rounded hover:bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
                                  title="Add device"
                                  aria-label={`Add device to ${group.name}`}
                                >
                                  <Plus size={14} aria-hidden="true" />
                                </button>

                                <button
                                  type="button"
                                  onClick={() => setDeleteTarget(group)}
                                  className="p-1 rounded hover:bg-rose-500/10 text-[var(--text-muted)] hover:text-rose-500 transition-colors cursor-pointer"
                                  title="Delete group"
                                  aria-label={`Delete ${group.name}`}
                                >
                                  <Trash2 size={14} aria-hidden="true" />
                                </button>
                              </div>
                            )}
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>

            <TablePagination
              currentPage={currentPage}
              totalItems={filteredAndSortedGroups.length}
              pageSize={pageSize}
              onPageChange={setCurrentPage}
              onPageSizeChange={setPageSize}
              pageSizeOptions={[10, 25, 50, 100]}
              itemLabel="groups"
              singularLabel="group"
            />
          </>
        )}
      </div>

      {/* CREATE GROUP MODAL */}
      {isCreateModalOpen && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4 animate-in fade-in" role="dialog" aria-modal="true" aria-labelledby="create-group-dialog-title">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-6 w-full max-w-md shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-[var(--border)] pb-3">
              <div className="flex items-center gap-2">
                <Layers size={18} className="text-[var(--text-muted)]" aria-hidden="true" />
                <h3 id="create-group-dialog-title" className="font-sans text-base font-medium text-[var(--text-primary)] m-0">Create device group</h3>
              </div>
              <button type="button" onClick={() => setIsCreateModalOpen(false)} aria-label="Close" className="text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer">
                <X size={18} aria-hidden="true" />
              </button>
            </div>

            <form onSubmit={handleCreateGroup} className="space-y-4">
              <div className="space-y-1.5">
                <label className="block text-xs font-medium text-[var(--text-muted)]">Group name</label>
                <input
                  type="text"
                  required
                  autoFocus
                  placeholder="HQ Workstations, Servers, Sales"
                  value={newGroupName}
                  onChange={e => setNewGroupName(e.target.value)}
                  className="w-full h-9 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--input-focus-border)] transition-colors"
                />
              </div>

              <div className="space-y-1.5">
                <label className="block text-xs font-medium text-[var(--text-muted)]">Description (optional)</label>
                <input
                  type="text"
                  placeholder="Primary site for managed workstations"
                  value={newGroupDesc}
                  onChange={e => setNewGroupDesc(e.target.value)}
                  className="w-full h-9 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--input-focus-border)] transition-colors"
                />
              </div>

              <div className="flex justify-end gap-2 pt-2">
                <button
                  type="button"
                  onClick={() => setIsCreateModalOpen(false)}
                  className="h-9 px-4 rounded-lg text-xs font-medium border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={isCreating}
                  className="h-9 px-4 rounded-lg text-xs font-medium bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 transition-opacity disabled:opacity-50 cursor-pointer"
                >
                  {isCreating ? 'Creating...' : 'Create group'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* ASSIGN DEVICE MODAL */}
      {assignModalTargetGroup && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4 animate-in fade-in" role="dialog" aria-modal="true" aria-labelledby="assign-device-dialog-title">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-6 w-full max-w-md shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-[var(--border)] pb-3">
              <div className="flex items-center gap-2">
                <Plus size={18} className="text-[var(--text-muted)]" aria-hidden="true" />
                <h3 id="assign-device-dialog-title" className="font-sans text-base font-medium text-[var(--text-primary)] m-0">
                  Add device to "{assignModalTargetGroup.name}"
                </h3>
              </div>
              <button type="button" onClick={() => setAssignModalTargetGroup(null)} aria-label="Close" className="text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer">
                <X size={18} aria-hidden="true" />
              </button>
            </div>

            <div className="space-y-2">
              <label className="block text-xs font-medium text-[var(--text-muted)]">Select device</label>
              <CustomSelect
                value={selectedAssetIdToAssign}
                options={[
                  { value: '', label: 'Select device...' },
                  ...assets.map(a => ({
                    value: a.id,
                    label: `${a.hostname || a.brandModel} ${a.group ? `[In: ${a.group}]` : '[Unassigned]'}`
                  }))
                ]}
                onChange={val => setSelectedAssetIdToAssign(val)}
              />
            </div>

            <div className="flex justify-end gap-2 pt-3 border-t border-[var(--border)]">
              <button
                type="button"
                onClick={() => setAssignModalTargetGroup(null)}
                className="h-9 px-4 rounded-lg text-xs font-medium border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleAssignDeviceToGroup}
                disabled={!selectedAssetIdToAssign}
                className="h-9 px-4 rounded-lg text-xs font-medium bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 transition-opacity disabled:opacity-50 cursor-pointer"
              >
                Assign device
              </button>
            </div>
          </div>
        </div>
      )}

      {/* DELETE CONFIRM MODAL */}
      {deleteTarget && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4 animate-in fade-in" role="alertdialog" aria-modal="true" aria-labelledby="delete-group-dialog-title">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-6 w-full max-w-sm shadow-2xl space-y-4">
            <div className="flex items-center gap-3 text-rose-500">
              <ShieldAlert size={20} aria-hidden="true" />
              <h3 id="delete-group-dialog-title" className="font-sans text-base font-medium text-[var(--text-primary)] m-0">Delete device group</h3>
            </div>

            <p className="text-xs text-[var(--text-muted)] leading-relaxed m-0">
              Delete <strong className="text-[var(--text-primary)]">"{deleteTarget.name}"</strong>? Devices in this group will become unassigned.
            </p>

            <div className="flex justify-end gap-2 pt-2">
              <button
                type="button"
                autoFocus
                onClick={() => setDeleteTarget(null)}
                className="h-9 px-4 rounded-lg text-xs font-medium border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleDeleteGroup}
                disabled={isDeleting}
                className="h-9 px-4 rounded-lg text-xs font-medium bg-rose-600 text-white hover:bg-rose-500 transition-colors disabled:opacity-50 cursor-pointer"
              >
                {isDeleting ? 'Deleting...' : 'Delete group'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}



