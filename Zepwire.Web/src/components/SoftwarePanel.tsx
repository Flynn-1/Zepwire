/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
import React, { useState, useEffect, useRef, useCallback } from 'react';
import { 
  Search, 
  Trash2, 
  RotateCw, 
  Loader2, 
  ChevronLeft, 
  ShieldAlert,
  Package,
  AlertTriangle
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface SoftwareItem {
  Name: string;
  Version: string;
  Publisher: string;
  InstallDate: string;
  UninstallString: string;
  Architecture: string;
}

interface SoftwarePanelProps {
  deviceId: string;
  deviceOS: string;
  deviceName: string;
  deviceGroup?: string;
  onClose: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

export default function SoftwarePanel({ deviceId, deviceOS, deviceName, deviceGroup, onClose, onTabChange, onSearchChange }: SoftwarePanelProps) {
  const [softwareList, setSoftwareList] = useState<SoftwareItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [archFilter, setArchFilter] = useState('All');
  const [actionsPending, setActionsPending] = useState<Record<string, boolean>>({});
  
  // Uninstall Modal State
  const [targetSoftware, setTargetSoftware] = useState<SoftwareItem | null>(null);
  const [showUninstallModal, setShowUninstallModal] = useState(false);

  // Pagination
  const [currentPage, setCurrentPage] = useState(1);
  const [itemsPerPage, setItemsPerPage] = useState(25);

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();
  const activeRequestId = useRef(0);

  const loadSoftware = useCallback(async (forceRefresh: boolean = false) => {
    const currentReqId = ++activeRequestId.current;
    const abortController = new AbortController();
    const safetyTimeout = setTimeout(() => abortController.abort(), 30000);

    try {
      setLoading(true);
      setError(null);
      const data = await api.getSoftware(deviceId, forceRefresh, abortController.signal);
      if (currentReqId === activeRequestId.current) {
        const rawList = Array.isArray(data) ? data : [];
        const normalized: SoftwareItem[] = rawList.map((item: any) => ({
          Name: item.Name || item.name || '',
          Version: item.Version || item.version || '',
          Publisher: item.Publisher || item.publisher || '',
          InstallDate: item.InstallDate || item.installDate || '',
          UninstallString: item.UninstallString || item.uninstallString || '',
          Architecture: item.Architecture || item.architecture || ''
        }));
        setSoftwareList(normalized);
      }
    } catch (err: any) {
      if (currentReqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to fetch installed software list.';
        if (err.name === 'AbortError' || msg.includes('504') || msg.includes('timed out')) {
          setError({ message: 'Request timed out waiting for agent response. Make sure the Zepwire agent is running and connected.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log in again.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You do not have permissions to view software inventory.', type: 'auth' });
        } else if (msg.toLowerCase().includes('not online') || msg.includes('404')) {
          setError({ message: 'Device is offline or not connected to the server.', type: 'offline' });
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
  }, [deviceId]);

  useEffect(() => {
    loadSoftware();
  }, [loadSoftware]);

  const handleUninstall = async () => {
    if (!targetSoftware) return;

    const softName = targetSoftware.Name;
    setActionsPending(prev => ({ ...prev, [softName]: true }));
    setShowUninstallModal(false);

    try {
      const res = await api.uninstallSoftware(deviceId, softName, targetSoftware.UninstallString);
      if (res.success) {
        addToast({ message: `Silent uninstallation dispatched for ${softName}.`, type: 'success' });
      } else {
        addToast({ message: res.message || `Failed to uninstall ${softName}`, type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || `Error triggering uninstallation for ${softName}`, type: 'error' });
    } finally {
      setActionsPending(prev => ({ ...prev, [softName]: false }));
      setTargetSoftware(null);
    }
  };

  // Filtering & Sorting
  const filteredSoftware = softwareList.filter(item => {
    const matchesSearch = !searchQuery.trim() || (
      item.Name.toLowerCase().includes(searchQuery.toLowerCase()) ||
      (item.Publisher && item.Publisher.toLowerCase().includes(searchQuery.toLowerCase())) ||
      (item.Version && item.Version.toLowerCase().includes(searchQuery.toLowerCase()))
    );

    const matchesArch = archFilter === 'All' || item.Architecture === archFilter;
    return matchesSearch && matchesArch;
  });

  // Pagination calculation
  const totalItems = filteredSoftware.length;
  const totalPages = Math.ceil(totalItems / itemsPerPage) || 1;
  const validCurrentPage = Math.min(currentPage, totalPages);
  const startIndex = (validCurrentPage - 1) * itemsPerPage;
  const endIndex = Math.min(startIndex + itemsPerPage, totalItems);
  const paginatedSoftware = filteredSoftware.slice(startIndex, endIndex);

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
        <span className="text-sky-500 dark:text-sky-400 font-bold">Installed Software</span>
      </div>

      {/* Page Header matching ServicesPanel */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <Package size={24} className="text-sky-600" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Installed Software
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-sky-50 dark:bg-sky-500/10 text-sky-700 dark:text-sky-400 border-sky-200 dark:border-sky-500/20">
                {softwareList.length} Installed
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName || deviceId} &bull; software inventory & package uninstaller
            </p>
          </div>
        </div>
      </div>

      {/* Content Area Card matching ServicesPanel */}
      <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-3xs overflow-hidden flex flex-col text-[var(--text-primary)]">
        <div className="flex flex-col min-h-0">
          
          {/* Filter Bar */}
          <div className="p-4 bg-[var(--bg-surface)] border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3 shrink-0">
            <div className="flex items-center gap-2 flex-1 min-w-[240px]">
              <div className="relative flex-1">
                <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
                <input
                  type="text"
                  placeholder="Search by software name, publisher, version..."
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg py-1.5 pl-8 pr-3 text-xs outline-none focus:border-[var(--input-focus-border)] text-[var(--text-primary)] placeholder:text-[var(--text-muted)]"
                  value={searchQuery}
                  onChange={(e) => {
                    setSearchQuery(e.target.value);
                    setCurrentPage(1);
                  }}
                />
              </div>
              
              <button
                onClick={() => loadSoftware(true)}
                disabled={loading}
                className="p-2 hover:bg-[var(--bg-hover)] rounded-lg text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors disabled:opacity-50 cursor-pointer"
                title="Force Live Scan & Sync Software List"
              >
                <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
              </button>
            </div>

            <div className="flex items-center gap-2 min-w-[200px]">
              <CustomSelect
                value={archFilter}
                options={[
                  { value: 'All', label: 'Architecture: All' },
                  { value: '64-bit', label: '64-bit' },
                  { value: '32-bit', label: '32-bit' },
                  { value: 'User', label: 'User Level' }
                ]}
                onChange={val => {
                  setArchFilter(val);
                  setCurrentPage(1);
                }}
              />
            </div>
          </div>

          {/* Table View */}
          <div className="overflow-x-auto bg-[var(--bg-surface)] min-h-[300px]">
            {loading ? (
              <div className="py-20 flex flex-col items-center justify-center gap-2 text-[var(--text-muted)]">
                <Loader2 size={24} className="animate-spin text-sky-500" />
                <span className="text-xs font-semibold">Querying software inventory on agent...</span>
              </div>
            ) : error ? (
              <div className="py-16 flex flex-col items-center justify-center gap-3 px-8 text-center">
                <ShieldAlert size={36} className={error.type === 'auth' ? 'text-rose-400' : 'text-amber-400'} />
                <div>
                  <p className="text-xs font-bold text-[var(--text-primary)] mb-1">
                    {error.type === 'auth' ? 'Permission Denied' : error.type === 'offline' ? 'Device Offline' : 'Error Loading Software'}
                  </p>
                  <p className="text-xs text-[var(--text-muted)] max-w-md">{error.message}</p>
                </div>
                <button
                  onClick={() => loadSoftware()}
                  className="mt-2 px-4 py-1.5 text-xs font-semibold bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg hover:bg-[var(--border)] transition-colors cursor-pointer"
                >
                  Retry
                </button>
              </div>
            ) : paginatedSoftware.length === 0 ? (
              <div className="py-20 text-center text-xs text-[var(--text-muted)] font-sans">
                No installed software matching current search filters
              </div>
            ) : (
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-mono text-[9px] font-black tracking-wider uppercase select-none">
                    <th className="px-5 py-2.5">Software Name</th>
                    <th className="px-5 py-2.5">Publisher</th>
                    <th className="px-5 py-2.5">Architecture</th>
                    <th className="px-5 py-2.5 text-right">Version</th>
                    <th className="px-5 py-2.5 text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)] font-sans text-[var(--text-primary)]">
                  {paginatedSoftware.map((item, idx) => {
                    const isPending = !!actionsPending[item.Name];
                    return (
                      <tr 
                        key={`${item.Name}-${idx}`} 
                        className="hover:bg-[var(--bg-hover)] transition-colors group"
                      >
                        {/* Software Name */}
                        <td className="px-5 py-3 font-semibold text-[var(--text-primary)]">
                          {item.Name}
                        </td>

                        {/* Publisher */}
                        <td className="px-5 py-3 text-[var(--text-muted)]">
                          {item.Publisher || 'N/A'}
                        </td>

                        {/* Architecture */}
                        <td className="px-5 py-3">
                          <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-mono font-bold bg-[var(--input-bg)] text-[var(--text-muted)] border border-[var(--border)]">
                            {item.Architecture || 'N/A'}
                          </span>
                        </td>

                        {/* Version */}
                        <td className="px-5 py-3 text-right font-mono text-[var(--text-muted)]">
                          {item.Version || 'N/A'}
                        </td>

                        {/* Action - Silent Uninstall */}
                        <td className="px-5 py-3 text-right">
                          <button
                            onClick={() => {
                              setTargetSoftware(item);
                              setShowUninstallModal(true);
                            }}
                            disabled={isPending}
                            className="inline-flex items-center gap-1 px-2.5 py-1 rounded-md text-xs font-semibold text-rose-500 bg-rose-500/10 border border-rose-500/20 hover:bg-rose-500/20 transition-colors disabled:opacity-50 cursor-pointer"
                            title={`Silently Uninstall ${item.Name}`}
                          >
                            {isPending ? (
                              <Loader2 size={13} className="animate-spin" />
                            ) : (
                              <Trash2 size={13} />
                            )}
                            <span>Uninstall</span>
                          </button>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            )}
          </div>

          {/* Pagination Footer */}
          {!loading && !error && filteredSoftware.length > 0 && (
            <div className="p-3.5 bg-[var(--bg-surface)] border-t border-[var(--border)] flex flex-wrap items-center justify-between gap-3 text-xs text-[var(--text-muted)]">
              <div>
                Showing <span className="font-semibold text-[var(--text-primary)]">{startIndex + 1}</span> to <span className="font-semibold text-[var(--text-primary)]">{endIndex}</span> of <span className="font-semibold text-[var(--text-primary)]">{totalItems}</span> entries
              </div>

              <div className="flex items-center gap-4">
                <div className="flex items-center gap-1">
                  <button
                    onClick={() => setCurrentPage(prev => Math.max(1, prev - 1))}
                    disabled={validCurrentPage === 1}
                    className="px-2.5 py-1 rounded border border-[var(--border)] bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] disabled:opacity-40 font-semibold text-[var(--text-primary)] text-xs transition-colors cursor-pointer"
                  >
                    Previous
                  </button>
                  <span className="px-3 py-1 font-mono text-xs font-bold text-[var(--text-primary)]">
                    {validCurrentPage} / {totalPages}
                  </span>
                  <button
                    onClick={() => setCurrentPage(prev => Math.min(totalPages, prev + 1))}
                    disabled={validCurrentPage === totalPages}
                    className="px-2.5 py-1 rounded border border-[var(--border)] bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] disabled:opacity-40 font-semibold text-[var(--text-primary)] text-xs transition-colors cursor-pointer"
                  >
                    Next
                  </button>
                </div>

                <div className="w-28">
                  <CustomSelect
                    value={itemsPerPage.toString()}
                    options={[
                      { value: '25', label: '25 / page' },
                      { value: '50', label: '50 / page' },
                      { value: '100', label: '100 / page' }
                    ]}
                    onChange={val => {
                      setItemsPerPage(Number(val));
                      setCurrentPage(1);
                    }}
                  />
                </div>
              </div>
            </div>
          )}
        </div>
      </div>

      {/* Uninstall Confirmation Modal */}
      {showUninstallModal && targetSoftware && (
        <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl max-w-md w-full p-6 shadow-2xl space-y-4 text-[var(--text-primary)]">
            <div className="flex items-start gap-3">
              <div className="p-2.5 bg-rose-500/10 border border-rose-500/20 text-rose-500 rounded-lg shrink-0">
                <AlertTriangle size={24} />
              </div>
              <div>
                <h3 className="text-base font-bold text-[var(--text-primary)]">Uninstall Software</h3>
                <p className="text-xs text-[var(--text-muted)] mt-1">
                  Are you sure you want to silently uninstall <strong className="text-[var(--text-primary)]">{targetSoftware.Name}</strong> on device <strong className="text-[var(--text-primary)]">{deviceName || deviceId}</strong>?
                </p>
              </div>
            </div>

            <div className="bg-[var(--input-bg)] p-3 rounded-lg text-xs text-[var(--text-primary)] space-y-1 border border-[var(--border)] font-mono">
              <div><span className="text-[var(--text-muted)]">Software:</span> {targetSoftware.Name}</div>
              <div><span className="text-[var(--text-muted)]">Version:</span> {targetSoftware.Version || 'N/A'}</div>
              {targetSoftware.Publisher && (
                <div><span className="text-[var(--text-muted)]">Publisher:</span> {targetSoftware.Publisher}</div>
              )}
              <div className="text-emerald-500 pt-1 font-sans text-[11px]">
                &check; Execution will run silently in the background with zero user prompts.
              </div>
            </div>

            <div className="flex justify-end gap-3 pt-2">
              <button
                onClick={() => {
                  setShowUninstallModal(false);
                  setTargetSoftware(null);
                }}
                className="px-4 py-2 text-xs font-semibold text-[var(--text-primary)] hover:bg-[var(--bg-hover)] bg-[var(--input-bg)] border border-[var(--border)] rounded-lg transition-colors cursor-pointer"
              >
                Cancel
              </button>
              <button
                onClick={handleUninstall}
                className="px-4 py-2 text-xs font-semibold text-white bg-rose-600 hover:bg-rose-500 rounded-lg transition-colors shadow-xs flex items-center gap-1.5 cursor-pointer"
              >
                <Trash2 size={14} />
                <span>Confirm Uninstall</span>
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
