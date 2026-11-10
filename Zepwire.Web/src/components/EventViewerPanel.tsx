/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */

import React, { useState, useEffect, useRef, useCallback } from 'react';
import { 
  Search, 
  RotateCw, 
  Loader2, 
  ChevronLeft, 
  ShieldAlert, 
  FileText, 
  AlertTriangle,
  AlertOctagon,
  AlertCircle,
  Info,
  X,
  Trash2,
  Copy,
  Check,
  Filter,
  Layers,
  ChevronDown
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface EventLogItem {
  id: number;
  eventId: number;
  level: string;
  provider: string;
  time: string;
  message: string;
  task?: string;
  machine?: string;
}

interface EventViewerPanelProps {
  deviceId: string;
  deviceOS: string;
  deviceName: string;
  deviceGroup?: string;
  onClose: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

const CHANNELS = [
  { value: 'System', label: 'System' },
  { value: 'Application', label: 'Application' },
  { value: 'Security', label: 'Security' },
  { value: 'Setup', label: 'Setup' }
];

const LEVELS = [
  { value: 'All', label: 'All Levels' },
  { value: 'Critical', label: 'Critical' },
  { value: 'Error', label: 'Error' },
  { value: 'Warning', label: 'Warning' },
  { value: 'Information', label: 'Information' }
];

const MAX_OPTIONS = [
  { value: '50', label: '50 entries' },
  { value: '100', label: '100 entries' },
  { value: '250', label: '250 entries' },
  { value: '500', label: '500 entries' }
];

const AUTO_REFRESH_OPTIONS = [
  { value: 'off', label: 'Auto-Refresh: Off' },
  { value: '10', label: 'Every 10s' },
  { value: '30', label: 'Every 30s' },
  { value: '60', label: 'Every 60s' }
];

export default function EventViewerPanel({
  deviceId,
  deviceOS,
  deviceName,
  deviceGroup,
  onClose,
  onTabChange,
  onSearchChange
}: EventViewerPanelProps) {
  const [logs, setLogs] = useState<EventLogItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  
  const [selectedChannel, setSelectedChannel] = useState('System');
  const [selectedLevel, setSelectedLevel] = useState('All');
  const [maxRecords, setMaxRecords] = useState('100');
  const [searchQuery, setSearchQuery] = useState('');
  const [autoRefreshInterval, setAutoRefreshInterval] = useState('off');
  
  // Selected detail modal
  const [selectedEvent, setSelectedEvent] = useState<EventLogItem | null>(null);
  const [copiedId, setCopiedId] = useState(false);

  // Clear log modal
  const [showClearModal, setShowClearModal] = useState(false);
  const [clearing, setClearing] = useState(false);

  // Pagination
  const [currentPage, setCurrentPage] = useState(1);
  const [itemsPerPage, setItemsPerPage] = useState(25);

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();
  const activeRequestId = useRef(0);

  const loadEventLogs = useCallback(async (isSilentRefresh: boolean = false) => {
    const currentReqId = ++activeRequestId.current;

    try {
      if (!isSilentRefresh) {
        setLoading(true);
        setError(null);
      }

      const res = await api.getEventLogs(
        deviceId, 
        selectedChannel, 
        selectedLevel === 'All' ? undefined : selectedLevel, 
        parseInt(maxRecords, 10) || 100, 
        searchQuery.trim() || undefined
      );

      if (currentReqId === activeRequestId.current) {
        if (res && Array.isArray(res.logs)) {
          setLogs(res.logs);
          setError(null);
        } else if (res && res.error) {
          setError({ message: res.error, type: 'generic' });
          setLogs([]);
        } else {
          setLogs([]);
        }
      }
    } catch (err: any) {
      if (currentReqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to fetch event logs.';
        if (msg.includes('504') || msg.includes('timed out')) {
          setError({ message: 'Request timed out waiting for agent response. Make sure the Zepwire agent is running and connected.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log in again.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You do not have permissions to view event logs.', type: 'auth' });
        } else if (msg.toLowerCase().includes('not online') || msg.includes('404')) {
          setError({ message: 'Device is offline or not connected to the server.', type: 'offline' });
        } else {
          setError({ message: msg, type: 'generic' });
        }
      }
    } finally {
      if (currentReqId === activeRequestId.current && !isSilentRefresh) {
        setLoading(false);
      }
    }
  }, [deviceId, selectedChannel, selectedLevel, maxRecords, searchQuery]);

  useEffect(() => {
    loadEventLogs();
  }, [loadEventLogs]);

  // Auto-refresh timer
  useEffect(() => {
    if (autoRefreshInterval === 'off') return;
    const sec = parseInt(autoRefreshInterval, 10);
    if (isNaN(sec) || sec <= 0) return;

    const timer = setInterval(() => {
      loadEventLogs(true);
    }, sec * 1000);

    return () => clearInterval(timer);
  }, [autoRefreshInterval, loadEventLogs]);

  const handleClearLog = async () => {
    try {
      setClearing(true);
      const res = await api.clearEventLog(deviceId, selectedChannel);
      if (res.success) {
        addToast({ message: `Cleared event log channel '${selectedChannel}'`, type: 'success' });
        setShowClearModal(false);
        loadEventLogs();
      } else {
        addToast({ message: res.message || 'Failed to clear log channel', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to clear log channel', type: 'error' });
    } finally {
      setClearing(false);
    }
  };

  const handleCopyEvent = (event: EventLogItem) => {
    const text = `Event ID: ${event.eventId}\nLevel: ${event.level}\nChannel: ${selectedChannel}\nProvider: ${event.provider}\nTimestamp: ${event.time}\nComputer: ${event.machine || deviceName}\n\nDescription:\n${event.message}`;
    navigator.clipboard.writeText(text);
    setCopiedId(true);
    setTimeout(() => setCopiedId(false), 2000);
    addToast({ message: 'Event details copied to clipboard', type: 'info' });
  };

  // Filter client-side if needed
  const filteredLogs = logs.filter(log => {
    if (!searchQuery.trim()) return true;
    const q = searchQuery.toLowerCase();
    return (
      log.eventId.toString().includes(q) ||
      (log.provider && log.provider.toLowerCase().includes(q)) ||
      (log.message && log.message.toLowerCase().includes(q)) ||
      (log.task && log.task.toLowerCase().includes(q)) ||
      (log.level && log.level.toLowerCase().includes(q))
    );
  });

  const totalPages = Math.ceil(filteredLogs.length / itemsPerPage) || 1;
  const paginatedLogs = filteredLogs.slice((currentPage - 1) * itemsPerPage, currentPage * itemsPerPage);

  const getLevelBadge = (level: string) => {
    const lvl = (level || '').toLowerCase();
    if (lvl.includes('crit')) {
      return (
        <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold uppercase tracking-wider bg-rose-500/15 text-rose-500 border border-rose-500/30">
          <AlertOctagon size={11} /> Critical
        </span>
      );
    }
    if (lvl.includes('err')) {
      return (
        <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold uppercase tracking-wider bg-red-500/15 text-red-500 border border-red-500/30">
          <AlertCircle size={11} /> Error
        </span>
      );
    }
    if (lvl.includes('warn')) {
      return (
        <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold uppercase tracking-wider bg-amber-500/15 text-amber-500 border border-amber-500/30">
          <AlertTriangle size={11} /> Warning
        </span>
      );
    }
    return (
      <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold uppercase tracking-wider bg-sky-500/15 text-sky-500 border border-sky-500/30">
        <Info size={11} /> Information
      </span>
    );
  };

  return (
    <div ref={panelRef} className="w-full space-y-6 font-sans">
      {/* Interactive Breadcrumb Trail Navigation */}
      <div className="flex items-center gap-2 text-xs font-semibold pb-1 select-none" style={{ color: 'var(--text-muted)' }}>
        <button
          onClick={() => {
            localStorage.removeItem('zepwire_target_group');
            if (onTabChange) onTabChange('groups');
            else onClose();
          }}
          className="hover:underline transition-colors cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
          title="Open Device Groups Tab"
        >
          Group
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <button
          onClick={() => {
            const grp = deviceGroup || 'Unassigned';
            localStorage.setItem('zepwire_target_group', grp);
            if (onTabChange) onTabChange('groups');
            else onClose();
          }}
          className="hover:underline transition-colors cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
          title={`Open group view for: ${deviceGroup || 'Unassigned'}`}
        >
          {deviceGroup || 'Unassigned'}
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <button onClick={onClose} className="hover:underline transition-colors cursor-pointer font-bold" style={{ color: 'var(--text-primary)' }}>
          {deviceName || deviceId}
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <span className="text-rose-500 dark:text-rose-400 font-bold">Event Viewer</span>
      </div>

      {/* Page Header matching Services & TaskManager Panels */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <FileText size={24} className="text-rose-500" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Event Viewer
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-rose-500/10 text-rose-500 border-rose-500/20">
                System Telemetry
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName} • eventvwr.msc
            </p>
          </div>
        </div>

        {/* Action Controls */}
        <div className="flex items-center gap-2 flex-wrap">
          <CustomSelect
            value={autoRefreshInterval}
            onChange={(val) => setAutoRefreshInterval(val)}
            options={AUTO_REFRESH_OPTIONS}
            className="w-40"
          />

          <button
            onClick={() => setShowClearModal(true)}
            className="px-3 py-1.5 bg-rose-500/10 hover:bg-rose-500/20 text-rose-500 border border-rose-500/30 rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors cursor-pointer"
            title="Clear current log channel"
          >
            <Trash2 size={13} />
            <span>Clear Log</span>
          </button>

          <button
            onClick={() => loadEventLogs()}
            disabled={loading}
            className="px-3 py-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
          >
            <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
            <span>Refresh</span>
          </button>
        </div>
      </div>

      {/* Filter / Search Bar */}
      <div className="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-4 gap-3 bg-[var(--bg-surface)] p-3.5 rounded-xl border border-[var(--border)] shadow-sm">
        {/* Channel Selector */}
        <div>
          <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase mb-1 font-bold">Channel</label>
          <CustomSelect
            value={selectedChannel}
            onChange={(val) => {
              setSelectedChannel(val);
              setCurrentPage(1);
            }}
            options={CHANNELS}
            className="w-full"
          />
        </div>

        {/* Severity Level Filter */}
        <div>
          <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase mb-1 font-bold">Severity Level</label>
          <CustomSelect
            value={selectedLevel}
            onChange={(val) => {
              setSelectedLevel(val);
              setCurrentPage(1);
            }}
            options={LEVELS}
            className="w-full"
          />
        </div>

        {/* Max Records */}
        <div>
          <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase mb-1 font-bold">Max Records</label>
          <CustomSelect
            value={maxRecords}
            onChange={(val) => {
              setMaxRecords(val);
              setCurrentPage(1);
            }}
            options={MAX_OPTIONS}
            className="w-full"
          />
        </div>

        {/* Search Query */}
        <div>
          <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase mb-1 font-bold">Search Query</label>
          <div className="relative">
            <Search size={13} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
            <input
              type="text"
              placeholder="Search Event ID, Source, Description..."
              value={searchQuery}
              onChange={(e) => {
                setSearchQuery(e.target.value);
                setCurrentPage(1);
              }}
              onKeyDown={(e) => {
                if (e.key === 'Enter') loadEventLogs();
              }}
              className="w-full pl-8 pr-8 py-1.5 bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs outline-none focus:border-[var(--input-focus-border)] transition-colors"
            />
            {searchQuery && (
              <button
                onClick={() => {
                  setSearchQuery('');
                  setCurrentPage(1);
                }}
                className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)]"
              >
                <X size={13} />
              </button>
            )}
          </div>
        </div>
      </div>

      {/* Main Table Content */}
      <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] overflow-hidden shadow-sm">
        {loading && logs.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-20 gap-3">
            <Loader2 size={32} className="animate-spin text-rose-500" />
            <span className="text-xs font-mono text-[var(--text-muted)]">Querying remote device event logs...</span>
          </div>
        ) : error ? (
          <div className="flex flex-col items-center justify-center py-16 px-4 text-center gap-3">
            <ShieldAlert size={36} className="text-rose-500" />
            <div className="max-w-md">
              <h3 className="text-sm font-bold text-[var(--text-primary)]">Unable to fetch event logs</h3>
              <p className="text-xs text-[var(--text-muted)] mt-1">{error.message}</p>
            </div>
            <button
              onClick={() => loadEventLogs()}
              className="mt-2 px-4 py-1.5 bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold hover:bg-[var(--border)] transition-colors"
            >
              Retry Query
            </button>
          </div>
        ) : filteredLogs.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-16 text-center gap-2">
            <FileText size={32} className="text-[var(--text-muted)] opacity-40" />
            <span className="text-xs font-mono text-[var(--text-muted)]">No event log entries found matching the filter.</span>
          </div>
        ) : (
          <>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs border-collapse">
                <thead>
                  <tr className="bg-[var(--bg-hover)] border-b border-[var(--border)] text-[10px] font-mono text-[var(--text-muted)] uppercase tracking-wider select-none">
                    <th className="py-2.5 px-4 font-bold w-28">Severity</th>
                    <th className="py-2.5 px-4 font-bold w-40">Date &amp; Time</th>
                    <th className="py-2.5 px-4 font-bold w-24">Event ID</th>
                    <th className="py-2.5 px-4 font-bold w-48">Source / Provider</th>
                    <th className="py-2.5 px-4 font-bold w-36">Task Category</th>
                    <th className="py-2.5 px-4 font-bold">Summary Description</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]/50">
                  {paginatedLogs.map((log, idx) => (
                    <tr
                      key={`${log.id}-${log.eventId}-${idx}`}
                      onClick={() => setSelectedEvent(log)}
                      className="hover:bg-[var(--bg-hover)]/70 transition-colors cursor-pointer group"
                    >
                      <td className="py-2.5 px-4 whitespace-nowrap">
                        {getLevelBadge(log.level)}
                      </td>
                      <td className="py-2.5 px-4 whitespace-nowrap font-mono text-[11px] text-[var(--text-muted)]">
                        {log.time || 'N/A'}
                      </td>
                      <td className="py-2.5 px-4 whitespace-nowrap font-mono font-bold text-[var(--text-primary)]">
                        {log.eventId}
                      </td>
                      <td className="py-2.5 px-4 whitespace-nowrap font-medium text-[var(--text-primary)] truncate max-w-[180px]">
                        {log.provider || 'System'}
                      </td>
                      <td className="py-2.5 px-4 whitespace-nowrap font-mono text-[11px] text-[var(--text-muted)] truncate max-w-[140px]">
                        {log.task || 'None'}
                      </td>
                      <td className="py-2.5 px-4 text-[var(--text-primary)] truncate max-w-[400px]">
                        {log.message || '(No description recorded)'}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            {/* Pagination footer */}
            <div className="flex items-center justify-between px-4 py-3 border-t border-[var(--border)] text-xs text-[var(--text-muted)] font-mono">
              <div className="flex items-center gap-2">
                <span>Showing {Math.min((currentPage - 1) * itemsPerPage + 1, filteredLogs.length)} to {Math.min(currentPage * itemsPerPage, filteredLogs.length)} of {filteredLogs.length} events</span>
              </div>
              <div className="flex items-center gap-2">
                <button
                  disabled={currentPage <= 1}
                  onClick={() => setCurrentPage(p => Math.max(1, p - 1))}
                  className="px-2.5 py-1 bg-[var(--input-bg)] border border-[var(--border)] rounded text-xs disabled:opacity-40 hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                >
                  Previous
                </button>
                <span>Page {currentPage} of {totalPages}</span>
                <button
                  disabled={currentPage >= totalPages}
                  onClick={() => setCurrentPage(p => Math.min(totalPages, p + 1))}
                  className="px-2.5 py-1 bg-[var(--input-bg)] border border-[var(--border)] rounded text-xs disabled:opacity-40 hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                >
                  Next
                </button>
              </div>
            </div>
          </>
        )}
      </div>

      {/* Event Details Modal */}
      {selectedEvent && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl w-full max-w-2xl max-h-[85vh] flex flex-col shadow-2xl overflow-hidden animate-in fade-in zoom-in-95 duration-150">
            {/* Modal Header */}
            <div className="flex items-center justify-between px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-hover)]">
              <div className="flex items-center gap-2.5">
                <FileText size={16} className="text-rose-500" />
                <h3 className="text-sm font-bold text-[var(--text-primary)]">
                  Event Properties &mdash; ID {selectedEvent.eventId}
                </h3>
              </div>
              <button
                onClick={() => setSelectedEvent(null)}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--border)] transition-colors"
              >
                <X size={16} />
              </button>
            </div>

            {/* Modal Body */}
            <div className="p-5 overflow-y-auto space-y-4 text-xs">
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 bg-[var(--input-bg)] p-3 rounded-lg border border-[var(--border)]">
                <div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Severity</div>
                  <div className="mt-0.5">{getLevelBadge(selectedEvent.level)}</div>
                </div>
                <div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Channel</div>
                  <div className="mt-1 font-semibold text-[var(--text-primary)]">{selectedChannel}</div>
                </div>
                <div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Log Time</div>
                  <div className="mt-1 font-mono text-[11px] text-[var(--text-primary)]">{selectedEvent.time}</div>
                </div>
                <div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Source</div>
                  <div className="mt-1 font-semibold text-[var(--text-primary)] truncate">{selectedEvent.provider}</div>
                </div>
              </div>

              <div>
                <div className="text-[11px] font-mono text-[var(--text-muted)] uppercase font-bold mb-1">
                  General Description
                </div>
                <div className="p-3 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg font-mono text-xs text-[var(--text-primary)] whitespace-pre-wrap max-h-60 overflow-y-auto leading-relaxed select-all">
                  {selectedEvent.message || '(No detailed description provided by the event source)'}
                </div>
              </div>

              <div className="grid grid-cols-2 gap-3 text-[11px] font-mono text-[var(--text-muted)] border-t border-[var(--border)] pt-3">
                <div>Computer: <span className="text-[var(--text-primary)]">{selectedEvent.machine || deviceName}</span></div>
                <div>Record ID: <span className="text-[var(--text-primary)]">{selectedEvent.id}</span></div>
              </div>
            </div>

            {/* Modal Footer */}
            <div className="flex items-center justify-between px-5 py-3 border-t border-[var(--border)] bg-[var(--bg-hover)]">
              <button
                onClick={() => handleCopyEvent(selectedEvent)}
                className="px-3 py-1.5 bg-[var(--input-bg)] hover:bg-[var(--border)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors"
              >
                {copiedId ? <Check size={13} className="text-emerald-500" /> : <Copy size={13} />}
                <span>{copiedId ? 'Copied!' : 'Copy Event Details'}</span>
              </button>

              <button
                onClick={() => setSelectedEvent(null)}
                className="px-4 py-1.5 bg-rose-500 hover:bg-rose-600 text-white rounded-lg text-xs font-bold transition-colors"
              >
                Close
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Clear Log Confirmation Modal */}
      {showClearModal && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl w-full max-w-md p-5 space-y-4 shadow-2xl">
            <div className="flex items-start gap-3">
              <div className="p-2 rounded-lg bg-rose-500/10 text-rose-500 border border-rose-500/20">
                <AlertTriangle size={20} />
              </div>
              <div>
                <h3 className="text-sm font-bold text-[var(--text-primary)]">Clear Event Log Channel?</h3>
                <p className="text-xs text-[var(--text-muted)] mt-1">
                  Are you sure you want to clear all events in the <span className="font-bold text-[var(--text-primary)]">{selectedChannel}</span> channel on <span className="font-bold text-[var(--text-primary)]">{deviceName}</span>? This action cannot be undone.
                </p>
              </div>
            </div>

            <div className="flex items-center justify-end gap-2 pt-2 border-t border-[var(--border)]">
              <button
                onClick={() => setShowClearModal(false)}
                disabled={clearing}
                className="px-3 py-1.5 bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold transition-colors"
              >
                Cancel
              </button>
              <button
                onClick={handleClearLog}
                disabled={clearing}
                className="px-3.5 py-1.5 bg-rose-500 hover:bg-rose-600 text-white rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors disabled:opacity-50"
              >
                {clearing && <Loader2 size={13} className="animate-spin" />}
                <span>{clearing ? 'Clearing...' : 'Yes, Clear Log'}</span>
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
