/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
 
 
 

import React, { useState, useEffect, useRef, useCallback } from 'react';
import { 
  Search, 
  Play, 
  Square, 
  RotateCw, 
  Settings, 
  Loader2, 
  ChevronLeft, 
  ChevronRight, 
  ShieldAlert
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface WindowsService {
  Name: string;
  DisplayName: string;
  Description: string;
  Status: string;
  StartupType: string;
  LogOnAs: string;
}

interface ServicesPanelProps {
  deviceId: string;
  deviceOS: string;
  deviceName: string;
  deviceGroup?: string;
  onClose: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

export default function ServicesPanel({ deviceId, deviceOS, deviceName, deviceGroup, onClose, onTabChange, onSearchChange }: ServicesPanelProps) {
  const [services, setServices] = useState<WindowsService[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState('All');
  const [startupFilter, setStartupFilter] = useState('All');
  const [actionsPending, setActionsPending] = useState<Record<string, boolean>>({});
  
  // Pagination
  const [currentPage, setCurrentPage] = useState(1);
  const itemsPerPage = 25;

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();

  const activeRequestId = useRef(0);

  const isNotWindows = deviceOS && (
    deviceOS.toLowerCase().includes('linux') || 
    deviceOS.toLowerCase().includes('ubuntu') || 
    deviceOS.toLowerCase().includes('mac') || 
    deviceOS.toLowerCase().includes('darwin')
  );
  const isWindows = !isNotWindows;

  const loadServices = useCallback(async () => {
    if (!isWindows) return;
    const currentReqId = ++activeRequestId.current;
    const abortController = new AbortController();
    // Safety net: abort after 25s (5s past server 20s timeout) so spinner never hangs forever
    const safetyTimeout = setTimeout(() => abortController.abort(), 25000);
    try {
      setLoading(true);
      setError(null);
      const data = await api.getServices(deviceId, abortController.signal);
      if (currentReqId === activeRequestId.current) {
        setServices(Array.isArray(data) ? data : []);
      }
    } catch (err: any) {
      if (currentReqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to fetch services list.';
        if (err.name === 'AbortError' || msg.includes('504') || msg.includes('timed out') || msg.includes('Gateway')) {
          setError({ message: 'Request timed out. The agent did not respond within 20 seconds. Make sure the Zepwire agent is running and connected.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log out and log back in.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You need Organization Administrator permissions to manage Windows Services.', type: 'auth' });
        } else if (msg.toLowerCase().includes('not online') || msg.toLowerCase().includes('not found') || msg.includes('404') || msg.includes('offline')) {
          setError({ message: 'Device is not connected to the server right now. The agent may need a moment to reconnect — try again in a few seconds.', type: 'offline' });
        } else {
          setError({ message: msg, type: 'generic' });
        }
      }
    } finally {
      clearTimeout(safetyTimeout);
      if (currentReqId === activeRequestId.current) {
        setLoading(false);
      }
    }
  }, [deviceId, isWindows]);

  useEffect(() => {
    setCurrentPage(1);
    loadServices();
  }, [loadServices]);

  const handleAction = async (serviceName: string, action: string, startupType?: string) => {
    try {
      setActionsPending(prev => ({ ...prev, [serviceName]: true }));
      const res = await api.controlService(deviceId, serviceName, action, startupType);
      if (res.success) {
        addToast({ 
          message: `Service '${serviceName}' ${action === 'setStartupType' ? 'startup type updated to ' + startupType : action + 'ed'} successfully.`, 
          type: 'success' 
        });
        await loadServices();
      } else {
        addToast({ message: res.message || 'Failed to execute service action.', type: 'error' });
      }
    } catch (err: any) {
      console.error(err);
      addToast({ message: err.message || 'Failed to control service.', type: 'error' });
    } finally {
      setActionsPending(prev => ({ ...prev, [serviceName]: false }));
    }
  };

  // Filter services
  const filteredServices = services.filter(service => {
    const query = searchQuery.toLowerCase();
    const matchesSearch = 
      service.Name.toLowerCase().includes(query) ||
      service.DisplayName.toLowerCase().includes(query) ||
      (service.Description && service.Description.toLowerCase().includes(query));

    const matchesStatus = 
      statusFilter === 'All' ||
      (statusFilter === 'Running' && service.Status === 'Running') ||
      (statusFilter === 'Stopped' && service.Status === 'Stopped');

    const matchesStartup =
      startupFilter === 'All' ||
      (startupFilter === 'Automatic' && (service.StartupType === 'Automatic' || service.StartupType === 'AutomaticDelayedStart')) ||
      (startupFilter === 'Manual' && service.StartupType === 'Manual') ||
      (startupFilter === 'Disabled' && service.StartupType === 'Disabled');

    return matchesSearch && matchesStatus && matchesStartup;
  });

  // Pagination Math
  const totalItems = filteredServices.length;
  const totalPages = Math.ceil(totalItems / itemsPerPage) || 1;
  const startIndex = (currentPage - 1) * itemsPerPage;
  const endIndex = Math.min(startIndex + itemsPerPage, totalItems);
  const paginatedServices = filteredServices.slice(startIndex, endIndex);

  return (
    <div ref={panelRef} className="w-full space-y-6">
      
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
        <span className="text-indigo-600 dark:text-indigo-400 font-bold">Active Services</span>
      </div>

      {/* Page Header */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <Settings size={24} className="text-slate-500 animate-spin-slow" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Windows Services
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-indigo-50 dark:bg-indigo-500/10 text-indigo-700 dark:text-indigo-400 border-indigo-200 dark:border-indigo-500/20">
                Active Manager
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName} {'•'} services.msc
            </p>
          </div>
        </div>
      </div>

      {/* Content Area Card */}
      <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-3xs overflow-hidden flex flex-col text-[var(--text-primary)]">
        {!isWindows ? (
          <div className="flex flex-col items-center justify-center p-12 text-center gap-3 text-[var(--text-muted)]">
            <ShieldAlert size={40} className="text-[#f59e0b]" />
            <h3 className="text-xs font-bold text-[var(--text-primary)]">Platform Not Supported</h3>
            <p className="text-xs max-w-md text-[var(--text-muted)]">
              Windows Services Management is only available on devices running Microsoft Windows. 
              This device is currently reporting as <span className="text-[#f59e0b] font-semibold">{deviceOS || 'Unknown'}</span>.
            </p>
          </div>
        ) : (
          <div className="flex flex-col min-h-0">
            
            {/* Filter Bar */}
            <div className="p-4 bg-[var(--bg-surface)] border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3 shrink-0">
              <div className="flex items-center gap-2 flex-1 min-w-[240px]">
                <div className="relative flex-1">
                  <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
                  <input
                    type="text"
                    placeholder="Search by name, display name, description..."
                    className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg py-1.5 pl-8 pr-3 text-xs outline-none focus:border-[var(--input-focus-border)] text-[var(--text-primary)] placeholder:text-[var(--text-muted)]"
                    value={searchQuery}
                    onChange={(e) => {
                      setSearchQuery(e.target.value);
                      setCurrentPage(1);
                    }}
                  />
                </div>
                
                <button
                  onClick={() => loadServices()}
                  disabled={loading}
                  className="p-2 hover:bg-[var(--bg-hover)] rounded-lg text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors disabled:opacity-50 cursor-pointer"
                  title="Reload Services List"
                >
                  <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
                </button>
              </div>

              <div className="flex items-center gap-2 min-w-[300px]">
                <CustomSelect
                  value={statusFilter}
                  options={[
                    { value: 'All', label: 'Status: All' },
                    { value: 'Running', label: 'Running' },
                    { value: 'Stopped', label: 'Stopped' }
                  ]}
                  onChange={val => {
                    setStatusFilter(val);
                    setCurrentPage(1);
                  }}
                />

                <CustomSelect
                  value={startupFilter}
                  options={[
                    { value: 'All', label: 'Startup: All' },
                    { value: 'Automatic', label: 'Automatic' },
                    { value: 'Manual', label: 'Manual' },
                    { value: 'Disabled', label: 'Disabled' }
                  ]}
                  onChange={val => {
                    setStartupFilter(val);
                    setCurrentPage(1);
                  }}
                />
              </div>
            </div>

            {/* Table */}
            <div className="overflow-x-auto bg-[var(--bg-surface)] min-h-[300px]">
              {loading ? (
                <div className="py-20 flex flex-col items-center justify-center gap-2 text-[var(--text-muted)]">
                  <Loader2 size={24} className="animate-spin text-sky-500" />
                  <span className="text-xs font-semibold">Querying services.msc on agent...</span>
                </div>
              ) : error ? (
                <div className="py-16 flex flex-col items-center justify-center gap-3 px-8 text-center">
                  <ShieldAlert size={36} className={error.type === 'auth' ? 'text-rose-400' : 'text-amber-400'} />
                  <div>
                    <p className="text-xs font-bold text-[var(--text-primary)] mb-1">
                      {error.type === 'auth' ? 'Permission Denied' : error.type === 'offline' ? 'Device Offline' : 'Error Loading Services'}
                    </p>
                    <p className="text-xs text-[var(--text-muted)] max-w-md">{error.message}</p>
                  </div>
                  <button
                    onClick={() => loadServices()}
                    className="mt-2 px-4 py-1.5 text-xs font-semibold bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg hover:bg-[var(--border)] transition-colors cursor-pointer"
                  >
                    Retry
                  </button>
                </div>
              ) : filteredServices.length === 0 ? (
                <div className="py-20 text-center text-xs text-[var(--text-muted)] font-sans">
                  No services found matching current filters
                </div>
              ) : (
                <table className="w-full text-left border-collapse text-xs">
                  <thead>
                    <tr className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-mono text-[9px] font-black tracking-wider uppercase select-none">
                      <th className="px-5 py-2.5">Service Name</th>
                      <th className="px-5 py-2.5">Description</th>
                      <th className="px-5 py-2.5">Status</th>
                      <th className="px-5 py-2.5">Startup Type</th>
                      <th className="px-5 py-2.5">Log On As</th>
                      <th className="px-5 py-2.5 text-right pr-6">Operations</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)] font-sans text-[var(--text-primary)]">
                    {paginatedServices.map((service) => {
                      const isRunning = service.Status.toLowerCase() === 'running';
                      const isPending = actionsPending[service.Name];
                      
                      return (
                        <tr key={service.Name} className="hover:bg-[var(--bg-hover)] transition-colors">
                          <td className="px-5 py-3">
                            <div className="font-semibold text-[var(--text-primary)]">{service.DisplayName}</div>
                            <div className="text-[10px] text-[var(--text-muted)] font-mono">{service.Name}</div>
                          </td>
                          <td className="px-5 py-3 max-w-[280px] truncate text-[var(--text-muted)]" title={service.Description}>
                            {service.Description || <span className="text-[var(--text-muted)] opacity-50 italic">No description</span>}
                          </td>
                          <td className="px-5 py-3">
                            <span className={`px-2 py-0.5 rounded text-[10px] font-bold border uppercase ${
                              isRunning
                                ? 'bg-emerald-500/10 text-emerald-500 border-emerald-500/20'
                                : 'bg-[var(--input-bg)] text-[var(--text-muted)] border border-[var(--border)]'
                            }`}>
                              {service.Status}
                            </span>
                          </td>
                          <td className="px-5 py-3 font-semibold text-[var(--text-primary)]">
                            {service.StartupType === 'AutomaticDelayedStart' ? 'Automatic (Delayed Start)' : service.StartupType}
                          </td>
                          <td className="px-5 py-3 font-mono text-[10px] text-[var(--text-muted)]">
                            {service.LogOnAs}
                          </td>
                          <td className="px-5 py-3 text-right pr-6" onClick={(e) => e.stopPropagation()}>
                            <div className="flex items-center justify-end gap-1.5">
                              {isPending ? (
                                <Loader2 size={12} className="animate-spin text-sky-500 mr-2" />
                              ) : (
                                <>
                                  {/* Start */}
                                  <button
                                    onClick={() => handleAction(service.Name, 'start')}
                                    disabled={isRunning}
                                    className="p-1 hover:bg-emerald-500/10 text-[var(--text-muted)] hover:text-emerald-500 rounded disabled:opacity-30 disabled:hover:bg-transparent cursor-pointer"
                                    title="Start Service"
                                  >
                                    <Play size={12} fill={isRunning ? 'none' : 'currentColor'} />
                                  </button>

                                  {/* Stop */}
                                  <button
                                    onClick={() => handleAction(service.Name, 'stop')}
                                    disabled={!isRunning}
                                    className="p-1 hover:bg-rose-500/10 text-[var(--text-muted)] hover:text-rose-500 rounded disabled:opacity-30 disabled:hover:bg-transparent cursor-pointer"
                                    title="Stop Service"
                                  >
                                    <Square size={11} fill={!isRunning ? 'none' : 'currentColor'} />
                                  </button>

                                  {/* Restart */}
                                  <button
                                    onClick={() => handleAction(service.Name, 'restart')}
                                    disabled={!isRunning}
                                    className="p-1 hover:bg-sky-500/10 text-[var(--text-muted)] hover:text-sky-500 rounded disabled:opacity-30 disabled:hover:bg-transparent cursor-pointer"
                                    title="Restart Service"
                                  >
                                    <RotateCw size={12} />
                                  </button>
                                </>
                              )}

                              {/* Startup Type Config */}
                              <div className="min-w-[130px]">
                                <CustomSelect
                                  value={service.StartupType}
                                  options={[
                                    { value: 'Automatic', label: 'Automatic' },
                                    { value: 'AutomaticDelayedStart', label: 'Delayed Start' },
                                    { value: 'Manual', label: 'Manual' },
                                    { value: 'Disabled', label: 'Disabled' }
                                  ]}
                                  onChange={val => handleAction(service.Name, 'setStartupType', val)}
                                  buttonClassName="h-7 px-2 text-[10px]"
                                />
                              </div>
                            </div>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              )}
            </div>

            {/* Pagination Footer */}
            <div className="px-6 py-3 border-t border-[var(--border)] bg-[var(--bg-surface)] flex items-center justify-between shrink-0 text-xs text-[var(--text-muted)]">
              <span className="text-[11px]">
                Showing <span className="font-semibold text-[var(--text-primary)] font-mono">{startIndex + 1}</span> to{' '}
                <span className="font-semibold text-[var(--text-primary)] font-mono">{endIndex}</span> of{' '}
                <span className="font-semibold text-[var(--text-primary)] font-mono">{totalItems}</span> services
              </span>
              
              <div className="flex items-center gap-1">
                <button
                  disabled={currentPage === 1 || loading}
                  onClick={() => setCurrentPage(prev => Math.max(1, prev - 1))}
                  className="p-1 border border-[var(--border)] bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] disabled:opacity-40 text-[var(--text-primary)] rounded transition-all cursor-pointer"
                >
                  <ChevronLeft size={13} />
                </button>
                <span className="text-[11px] px-2 text-[var(--text-muted)]">
                  Page <span className="font-semibold text-[var(--text-primary)]">{currentPage}</span> of{' '}
                  <span className="font-semibold text-[var(--text-primary)]">{totalPages}</span>
                </span>
                <button
                  disabled={currentPage === totalPages || loading}
                  onClick={() => setCurrentPage(prev => Math.min(totalPages, prev + 1))}
                  className="p-1 border border-[var(--border)] bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] disabled:opacity-40 text-[var(--text-primary)] rounded transition-all cursor-pointer"
                >
                  <ChevronRight size={13} />
                </button>
              </div>
            </div>

          </div>
        )}
      </div>
    </div>
  );
}



