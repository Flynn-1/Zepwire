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
  CalendarClock, 
  Play,
  Pause,
  Trash2,
  AlertTriangle,
  Check,
  X,
  Copy,
  Clock,
  CheckCircle2,
  XCircle,
  ToggleLeft,
  ToggleRight,
  Info,
  Plus
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface ScheduledTaskItem {
  name: string;
  path: string;
  fullPath: string;
  state: string; // 'Ready', 'Running', 'Disabled'
  lastRun: string;
  nextRun: string;
  lastResult: string;
  author?: string;
  description?: string;
  action?: string;
}

interface ScheduledTasksPanelProps {
  deviceId: string;
  deviceOS: string;
  deviceName: string;
  deviceGroup?: string;
  onClose: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

const STATUS_OPTIONS = [
  { value: 'All', label: 'All Statuses' },
  { value: 'Ready', label: 'Ready' },
  { value: 'Running', label: 'Running' },
  { value: 'Disabled', label: 'Disabled' }
];

const TRIGGER_OPTIONS = [
  { value: 'DAILY', label: 'Daily' },
  { value: 'WEEKLY', label: 'Weekly' },
  { value: 'MONTHLY', label: 'Monthly' },
  { value: 'ONSTART', label: 'At System Startup' },
  { value: 'ONLOGON', label: 'At User Logon' },
  { value: 'ONCE', label: 'One Time' }
];

const AUTO_REFRESH_OPTIONS = [
  { value: 'off', label: 'Auto-Refresh: Off' },
  { value: '10', label: 'Every 10s' },
  { value: '30', label: 'Every 30s' },
  { value: '60', label: 'Every 60s' }
];

export default function ScheduledTasksPanel({
  deviceId,
  deviceOS,
  deviceName,
  deviceGroup,
  onClose,
  onTabChange,
  onSearchChange
}: ScheduledTasksPanelProps) {
  const [tasks, setTasks] = useState<ScheduledTaskItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  
  const [searchQuery, setSearchQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState('All');
  const [autoRefreshInterval, setAutoRefreshInterval] = useState('off');
  
  // Pending actions for inline buttons (Run, Toggle, Delete)
  const [actionPending, setActionPending] = useState<Record<string, boolean>>({});

  // Selected detail modal
  const [selectedTask, setSelectedTask] = useState<ScheduledTaskItem | null>(null);
  const [copiedTask, setCopiedTask] = useState(false);

  // Delete modal
  const [taskToDelete, setTaskToDelete] = useState<ScheduledTaskItem | null>(null);
  const [deleting, setDeleting] = useState(false);

  // Create Task modal
  const [showCreateModal, setShowCreateModal] = useState(false);
  const [creatingTask, setCreatingTask] = useState(false);
  const [createForm, setCreateForm] = useState({
    taskName: '',
    actionPath: '',
    arguments: '',
    triggerType: 'DAILY',
    startTime: '12:00',
    runAsSystem: true
  });

  // Pagination
  const [currentPage, setCurrentPage] = useState(1);
  const [itemsPerPage, setItemsPerPage] = useState(25);

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();
  const activeRequestId = useRef(0);

  const loadScheduledTasks = useCallback(async (isSilentRefresh: boolean = false) => {
    const currentReqId = ++activeRequestId.current;

    try {
      if (!isSilentRefresh) {
        setLoading(true);
        setError(null);
      }

      const res = await api.getScheduledTasks(deviceId);

      if (currentReqId === activeRequestId.current) {
        if (res && Array.isArray(res.tasks)) {
          setTasks(res.tasks);
          setError(null);
        } else if (res && res.error) {
          setError({ message: res.error, type: 'generic' });
          setTasks([]);
        } else {
          setTasks([]);
        }
      }
    } catch (err: any) {
      if (currentReqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to fetch scheduled tasks.';
        if (msg.includes('504') || msg.includes('timed out')) {
          setError({ message: 'Request timed out waiting for agent response. Make sure the Zepwire agent is running and connected.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log in again.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You do not have permissions to view scheduled tasks.', type: 'auth' });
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
  }, [deviceId]);

  useEffect(() => {
    loadScheduledTasks();
  }, [loadScheduledTasks]);

  // Auto-refresh timer
  useEffect(() => {
    if (autoRefreshInterval === 'off') return;
    const sec = parseInt(autoRefreshInterval, 10);
    if (isNaN(sec) || sec <= 0) return;

    const timer = setInterval(() => {
      loadScheduledTasks(true);
    }, sec * 1000);

    return () => clearInterval(timer);
  }, [autoRefreshInterval, loadScheduledTasks]);

  const handleRunTask = async (task: ScheduledTaskItem, e?: React.MouseEvent) => {
    if (e) e.stopPropagation();
    const taskPath = task.fullPath || task.path + '\\' + task.name;
    try {
      setActionPending(prev => ({ ...prev, [`run-${taskPath}`]: true }));
      const res = await api.runScheduledTask(deviceId, taskPath);
      if (res.success) {
        addToast({ message: res.message || `Triggered task '${task.name}'`, type: 'success' });
        loadScheduledTasks(true);
      } else {
        addToast({ message: res.message || 'Failed to trigger task', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to trigger task', type: 'error' });
    } finally {
      setActionPending(prev => ({ ...prev, [`run-${taskPath}`]: false }));
    }
  };

  const handleToggleState = async (task: ScheduledTaskItem, e?: React.MouseEvent) => {
    if (e) e.stopPropagation();
    const taskPath = task.fullPath || task.path + '\\' + task.name;
    const isCurrentlyDisabled = task.state.toLowerCase() === 'disabled';
    const newEnable = isCurrentlyDisabled;

    try {
      setActionPending(prev => ({ ...prev, [`toggle-${taskPath}`]: true }));
      const res = await api.setScheduledTaskState(deviceId, taskPath, newEnable);
      if (res.success) {
        addToast({ message: res.message || `Task '${task.name}' ${newEnable ? 'enabled' : 'disabled'}`, type: 'success' });
        loadScheduledTasks(true);
      } else {
        addToast({ message: res.message || 'Failed to change task state', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to change task state', type: 'error' });
    } finally {
      setActionPending(prev => ({ ...prev, [`toggle-${taskPath}`]: false }));
    }
  };

  const handleDeleteTask = async () => {
    if (!taskToDelete) return;
    const taskPath = taskToDelete.fullPath || taskToDelete.path + '\\' + taskToDelete.name;

    try {
      setDeleting(true);
      const res = await api.deleteScheduledTask(deviceId, taskPath);
      if (res.success) {
        addToast({ message: res.message || `Deleted task '${taskToDelete.name}'`, type: 'success' });
        setTaskToDelete(null);
        loadScheduledTasks();
      } else {
        addToast({ message: res.message || 'Failed to delete task', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to delete task', type: 'error' });
    } finally {
      setDeleting(false);
    }
  };

  const handleCreateTask = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!createForm.taskName.trim() || !createForm.actionPath.trim()) {
      addToast({ message: 'Task Name and Action Path are required.', type: 'error' });
      return;
    }

    try {
      setCreatingTask(true);
      const res = await api.createScheduledTask(deviceId, createForm);
      if (res.success) {
        addToast({ message: res.message || `Scheduled task '${createForm.taskName}' created successfully.`, type: 'success' });
        setShowCreateModal(false);
        setCreateForm({
          taskName: '',
          actionPath: '',
          arguments: '',
          triggerType: 'DAILY',
          startTime: '12:00',
          runAsSystem: true
        });
        loadScheduledTasks();
      } else {
        addToast({ message: res.message || 'Failed to create scheduled task', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to create scheduled task', type: 'error' });
    } finally {
      setCreatingTask(false);
    }
  };

  const handleCopyTask = (task: ScheduledTaskItem) => {
    const text = `Task Name: ${task.name}\nPath: ${task.path}\nFull Path: ${task.fullPath}\nStatus: ${task.state}\nAuthor: ${task.author || 'N/A'}\nNext Run: ${task.nextRun}\nLast Run: ${task.lastRun}\nLast Result: ${task.lastResult}\nAction: ${task.action || 'N/A'}\nDescription:\n${task.description || 'N/A'}`;
    navigator.clipboard.writeText(text);
    setCopiedTask(true);
    setTimeout(() => setCopiedTask(false), 2000);
    addToast({ message: 'Task details copied to clipboard', type: 'info' });
  };

  // Filter tasks
  const filteredTasks = tasks.filter(task => {
    // Status filter
    if (statusFilter !== 'All') {
      if (task.state.toLowerCase() !== statusFilter.toLowerCase()) return false;
    }

    // Search query
    if (searchQuery.trim()) {
      const q = searchQuery.toLowerCase();
      return (
        task.name.toLowerCase().includes(q) ||
        task.path.toLowerCase().includes(q) ||
        (task.author && task.author.toLowerCase().includes(q)) ||
        (task.action && task.action.toLowerCase().includes(q)) ||
        (task.description && task.description.toLowerCase().includes(q))
      );
    }
    return true;
  });

  const totalPages = Math.ceil(filteredTasks.length / itemsPerPage) || 1;
  const paginatedTasks = filteredTasks.slice((currentPage - 1) * itemsPerPage, currentPage * itemsPerPage);

  const getStatusBadge = (state: string) => {
    const s = (state || '').toLowerCase();
    if (s === 'running') {
      return (
        <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold uppercase tracking-wider bg-sky-500/15 text-sky-500 border border-sky-500/30 animate-pulse">
          <RotateCw size={11} className="animate-spin" /> Running
        </span>
      );
    }
    if (s === 'disabled') {
      return (
        <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold uppercase tracking-wider bg-slate-500/15 text-slate-400 border border-slate-500/30">
          <Pause size={11} /> Disabled
        </span>
      );
    }
    return (
      <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded text-[10px] font-bold uppercase tracking-wider bg-emerald-500/15 text-emerald-500 border border-emerald-500/30">
        <CheckCircle2 size={11} /> Ready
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
        <span className="text-cyan-500 dark:text-cyan-400 font-bold">Scheduled Tasks</span>
      </div>

      {/* Page Header matching Services & TaskManager Panels */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <CalendarClock size={24} className="text-cyan-500" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Scheduled Tasks
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-cyan-500/10 text-cyan-500 border-cyan-500/20">
                Task Automation
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName} • taskschd.msc
            </p>
          </div>
        </div>

        {/* Top Actions */}
        <div className="flex items-center gap-2 flex-wrap">
          <button
            onClick={() => setShowCreateModal(true)}
            className="px-3.5 py-1.5 bg-cyan-600 hover:bg-cyan-700 text-white rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors shadow-xs cursor-pointer"
          >
            <Plus size={13} />
            <span>Create Task</span>
          </button>

          <CustomSelect
            value={autoRefreshInterval}
            onChange={(val) => setAutoRefreshInterval(val)}
            options={AUTO_REFRESH_OPTIONS}
            className="w-40"
          />

          <button
            onClick={() => loadScheduledTasks()}
            disabled={loading}
            className="px-3 py-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
          >
            <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
            <span>Refresh</span>
          </button>
        </div>
      </div>

      {/* Filter / Search Bar */}
      <div className="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-3 gap-3 bg-[var(--bg-surface)] p-3.5 rounded-xl border border-[var(--border)] shadow-sm">
        {/* Status Filter */}
        <div>
          <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase mb-1 font-bold">Status Filter</label>
          <CustomSelect
            value={statusFilter}
            onChange={(val) => {
              setStatusFilter(val);
              setCurrentPage(1);
            }}
            options={STATUS_OPTIONS}
            className="w-full"
          />
        </div>

        {/* Search Query */}
        <div className="sm:col-span-2">
          <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase mb-1 font-bold">Search Tasks</label>
          <div className="relative">
            <Search size={13} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
            <input
              type="text"
              placeholder="Search by Task Name, Path, Action, Author..."
              value={searchQuery}
              onChange={(e) => {
                setSearchQuery(e.target.value);
                setCurrentPage(1);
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

      {/* Main Tasks Table */}
      <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] overflow-hidden shadow-sm">
        {loading && tasks.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-20 gap-3">
            <Loader2 size={32} className="animate-spin text-cyan-500" />
            <span className="text-xs font-mono text-[var(--text-muted)]">Querying remote scheduled tasks...</span>
          </div>
        ) : error ? (
          <div className="flex flex-col items-center justify-center py-16 px-4 text-center gap-3">
            <ShieldAlert size={36} className="text-rose-500" />
            <div className="max-w-md">
              <h3 className="text-sm font-bold text-[var(--text-primary)]">Unable to fetch scheduled tasks</h3>
              <p className="text-xs text-[var(--text-muted)] mt-1">{error.message}</p>
            </div>
            <button
              onClick={() => loadScheduledTasks()}
              className="mt-2 px-4 py-1.5 bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold hover:bg-[var(--border)] transition-colors"
            >
              Retry Query
            </button>
          </div>
        ) : filteredTasks.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-16 text-center gap-2">
            <CalendarClock size={32} className="text-[var(--text-muted)] opacity-40" />
            <span className="text-xs font-mono text-[var(--text-muted)]">No scheduled tasks found matching criteria.</span>
          </div>
        ) : (
          <>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs border-collapse">
                <thead>
                  <tr className="bg-[var(--bg-hover)] border-b border-[var(--border)] text-[10px] font-mono text-[var(--text-muted)] uppercase tracking-wider select-none">
                    <th className="py-2.5 px-4 font-bold w-28">Status</th>
                    <th className="py-2.5 px-4 font-bold">Task Name &amp; Path</th>
                    <th className="py-2.5 px-4 font-bold w-44">Next Run Time</th>
                    <th className="py-2.5 px-4 font-bold w-44">Last Run Time</th>
                    <th className="py-2.5 px-4 font-bold w-32">Last Result</th>
                    <th className="py-2.5 px-4 font-bold text-right w-36">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]/50">
                  {paginatedTasks.map((task, idx) => {
                    const taskPath = task.fullPath || task.path + '\\' + task.name;
                    const isRunning = actionPending[`run-${taskPath}`];
                    const isToggling = actionPending[`toggle-${taskPath}`];
                    const isDisabled = task.state.toLowerCase() === 'disabled';

                    return (
                      <tr
                        key={`${task.fullPath}-${idx}`}
                        onClick={() => setSelectedTask(task)}
                        className="hover:bg-[var(--bg-hover)]/70 transition-colors cursor-pointer group"
                      >
                        <td className="py-2.5 px-4 whitespace-nowrap">
                          {getStatusBadge(task.state)}
                        </td>
                        <td className="py-2.5 px-4">
                          <div className="font-semibold text-[var(--text-primary)] truncate max-w-[320px]">
                            {task.name}
                          </div>
                          <div className="font-mono text-[10px] text-[var(--text-muted)] truncate max-w-[320px]">
                            {task.path}
                          </div>
                        </td>
                        <td className="py-2.5 px-4 whitespace-nowrap font-mono text-[11px] text-[var(--text-muted)]">
                          {task.nextRun || 'N/A'}
                        </td>
                        <td className="py-2.5 px-4 whitespace-nowrap font-mono text-[11px] text-[var(--text-muted)]">
                          {task.lastRun || 'Never'}
                        </td>
                        <td className="py-2.5 px-4 whitespace-nowrap font-mono text-[11px]">
                          <span className={task.lastResult.startsWith('0') ? 'text-emerald-500 font-semibold' : 'text-amber-500 font-semibold'}>
                            {task.lastResult}
                          </span>
                        </td>
                        <td className="py-2.5 px-4 text-right whitespace-nowrap" onClick={e => e.stopPropagation()}>
                          <div className="flex items-center justify-end gap-1.5">
                            {/* Run Now */}
                            <button
                              onClick={(e) => handleRunTask(task, e)}
                              disabled={isRunning}
                              title="Run Task Now"
                              className="p-1.5 text-emerald-500 hover:bg-emerald-500/10 rounded-md transition-colors disabled:opacity-50"
                            >
                              {isRunning ? <Loader2 size={13} className="animate-spin" /> : <Play size={13} />}
                            </button>

                            {/* Enable/Disable Toggle */}
                            <button
                              onClick={(e) => handleToggleState(task, e)}
                              disabled={isToggling}
                              title={isDisabled ? 'Enable Task' : 'Disable Task'}
                              className={`p-1.5 rounded-md transition-colors disabled:opacity-50 ${isDisabled ? 'text-slate-400 hover:bg-slate-500/10' : 'text-cyan-500 hover:bg-cyan-500/10'}`}
                            >
                              {isToggling ? <Loader2 size={13} className="animate-spin" /> : isDisabled ? <ToggleLeft size={15} /> : <ToggleRight size={15} />}
                            </button>

                            {/* Delete */}
                            <button
                              onClick={(e) => {
                                e.stopPropagation();
                                setTaskToDelete(task);
                              }}
                              title="Delete Task"
                              className="p-1.5 text-rose-500 hover:bg-rose-500/10 rounded-md transition-colors"
                            >
                              <Trash2 size={13} />
                            </button>
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            {/* Pagination footer */}
            <div className="flex items-center justify-between px-4 py-3 border-t border-[var(--border)] text-xs text-[var(--text-muted)] font-mono">
              <div className="flex items-center gap-2">
                <span>Showing {Math.min((currentPage - 1) * itemsPerPage + 1, filteredTasks.length)} to {Math.min(currentPage * itemsPerPage, filteredTasks.length)} of {filteredTasks.length} tasks</span>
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

      {/* Task Details Modal */}
      {selectedTask && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl w-full max-w-2xl max-h-[85vh] flex flex-col shadow-2xl overflow-hidden animate-in fade-in zoom-in-95 duration-150">
            {/* Modal Header */}
            <div className="flex items-center justify-between px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-hover)]">
              <div className="flex items-center gap-2.5">
                <CalendarClock size={16} className="text-cyan-500" />
                <h3 className="text-sm font-bold text-[var(--text-primary)] truncate max-w-md">
                  {selectedTask.name}
                </h3>
              </div>
              <button
                onClick={() => setSelectedTask(null)}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--border)] transition-colors"
              >
                <X size={16} />
              </button>
            </div>

            {/* Modal Body */}
            <div className="p-5 overflow-y-auto space-y-4 text-xs">
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 bg-[var(--input-bg)] p-3 rounded-lg border border-[var(--border)]">
                <div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Status</div>
                  <div className="mt-0.5">{getStatusBadge(selectedTask.state)}</div>
                </div>
                <div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Author / Creator</div>
                  <div className="mt-1 font-semibold text-[var(--text-primary)] truncate">{selectedTask.author || 'System'}</div>
                </div>
                <div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Next Run</div>
                  <div className="mt-1 font-mono text-[11px] text-[var(--text-primary)]">{selectedTask.nextRun}</div>
                </div>
                <div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Last Run</div>
                  <div className="mt-1 font-mono text-[11px] text-[var(--text-primary)]">{selectedTask.lastRun}</div>
                </div>
              </div>

              <div>
                <div className="text-[11px] font-mono text-[var(--text-muted)] uppercase font-bold mb-1">
                  Full Path
                </div>
                <div className="p-2.5 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg font-mono text-xs text-[var(--text-primary)] select-all">
                  {selectedTask.fullPath}
                </div>
              </div>

              {selectedTask.action && (
                <div>
                  <div className="text-[11px] font-mono text-[var(--text-muted)] uppercase font-bold mb-1">
                    Action / Executable Command
                  </div>
                  <div className="p-2.5 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg font-mono text-xs text-[var(--text-primary)] whitespace-pre-wrap select-all max-h-32 overflow-y-auto">
                    {selectedTask.action}
                  </div>
                </div>
              )}

              {selectedTask.description && (
                <div>
                  <div className="text-[11px] font-mono text-[var(--text-muted)] uppercase font-bold mb-1">
                    Description
                  </div>
                  <div className="p-2.5 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg text-xs text-[var(--text-primary)] leading-relaxed">
                    {selectedTask.description}
                  </div>
                </div>
              )}

              <div className="grid grid-cols-2 gap-3 text-[11px] font-mono text-[var(--text-muted)] border-t border-[var(--border)] pt-3">
                <div>Last Result Code: <span className="text-[var(--text-primary)] font-bold">{selectedTask.lastResult}</span></div>
                <div>Computer: <span className="text-[var(--text-primary)]">{deviceName}</span></div>
              </div>
            </div>

            {/* Modal Footer */}
            <div className="flex items-center justify-between px-5 py-3 border-t border-[var(--border)] bg-[var(--bg-hover)]">
              <button
                onClick={() => handleCopyTask(selectedTask)}
                className="px-3 py-1.5 bg-[var(--input-bg)] hover:bg-[var(--border)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors"
              >
                {copiedTask ? <Check size={13} className="text-emerald-500" /> : <Copy size={13} />}
                <span>{copiedTask ? 'Copied!' : 'Copy Task Details'}</span>
              </button>

              <div className="flex items-center gap-2">
                <button
                  onClick={() => handleRunTask(selectedTask)}
                  className="px-3.5 py-1.5 bg-emerald-500 hover:bg-emerald-600 text-white rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors"
                >
                  <Play size={12} /> Run Task
                </button>
                <button
                  onClick={() => setSelectedTask(null)}
                  className="px-4 py-1.5 bg-[var(--border)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] rounded-lg text-xs font-bold transition-colors"
                >
                  Close
                </button>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* Delete Task Confirmation Modal */}
      {taskToDelete && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl w-full max-w-md p-5 space-y-4 shadow-2xl">
            <div className="flex items-start gap-3">
              <div className="p-2 rounded-lg bg-rose-500/10 text-rose-500 border border-rose-500/20">
                <AlertTriangle size={20} />
              </div>
              <div>
                <h3 className="text-sm font-bold text-[var(--text-primary)]">Delete Scheduled Task?</h3>
                <p className="text-xs text-[var(--text-muted)] mt-1">
                  Are you sure you want to permanently delete the scheduled task <span className="font-bold text-[var(--text-primary)]">{taskToDelete.name}</span> from <span className="font-bold text-[var(--text-primary)]">{deviceName}</span>?
                </p>
              </div>
            </div>

            <div className="flex items-center justify-end gap-2 pt-2 border-t border-[var(--border)]">
              <button
                onClick={() => setTaskToDelete(null)}
                disabled={deleting}
                className="px-3 py-1.5 bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold transition-colors"
              >
                Cancel
              </button>
              <button
                onClick={handleDeleteTask}
                disabled={deleting}
                className="px-3.5 py-1.5 bg-rose-500 hover:bg-rose-600 text-white rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors disabled:opacity-50"
              >
                {deleting && <Loader2 size={13} className="animate-spin" />}
                <span>{deleting ? 'Deleting...' : 'Yes, Delete Task'}</span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Create Scheduled Task Modal */}
      {showCreateModal && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl w-full max-w-lg shadow-2xl overflow-hidden animate-in fade-in zoom-in-95 duration-150">
            <form onSubmit={handleCreateTask}>
              {/* Modal Header */}
              <div className="flex items-center justify-between px-5 py-4 border-b border-[var(--border)] bg-[var(--bg-hover)]">
                <div className="flex items-center gap-2.5">
                  <div className="p-2 rounded-lg bg-cyan-500/10 text-cyan-500 border border-cyan-500/20">
                    <CalendarClock size={18} />
                  </div>
                  <div>
                    <h3 className="text-sm font-bold text-[var(--text-primary)]">Create Scheduled Task</h3>
                    <p className="text-[11px] text-[var(--text-muted)]">Deploy automated schedule on {deviceName}</p>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setShowCreateModal(false)}
                  className="p-1 text-[var(--text-muted)] hover:text-[var(--text-primary)] rounded-md hover:bg-[var(--border)] transition-colors"
                >
                  <X size={16} />
                </button>
              </div>

              {/* Modal Body */}
              <div className="p-5 space-y-4 max-h-[70vh] overflow-y-auto">
                <div>
                  <label className="block text-xs font-bold text-[var(--text-primary)] mb-1">
                    Task Name <span className="text-rose-500">*</span>
                  </label>
                  <input
                    type="text"
                    required
                    placeholder="e.g. DailyDiskClean or CustomBackup"
                    value={createForm.taskName}
                    onChange={(e) => setCreateForm(prev => ({ ...prev, taskName: e.target.value }))}
                    className="w-full px-3 py-2 bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs outline-none focus:border-cyan-500 transition-colors font-mono"
                  />
                  <p className="text-[10px] text-[var(--text-muted)] mt-1">Unique identifier for the scheduled task on the endpoint.</p>
                </div>

                <div>
                  <label className="block text-xs font-bold text-[var(--text-primary)] mb-1">
                    Program / Script Action <span className="text-rose-500">*</span>
                  </label>
                  <input
                    type="text"
                    required
                    placeholder="e.g. powershell.exe, cmd.exe, or C:\Scripts\run.bat"
                    value={createForm.actionPath}
                    onChange={(e) => setCreateForm(prev => ({ ...prev, actionPath: e.target.value }))}
                    className="w-full px-3 py-2 bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs outline-none focus:border-cyan-500 transition-colors font-mono"
                  />
                </div>

                <div>
                  <label className="block text-xs font-bold text-[var(--text-primary)] mb-1">
                    Arguments (Optional)
                  </label>
                  <input
                    type="text"
                    placeholder="e.g. -ExecutionPolicy Bypass -File C:\Scripts\clean.ps1"
                    value={createForm.arguments}
                    onChange={(e) => setCreateForm(prev => ({ ...prev, arguments: e.target.value }))}
                    className="w-full px-3 py-2 bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs outline-none focus:border-cyan-500 transition-colors font-mono"
                  />
                </div>

                <div className="grid grid-cols-2 gap-3">
                  <div>
                    <label className="block text-xs font-bold text-[var(--text-primary)] mb-1">
                      Trigger Schedule
                    </label>
                    <CustomSelect
                      value={createForm.triggerType}
                      onChange={(val) => setCreateForm(prev => ({ ...prev, triggerType: val }))}
                      options={TRIGGER_OPTIONS}
                      className="w-full"
                    />
                  </div>

                  {createForm.triggerType !== 'ONSTART' && createForm.triggerType !== 'ONLOGON' && (
                    <div>
                      <label className="block text-xs font-bold text-[var(--text-primary)] mb-1">
                        Start Time (HH:MM)
                      </label>
                      <input
                        type="time"
                        value={createForm.startTime}
                        onChange={(e) => setCreateForm(prev => ({ ...prev, startTime: e.target.value }))}
                        className="w-full px-3 py-1.5 bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs outline-none focus:border-cyan-500 transition-colors font-mono"
                      />
                    </div>
                  )}
                </div>

                <div className="pt-2 border-t border-[var(--border)]">
                  <label className="flex items-center gap-2.5 cursor-pointer">
                    <input
                      type="checkbox"
                      checked={createForm.runAsSystem}
                      onChange={(e) => setCreateForm(prev => ({ ...prev, runAsSystem: e.target.checked }))}
                      className="rounded border-[var(--border)] text-cyan-600 focus:ring-cyan-500 w-4 h-4 cursor-pointer"
                    />
                    <div>
                      <span className="text-xs font-bold text-[var(--text-primary)] block">Run with Highest Privileges (NT AUTHORITY\SYSTEM)</span>
                      <span className="text-[10px] text-[var(--text-muted)] block">Runs non-interactively in background even when no user is logged in.</span>
                    </div>
                  </label>
                </div>
              </div>

              {/* Modal Footer */}
              <div className="flex items-center justify-end gap-2 px-5 py-3 border-t border-[var(--border)] bg-[var(--bg-hover)]">
                <button
                  type="button"
                  onClick={() => setShowCreateModal(false)}
                  disabled={creatingTask}
                  className="px-3.5 py-1.5 bg-[var(--input-bg)] hover:bg-[var(--border)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold transition-colors"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={creatingTask}
                  className="px-4 py-1.5 bg-cyan-600 hover:bg-cyan-700 text-white rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer shadow-xs"
                >
                  {creatingTask && <Loader2 size={13} className="animate-spin" />}
                  <span>{creatingTask ? 'Creating Task...' : 'Create Scheduled Task'}</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
