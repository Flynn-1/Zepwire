/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */





/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useEffect } from 'react';
import {
  History,
  Search,
  Plus,
  Trash2,
  CheckCircle2,
  Wrench,
  RefreshCw,
  FileText,
  User,
  Clock,
  RotateCw,
  ShieldAlert,
  ChevronLeft,
  ChevronRight,
  ArrowUpRight,
  ShieldCheck
} from 'lucide-react';
import CustomSelect from './CustomSelect';
import { Asset, MaintenanceLog } from '../types';
import { api } from '../lib/api';

interface SystemChangeLogsViewProps {
  asset: Asset;
  logs: MaintenanceLog[];
  onAddMaintenanceLog: (log: Omit<MaintenanceLog, 'id'>) => void;
  onBack?: () => void;
}

interface ActivityItem {
  id?: string;
  type?: string;
  text?: string;
  entityName?: string;
  statusLabel?: string;
  timeAgo?: string;
  timestamp?: string;
}

export default function SystemChangeLogsView({
  asset,
  logs,
  onAddMaintenanceLog,
  onBack
}: SystemChangeLogsViewProps) {
  const [activities, setActivities] = useState<ActivityItem[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  const [searchQuery, setSearchQuery] = useState<string>('');
  const [filterCategory, setFilterCategory] = useState<string>('All'); // All, Software, Maintenance

  // Pagination
  const [currentPage, setCurrentPage] = useState<number>(1);
  const itemsPerPage = 25;

  // Form State
  const [isAddFormOpen, setIsAddFormOpen] = useState<boolean>(false);
  const [actionPerformed, setActionPerformed] = useState<string>('');
  const [technicianName, setTechnicianName] = useState<string>('IT Admin');
  const [notes, setNotes] = useState<string>('');

  const fetchSystemActivities = async () => {
    try {
      setLoading(true);
      setError(null);
      const data = await api.getActivities();
      if (Array.isArray(data)) {
        setActivities(data);
      }
    } catch (err: any) {
      console.error('Failed to fetch system activities for change logs', err);
      setError({ message: err.message || 'Failed to fetch change logs from server.', type: 'generic' });
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    setCurrentPage(1);
    if (asset?.id) {
      fetchSystemActivities();
    }
  }, [asset?.id]);

  if (!asset) {
    return (
      <div className="p-8 text-center" style={{ color: 'var(--text-muted)' }}>
        Loading device details...
      </div>
    );
  }

  // Filter maintenance logs for this asset
  const assetMaintenanceLogs = (logs || []).filter(l => l.assetId === asset.id);

  // Filter global activities relevant to this device
  const assetActivities = activities.filter(a => {
    if (!a.text && !a.entityName) return false;
    const textLower = (a.text || '').toLowerCase();
    const entityLower = (a.entityName || '').toLowerCase();
    const assetModelLower = (asset.brandModel || '').toLowerCase();
    const assetIdLower = (asset.id || '').toLowerCase();

    return (
      entityLower === assetModelLower ||
      entityLower === assetIdLower ||
      textLower.includes(assetModelLower) ||
      textLower.includes(assetIdLower)
    );
  });

  // Synthesize combined timeline events
  const combinedEvents = [
    ...assetMaintenanceLogs.map(log => ({
      id: `maint-${log.id}`,
      type: 'maintenance',
      category: 'Maintenance',
      title: log.actionPerformed || log.serviceType || 'Maintenance Action',
      description: log.notes ? `Note: ${log.notes}` : `Performed maintenance action`,
      user: log.technicianName || log.technician || 'Technician',
      date: log.date || new Date().toISOString().split('T')[0],
      status: 'Completed',
      rawDate: log.date ? new Date(log.date).getTime() : 0
    })),
    ...assetActivities.map((act, index) => {
      const isSoftware = (act.text || '').toLowerCase().includes('install') ||
        (act.text || '').toLowerCase().includes('uninstall') ||
        (act.text || '').toLowerCase().includes('app') ||
        (act.text || '').toLowerCase().includes('package') ||
        (act.text || '').toLowerCase().includes('winget');
      return {
        id: `act-${act.id || index}`,
        type: act.type || (isSoftware ? 'software' : 'system'),
        category: isSoftware ? 'Software' : 'System',
        title: act.text || 'System Activity',
        description: '',
        user: 'System Admin',
        date: act.timeAgo || act.timestamp || 'Recent',
        status: act.statusLabel || 'Logged',
        rawDate: act.timestamp ? new Date(act.timestamp).getTime() : 0
      };
    })
  ];

  // Baseline audit logs if empty
  if (combinedEvents.length === 0) {
    if (asset.lastSync) {
      combinedEvents.push({
        id: 'init-sync',
        type: 'system',
        category: 'System',
        title: 'Agent Telemetry Sync Registered',
        description: `Endpoint ${asset.brandModel || asset.id} reported active agent heartbeat.`,
        user: 'Zepwire Agent',
        date: asset.lastSync,
        status: 'Active',
        rawDate: new Date().getTime()
      });
    }
    combinedEvents.push({
      id: 'init-provision',
      type: 'maintenance',
      category: 'Maintenance',
      title: 'Workstation Enrolled in Inventory',
      description: `Asset registered with OS ${asset.os || 'N/A'}, ${asset.ram || 'N/A'}, assigned to ${asset.assignedTo || 'Unassigned'}.`,
      user: 'System Administration',
      date: asset.purchaseDate || 'Enrollment',
      status: 'Provisioned',
      rawDate: 0
    });
  }

  // Sort descending by date
  combinedEvents.sort((a, b) => b.rawDate - a.rawDate);

  // Apply filters
  const filteredEvents = combinedEvents.filter(event => {
    if (filterCategory === 'Software' && event.category !== 'Software') return false;
    if (filterCategory === 'Maintenance' && event.category !== 'Maintenance') return false;

    if (searchQuery.trim()) {
      const q = searchQuery.toLowerCase();
      return (
        event.title.toLowerCase().includes(q) ||
        event.description.toLowerCase().includes(q) ||
        event.user.toLowerCase().includes(q) ||
        event.status.toLowerCase().includes(q)
      );
    }
    return true;
  });

  // Pagination Math
  const totalItems = filteredEvents.length;
  const totalPages = Math.ceil(totalItems / itemsPerPage) || 1;
  const startIndex = (currentPage - 1) * itemsPerPage;
  const endIndex = Math.min(startIndex + itemsPerPage, totalItems);
  const paginatedEvents = filteredEvents.slice(startIndex, endIndex);

  const handleAddSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (!actionPerformed.trim()) return;

    onAddMaintenanceLog({
      assetId: asset.id,
      date: new Date().toISOString().split('T')[0],
      serviceType: actionPerformed.trim(),
      technician: technicianName.trim() || 'IT Admin',
      technicianName: technicianName.trim() || 'IT Admin',
      actionPerformed: actionPerformed.trim(),
      cost: '$0',
      notes: notes.trim()
    });

    api.addActivity({
      type: 'maintenance',
      text: `Change log added for ${asset.brandModel || asset.id}: ${actionPerformed.trim()}`,
      entityName: asset.brandModel || asset.id,
      statusLabel: 'Logged'
    });

    setActionPerformed('');
    setNotes('');
    setIsAddFormOpen(false);
    fetchSystemActivities();
  };

  const getEventBadge = (event: typeof combinedEvents[0]) => {
    const textLower = event.title.toLowerCase();
    if (textLower.includes('uninstall') || textLower.includes('removed') || textLower.includes('deleted')) {
      return (
        <span className="px-2 py-0.5 rounded text-[10px] font-bold bg-rose-500/10 text-rose-500 border border-rose-500/20 flex items-center gap-1 shrink-0">
          <Trash2 size={11} />
          <span>Removed</span>
        </span>
      );
    }
    if (textLower.includes('install') || textLower.includes('added') || textLower.includes('provisioned')) {
      return (
        <span className="px-2 py-0.5 rounded text-[10px] font-bold bg-emerald-500/10 text-emerald-500 border border-emerald-500/20 flex items-center gap-1 shrink-0">
          <CheckCircle2 size={11} />
          <span>Installed</span>
        </span>
      );
    }
    if (textLower.includes('upgrade') || textLower.includes('update') || textLower.includes('patch')) {
      return (
        <span className="px-2 py-0.5 rounded text-[10px] font-bold bg-sky-500/10 text-sky-500 border border-sky-500/20 flex items-center gap-1 shrink-0">
          <RefreshCw size={11} />
          <span>Upgraded</span>
        </span>
      );
    }
    return (
      <span className="px-2 py-0.5 rounded text-[10px] font-bold bg-amber-500/10 text-amber-500 border border-amber-500/20 flex items-center gap-1 shrink-0">
        <Wrench size={11} />
        <span>{event.status || 'Changed'}</span>
      </span>
    );
  };

  return (
    <div className="w-full space-y-6" style={{ color: 'var(--text-primary)' }}>

      {/* Interactive Breadcrumb Trail Navigation */}
      {onBack && (
        <div className="flex items-center gap-2 text-xs font-semibold text-slate-500 pb-1 select-none">
          <button
            onClick={onBack}
            className="hover:underline transition-colors cursor-pointer text-sky-600 font-bold"
            title="Open Device Groups Tab"
          >
            Group
          </button>
          <span className="text-slate-400 font-mono text-[11px]">\</span>
          <button
            onClick={onBack}
            className="hover:underline transition-colors cursor-pointer text-sky-600 font-bold"
            title={`Open group view for: ${asset.group || asset.department || 'Unassigned'}`}
          >
            {asset.group || asset.department || 'Unassigned'}
          </button>
          <span className="text-slate-400 font-mono text-[11px]">\</span>
          <button onClick={onBack} className="hover:underline transition-colors cursor-pointer text-slate-700 dark:text-slate-200 font-bold">
            {asset.hostname || asset.brandModel || asset.id}
          </button>
          <span className="text-slate-400 font-mono text-[11px]">\</span>
          <span className="text-sky-600 font-bold">Change Logs</span>
        </div>
      )}

      {/* Page Header */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <History size={24} className="text-amber-500" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                System Change Logs
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-amber-500/10 text-amber-500 border-amber-500/20">
                Audit History
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {asset.serial || asset.id} • System Audit Logs
            </p>
          </div>
        </div>
      </div>

      {/* Main Content Card Container */}
      <div
        className="rounded-xl shadow-3xs overflow-hidden flex flex-col transition-all"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
      >

        {/* Filter & Action Toolbar */}
        <div
          className="p-4 flex flex-wrap items-center justify-between gap-3 shrink-0"
          style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)' }}
        >
          <div className="flex items-center gap-2 flex-1 min-w-[240px]">
            <div className="relative flex-1">
              <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2" style={{ color: 'var(--text-muted)' }} />
              <input
                type="text"
                placeholder="Search by log title, description, technician..."
                className="w-full rounded-lg pl-8 pr-3 py-1.5 text-xs outline-none transition-colors"
                style={{
                  backgroundColor: 'var(--bg-surface)',
                  border: '1px solid var(--border)',
                  color: 'var(--text-primary)'
                }}
                value={searchQuery}
                onChange={e => {
                  setSearchQuery(e.target.value);
                  setCurrentPage(1);
                }}
              />
            </div>

            <button
              onClick={() => fetchSystemActivities()}
              disabled={loading}
              className="p-2 rounded-lg transition-colors disabled:opacity-50 cursor-pointer"
              style={{ color: 'var(--text-muted)' }}
              title="Reload System Logs"
            >
              <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
            </button>
          </div>

          <div className="flex items-center gap-2 min-w-[170px]">
            <CustomSelect
              value={filterCategory}
              options={[
                { value: 'All', label: 'Category: All' },
                { value: 'Software', label: 'Software & Apps' },
                { value: 'Hardware', label: 'Hardware Maintenance' },
                { value: 'Diagnostics', label: 'Diagnostics & Services' }
              ]}
              onChange={val => {
                setFilterCategory(val);
                setCurrentPage(1);
              }}
            />
          </div>
        </div>

        {/* Content Body */}
        <div className="overflow-x-auto min-h-[350px]" style={{ backgroundColor: 'var(--bg-surface)' }}>
          {loading ? (
            <div className="py-20 flex flex-col items-center justify-center gap-3" style={{ color: 'var(--text-muted)' }}>
              <RotateCw size={28} className="animate-spin text-sky-500" />
              <span className="text-xs font-semibold">Querying system change logs...</span>
            </div>
          ) : error ? (
            <div className="py-16 flex flex-col items-center justify-center gap-3 px-8 text-center">
              <ShieldAlert size={38} className="text-amber-500" />
              <div>
                <p className="text-xs font-bold mb-1" style={{ color: 'var(--text-primary)' }}>Error Loading Change Logs</p>
                <p className="text-xs max-w-md" style={{ color: 'var(--text-muted)' }}>{error.message}</p>
              </div>
              <button
                onClick={() => fetchSystemActivities()}
                className="mt-2 px-4 py-1.5 text-xs font-semibold rounded-lg transition-colors cursor-pointer"
                style={{
                  backgroundColor: 'var(--text-primary)',
                  color: 'var(--bg-surface)'
                }}
              >
                Retry
              </button>
            </div>
          ) : paginatedEvents.length === 0 ? (
            <div className="py-20 flex flex-col items-center justify-center gap-2" style={{ color: 'var(--text-muted)' }}>
              <FileText size={36} className="opacity-40" />
              <span className="text-sm font-semibold">No change logs found</span>
              <span className="text-xs opacity-75">No system software or maintenance events match current filters.</span>
            </div>
          ) : (
            <div className="p-4 space-y-3">
              {paginatedEvents.map(event => (
                <div
                  key={event.id}
                  className="p-4 rounded-xl transition-all flex flex-col sm:flex-row justify-between items-start sm:items-center gap-3 shadow-2xs hover:bg-[var(--bg-hover)]"
                  style={{
                    backgroundColor: 'var(--input-bg)',
                    border: '1px solid var(--border)'
                  }}
                >
                  <div className="space-y-1">
                    <div className="flex items-center gap-2.5 flex-wrap">
                      <span className="font-bold text-xs" style={{ color: 'var(--text-primary)' }}>{event.title}</span>
                      {getEventBadge(event)}
                    </div>
                    {event.description && !event.description.startsWith('Target:') && (
                      <p className="text-xs m-0" style={{ color: 'var(--text-muted)' }}>{event.description}</p>
                    )}
                  </div>

                  <div className="flex items-center gap-4 text-[11px] font-mono shrink-0 self-end sm:self-center" style={{ color: 'var(--text-muted)' }}>
                    <div className="flex items-center gap-1">
                      <User size={12} className="opacity-60" />
                      <span>{event.user}</span>
                    </div>
                    <div className="flex items-center gap-1">
                      <Clock size={12} className="opacity-60" />
                      <span>{event.date}</span>
                    </div>
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>

        {/* Card Footer with Item Count & Pagination */}
        <div
          className="p-4 flex flex-col sm:flex-row justify-between items-center gap-3 text-xs font-mono"
          style={{
            backgroundColor: 'var(--input-bg)',
            borderTop: '1px solid var(--border)',
            color: 'var(--text-muted)'
          }}
        >
          <div>
            Showing <span className="font-bold" style={{ color: 'var(--text-primary)' }}>{totalItems > 0 ? startIndex + 1 : 0}</span> to <span className="font-bold" style={{ color: 'var(--text-primary)' }}>{endIndex}</span> of <span className="font-bold" style={{ color: 'var(--text-primary)' }}>{totalItems}</span> logs (90-day retention policy)
          </div>

          <div className="flex items-center gap-2">
            <button
              onClick={() => setCurrentPage(prev => Math.max(prev - 1, 1))}
              disabled={currentPage === 1 || loading}
              className="p-1 rounded disabled:opacity-40 transition-colors cursor-pointer hover:bg-[var(--bg-hover)]"
            >
              <ChevronLeft size={15} />
            </button>
            <span>
              Page <strong style={{ color: 'var(--text-primary)' }}>{currentPage}</strong> of {totalPages}
            </span>
            <button
              onClick={() => setCurrentPage(prev => Math.min(prev + 1, totalPages))}
              disabled={currentPage === totalPages || loading}
              className="p-1 rounded disabled:opacity-40 transition-colors cursor-pointer hover:bg-[var(--bg-hover)]"
            >
              <ChevronRight size={15} />
            </button>
          </div>
        </div>

      </div>
    </div>
  );
}



