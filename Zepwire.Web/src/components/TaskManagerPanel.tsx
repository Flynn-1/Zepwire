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
  Activity, 
  AlertTriangle,
  X
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface ProcessItem {
  ProcessId: number;
  ProcessName: string;
  MemoryMb: number;
  Responding: boolean;
  SessionId: number;
  ThreadCount: number;
  StartTime?: string;
  Path?: string;
}

interface TaskManagerPanelProps {
  deviceId: string;
  deviceOS: string;
  deviceName: string;
  deviceGroup?: string;
  onClose: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

export default function TaskManagerPanel({ 
  deviceId, 
  deviceOS, 
  deviceName, 
  deviceGroup, 
  onClose, 
  onTabChange, 
  onSearchChange 
}: TaskManagerPanelProps) {
  const [processes, setProcesses] = useState<ProcessItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState('All');
  const [sortBy, setSortBy] = useState('memory-desc');
  const [autoRefreshInterval, setAutoRefreshInterval] = useState('5'); // 'off', '5', '10', '30'
  const [actionsPending, setActionsPending] = useState<Record<number, boolean>>({});
  
  // Kill Task Modal State
  const [targetProcess, setTargetProcess] = useState<ProcessItem | null>(null);
  const [showKillModal, setShowKillModal] = useState(false);

  // Pagination
  const [currentPage, setCurrentPage] = useState(1);
  const [itemsPerPage, setItemsPerPage] = useState(25);

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();
  const activeRequestId = useRef(0);

  const loadProcesses = useCallback(async (isSilentRefresh: boolean = false) => {
    const currentReqId = ++activeRequestId.current;
    const abortController = new AbortController();
    const safetyTimeout = setTimeout(() => abortController.abort(), 25000);

    try {
      if (!isSilentRefresh) {
        setLoading(true);
        setError(null);
      }
      const data = await api.getProcesses(deviceId, abortController.signal);
      if (currentReqId === activeRequestId.current) {
        setProcesses(Array.isArray(data) ? data : []);
        if (!isSilentRefresh) {
          setError(null);
        }
      }
    } catch (err: any) {
      if (currentReqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to fetch process list.';
        if (err.name === 'AbortError' || msg.includes('504') || msg.includes('timed out')) {
          setError({ message: 'Request timed out waiting for agent response. Make sure the Zepwire agent is running and connected.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log in again.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You do not have permissions to view processes.', type: 'auth' });
        } else if (msg.toLowerCase().includes('not online') || msg.includes('404')) {
          setError({ message: 'Device is offline or not connected to the server.', type: 'offline' });
        } else {
          setError({ message: msg, type: 'generic' });
        }
      }
    } finally {
      clearTimeout(safetyTimeout);
      if (currentReqId === activeRequestId.current && !isSilentRefresh) {
        setLoading(false);
      }
    }
  }, [deviceId]);

  useEffect(() => {
    loadProcesses();
  }, [loadProcesses]);

  // Auto-refresh interval timer
  useEffect(() => {
    if (autoRefreshInterval === 'off') return;
    const seconds = parseInt(autoRefreshInterval, 10) || 5;
    const interval = setInterval(() => {
      loadProcesses(true);
    }, seconds * 1000);
    return () => clearInterval(interval);
  }, [autoRefreshInterval, loadProcesses]);

  const handleKillProcess = async () => {
    if (!targetProcess) return;

    const pid = targetProcess.ProcessId;
    const pName = targetProcess.ProcessName;
    setActionsPending(prev => ({ ...prev, [pid]: true }));

    try {
      const res = await api.killProcess(deviceId, pid, pName);
      if (res.success) {
        addToast({
          message: res.message || `Successfully terminated process '${pName}' (PID ${pid}).`,
          type: 'success'
        });
        setShowKillModal(false);
        setTargetProcess(null);
        await loadProcesses(true);
      } else {
        addToast({
          message: res.message || `Failed to end process '${pName}'.`,
          type: 'error'
        });
      }
    } catch (err: any) {
      console.error(err);
      addToast({
        message: err.message || `Failed to terminate process '${pName}'.`,
        type: 'error'
      });
    } finally {
      setActionsPending(prev => ({ ...prev, [pid]: false }));
    }
  };

  // Metrics summary calculations
  const totalMemoryMb = processes.reduce((sum, p) => sum + (p.MemoryMb || 0), 0);
  const totalRespondingCount = processes.filter(p => p.Responding).length;
  const totalHungCount = processes.filter(p => !p.Responding).length;

  // Filter & Sort
  const filteredProcesses = processes.filter(proc => {
    const q = searchQuery.toLowerCase().trim();
    const matchesQuery = !q || 
      proc.ProcessName.toLowerCase().includes(q) || 
      proc.ProcessId.toString().includes(q) ||
      (proc.Path && proc.Path.toLowerCase().includes(q));

    const matchesStatus = 
      statusFilter === 'All' ||
      (statusFilter === 'Responding' && proc.Responding) ||
      (statusFilter === 'Hung' && !proc.Responding);

    return matchesQuery && matchesStatus;
  }).sort((a, b) => {
    if (sortBy === 'memory-desc') return (b.MemoryMb || 0) - (a.MemoryMb || 0);
    if (sortBy === 'memory-asc') return (a.MemoryMb || 0) - (b.MemoryMb || 0);
    if (sortBy === 'name-asc') return a.ProcessName.localeCompare(b.ProcessName);
    if (sortBy === 'name-desc') return b.ProcessName.localeCompare(a.ProcessName);
    if (sortBy === 'pid-asc') return a.ProcessId - b.ProcessId;
    if (sortBy === 'pid-desc') return b.ProcessId - a.ProcessId;
    return 0;
  });

  // Pagination calculation
  const totalPages = Math.ceil(filteredProcesses.length / itemsPerPage) || 1;
  const validPage = Math.min(Math.max(1, currentPage), totalPages);
  const startIndex = (validPage - 1) * itemsPerPage;
  const paginatedProcesses = filteredProcesses.slice(startIndex, startIndex + itemsPerPage);

  return (
    <div ref={panelRef} className="space-y-4 font-sans text-slate-800">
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
        <span className="text-emerald-500 dark:text-emerald-400 font-bold">Task Manager</span>
      </div>

      {/* Page Header matching ServicesPanel */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <Activity size={24} className="text-emerald-600" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Task Manager
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-emerald-50 dark:bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 border-emerald-200 dark:border-emerald-500/20">
                {processes.length} Running Processes
              </span>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-mono font-bold tracking-wider uppercase border bg-slate-50 dark:bg-slate-800 text-slate-700 dark:text-slate-300 border-slate-200 dark:border-slate-700">
                {totalMemoryMb > 1024 ? `${(totalMemoryMb / 1024).toFixed(2)} GB` : `${totalMemoryMb.toFixed(0)} MB`} Total RAM
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName || deviceId} &bull; live process monitor & remote task termination
            </p>
          </div>
        </div>
      </div>

      {/* Content Area Card matching ServicesPanel & SoftwarePanel */}
      <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-3xs overflow-hidden flex flex-col text-[var(--text-primary)]">
        <div className="flex flex-col min-h-0">
          
          {/* Filter Bar */}
          <div className="p-4 bg-[var(--bg-surface)] border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3 shrink-0">
            <div className="flex items-center gap-2 flex-1 min-w-[240px]">
              <div className="relative flex-1">
                <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
                <input
                  type="text"
                  placeholder="Search by process name, PID, or path..."
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg py-1.5 pl-8 pr-3 text-xs outline-none focus:border-[var(--input-focus-border)] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] font-mono"
                  value={searchQuery}
                  onChange={(e) => {
                    setSearchQuery(e.target.value);
                    setCurrentPage(1);
                  }}
                />
              </div>
              
              <button
                onClick={() => loadProcesses(false)}
                disabled={loading}
                className="p-2 hover:bg-[var(--bg-hover)] rounded-lg text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors disabled:opacity-50 cursor-pointer"
                title="Refresh Process List"
              >
                <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
              </button>
            </div>

            <div className="flex items-center gap-2 flex-wrap">
              {/* Sort selector */}
              <div className="min-w-[170px]">
                <CustomSelect
                  value={sortBy}
                  options={[
                    { value: 'memory-desc', label: 'Sort: Memory (High → Low)' },
                    { value: 'memory-asc', label: 'Sort: Memory (Low → High)' },
                    { value: 'name-asc', label: 'Sort: Name (A → Z)' },
                    { value: 'name-desc', label: 'Sort: Name (Z → A)' },
                    { value: 'pid-asc', label: 'Sort: PID (Low → High)' },
                    { value: 'pid-desc', label: 'Sort: PID (High → Low)' }
                  ]}
                  onChange={val => setSortBy(val)}
                />
              </div>

              {/* Status filter */}
              <div className="min-w-[140px]">
                <CustomSelect
                  value={statusFilter}
                  options={[
                    { value: 'All', label: 'Status: All' },
                    { value: 'Responding', label: 'Responding' },
                    { value: 'Hung', label: 'Hung / Frozen' }
                  ]}
                  onChange={val => {
                    setStatusFilter(val);
                    setCurrentPage(1);
                  }}
                />
              </div>

              {/* Auto Refresh interval */}
              <div className="min-w-[130px]">
                <CustomSelect
                  value={autoRefreshInterval}
                  options={[
                    { value: '5', label: 'Live: 5s interval' },
                    { value: '10', label: 'Live: 10s interval' },
                    { value: '30', label: 'Live: 30s interval' },
                    { value: 'off', label: 'Auto-refresh: Off' }
                  ]}
                  onChange={val => setAutoRefreshInterval(val)}
                />
              </div>
            </div>
          </div>

          {/* Table View */}
          <div className="overflow-x-auto bg-[var(--bg-surface)] min-h-[300px]">
            {loading ? (
              <div className="py-20 flex flex-col items-center justify-center gap-2 text-[var(--text-muted)]">
                <Loader2 size={24} className="animate-spin text-emerald-500" />
                <span className="text-xs font-semibold">Querying live processes from agent...</span>
              </div>
            ) : error ? (
              <div className="py-16 flex flex-col items-center justify-center gap-3 px-8 text-center">
                <ShieldAlert size={36} className={error.type === 'auth' ? 'text-rose-400' : 'text-amber-400'} />
                <div>
                  <p className="text-xs font-bold text-[var(--text-primary)] mb-1">
                    {error.type === 'auth' ? 'Permission Denied' : error.type === 'offline' ? 'Device Offline' : 'Error Loading Processes'}
                  </p>
                  <p className="text-xs text-[var(--text-muted)] max-w-md">{error.message}</p>
                </div>
                <button
                  onClick={() => loadProcesses(false)}
                  className="mt-2 px-4 py-1.5 text-xs font-semibold bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg hover:bg-[var(--border)] transition-colors cursor-pointer"
                >
                  Retry
                </button>
              </div>
            ) : paginatedProcesses.length === 0 ? (
              <div className="py-20 text-center text-xs text-[var(--text-muted)] font-sans">
                No active processes matching current search or filters
              </div>
            ) : (
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-mono text-[9px] font-black tracking-wider uppercase select-none">
                    <th className="px-5 py-2.5">Process Name</th>
                    <th className="px-5 py-2.5">PID</th>
                    <th className="px-5 py-2.5 text-right">Memory (RAM)</th>
                    <th className="px-5 py-2.5 text-right">Threads</th>
                    <th className="px-5 py-2.5 text-center">Session</th>
                    <th className="px-5 py-2.5 text-center">Status</th>
                    <th className="px-5 py-2.5 text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)] font-sans text-[var(--text-primary)]">
                  {paginatedProcesses.map((proc) => {
                    const isPending = !!actionsPending[proc.ProcessId];
                    const isCritical = proc.ProcessId <= 4;

                    return (
                      <tr 
                        key={`${proc.ProcessId}-${proc.ProcessName}`} 
                        className="hover:bg-[var(--bg-hover)] transition-colors group"
                      >
                        {/* Process Name */}
                        <td className="px-5 py-3">
                          <div className="flex flex-col">
                            <span className="font-bold text-[var(--text-primary)] font-mono text-xs">
                              {proc.ProcessName}
                            </span>
                            {proc.Path && (
                              <span className="text-[10px] text-[var(--text-muted)] truncate max-w-sm font-mono mt-0.5" title={proc.Path}>
                                {proc.Path}
                              </span>
                            )}
                          </div>
                        </td>

                        {/* PID */}
                        <td className="px-5 py-3 font-mono text-[var(--text-muted)]">
                          <span className="inline-flex items-center px-1.5 py-0.5 rounded bg-[var(--input-bg)] border border-[var(--border)] text-[10px] font-bold">
                            {proc.ProcessId}
                          </span>
                        </td>

                        {/* Memory */}
                        <td className="px-5 py-3 text-right font-mono font-semibold">
                          <span className={proc.MemoryMb > 500 ? 'text-amber-500 font-bold' : proc.MemoryMb > 1000 ? 'text-rose-500 font-bold' : 'text-[var(--text-primary)]'}>
                            {proc.MemoryMb >= 1024 
                              ? `${(proc.MemoryMb / 1024).toFixed(2)} GB` 
                              : `${proc.MemoryMb.toFixed(1)} MB`}
                          </span>
                        </td>

                        {/* Threads */}
                        <td className="px-5 py-3 text-right font-mono text-[var(--text-muted)]">
                          {proc.ThreadCount || 1}
                        </td>

                        {/* Session */}
                        <td className="px-5 py-3 text-center font-mono text-[var(--text-muted)]">
                          {proc.SessionId >= 0 ? proc.SessionId : '-'}
                        </td>

                        {/* Status */}
                        <td className="px-5 py-3 text-center">
                          {proc.Responding ? (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold bg-emerald-500/10 text-emerald-500 border border-emerald-500/20">
                              <span className="w-1.5 h-1.5 rounded-full bg-emerald-500" />
                              Running
                            </span>
                          ) : (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold bg-rose-500/10 text-rose-500 border border-rose-500/20">
                              <span className="w-1.5 h-1.5 rounded-full bg-rose-500" />
                              Hung
                            </span>
                          )}
                        </td>

                        {/* Actions */}
                        <td className="px-5 py-3 text-right">
                          <button
                            type="button"
                            disabled={isPending || isCritical}
                            onClick={() => {
                              setTargetProcess(proc);
                              setShowKillModal(true);
                            }}
                            className={`px-2.5 py-1 rounded text-[11px] font-semibold transition-all cursor-pointer ${
                              isCritical 
                                ? 'opacity-30 cursor-not-allowed text-[var(--text-muted)] bg-[var(--input-bg)]' 
                                : 'bg-rose-500/10 text-rose-500 border border-rose-500/20 hover:bg-rose-600 hover:text-white'
                            }`}
                            title={isCritical ? 'Protected system process' : `End process ${proc.ProcessName} (PID ${proc.ProcessId})`}
                          >
                            {isPending ? (
                              <span className="flex items-center gap-1">
                                <Loader2 size={11} className="animate-spin" />
                                Ending...
                              </span>
                            ) : (
                              'End Task'
                            )}
                          </button>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            )}
          </div>

          {/* Footer with Pagination */}
          {!loading && !error && filteredProcesses.length > 0 && (
            <div className="p-4 bg-[var(--bg-surface)] border-t border-[var(--border)] flex flex-wrap items-center justify-between gap-3 text-xs text-[var(--text-muted)]">
              <div className="flex items-center gap-2">
                <span>Showing <span className="font-semibold text-[var(--text-primary)]">{startIndex + 1}</span> to <span className="font-semibold text-[var(--text-primary)]">{Math.min(startIndex + itemsPerPage, filteredProcesses.length)}</span> of <span className="font-semibold text-[var(--text-primary)]">{filteredProcesses.length}</span> processes</span>
              </div>

              <div className="flex items-center gap-2">
                <button
                  type="button"
                  disabled={currentPage <= 1}
                  onClick={() => setCurrentPage(p => Math.max(1, p - 1))}
                  className="px-2.5 py-1 border border-[var(--border)] bg-[var(--input-bg)] text-[var(--text-primary)] rounded hover:bg-[var(--bg-hover)] disabled:opacity-40 transition-colors cursor-pointer"
                >
                  Previous
                </button>
                <span className="font-mono text-[var(--text-primary)] font-semibold px-1">
                  Page {currentPage} of {totalPages}
                </span>
                <button
                  type="button"
                  disabled={currentPage >= totalPages}
                  onClick={() => setCurrentPage(p => Math.min(totalPages, p + 1))}
                  className="px-2.5 py-1 border border-[var(--border)] bg-[var(--input-bg)] text-[var(--text-primary)] rounded hover:bg-[var(--bg-hover)] disabled:opacity-40 transition-colors cursor-pointer"
                >
                  Next
                </button>
              </div>
            </div>
          )}

        </div>
      </div>

      {/* End Task Confirmation Modal */}
      {showKillModal && targetProcess && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-md w-full p-6 text-[var(--text-primary)] space-y-4 animate-in zoom-in-95 duration-150">
            <div className="flex items-start justify-between">
              <div className="flex items-center gap-3">
                <div className="w-10 h-10 rounded-full bg-rose-500/10 text-rose-500 flex items-center justify-center shrink-0">
                  <AlertTriangle size={20} />
                </div>
                <div>
                  <h4 className="text-base font-bold text-[var(--text-primary)]">End Process?</h4>
                  <p className="text-xs text-[var(--text-muted)] mt-0.5">
                    Terminate running task on remote endpoint
                  </p>
                </div>
              </div>
              <button 
                onClick={() => { setShowKillModal(false); setTargetProcess(null); }}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
              >
                <X size={16} />
              </button>
            </div>

            <div className="p-3 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg space-y-2 text-xs">
              <div className="flex justify-between items-center">
                <span className="text-[var(--text-muted)]">Process Name:</span>
                <span className="font-bold font-mono text-[var(--text-primary)]">{targetProcess.ProcessName}</span>
              </div>
              <div className="flex justify-between items-center">
                <span className="text-[var(--text-muted)]">Process ID (PID):</span>
                <span className="font-mono font-bold text-[var(--text-primary)]">{targetProcess.ProcessId}</span>
              </div>
              <div className="flex justify-between items-center">
                <span className="text-[var(--text-muted)]">Memory Usage:</span>
                <span className="font-mono font-bold text-[var(--text-primary)]">
                  {targetProcess.MemoryMb >= 1024 
                    ? `${(targetProcess.MemoryMb / 1024).toFixed(2)} GB` 
                    : `${targetProcess.MemoryMb.toFixed(1)} MB`}
                </span>
              </div>
              {targetProcess.Path && (
                <div className="flex flex-col gap-0.5 pt-1 border-t border-[var(--border)]">
                  <span className="text-[var(--text-muted)] text-[10px]">Executable Path:</span>
                  <span className="font-mono text-[10px] text-[var(--text-primary)] truncate" title={targetProcess.Path}>
                    {targetProcess.Path}
                  </span>
                </div>
              )}
            </div>

            <p className="text-xs text-amber-500 bg-amber-500/10 p-2.5 rounded-lg border border-amber-500/20 leading-relaxed">
              <strong>Warning:</strong> Terminating this process will immediately close the program and any child processes. Unsaved user data may be lost.
            </p>

            <div className="flex items-center justify-end gap-2 pt-2 border-t border-[var(--border)]">
              <button
                type="button"
                onClick={() => { setShowKillModal(false); setTargetProcess(null); }}
                className="px-3.5 py-1.5 border border-[var(--border)] bg-[var(--input-bg)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] rounded text-xs font-semibold cursor-pointer transition-colors"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleKillProcess}
                disabled={actionsPending[targetProcess.ProcessId]}
                className="px-4 py-1.5 bg-rose-600 text-white rounded text-xs font-bold hover:bg-rose-500 transition-colors cursor-pointer flex items-center gap-1.5 shadow-xs disabled:opacity-50"
              >
                {actionsPending[targetProcess.ProcessId] ? (
                  <>
                    <Loader2 size={12} className="animate-spin" />
                    <span>Ending Process...</span>
                  </>
                ) : (
                  'Confirm End Process'
                )}
              </button>
            </div>
          </div>
        </div>
      )}

    </div>
  );
}
