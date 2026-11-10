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
  Filter
} from 'lucide-react';
import { Asset, AdminUser } from '../types';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';
import { getOnlineStatus } from '../lib/telemetry';
import { getOsDisplay } from './InventoryView';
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

  // Custom groups list for table
  const allGroupsList = useMemo(() => {
    return groups;
  }, [groups]);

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
      let valA: any = a[sortField === 'deviceCount' ? 'name' : sortField] || '';
      let valB: any = b[sortField === 'deviceCount' ? 'name' : sortField] || '';

      if (sortField === 'deviceCount') {
        valA = (groupedAssets[a.name] || []).length;
        valB = (groupedAssets[b.name] || []).length;
        return sortOrder === 'asc' ? valA - valB : valB - valA;
      }

      if (typeof valA === 'string' && typeof valB === 'string') {
        return sortOrder === 'asc' ? valA.localeCompare(valB) : valB.localeCompare(valA);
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

  const isSelectedUnassignedPool = selectedGroup?.isUnassignedPool ?? false;

  // Pool pagination derived values
  const totalPoolPages = Math.max(1, Math.ceil(currentGroupDevices.length / poolPageSize));
  const paginatedPoolDevices = useMemo(() => {
    if (!isSelectedUnassignedPool) return currentGroupDevices;
    const start = (poolPage - 1) * poolPageSize;
    return currentGroupDevices.slice(start, start + poolPageSize);
  }, [currentGroupDevices, poolPage, poolPageSize, isSelectedUnassignedPool]);

  return (
    <div className="w-full space-y-6" style={{ color: 'var(--text-primary)' }}>

      {/* ========================================================================= */}
      {/* LEVEL 2: INSIDE THE GROUP OR UNASSIGNED POOL (DRILL-DOWN DETAIL VIEW) */}
      {/* ========================================================================= */}
      {selectedGroup ? (
        <div className="space-y-6 animate-in fade-in duration-150">
          {/* Interactive Breadcrumb Trail Navigation */}
          <div className="flex items-center gap-2 text-xs font-semibold text-slate-500 pb-1 select-none">
            <button onClick={() => setSelectedGroup(null)} className="hover:underline transition-colors cursor-pointer text-sky-600 font-bold">
              Groups
            </button>
            <span className="text-slate-400 font-mono text-[11px]">\</span>
            <span className="text-slate-700 font-bold">{selectedGroup.name}</span>
          </div>

          {/* Header Bar */}
          <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
            <div className="flex items-center gap-4">
              <div
                className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
                style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
              >
                {isSelectedUnassignedPool ? (
                  <FolderInput size={24} className="text-amber-500" />
                ) : (
                  <Layers size={24} className="text-indigo-500" />
                )}
              </div>
              <div>
                <div className="flex items-center gap-3 mb-1 flex-wrap">
                  <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                    {selectedGroup.name}
                  </h2>
                  <span className={`inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border ${
                    isSelectedUnassignedPool
                      ? 'bg-amber-500/10 text-amber-500 border-amber-500/20'
                      : 'bg-indigo-500/10 text-indigo-400 border-indigo-500/20'
                  }`}>
                    {currentGroupDevices.length} {currentGroupDevices.length === 1 ? 'Device' : 'Devices'}
                  </span>
                </div>
                <p className="font-sans text-xs m-0" style={{ color: 'var(--text-muted)' }}>
                  {currentGroupDevices.filter(d => getOnlineStatus(d.lastSeen) === 'Online').length} Online • {currentGroupDevices.filter(d => getOnlineStatus(d.lastSeen) !== 'Online').length} Offline
                </p>
              </div>
            </div>

            {!isSelectedUnassignedPool && (
              <div className="flex items-center gap-3 shrink-0 flex-wrap">
                <button
                  type="button"
                  onClick={() => {
                    setAssignModalTargetGroup(selectedGroup);
                    setSelectedAssetIdToAssign('');
                  }}
                  className="h-9 px-4 flex items-center gap-2 bg-indigo-600 hover:bg-indigo-500 text-white font-sans text-xs font-bold rounded-lg transition-all shadow-2xs cursor-pointer active:scale-95"
                >
                  <Plus size={15} />
                  <span>Add Device to Group</span>
                </button>

                <button
                  type="button"
                  onClick={() => setDeleteTarget(selectedGroup)}
                  className="h-9 px-3.5 rounded-lg text-rose-400 hover:text-rose-300 hover:bg-rose-500/10 border border-rose-500/20 transition-colors cursor-pointer flex items-center gap-1.5 text-xs font-semibold"
                  title="Delete Group"
                  {...deleteGroupProps}
                >
                  <Trash2 size={15} />
                  <span>Delete Group</span>
                </button>
              </div>
            )}
          </div>

          {/* Group / Pool Devices Main Content Card Container */}
          <div
            className="rounded-xl shadow-3xs overflow-hidden flex flex-col transition-all"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            {/* Filter / Search Bar */}
            <div
              className="p-4 flex flex-wrap items-center justify-between gap-3 shrink-0"
              style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)' }}
            >
              <h3 className="font-sans text-xs font-bold m-0" style={{ color: 'var(--text-primary)' }}>
                Devices inside "{selectedGroup.name}"
              </h3>

              {/* Bulk assign bar */}
              {isSelectedUnassignedPool && selectedDeviceIds.size > 0 ? (
                <div className="flex items-center gap-3">
                  <span className="font-mono text-[11px] font-bold" style={{ color: 'var(--accent)' }}>
                    {selectedDeviceIds.size} selected
                  </span>
                  <div className="w-44">
                    <CustomSelect
                      value={bulkGroupTarget}
                      options={[
                        { value: '', label: 'Assign to Group...' },
                        ...groups.map(g => ({ value: g.name, label: g.name }))
                      ]}
                      onChange={val => setBulkGroupTarget(val)}
                      buttonClassName="h-7 text-[10px] px-2"
                    />
                  </div>
                  <button
                    type="button"
                    disabled={!bulkGroupTarget || bulkAssignLoading || !!bulkAssignProps.disabled}
                    onClick={() => handleBulkAssignGroup(bulkGroupTarget)}
                    className="h-7 px-3 rounded-lg text-[11px] font-bold bg-indigo-600 hover:bg-indigo-500 text-white transition-colors disabled:opacity-50 cursor-pointer flex items-center gap-1.5"
                    {...bulkAssignProps}
                  >
                    {bulkAssignLoading ? <RefreshCw size={11} className="animate-spin" /> : <Check size={11} />}
                    {bulkAssignLoading ? 'Assigning…' : 'Assign'}
                  </button>
                  <button
                    type="button"
                    onClick={() => setSelectedDeviceIds(new Set())}
                    className="h-7 px-2 rounded-lg text-[11px] font-semibold cursor-pointer hover:opacity-80"
                    style={{ color: 'var(--text-muted)' }}
                  >
                    Clear
                  </button>
                </div>
              ) : (
                <span className="text-xs" style={{ color: 'var(--text-muted)' }}>
                  Showing {currentGroupDevices.length} workstations
                </span>
              )}
            </div>

            {currentGroupDevices.length === 0 ? (
              <div className="p-12 text-center text-xs space-y-3" style={{ color: 'var(--text-muted)' }}>
                <Monitor size={36} className="mx-auto opacity-40 text-indigo-500" />
                <p className="font-semibold text-sm" style={{ color: 'var(--text-primary)' }}>No Devices in this {isSelectedUnassignedPool ? 'Pool' : 'Group'}</p>
                <p className="max-w-md mx-auto">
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
                    className="px-4 py-2 bg-indigo-600 text-white rounded-lg text-xs font-bold hover:bg-indigo-500 transition-colors inline-flex items-center gap-2 cursor-pointer shadow-2xs"
                  >
                    <Plus size={14} />
                    <span>Add First Device</span>
                  </button>
                )}
              </div>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-left border-collapse text-xs">
                  <thead>
                    <tr
                      className="font-mono text-[10px] font-bold uppercase select-none"
                      style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                    >
                      {isSelectedUnassignedPool && (
                        <th className="px-4 py-3 w-10">
                          <input
                            type="checkbox"
                            className="rounded border-slate-300 w-3.5 h-3.5 cursor-pointer"
                            checked={currentGroupDevices.length > 0 && currentGroupDevices.every(a => selectedDeviceIds.has(a.id))}
                            onChange={e => {
                              if (e.target.checked) {
                                setSelectedDeviceIds(new Set(currentGroupDevices.map(a => a.id)));
                              } else {
                                setSelectedDeviceIds(new Set());
                              }
                            }}
                          />
                        </th>
                      )}
                      <th className="px-4 py-3">Device / Hostname</th>
                      <th className="px-4 py-3">OS Type</th>
                      <th className="px-4 py-3">Serial Number</th>
                      <th className="px-4 py-3">Assigned User</th>
                      <th className="px-4 py-3">Status</th>
                      <th className="px-4 py-3 text-right">
                        {isSelectedUnassignedPool ? 'Assign to Group' : 'Actions'}
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)]">
                    {(isSelectedUnassignedPool ? paginatedPoolDevices : currentGroupDevices).map(asset => {
                      const isOnline = getOnlineStatus(asset.lastSeen) === 'Online';
                      return (
                        <tr key={asset.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                          {isSelectedUnassignedPool && (
                            <td className="px-4 py-3 w-10"
                              onClick={e => e.stopPropagation()}
                            >
                              <input
                                type="checkbox"
                                className="rounded border-slate-300 w-3.5 h-3.5 cursor-pointer"
                                checked={selectedDeviceIds.has(asset.id)}
                                onChange={e => {
                                  const next = new Set(selectedDeviceIds);
                                  if (e.target.checked) next.add(asset.id);
                                  else next.delete(asset.id);
                                  setSelectedDeviceIds(next);
                                }}
                              />
                            </td>
                          )}
                          <td className="px-4 py-3">
                            <button
                              type="button"
                              onClick={() => onSelectAssetAndTab(asset.id, 'hardware-details')}
                              className="font-bold text-xs text-[var(--text-primary)] hover:text-indigo-400 transition-colors text-left font-sans cursor-pointer"
                            >
                              {asset.hostname || asset.brandModel}
                            </button>
                          </td>
                          <td className="px-4 py-3 font-medium" style={{ color: 'var(--text-primary)' }}>
                            {getOsDisplay(asset).osType}
                          </td>
                          <td className="px-4 py-3 font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>
                            {asset.serial}
                          </td>
                          <td className="px-4 py-3" style={{ color: 'var(--text-primary)' }}>
                            {asset.assignedTo || 'Unassigned'}
                          </td>
                          <td className="px-4 py-3">
                            <span className={`inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold ${
                              isOnline 
                                ? 'bg-emerald-500/10 text-emerald-400 border border-emerald-500/20' 
                                : 'bg-slate-500/10 text-slate-400 border border-slate-500/20'
                            }`}>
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
                                    buttonClassName="h-7 text-[10px] px-2"
                                  />
                                </div>
                              ) : (
                                <span className="text-[11px] italic" style={{ color: 'var(--text-muted)' }}>No groups defined</span>
                              )
                            ) : (
                              <button
                                type="button"
                                onClick={() => handleRemoveDeviceFromGroup(asset.id)}
                                className="px-2.5 py-1 rounded text-[11px] font-semibold text-rose-400 hover:text-rose-300 hover:bg-rose-500/10 transition-colors cursor-pointer"
                              >
                                Remove from Group
                              </button>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}

            {/* Pagination Footer (Pool only) */}
            {isSelectedUnassignedPool && currentGroupDevices.length > 0 && (
              <div
                className="flex flex-col sm:flex-row items-center justify-between px-6 py-3.5 gap-4"
                style={{ backgroundColor: 'var(--bg-surface)', borderTop: '1px solid var(--border)' }}
              >
                <div className="flex items-center gap-2">
                  <span className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>Showing</span>
                  <div className="w-24">
                    <CustomSelect
                      value={String(poolPageSize)}
                      options={[
                        { value: '10', label: '10 / page' },
                        { value: '25', label: '25 / page' },
                        { value: '50', label: '50 / page' },
                        { value: '100', label: '100 / page' }
                      ]}
                      onChange={val => {
                        setPoolPageSize(Number(val));
                        setPoolPage(1);
                      }}
                    />
                  </div>
                  <span className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>of {currentGroupDevices.length} devices</span>
                </div>

                <div className="flex items-center gap-2">
                  <button
                    type="button"
                    disabled={poolPage === 1}
                    onClick={() => setPoolPage(prev => Math.max(1, prev - 1))}
                    className="p-1.5 rounded-lg border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] disabled:opacity-30 cursor-pointer transition-colors"
                  >
                    <ChevronLeft size={16} />
                  </button>
                  <span className="font-sans text-xs font-bold px-2" style={{ color: 'var(--text-primary)' }}>
                    Page {poolPage} of {totalPoolPages}
                  </span>
                  <button
                    type="button"
                    disabled={poolPage >= totalPoolPages}
                    onClick={() => setPoolPage(prev => Math.min(totalPoolPages, prev + 1))}
                    className="p-1.5 rounded-lg border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] disabled:opacity-30 cursor-pointer transition-colors"
                  >
                    <ChevronRight size={16} />
                  </button>
                </div>
              </div>
            )}
          </div>
        </div>
      ) : (
        /* ========================================================================= */
        /* LEVEL 1: ALL GROUPS OVERVIEW (INCLUDES UNASSIGNED DEVICES POOL ENTRY) */
        /* ========================================================================= */
        <div className="space-y-6">
          {/* Interactive Breadcrumb Trail Navigation matching Reference Screenshot */}
          <div className="flex items-center gap-2 text-xs font-semibold text-slate-500 pb-1 select-none">
            <button onClick={() => setSelectedGroup(null)} className="hover:underline transition-colors cursor-pointer text-sky-600 font-bold">
              Groups
            </button>
            <span className="text-slate-400 font-mono text-[11px]">\</span>
            <span className="text-slate-700 font-bold">All</span>
          </div>

          {/* Page Header Bar */}
          <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
            <div className="flex items-center gap-4">
              <div
                className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
                style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
              >
                <Layers size={24} className="text-indigo-500" />
              </div>
              <div>
                <div className="flex items-center gap-3 mb-1 flex-wrap">
                  <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                    Device Groups
                  </h2>
                  <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-indigo-500/10 text-indigo-400 border-indigo-500/20">
                    Organization Groups
                  </span>
                </div>
                <p className="font-sans text-xs m-0" style={{ color: 'var(--text-muted)' }}>
                  Organize workstations and servers into logical administrative groups across your organization.
                </p>
              </div>
            </div>

            <div className="flex items-center gap-3 shrink-0 flex-wrap">
              <button
                type="button"
                onClick={loadGroups}
                disabled={loading}
                className="h-9 px-3.5 flex items-center gap-2 border rounded-lg text-xs font-semibold transition-colors cursor-pointer active:scale-95 disabled:opacity-50"
                style={{ backgroundColor: 'var(--input-bg)', borderColor: 'var(--border)', color: 'var(--text-primary)' }}
              >
                <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
                <span>Refresh</span>
              </button>

              <button
                type="button"
                onClick={() => setIsCreateModalOpen(true)}
                className="h-9 px-4 flex items-center gap-2 bg-indigo-600 hover:bg-indigo-500 text-white font-sans text-xs font-bold rounded-lg transition-all shadow-2xs cursor-pointer active:scale-95"
                {...createGroupProps}
              >
                <Plus size={15} />
                <span>Create Device Group</span>
              </button>
            </div>
          </div>

          {/* UNASSIGNED DEVICES POOL CARD (OUTSIDE ABOVE MAIN GROUPS TABLE) */}
          {unassignedAssets.length > 0 && (
            <div
              className="rounded-xl shadow-3xs overflow-hidden flex flex-col transition-all cursor-pointer hover:border-amber-500/50"
              style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
              onClick={() => {
                setSelectedGroup({
                  id: UNASSIGNED_POOL_ID,
                  name: 'Unassigned Devices Pool',
                  description: 'Workstations not currently assigned to any device group.',
                  type: 'System Pool',
                  isUnassignedPool: true
                });
              }}
            >
              <div
                className="p-4 flex items-center justify-between gap-4"
                style={{ backgroundColor: 'var(--input-bg)' }}
              >
                <div className="flex items-center gap-3.5">
                  <div className="w-10 h-10 rounded-xl flex items-center justify-center bg-amber-500/10 border border-amber-500/20 shrink-0">
                    <FolderInput size={20} className="text-amber-500" />
                  </div>
                  <div>
                    <div className="flex items-center gap-2.5">
                      <h3 className="font-sans text-sm font-bold m-0 text-amber-500 hover:underline">
                        Unassigned Devices Pool
                      </h3>
                      <span className="px-2.5 py-0.5 rounded-full text-[10px] font-bold bg-amber-500/10 text-amber-500 border border-amber-500/20">
                        {unassignedAssets.length} {unassignedAssets.length === 1 ? 'Device' : 'Devices'}
                      </span>
                    </div>
                    <p className="font-sans text-xs m-0 mt-0.5" style={{ color: 'var(--text-muted)' }}>
                      Workstations not currently assigned to any device group. Click to view and manage unassigned devices.
                    </p>
                  </div>
                </div>

                <div className="flex items-center gap-2 shrink-0">
                  <span className="text-xs font-semibold text-amber-400 hover:text-amber-300">View Devices &rarr;</span>
                </div>
              </div>
            </div>
          )}

          {/* GROUPS MAIN CONTENT CARD CONTAINER */}
          <div
            className="rounded-xl shadow-3xs overflow-hidden flex flex-col transition-all"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            {/* Filter / Search Bar */}
            <div
              className="p-4 flex flex-wrap items-center justify-between gap-3 shrink-0"
              style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)' }}
            >
              <div className="relative flex-1 max-w-md">
                <Search size={14} className="absolute left-3 top-1/2 -translate-y-1/2 text-slate-400" />
                <input
                  type="text"
                  placeholder="Search by group name or description..."
                  value={searchQuery}
                  onChange={e => {
                    setSearchQuery(e.target.value);
                    setCurrentPage(1);
                  }}
                  className="w-full bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg py-1.5 pl-9 pr-3 text-xs outline-none focus:border-indigo-500 text-[var(--text-primary)]"
                />
              </div>

              <div className="flex items-center gap-4 text-xs font-semibold" style={{ color: 'var(--text-muted)' }}>
                <span>Total Groups: <strong style={{ color: 'var(--text-primary)' }}>{groups.length}</strong></span>
                <span>Grouped: <strong style={{ color: 'var(--text-primary)' }}>{totalGroupedCount}</strong></span>
                <span>Unassigned: <strong style={{ color: 'var(--text-primary)' }}>{unassignedAssets.length}</strong></span>
              </div>
            </div>

            {/* Table */}
            <div className="overflow-x-auto">
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr
                    className="font-mono text-[10px] font-bold uppercase select-none"
                    style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)', color: 'var(--text-muted)' }}
                  >
                    <th className="px-4 py-3 w-10">
                      <input
                        type="checkbox"
                        checked={isAllSelected}
                        onChange={e => handleSelectAll(e.target.checked)}
                        className="rounded border-[var(--border)] text-indigo-600 focus:ring-indigo-500 cursor-pointer"
                      />
                    </th>

                    {/* Name Header */}
                    <th
                      onClick={() => handleSort('name')}
                      className="px-4 py-3 cursor-pointer hover:bg-[var(--bg-hover)] transition-colors"
                    >
                      <div className="flex items-center gap-1.5">
                        <span>Name</span>
                        <span className="opacity-70">↕</span>
                      </div>
                    </th>

                    {/* Description Header */}
                    <th
                      onClick={() => handleSort('description')}
                      className="px-4 py-3 cursor-pointer hover:bg-[var(--bg-hover)] transition-colors"
                    >
                      <div className="flex items-center gap-1.5">
                        <Filter size={12} className="opacity-70 shrink-0" />
                        <span>Description</span>
                        <span className="opacity-70">↕</span>
                      </div>
                    </th>

                    {/* Devices Count Header */}
                    <th
                      onClick={() => handleSort('deviceCount')}
                      className="px-4 py-3 cursor-pointer hover:bg-[var(--bg-hover)] transition-colors"
                    >
                      <div className="flex items-center gap-1.5">
                        <Filter size={12} className="opacity-70 shrink-0" />
                        <span>Devices</span>
                        <span className="opacity-70">↕</span>
                      </div>
                    </th>

                    {/* Type Header */}
                    <th className="px-4 py-3">
                      <div className="flex items-center gap-1.5">
                        <Filter size={12} className="opacity-70 shrink-0" />
                        <span>Type</span>
                      </div>
                    </th>

                    <th className="px-4 py-3 text-right w-24">Actions</th>
                  </tr>
                </thead>

                <tbody className="divide-y divide-[var(--border)]">
                  {loading ? (
                    <tr>
                      <td colSpan={6} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                        <RefreshCw size={24} className="animate-spin mx-auto mb-2 text-indigo-500" />
                        Loading device groups...
                      </td>
                    </tr>
                  ) : paginatedGroups.length === 0 ? (
                    <tr>
                      <td colSpan={6} className="px-6 py-12 text-center" style={{ color: 'var(--text-muted)' }}>
                        No device groups found. Try adjusting your search query or create a new group.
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
                              checked={isRowSelected}
                              onChange={e => handleSelectRow(group.id, e.target.checked)}
                              className="rounded border-[var(--border)] text-indigo-600 focus:ring-indigo-500 cursor-pointer"
                            />
                          </td>

                          {/* Group Name Link */}
                          <td className="px-4 py-3 font-semibold">
                            <button
                              type="button"
                              onClick={() => setSelectedGroup(group)}
                              className={`font-sans text-xs font-bold flex items-center gap-2 hover:underline cursor-pointer text-left ${
                                isUnassignedPool ? 'text-amber-500 hover:text-amber-400' : 'text-indigo-400 hover:text-indigo-300'
                              }`}
                            >
                              {isUnassignedPool ? (
                                <FolderInput size={14} className="text-amber-500 shrink-0" />
                              ) : (
                                <Layers size={14} className="text-indigo-400 shrink-0" />
                              )}
                              <span>{group.name}</span>
                            </button>
                          </td>

                          {/* Description */}
                          <td className="px-4 py-3 font-sans text-xs max-w-md truncate" style={{ color: 'var(--text-muted)' }}>
                            {group.description || (
                              <span className="italic opacity-60">
                                {group.name === 'Unassigned' ? 'This is the default site for your Managed devices.' : 'Standard Organization Device Group'}
                              </span>
                            )}
                          </td>

                          {/* Devices Count */}
                          <td className="px-4 py-3 font-mono text-xs font-bold" style={{ color: 'var(--text-primary)' }}>
                            {memberDevices.length}
                          </td>

                          {/* Type */}
                          <td className="px-4 py-3">
                            <span className={`inline-flex items-center px-2 py-0.5 rounded text-[10px] font-semibold border ${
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
                                  className="p-1 rounded hover:bg-indigo-500/10 text-indigo-400 transition-colors cursor-pointer"
                                  title="Add Device"
                                >
                                  <Plus size={14} />
                                </button>

                                <button
                                  type="button"
                                  onClick={() => setDeleteTarget(group)}
                                  className="p-1 rounded hover:bg-rose-500/10 text-slate-400 hover:text-rose-500 transition-colors cursor-pointer"
                                  title="Delete Group"
                                >
                                  <Trash2 size={14} />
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

            {/* Pagination Controls Footer */}
            <div
              className="flex flex-col sm:flex-row items-center justify-between px-6 py-3.5 gap-4"
              style={{ backgroundColor: 'var(--bg-surface)', borderTop: '1px solid var(--border)' }}
            >
              <div className="flex items-center gap-2">
                <span className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>Showing</span>
                <div className="w-24">
                  <CustomSelect
                    value={String(pageSize)}
                    options={[
                      { value: '10', label: '10 / page' },
                      { value: '25', label: '25 / page' },
                      { value: '50', label: '50 / page' },
                      { value: '100', label: '100 / page' }
                    ]}
                    onChange={val => {
                      setPageSize(Number(val));
                      setCurrentPage(1);
                    }}
                  />
                </div>
                <span className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>of {filteredAndSortedGroups.length} groups</span>
              </div>

              <div className="flex items-center gap-2">
                <button
                  type="button"
                  disabled={currentPage === 1}
                  onClick={() => setCurrentPage(prev => Math.max(1, prev - 1))}
                  className="p-1.5 rounded-lg border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] disabled:opacity-30 cursor-pointer transition-colors"
                >
                  <ChevronLeft size={16} />
                </button>
                <span className="font-sans text-xs font-bold px-2" style={{ color: 'var(--text-primary)' }}>
                  Page {currentPage} of {totalPages}
                </span>
                <button
                  type="button"
                  disabled={currentPage >= totalPages}
                  onClick={() => setCurrentPage(prev => Math.min(totalPages, prev + 1))}
                  className="p-1.5 rounded-lg border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] disabled:opacity-30 cursor-pointer transition-colors"
                >
                  <ChevronRight size={16} />
                </button>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* CREATE GROUP MODAL */}
      {isCreateModalOpen && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4 animate-in fade-in">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-2xl p-6 w-full max-w-md shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-[var(--border)] pb-3">
              <div className="flex items-center gap-2">
                <Layers size={18} className="text-indigo-500" />
                <h3 className="font-sans text-base font-bold text-[var(--text-primary)] m-0">Create Device Group</h3>
              </div>
              <button onClick={() => setIsCreateModalOpen(false)} className="text-[var(--text-muted)] hover:text-[var(--text-primary)]">
                <X size={18} />
              </button>
            </div>

            <form onSubmit={handleCreateGroup} className="space-y-4">
              <div className="space-y-1.5">
                <label className="block text-xs font-semibold text-[var(--text-muted)]">Group Name</label>
                <input
                  type="text"
                  required
                  placeholder="e.g. HQ Workstations, Servers, Sales"
                  value={newGroupName}
                  onChange={e => setNewGroupName(e.target.value)}
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-xl px-3.5 py-2.5 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--input-focus-border)] transition-colors"
                />
              </div>

              <div className="space-y-1.5">
                <label className="block text-xs font-semibold text-[var(--text-muted)]">Description (Optional)</label>
                <input
                  type="text"
                  placeholder="e.g. Primary site for managed workstations"
                  value={newGroupDesc}
                  onChange={e => setNewGroupDesc(e.target.value)}
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-xl px-3.5 py-2.5 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--input-focus-border)] transition-colors"
                />
              </div>

              <div className="flex justify-end gap-2 pt-2">
                <button
                  type="button"
                  onClick={() => setIsCreateModalOpen(false)}
                  className="px-4 py-2 rounded-xl text-xs font-semibold border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)]"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={isCreating}
                  className="px-5 py-2 rounded-xl text-xs font-bold bg-indigo-600 text-white hover:bg-indigo-500 transition-colors disabled:opacity-50"
                >
                  {isCreating ? 'Creating...' : 'Create Group'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* ASSIGN DEVICE MODAL */}
      {assignModalTargetGroup && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4 animate-in fade-in">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-2xl p-6 w-full max-w-md shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-[var(--border)] pb-3">
              <div className="flex items-center gap-2">
                <Plus size={18} className="text-indigo-500" />
                <h3 className="font-sans text-base font-bold text-[var(--text-primary)] m-0">
                  Add Device to "{assignModalTargetGroup.name}"
                </h3>
              </div>
              <button onClick={() => setAssignModalTargetGroup(null)} className="text-[var(--text-muted)] hover:text-[var(--text-primary)]">
                <X size={18} />
              </button>
            </div>

            <div className="space-y-3">
              <label className="block text-xs font-semibold text-[var(--text-muted)]">Select Device to Assign</label>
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
                className="px-4 py-2 rounded-xl text-xs font-semibold border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)]"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleAssignDeviceToGroup}
                disabled={!selectedAssetIdToAssign}
                className="px-5 py-2 rounded-xl text-xs font-bold bg-indigo-600 text-white hover:bg-indigo-500 transition-colors disabled:opacity-50"
              >
                Assign Device
              </button>
            </div>
          </div>
        </div>
      )}

      {/* DELETE CONFIRM MODAL */}
      {deleteTarget && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4 animate-in fade-in">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-2xl p-6 w-full max-w-sm shadow-2xl space-y-4">
            <div className="flex items-center gap-3 text-rose-500">
              <ShieldAlert size={24} />
              <h3 className="font-sans text-base font-bold text-[var(--text-primary)] m-0">Delete Device Group</h3>
            </div>

            <p className="text-xs text-[var(--text-muted)] leading-relaxed m-0">
              Are you sure you want to delete <strong className="text-[var(--text-primary)]">"{deleteTarget.name}"</strong>? Devices in this group will become unassigned.
            </p>

            <div className="flex justify-end gap-2 pt-2">
              <button
                type="button"
                onClick={() => setDeleteTarget(null)}
                className="px-4 py-2 rounded-xl text-xs font-semibold border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)]"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleDeleteGroup}
                disabled={isDeleting}
                className="px-5 py-2 rounded-xl text-xs font-bold bg-rose-600 text-white hover:bg-rose-500 transition-colors disabled:opacity-50"
              >
                {isDeleting ? 'Deleting...' : 'Delete Group'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}



