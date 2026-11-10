/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
 
/* eslint-disable @typescript-eslint/no-unused-vars */
 
 
 
 

/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useEffect } from 'react';
import {
  History,
  X,
  Search,
  Plus,
  Package,
  Wrench,
  ShieldCheck,
  Trash2,
  Download,
  Terminal,
  Clock,
  User,
  CheckCircle2,
  AlertTriangle,
  RefreshCw,
  FileText
} from 'lucide-react';
import { Asset, MaintenanceLog } from '../types';
import { api } from '../lib/api';

interface SystemChangeLogsModalProps {
  isOpen: boolean;
  onClose: () => void;
  asset: Asset;
  logs: MaintenanceLog[];
  onAddMaintenanceLog: (log: Omit<MaintenanceLog, 'id'>) => void;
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

export default function SystemChangeLogsModal({
  isOpen,
  onClose,
  asset,
  logs,
  onAddMaintenanceLog
}: SystemChangeLogsModalProps) {
  const [activities, setActivities] = useState<ActivityItem[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [searchQuery, setSearchQuery] = useState<string>('');
  const [filterType, setFilterType] = useState<string>('all'); // all, software, maintenance, system

  // State for manual change log entry form
  const [isAddFormOpen, setIsAddFormOpen] = useState<boolean>(false);
  const [actionPerformed, setActionPerformed] = useState<string>('');
  const [technicianName, setTechnicianName] = useState<string>('IT Admin');
  const [notes, setNotes] = useState<string>('');

  const fetchSystemActivities = async () => {
    try {
      setLoading(true);
      const data = await api.getActivities();
      if (Array.isArray(data)) {
        setActivities(data);
      }
    } catch (err) {
      console.error('Failed to fetch system activities for change logs', err);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (isOpen) {
      fetchSystemActivities();
    }
  }, [isOpen, asset.id]);

  if (!isOpen) return null;

  // Filter maintenance logs for this asset
  const assetMaintenanceLogs = logs.filter(l => l.assetId === asset.id);

  // Filter global activities relevant to this device or general system changes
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
      category: 'maintenance',
      title: log.actionPerformed,
      description: log.notes ? `Note: ${log.notes}` : `Performed maintenance action`,
      user: log.technicianName || 'Technician',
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
        category: isSoftware ? 'software' : 'system',
        title: act.text || 'System Activity',
        description: act.entityName ? `Target: ${act.entityName}` : 'Endpoint configuration change',
        user: 'System Admin',
        date: act.timeAgo || act.timestamp || 'Recent',
        status: act.statusLabel || 'Logged',
        rawDate: act.timestamp ? new Date(act.timestamp).getTime() : 0
      };
    })
  ];

  // If no specific activities found for this exact ID, construct baseline audit log items from asset metadata
  if (combinedEvents.length === 0) {
    if (asset.lastSync) {
      combinedEvents.push({
        id: 'init-sync',
        type: 'system',
        category: 'system',
        title: 'Agent Telemetry Sync Registered',
        description: `Endpoint ${asset.brandModel} reported active agent heartbeat and system specs.`,
        user: 'Zepwire Agent',
        date: asset.lastSync,
        status: 'Active',
        rawDate: new Date().getTime()
      });
    }
    combinedEvents.push({
      id: 'init-provision',
      type: 'maintenance',
      category: 'maintenance',
      title: 'Workstation Enrolled in Inventory',
      description: `Asset registered with OS ${asset.os || 'Windows'}, ${asset.ram || '8GB RAM'}, assigned to ${asset.assignedTo || 'Unassigned'}.`,
      user: 'IT Administration',
      date: asset.purchaseDate || 'Enrollment',
      status: 'Provisioned',
      rawDate: 0
    });
  }

  // Sort descending by date
  combinedEvents.sort((a, b) => b.rawDate - a.rawDate);

  // Apply filters
  const filteredEvents = combinedEvents.filter(event => {
    // Type filter
    if (filterType === 'software' && event.category !== 'software') return false;
    if (filterType === 'maintenance' && event.category !== 'maintenance') return false;
    if (filterType === 'system' && event.category !== 'system') return false;

    // Search query filter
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
      text: `Change log added for ${asset.brandModel}: ${actionPerformed.trim()}`,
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
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/70 backdrop-blur-xs animate-in fade-in duration-200">
      <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-2xl w-full max-w-3xl max-h-[85vh] flex flex-col overflow-hidden text-[var(--text-primary)]">
        
        {/* Modal Header */}
        <div className="px-6 py-4 bg-[var(--bg-card)] border-b border-[var(--border)] flex items-center justify-between gap-4">
          <div className="flex items-center gap-3">
            <div className="p-2 rounded-lg bg-amber-500/10 text-amber-500 border border-amber-500/20">
              <History size={20} />
            </div>
            <div>
              <div className="flex items-center gap-2">
                <h2 className="font-bold text-base tracking-tight m-0">System Change Logs</h2>
                <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-sky-500/10 text-sky-500 border border-sky-500/20">
                  {filteredEvents.length} Events
                </span>
              </div>
              <p className="text-xs text-[var(--text-muted)] mt-0.5 m-0 font-mono">
                {asset.serial || asset.id}
              </p>
            </div>
          </div>

          <button
            onClick={onClose}
            className="p-1.5 rounded-lg text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
          >
            <X size={18} />
          </button>
        </div>

        {/* Modal Action Toolbar & Filters */}
        <div className="p-4 bg-[var(--bg-surface)] border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3">
          {/* Category Tabs */}
          <div className="flex items-center gap-1.5 bg-[var(--input-bg)] p-1 rounded-lg border border-[var(--border)] text-xs">
            <button
              onClick={() => setFilterType('all')}
              className={`px-3 py-1 rounded-md font-semibold transition-all cursor-pointer ${
                filterType === 'all'
                  ? 'bg-sky-600 text-white shadow-2xs'
                  : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
              }`}
            >
              All Logs
            </button>
            <button
              onClick={() => setFilterType('software')}
              className={`px-3 py-1 rounded-md font-semibold transition-all cursor-pointer ${
                filterType === 'software'
                  ? 'bg-sky-600 text-white shadow-2xs'
                  : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
              }`}
            >
              Software &amp; Apps
            </button>
            <button
              onClick={() => setFilterType('maintenance')}
              className={`px-3 py-1 rounded-md font-semibold transition-all cursor-pointer ${
                filterType === 'maintenance'
                  ? 'bg-sky-600 text-white shadow-2xs'
                  : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
              }`}
            >
              Maintenance
            </button>
          </div>

          <div className="flex items-center gap-2">
            {/* Search Input */}
            <div className="relative w-48 sm:w-56">
              <Search size={14} className="absolute left-2.5 top-2.5 text-[var(--text-muted)]" />
              <input
                type="text"
                value={searchQuery}
                onChange={e => setSearchQuery(e.target.value)}
                placeholder="Search log history..."
                className="w-full bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg pl-8 pr-3 py-1.5 text-xs outline-none focus:border-sky-500 transition-colors"
              />
            </div>

            <button
              onClick={() => setIsAddFormOpen(!isAddFormOpen)}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-emerald-600 text-white hover:bg-emerald-500 cursor-pointer transition-all shadow-2xs shrink-0"
            >
              <Plus size={14} />
              <span>Record Change</span>
            </button>
          </div>
        </div>

        {/* Add Manual Change Entry Drawer Form */}
        {isAddFormOpen && (
          <form onSubmit={handleAddSubmit} className="p-4 bg-[var(--bg-card)] border-b border-[var(--border)] space-y-3 animate-in slide-in-from-top-2 duration-200">
            <div className="flex items-center justify-between">
              <h4 className="text-xs font-bold uppercase tracking-wider text-[var(--sidebar-active-ind)] m-0">Record Manual System Change</h4>
              <button
                type="button"
                onClick={() => setIsAddFormOpen(false)}
                className="text-xs text-[var(--text-muted)] hover:underline cursor-pointer"
              >
                Cancel
              </button>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div className="space-y-1">
                <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase">Action Performed</label>
                <input
                  type="text"
                  required
                  value={actionPerformed}
                  onChange={e => setActionPerformed(e.target.value)}
                  placeholder="e.g. Installed Docker Desktop, Upgraded RAM, Uninstalled legacy software"
                  className="w-full bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded px-3 py-1.5 text-xs outline-none focus:border-sky-500"
                />
              </div>

              <div className="space-y-1">
                <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase">Technician / Operator</label>
                <input
                  type="text"
                  value={technicianName}
                  onChange={e => setTechnicianName(e.target.value)}
                  placeholder="e.g. IT Administrator"
                  className="w-full bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded px-3 py-1.5 text-xs outline-none focus:border-sky-500"
                />
              </div>
            </div>

            <div className="space-y-1">
              <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase">Notes / Configuration Details</label>
              <textarea
                rows={2}
                value={notes}
                onChange={e => setNotes(e.target.value)}
                placeholder="Optional notes, software version, or reason for change..."
                className="w-full bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded px-3 py-1.5 text-xs outline-none focus:border-sky-500 resize-none"
              />
            </div>

            <div className="flex justify-end">
              <button
                type="submit"
                className="px-4 py-1.5 rounded-lg text-xs font-bold bg-emerald-600 text-white hover:bg-emerald-500 cursor-pointer shadow-2xs transition-colors"
              >
                Save Change Event
              </button>
            </div>
          </form>
        )}

        {/* Change Logs List */}
        <div className="flex-1 overflow-y-auto p-4 space-y-3 min-h-[300px]">
          {loading ? (
            <div className="py-16 flex flex-col items-center justify-center gap-3 text-[var(--text-muted)]">
              <RefreshCw size={24} className="animate-spin text-sky-500" />
              <span className="text-xs font-medium">Loading system change logs...</span>
            </div>
          ) : filteredEvents.length === 0 ? (
            <div className="py-16 flex flex-col items-center justify-center gap-2 text-[var(--text-muted)]">
              <FileText size={32} className="opacity-40" />
              <span className="text-sm font-semibold">No change log events found</span>
              <span className="text-xs opacity-75">No recorded software changes or maintenance history match your filters.</span>
            </div>
          ) : (
            filteredEvents.map(event => (
              <div
                key={event.id}
                className="p-3.5 bg-[var(--bg-card)] border border-[var(--border)] rounded-xl hover:border-sky-500/40 transition-all flex flex-col sm:flex-row justify-between items-start sm:items-center gap-3"
              >
                <div className="space-y-1">
                  <div className="flex items-center gap-2.5 flex-wrap">
                    <span className="font-bold text-xs text-[var(--text-primary)]">{event.title}</span>
                    {getEventBadge(event)}
                  </div>
                  <p className="text-xs text-[var(--text-muted)] m-0">{event.description}</p>
                </div>

                <div className="flex items-center gap-4 text-[11px] font-mono text-[var(--text-muted)] shrink-0 self-end sm:self-center">
                  <div className="flex items-center gap-1">
                    <User size={12} className="text-slate-400" />
                    <span>{event.user}</span>
                  </div>
                  <div className="flex items-center gap-1">
                    <Clock size={12} className="text-slate-400" />
                    <span>{event.date}</span>
                  </div>
                </div>
              </div>
            ))
          )}
        </div>

        {/* Modal Footer */}
        <div className="px-6 py-3 bg-[var(--bg-card)] border-t border-[var(--border)] text-xs text-[var(--text-muted)] font-mono flex justify-between items-center">
          <span>Tracking system software &amp; hardware maintenance events</span>
          <button
            onClick={onClose}
            className="px-4 py-1.5 rounded-lg font-semibold bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
          >
            Close
          </button>
        </div>
      </div>
    </div>
  );
}


