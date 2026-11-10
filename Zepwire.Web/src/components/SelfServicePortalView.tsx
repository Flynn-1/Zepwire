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
    <div className="min-h-screen bg-[var(--bg-app)] text-[var(--text-primary)] flex items-center justify-center p-3 font-sans selection:bg-[var(--accent-transparent)]">
      
      {/* Minimalist Portal Card View matching reference layout */}
      <div className="w-full max-w-[420px] bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-xl flex flex-col h-[520px] overflow-hidden">
        
        {/* Simple Search Header */}
        <div className="p-3 border-b border-[var(--border)] bg-[var(--bg-app)] shrink-0">
          <div className="relative">
            <span className="absolute inset-y-0 left-3 flex items-center pointer-events-none text-[var(--text-muted)]">
              <Search size={14} />
            </span>
            <input 
              type="text" 
              placeholder="Search featured applications..." 
              className="block w-full pl-9 pr-3 py-1.5 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg text-xs text-[var(--text-primary)] placeholder-[var(--text-muted)] focus:outline-none focus:border-[var(--input-focus-border)] transition-colors"
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
            />
          </div>
        </div>

        {/* Global Notifications Alert Banner */}
        {actionStatus && (
          <div
            role="alert"
            className={`p-2 mx-3 mt-3 rounded text-[10px] font-medium flex items-center gap-1.5 border animate-in slide-in-from-top-1 duration-200 ${
              actionStatus.type === 'success'
                ? 'bg-green-500/10 text-green-500 border-green-500/30'
                : 'bg-rose-500/10 text-rose-500 border-rose-500/30'
            }`}
          >
            {actionStatus.type === 'success' ? <Check size={12} /> : <ShieldAlert size={12} />}
            <span className="truncate flex-1">{actionStatus.text}</span>
          </div>
        )}

        {/* Table/List Area */}
        <div className="flex-1 overflow-y-auto p-3">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg overflow-hidden flex flex-col h-full">
            <div className="overflow-x-auto flex-1">
              <table className="w-full text-left border-collapse text-[11px]">
                <thead className="bg-[var(--bg-app)] border-b border-[var(--border)]">
                  <tr>
                    <th className="px-3 py-2 font-mono text-[9px] text-[var(--text-muted)] uppercase tracking-wider">Application</th>
                    <th className="px-3 py-2 font-mono text-[9px] text-[var(--text-muted)] uppercase tracking-wider">Status</th>
                    <th className="px-3 py-2 font-mono text-[9px] text-[var(--text-muted)] uppercase tracking-wider text-right">Actions</th>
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
                          <td className="px-3 py-2.5">
                            <div className="flex items-center gap-2.5">
                              <div className="w-6 h-6 rounded bg-[var(--accent-transparent)] flex items-center justify-center text-[var(--accent)]">
                                <Package size={14} />
                              </div>
                              <div>
                                <div className="font-semibold text-[var(--text-primary)] leading-none">{app.name}</div>
                                <div className="text-[8px] text-[var(--text-muted)] font-mono mt-0.5">{app.category || 'Browser'}</div>
                              </div>
                            </div>
                          </td>

                          {/* Status Cell */}
                          <td className="px-3 py-2.5">
                            <span className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded bg-emerald-500/10 text-emerald-500 text-[9px] font-bold uppercase">
                              <span className="w-1 h-1 rounded-full bg-emerald-500 animate-pulse"></span>
                              Active
                            </span>
                          </td>

                          {/* Actions Cell */}
                          <td className="px-3 py-2.5 text-right">
                            <div className="flex items-center justify-end gap-1.5">
                              {deviceId ? (
                                <>
                                  <button 
                                    onClick={() => handleInstall(app)}
                                    disabled={isProcessing}
                                    className="px-2.5 py-1 bg-[var(--accent)] text-[var(--accent-fg)] font-bold text-[10px] rounded hover:opacity-90 transition-opacity cursor-pointer disabled:opacity-50"
                                  >
                                    {isProcessing ? '...' : 'Install'}
                                  </button>
                                  {app.uninstallPath && (
                                    <button 
                                      onClick={() => handleUninstall(app)}
                                      disabled={isProcessing}
                                      className="px-2.5 py-1 bg-[var(--input-bg)] text-[var(--text-primary)] font-bold text-[10px] rounded border border-[var(--border)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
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
                                  className="px-2.5 py-1 bg-[var(--accent)] text-[var(--accent-fg)] font-bold text-[10px] rounded hover:opacity-90 transition-opacity cursor-pointer"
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
            <div className="p-2 bg-[var(--bg-app)] border-t border-[var(--border)] flex justify-center">
              <button 
                onClick={() => fetchApps(deviceId || undefined, orgId || undefined)}
                className="text-[var(--accent)] font-mono text-[9px] hover:underline flex items-center gap-1 transition-all uppercase cursor-pointer"
              >
                Sync Application Catalog <ArrowRight size={10} />
              </button>
            </div>
          </div>
        </div>

      </div>
    </div>
  );
}



