/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/immutability */
 
 
 

import { useState, useEffect } from 'react';
import { Search, Check, ShieldAlert, RefreshCw, Trash2, ArrowRight, Package } from 'lucide-react';
import { api } from '../lib/api';

export default function SelfServicePortalView() {
  const [apps, setApps] = useState<any[]>([]);
  const [searchQuery, setSearchQuery] = useState('');
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [deviceId, setDeviceId] = useState<string | null>(null);
  const [orgId, setOrgId] = useState<string | null>(null);
  const [actionStatus, setActionStatus] = useState<{ text: string; type: 'success' | 'error' } | null>(null);
  const [processingAppId, setProcessingAppId] = useState<string | null>(null);

  useEffect(() => {
    const hash = window.location.hash;
    const query = hash.includes('?') ? hash.split('?')[1] : window.location.search;
    const params = new URLSearchParams(query);
    const id = params.get('deviceId');
    const org = params.get('orgId');
    setDeviceId(id);
    setOrgId(org);
    fetchApps(id || undefined, org || undefined);
  }, []);

  const fetchApps = async (id?: string, organizationId?: string) => {
    try {
      setIsLoading(true);
      const data = await api.getSelfServiceApps(id, organizationId);
      setApps(data);
    } catch (err: any) {
      setError(err.message || 'Failed to fetch self service apps');
    } finally {
      setIsLoading(false);
    }
  };

  const handleInstall = async (app: any) => {
    if (!deviceId) return;
    setProcessingAppId(app.id);
    setActionStatus(null);
    try {
      await api.installSelfServiceApp(deviceId, app.name, app.downloadUrl);
      setActionStatus({ text: `Installing ${app.name}...`, type: 'success' });
    } catch (err: any) {
      setActionStatus({ text: err.message || 'Install failed', type: 'error' });
    } finally {
      setProcessingAppId(null);
    }
  };

  const handleUninstall = async (app: any) => {
    if (!deviceId || !app.uninstallPath) return;
    setProcessingAppId(app.id);
    setActionStatus(null);
    try {
      await api.uninstallSelfServiceApp(deviceId, app.name, app.uninstallPath, app.uninstallArguments);
      setActionStatus({ text: `Uninstalling ${app.name}...`, type: 'success' });
    } catch (err: any) {
      setActionStatus({ text: err.message || 'Uninstall failed', type: 'error' });
    } finally {
      setProcessingAppId(null);
    }
  };

  const filteredApps = apps.filter(app => {
    return app.name?.toLowerCase().includes(searchQuery.toLowerCase()) ||
           app.description?.toLowerCase().includes(searchQuery.toLowerCase());
  });

  return (
    <div className="min-h-dvh bg-[var(--bg-app)] text-[var(--text-primary)] flex items-center justify-center p-4 pt-[max(1rem,env(safe-area-inset-top))] pb-[max(1rem,env(safe-area-inset-bottom))] font-sans selection:bg-[var(--accent-transparent)]">
      
      {/* Portal Card View */}
      <div className="w-full max-w-[460px] bg-[var(--bg-surface)] rounded-2xl border border-[var(--border)] shadow-xl flex flex-col h-[min(560px,calc(100dvh-2rem))] overflow-hidden">
        
        {/* Simple Search Header */}
        <div className="p-3 border-b border-[var(--border)] bg-[var(--bg-app)] shrink-0">
          <div className="relative">
            <span className="absolute inset-y-0 left-3 flex items-center pointer-events-none text-[var(--text-muted)]">
              <Search size={15} strokeWidth={1.5} />
            </span>
            <input 
              type="search" 
              placeholder="Search applications"
              enterKeyHint="search"
              aria-label="Search applications"
              className="block w-full pl-9 pr-3 py-2 bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] text-xs text-[var(--text-primary)] placeholder-[var(--text-muted)] focus:outline-none focus:border-[var(--input-focus-border)] transition-colors"
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
            />
          </div>
        </div>

        {/* Global Notifications Alert Banner */}
        {actionStatus && (
          <div
            role="alert"
            className={`p-2.5 mx-3 mt-3 rounded-[10px] text-xs font-medium flex items-center gap-2 border ${
              actionStatus.type === 'success'
                ? 'bg-emerald-500/10 text-emerald-500 border-emerald-500/25'
                : 'bg-rose-500/10 text-rose-500 border-rose-500/25'
            }`}
          >
            {actionStatus.type === 'success' ? <Check size={14} strokeWidth={1.5} /> : <ShieldAlert size={14} strokeWidth={1.5} />}
            <span className="truncate flex-1">{actionStatus.text}</span>
          </div>
        )}

        {/* Table/List Area */}
        <div className="flex-1 overflow-y-auto overscroll-contain p-3">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl overflow-hidden flex flex-col h-full">
            <div className="overflow-x-auto flex-1">
              <table className="w-full text-left border-collapse text-xs">
                <thead className="bg-[var(--bg-app)] border-b border-[var(--border)]">
                  <tr>
                    <th className="px-3 py-2.5 font-medium text-[11px] text-[var(--text-muted)]">Application</th>
                    <th className="px-3 py-2.5 font-medium text-[11px] text-[var(--text-muted)]">Status</th>
                    <th className="px-3 py-2.5 font-medium text-[11px] text-[var(--text-muted)] text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {isLoading ? (
                    [1, 2, 3].map(i => (
                      <tr key={i} className="animate-pulse">
                        <td colSpan={3} className="px-3 py-4 h-12 bg-[var(--bg-hover)] opacity-50"></td>
                      </tr>
                    ))
                  ) : error ? (
                    <tr>
                      <td colSpan={3} className="px-3 py-8 text-center text-rose-500 font-semibold">{error}</td>
                    </tr>
                  ) : filteredApps.length === 0 ? (
                    <tr>
                      <td colSpan={3} className="px-3 py-8 text-center text-[var(--text-muted)]">No applications found</td>
                    </tr>
                  ) : (
                    filteredApps.map(app => {
                      const isProcessing = processingAppId === app.id;

                      return (
                        <tr key={app.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                          {/* Application Info Cell */}
                          <td className="px-3 py-3">
                            <div className="flex items-center gap-2.5">
                              <div className="w-8 h-8 rounded-[9px] squircle bg-[var(--accent-transparent)] flex items-center justify-center text-[var(--accent)] shrink-0">
                                <Package size={16} strokeWidth={1.5} />
                              </div>
                              <div className="min-w-0">
                                <div className="font-medium text-[var(--text-primary)] leading-tight truncate">{app.name}</div>
                                <div className="text-[11px] text-[var(--text-muted)] mt-0.5 truncate">{app.category || 'Utility'}</div>
                              </div>
                            </div>
                          </td>

                          {/* Status Cell */}
                          <td className="px-3 py-3">
                            <span className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded-md bg-emerald-500/10 text-emerald-500 text-[11px] font-medium">
                              <span className="w-1.5 h-1.5 rounded-full bg-emerald-500" aria-hidden="true"></span>
                              Available
                            </span>
                          </td>

                          {/* Actions Cell */}
                          <td className="px-3 py-3 text-right">
                            <div className="flex items-center justify-end gap-1.5">
                              {deviceId ? (
                                <>
                                  <button 
                                    type="button"
                                    onClick={() => handleInstall(app)}
                                    disabled={isProcessing}
                                    className="squircle h-7 px-3 bg-[var(--accent)] text-[var(--accent-fg)] font-medium text-[11px] rounded-[9px] hover:opacity-90 active:scale-[0.97] transition-[opacity,transform] duration-100 ease-[var(--ease-out)] cursor-pointer disabled:opacity-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
                                  >
                                    {isProcessing ? 'Installing…' : 'Install'}
                                  </button>
                                  {app.uninstallPath && (
                                    <button 
                                      type="button"
                                      onClick={() => handleUninstall(app)}
                                      disabled={isProcessing}
                                      className="squircle h-7 px-3 bg-[var(--input-bg)] text-[var(--text-primary)] font-medium text-[11px] rounded-[9px] border border-[var(--border)] hover:bg-[var(--bg-hover)] active:scale-[0.97] transition-[background-color,transform] duration-100 ease-[var(--ease-out)] cursor-pointer disabled:opacity-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
                                    >
                                      Uninstall
                                    </button>
                                  )}
                                </>
                              ) : (
                                <a 
                                  href={app.downloadUrl ? (app.downloadUrl.startsWith('http') ? app.downloadUrl : `${window.location.origin}${app.downloadUrl}`) : '#'}
                                  target="_blank"
                                  rel="noopener noreferrer"
                                  className="squircle inline-flex items-center h-7 px-3 bg-[var(--accent)] text-[var(--accent-fg)] font-medium text-[11px] rounded-[9px] hover:opacity-90 active:scale-[0.97] transition-[opacity,transform] duration-100 ease-[var(--ease-out)] cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
                                >
                                  Download
                                </a>
                              )}
                            </div>
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>

            {/* Compact Footer Link */}
            <div className="p-2.5 bg-[var(--bg-app)] border-t border-[var(--border)] flex justify-center">
              <button 
                type="button"
                onClick={() => fetchApps(deviceId || undefined, orgId || undefined)}
                className="squircle px-3 py-1.5 rounded-[8px] text-[var(--accent)] text-xs font-medium hover:bg-[var(--bg-hover)] active:scale-[0.98] flex items-center gap-1.5 transition-[background-color,transform] duration-100 cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
              >
                Sync application catalog <ArrowRight size={12} strokeWidth={1.5} />
              </button>
            </div>
          </div>
        </div>

      </div>
    </div>
  );
}



