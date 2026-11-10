/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
 
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/exhaustive-deps */
/* eslint-disable react-hooks/purity */
 

import React, { useState, useEffect } from 'react';
import { Play, CheckCircle, Search, RefreshCw, AlertTriangle, Clock, ChevronRight, ChevronLeft, ArrowLeft, Laptop } from 'lucide-react';
import { api } from '../lib/api';
import { DevicePatch, Asset, comparePatchesLatestFirst } from '../types';
import { getOnlineStatus } from '../lib/telemetry';
import { useToast } from '../components/Toast';
import CustomSelect from './CustomSelect';

interface PatchManagementViewProps {
  assets: Asset[];
}

export default function PatchManagementView({ assets }: PatchManagementViewProps) {
  const [patches, setPatches] = useState<DevicePatch[]>([]);
  const [loading, setLoading] = useState(true);
  const [upgrading, setUpgrading] = useState<string | null>(null);
  const [upgradeProgress, setUpgradeProgress] = useState<{[deviceId: string]: { status: string; percent: number } | null}>({});
  const [completedDevices, setCompletedDevices] = useState<string[]>([]);
  
  // Selected device for dedicated deep view
  const [focusedDeviceId, setFocusedDeviceId] = useState<string | null>(null);

  // Filters
  const [searchQuery, setSearchQuery] = useState('');
  const [osFilter, setOsFilter] = useState('OS: All');
  const [statusFilter, setStatusFilter] = useState('Status: All');
  const [activeCategoryTab, setActiveCategoryTab] = useState<'ALL' | 'OS' | 'APP'>('ALL');

  const { addToast } = useToast();

  // Group patches by unique device
  const devicesWithPatches = React.useMemo(() => {
    const map = new Map<string, {
      deviceId: string;
      serialNumber: string;
      asset?: Asset;
      patches: DevicePatch[];
    }>();

    patches.forEach(patch => {
      if (!map.has(patch.deviceId)) {
        const asset = assets.find(a => a.id === patch.deviceId);
        map.set(patch.deviceId, {
          deviceId: patch.deviceId,
          serialNumber: patch.deviceSerialNumber || patch.deviceId,
          asset,
          patches: []
        });
      }
      map.get(patch.deviceId)!.patches.push(patch);
    });

    return Array.from(map.values());
  }, [patches, assets]);

  const loadPatches = async (silent = false) => {
    try {
      if (!silent) setLoading(true);
      const data: DevicePatch[] = await api.getDevicePatches();
      const sorted = [...data].sort(comparePatchesLatestFirst);
      setPatches(sorted);

      // Populate upgradeProgress from server state
      setUpgradeProgress(prev => {
        const next = { ...prev };
        data.forEach(p => {
          if (p.status === 'In Progress' && !next[p.deviceId]) {
            next[p.deviceId] = {
              status: p.progressStatus || 'Deploying...',
              percent: p.progressPercent || 10
            };
          }
        });
        return next;
      });
    } catch (err) {
      console.error('Failed to load device patches', err);
    } finally {
      if (!silent) setLoading(false);
    }
  };

  useEffect(() => {
    loadPatches();
  }, []);

  useEffect(() => {
    const handleOrgSwitch = () => {
      loadPatches();
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, []);

  // Periodic multi-technician fleet synchronization (every 8s)
  useEffect(() => {
    const syncInterval = setInterval(() => {
      loadPatches(true);
    }, 8000);
    return () => clearInterval(syncInterval);
  }, []);

  // Polling for live status updates for all active / in-progress devices
  useEffect(() => {
    const activeDeviceIds = Array.from(new Set([
      ...(upgrading ? [upgrading] : []),
      ...devicesWithPatches.filter(dev => dev.patches.some(p => p.status === 'In Progress')).map(dev => dev.deviceId)
    ]));

    if (activeDeviceIds.length === 0) return;

    const intervalId = setInterval(async () => {
      for (const devId of activeDeviceIds) {
        try {
          const progress = await api.getPatchUpgradeProgress(devId);
          if (!progress || progress.active === false || progress.status === 'Idle') {
            setUpgradeProgress(prev => {
              const updated = { ...prev };
              delete updated[devId];
              return updated;
            });
            if (upgrading === devId) setUpgrading(null);
            continue;
          }

          setUpgradeProgress(prev => ({ ...prev, [devId]: progress }));

          if (progress.status === 'Completed' || progress.status.startsWith('Failed') || progress.percent >= 100) {
            setCompletedDevices(prev => [...prev, devId]);
            if (upgrading === devId) setUpgrading(null);
            if (progress.status === 'Completed') {
              addToast({ message: `Patch upgrade completed for device ${devId}!`, type: 'success' });
            } else if (progress.status.startsWith('Failed')) {
              addToast({ message: `Patch upgrade failed for device ${devId}: ${progress.status}`, type: 'error' });
            }
            setTimeout(() => {
              loadPatches(true);
            }, 1500);
          }
        } catch (err) {
          if (upgrading === devId) setUpgrading(null);
        }
      }
    }, 2500);

    return () => clearInterval(intervalId);
  }, [upgrading, devicesWithPatches]);

  const handleUpgrade = async (deviceId: string) => {
    try {
      setCompletedDevices(prev => prev.filter(id => id !== deviceId));
      setUpgrading(deviceId);
      setUpgradeProgress(prev => ({
        ...prev,
        [deviceId]: { status: 'Triggering upgrade...', percent: 5 }
      }));
      await api.triggerPatchUpgrade(deviceId);
      addToast({ message: `Upgrade triggered successfully for ${deviceId}`, type: 'success' });
      await loadPatches(true);
    } catch (err: any) {
      console.error('Failed to trigger upgrade', err);
      addToast({ message: err?.message || `Upgrade failed for device ${deviceId}`, type: 'error' });
      await loadPatches(true);
    }
  };

  const handleSingleUpgrade = async (deviceId: string, patchId: string, patchType: string = 'App') => {
    try {
      setCompletedDevices(prev => prev.filter(id => id !== deviceId));
      setUpgrading(deviceId);
      setUpgradeProgress(prev => ({
        ...prev,
        [deviceId]: { status: `Upgrading ${patchId}...`, percent: 10 }
      }));
      await api.triggerSinglePatchUpgrade(deviceId, patchId, patchType);
      addToast({ message: `Upgrade command dispatched for ${patchId}!`, type: 'info' });
      await loadPatches(true);
    } catch (err: any) {
      console.error('Failed to trigger single patch upgrade', err);
      addToast({ message: err?.message || `Failed to upgrade ${patchId}`, type: 'error' });
      await loadPatches(true);
    }
  };



  // Filtered devices list
  const filteredDevices = React.useMemo(() => {
    return devicesWithPatches.filter(dev => {
      const searchLower = searchQuery.toLowerCase();
      const asset = dev.asset;
      const deviceName = asset?.brandModel || dev.deviceId;
      const deviceIp = asset?.publicIp || '192.168.1.100';
      const serial = dev.serialNumber || '';

      const matchesSearch = 
        deviceName.toLowerCase().includes(searchLower) ||
        deviceIp.toLowerCase().includes(searchLower) ||
        serial.toLowerCase().includes(searchLower);

      if (!matchesSearch) return false;

      // OS Filter
      if (osFilter !== 'OS: All') {
        const os = (asset?.specSummary || '').toLowerCase();
        if (osFilter === 'Windows' && !os.includes('win')) return false;
        if (osFilter === 'macOS' && !os.includes('mac')) return false;
        if (osFilter === 'Linux' && !os.includes('linux') && !os.includes('ubuntu')) return false;
      }

      // Status Filter
      const pendingPatchesCount = dev.patches.filter(p => !p.isInstalled).length;
      const hasCritical = dev.patches.some(p => !p.isInstalled && p.severity === 'Critical');
      const isHealthy = pendingPatchesCount === 0;

      if (statusFilter === 'Critical' && !hasCritical) return false;
      if (statusFilter === 'Pending' && (pendingPatchesCount === 0 || hasCritical)) return false;
      if (statusFilter === 'Up to Date' && !isHealthy) return false;

      return true;
    });
  }, [devicesWithPatches, searchQuery, osFilter, statusFilter]);

  // Stats calculation
  const totalPendingCount = patches.filter(p => !p.isInstalled).length;
  const criticalPatchesCount = patches.filter(p => !p.isInstalled && p.severity === 'Critical').length;
  const activeDeploymentsCount = devicesWithPatches.filter(dev => 
    dev.patches.some(p => p.status === 'In Progress') ||
    upgrading === dev.deviceId ||
    Boolean(upgradeProgress[dev.deviceId] && (upgradeProgress[dev.deviceId]?.percent ?? 0) < 100 && upgradeProgress[dev.deviceId]?.status !== 'Completed' && !upgradeProgress[dev.deviceId]?.status?.startsWith('Failed') && upgradeProgress[dev.deviceId]?.status !== 'Idle')
  ).length;

  // Selected device detailed patches
  const selectedDeviceDetail = devicesWithPatches.find(d => d.deviceId === focusedDeviceId);

  if (loading) return <div className="p-8" style={{ color: 'var(--text-primary)' }}>Loading...</div>;

  // Render Inside Laptop Detail View
  if (focusedDeviceId && selectedDeviceDetail) {
    const asset = selectedDeviceDetail.asset;
    const displayName = asset?.hostname || asset?.serial || selectedDeviceDetail.serialNumber || selectedDeviceDetail.deviceId;
    const deviceIp = asset?.publicIp || '192.168.1.100';
    const osVer = asset?.specSummary || 'macOS';
    const isOnline = getOnlineStatus(asset?.lastSeen) === 'Online';
    const pendingPatches = selectedDeviceDetail.patches.filter(p => !p.isInstalled);
    const installedPatches = selectedDeviceDetail.patches.filter(p => p.isInstalled);

    return (
      <div className="w-full space-y-6 animate-fade-in p-2 md:p-4 selection:bg-primary/30" style={{ color: 'var(--text-primary)' }}>
        
        {/* Back Button and Heading */}
        <div className="flex items-center gap-3">
          <button 
            onClick={() => setFocusedDeviceId(null)}
            className="p-2 rounded hover:opacity-80 transition-colors flex items-center justify-center"
            style={{ background: 'var(--bg-surface)', border: '1px solid var(--border)', color: 'var(--text-muted)' }}
            title="Go back to fleet list"
          >
            <ArrowLeft size={16} />
          </button>
          <div>
            <div className="flex items-center gap-2">
              <span 
                className={`w-2.5 h-2.5 rounded-full shadow-sm relative shrink-0 ${
                  isOnline ? 'bg-green-500' : 'bg-rose-500'
                }`}
              >
                {isOnline && (
                  <span className="absolute inset-0 rounded-full animate-ping opacity-50 bg-green-500"></span>
                )}
              </span>
              <h2 className="text-lg font-bold" style={{ color: 'var(--text-primary)' }}>{displayName}</h2>
            </div>
            <p className="text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>
              IP Address: <span className="font-mono">{deviceIp}</span> &bull; Platform: {osVer}
            </p>
          </div>
        </div>

        {/* Category Tabs & Upgrade Actions */}
        {(() => {
          const allDevicePatches = selectedDeviceDetail.patches;
          const osDevicePatches = allDevicePatches.filter(p => (p.patchType || 'OS').toUpperCase() === 'OS');
          const appDevicePatches = allDevicePatches.filter(p => (p.patchType || '').toUpperCase() === 'APP' || p.severity === 'App Update');
          const displayedPatches = (activeCategoryTab === 'OS' ? osDevicePatches : (activeCategoryTab === 'APP' ? appDevicePatches : allDevicePatches)).slice().sort(comparePatchesLatestFirst);
          const pendingAppCount = appDevicePatches.filter(p => !p.isInstalled).length;
          const pendingOsCount = osDevicePatches.filter(p => !p.isInstalled).length;

          const devProgress = upgradeProgress[selectedDeviceDetail.deviceId];
          const isDeviceDeploying = selectedDeviceDetail.patches.some(p => p.status === 'In Progress') ||
                                   upgrading === selectedDeviceDetail.deviceId ||
                                   Boolean(devProgress && devProgress.status !== 'Completed' && !devProgress.status?.startsWith('Failed') && devProgress.status !== 'Idle' && devProgress.percent < 100);

          return (
            <>
              {/* Category Filter Tabs */}
              <div className="flex items-center gap-2 border-b pb-1" style={{ borderColor: 'var(--border)' }}>
                <button
                  onClick={() => setActiveCategoryTab('ALL')}
                  className={`px-3 py-1.5 rounded text-xs font-bold transition-all ${
                    activeCategoryTab === 'ALL'
                      ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                      : 'text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
                  }`}
                >
                  All Updates ({allDevicePatches.length})
                </button>
                <button
                  onClick={() => setActiveCategoryTab('OS')}
                  className={`px-3 py-1.5 rounded text-xs font-bold transition-all ${
                    activeCategoryTab === 'OS'
                      ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                      : 'text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
                  }`}
                >
                  OS Updates ({osDevicePatches.length})
                </button>
                <button
                  onClick={() => setActiveCategoryTab('APP')}
                  className={`px-3 py-1.5 rounded text-xs font-bold transition-all ${
                    activeCategoryTab === 'APP'
                      ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                      : 'text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
                  }`}
                >
                  Software Updates ({appDevicePatches.length})
                </button>
              </div>

              {/* Upgrade Actions Row */}
              {pendingPatches.length > 0 && (
                <div className="p-3 rounded flex items-center justify-between gap-4 flex-wrap" style={{ background: 'rgba(245,158,11,0.05)', border: '1px solid rgba(245,158,11,0.2)' }}>
                  <div className="flex items-center gap-2 text-xs text-amber-400">
                    <Clock size={16} />
                    <span>
                      This device has <strong>{pendingPatches.length}</strong> pending updates
                      {pendingAppCount > 0 && ` (${pendingAppCount} Software, ${pendingOsCount} OS)`}.
                    </span>
                  </div>
                  <div className="flex items-center gap-2">
                    {pendingAppCount > 0 && (
                      <button 
                        onClick={() => handleUpgrade(selectedDeviceDetail.deviceId)}
                        disabled={isDeviceDeploying}
                        className="px-3 py-1 rounded text-xs font-bold transition-all disabled:opacity-50 uppercase tracking-wider"
                        style={{ background: 'transparent', border: '1px solid var(--accent)', color: 'var(--accent)' }}
                      >
                        {isDeviceDeploying ? 'Software Deployment In Progress...' : `Push All Software Updates (${pendingAppCount})`}
                      </button>
                    )}
                    <button 
                      onClick={() => handleUpgrade(selectedDeviceDetail.deviceId)}
                      disabled={isDeviceDeploying}
                      className="px-3 py-1 rounded text-xs font-bold transition-all disabled:opacity-50 uppercase tracking-wider"
                      style={{ background: 'var(--accent)', color: 'var(--accent-fg)' }}
                    >
                      {isDeviceDeploying ? 'Deployment In Progress...' : 'Push All Updates'}
                    </button>
                  </div>
                </div>
              )}

              {/* Patches Details Table */}
              <div className="rounded overflow-hidden shadow-md" style={{ background: 'var(--bg-surface)', border: '1px solid var(--border)' }}>
                <div className="p-3 border-b flex justify-between items-center" style={{ borderColor: 'var(--border)', background: 'var(--bg-app)' }}>
                  <h3 className="font-bold text-xs uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                    {activeCategoryTab === 'APP' ? 'Software Updates' : activeCategoryTab === 'OS' ? 'OS Patches' : 'Registered Patches'} ({displayedPatches.length})
                  </h3>
                </div>
                
                <div className="overflow-x-auto">
                  <table className="w-full text-left border-collapse text-xs">
                    <thead>
                      <tr style={{ background: 'var(--bg-app)', borderBottom: '1px solid var(--border)' }}>
                        <th className="px-4 py-2.5 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>Application / Patch</th>
                        <th className="px-4 py-2.5 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>Version</th>
                        <th className="px-4 py-2.5 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>Type / Severity</th>
                        <th className="px-4 py-2.5 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>Status</th>
                        <th className="px-4 py-2.5 font-medium font-label-mono uppercase text-right" style={{ color: 'var(--text-muted)' }}>Action</th>
                      </tr>
                    </thead>
                    <tbody>
                      {displayedPatches.length === 0 ? (
                        <tr>
                          <td colSpan={5} className="px-4 py-8 text-center" style={{ color: 'var(--text-muted)' }}>
                            No updates found in this category.
                          </td>
                        </tr>
                      ) : (
                        displayedPatches.map(patch => {
                          const prog = upgradeProgress[patch.deviceId];
                          const patchIdValue = patch.patchId || patch.id;
                          const isPatchInProgress = patch.status === 'In Progress';
                          const isUpgradingThisPatch = (() => {
                            if (isPatchInProgress) return true;
                            if (upgrading !== patch.deviceId || !prog) return false;
                            if (pendingPatches.length === 1 && pendingPatches[0].id === patch.id) return true;
                            
                            const statusLower = (prog.status || '').toLowerCase();
                            const titleLower = patch.patchName.toLowerCase();
                            const pIdLower = patchIdValue.toLowerCase();
                            
                            if (patch.severity === 'OS Update' && (statusLower.includes('windows update') || statusLower.includes('os update') || statusLower.includes('initiating windows'))) {
                              return true;
                            }
                            if (statusLower.includes(titleLower) || titleLower.includes(statusLower)) {
                              return true;
                            }
                            if (statusLower.includes(pIdLower) || pIdLower.includes(statusLower)) {
                              return true;
                            }
                            return false;
                          })();

                          const currentStatusText = prog?.status || patch.progressStatus || 'Deploying...';
                          const currentPercent = prog?.percent ?? patch.progressPercent ?? 10;
                          const isApp = (patch.patchType || '').toUpperCase() === 'APP' || patch.severity === 'App Update';

                          return (
                            <tr key={patch.id} className="transition-colors" style={{ borderBottom: '1px solid var(--border)' }}
                              onMouseEnter={e => (e.currentTarget.style.background = 'var(--bg-hover)')}
                              onMouseLeave={e => (e.currentTarget.style.background = '')}
                            >
                              <td className="px-4 py-3 font-semibold" style={{ color: 'var(--text-primary)' }}>
                                <div>{patch.patchName}</div>
                                <div className="text-[10px] font-mono mt-0.5" style={{ color: 'var(--text-muted)' }}>{patchIdValue}</div>
                              </td>
                              <td className="px-4 py-3 font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>
                                {patch.availableVersion ? (
                                  <div className="flex items-center gap-1.5">
                                    <span className="text-[10px] text-gray-400">{patch.currentVersion || 'Installed'}</span>
                                    <span className="text-gray-500">&rarr;</span>
                                    <span className="font-bold text-green-400">{patch.availableVersion}</span>
                                  </div>
                                ) : (
                                  <span>{patch.description || 'Latest'}</span>
                                )}
                              </td>
                              <td className="px-4 py-3">
                                <span className={`inline-block px-2 py-0.5 rounded text-[10px] font-bold whitespace-nowrap ${
                                  isApp
                                    ? 'bg-blue-500/10 text-blue-400 border border-blue-500/20'
                                    : patch.severity === 'Critical'
                                    ? 'bg-rose-500/10 text-rose-400 border border-rose-500/20'
                                    : 'bg-amber-500/10 text-amber-400 border border-amber-500/20'
                                }`}>
                                  {isApp ? 'Software Update' : patch.severity || 'OS Update'}
                                </span>
                              </td>
                              <td className="px-4 py-3">
                                {patch.isInstalled ? (
                                  <span className="text-green-400 flex items-center gap-1 font-semibold">
                                    <CheckCircle size={12} /> Installed
                                  </span>
                                ) : isUpgradingThisPatch ? (
                                  <div className="space-y-1 max-w-[200px]">
                                    <div className="flex justify-between items-center gap-2 text-[10px] font-bold" style={{ color: 'var(--accent)' }}>
                                      <span className="flex items-center gap-1 truncate max-w-[140px]" title={currentStatusText}>
                                        <RefreshCw size={10} className="animate-spin shrink-0" />
                                        {currentStatusText}
                                      </span>
                                      <span className="shrink-0">{currentPercent}%</span>
                                    </div>
                                    <div className="w-full rounded-full h-1 overflow-hidden" style={{ background: 'var(--border)' }}>
                                      <div 
                                        className="h-1 rounded-full transition-all duration-300"
                                        style={{ width: `${currentPercent}%`, background: 'var(--accent)' }}
                                      ></div>
                                    </div>
                                  </div>
                                ) : completedDevices.includes(selectedDeviceDetail.deviceId) && (pendingPatches.length === 1 && pendingPatches[0].id === patch.id) ? (
                                  <span className="text-green-400 flex items-center gap-1 font-bold animate-pulse text-[10px]">
                                    <CheckCircle size={12} /> Patch is completed!
                                  </span>
                                ) : (
                                  <span className="text-amber-400 flex items-center gap-1 font-semibold">
                                    <Clock size={12} /> Pending
                                  </span>
                                )}
                              </td>
                              <td className="px-4 py-3 text-right">
                                {!patch.isInstalled && (
                                  <button 
                                    onClick={() => handleSingleUpgrade(selectedDeviceDetail.deviceId, patchIdValue, isApp ? 'App' : 'OS')}
                                    disabled={isUpgradingThisPatch || isDeviceDeploying}
                                    className="px-2.5 py-1 rounded text-[10px] font-bold transition-all disabled:opacity-50"
                                    style={{ background: 'var(--accent)', color: 'var(--accent-fg)' }}
                                    title={isUpgradingThisPatch ? 'Patch deployment in progress' : `Push upgrade for ${patch.patchName}`}
                                  >
                                    {isUpgradingThisPatch ? 'DEPLOYING...' : 'PUSH'}
                                  </button>
                                )}
                              </td>
                            </tr>
                          );
                        })
                      )}
                    </tbody>
                  </table>
                </div>
              </div>
            </>
          );
        })()}

      </div>
    );
  }

  // Render List View
  return (
    <div className="w-full space-y-4 animate-fade-in p-2 md:p-4 selection:bg-primary/30" style={{ color: 'var(--text-primary)' }}>
      
      {/* High-Density Metrics Row */}
      <section className="grid grid-cols-1 md:grid-cols-3 gap-3">
        {/* Pending Updates */}
        <div className="p-3 rounded flex flex-col justify-between min-h-[80px]" style={{ background: 'var(--bg-surface)', border: '1px solid var(--border)' }}>
          <div className="flex justify-between items-center mb-1">
            <span className="text-[10px] font-label-mono uppercase tracking-wider font-medium" style={{ color: 'var(--text-muted)' }}>Pending Updates</span>
            <span className="text-[14px] font-bold" style={{ color: 'var(--accent)' }}>•</span>
          </div>
          <div className="flex items-baseline gap-2">
            <div className="text-xl font-bold" style={{ color: 'var(--text-primary)' }}>{totalPendingCount}</div>
            <div className="text-[10px] font-label-mono font-bold" style={{ color: 'var(--accent)' }}>+12 (24h)</div>
          </div>
        </div>

        {/* Critical Patches */}
        <div className="p-3 rounded flex flex-col justify-between min-h-[80px]" style={{ background: 'rgba(239,68,68,0.05)', border: '1px solid var(--border)' }}>
          <div className="flex justify-between items-center mb-1">
            <span className="text-[10px] font-label-mono uppercase tracking-wider font-medium text-rose-400">Critical Patches</span>
            <AlertTriangle size={14} className="text-rose-400" />
          </div>
          <div className="flex items-baseline gap-2">
            <div className="text-xl font-bold text-rose-400">{criticalPatchesCount}</div>
            <div className="text-[10px] bg-rose-500/10 text-rose-400 px-1.5 py-0.5 rounded font-label-mono font-bold">ACTION REQ</div>
          </div>
        </div>

        {/* Deploying */}
        <div className="p-3 rounded flex flex-col justify-between min-h-[80px]" style={{ background: 'var(--bg-surface)', border: '1px solid var(--border)' }}>
          <div className="flex justify-between items-center mb-1">
            <span className="text-[10px] font-label-mono uppercase tracking-wider font-medium" style={{ color: 'var(--text-muted)' }}>Deploying</span>
            <RefreshCw size={14} className={upgrading ? 'animate-spin' : ''} style={{ color: 'var(--accent)' }} />
          </div>
          <div className="flex items-baseline gap-2">
            <div className="text-xl font-bold" style={{ color: 'var(--text-primary)' }}>{activeDeploymentsCount < 10 ? `0${activeDeploymentsCount}` : activeDeploymentsCount}</div>
            <div className="text-[10px] font-label-mono font-medium" style={{ color: 'var(--text-muted)' }}>NODES ACTIVE</div>
          </div>
        </div>
      </section>

      {/* Advanced Filter Bar */}
      <section className="p-2 rounded flex flex-col md:flex-row items-center gap-3 w-full" style={{ background: 'var(--bg-surface)', border: '1px solid var(--border)' }}>
        <div className="relative flex-1 w-full">
          <Search size={16} className="absolute left-2.5 top-1/2 -translate-y-1/2" style={{ color: 'var(--text-muted)' }} />
          <input 
            className="w-full rounded py-1 pl-8 pr-3 text-xs focus:outline-none"
            style={{ background: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}
            placeholder="Filter by name, ID, or IP..." 
            type="text"
            value={searchQuery}
            onChange={(e) => setSearchQuery(e.target.value)}
          />
        </div>
        <div className="flex items-center gap-2 w-full md:w-auto overflow-visible justify-end min-w-[320px]">
          <CustomSelect
            value={osFilter}
            options={[
              { value: 'OS: All', label: 'OS: All' },
              { value: 'macOS', label: 'macOS' },
              { value: 'Windows', label: 'Windows' },
              { value: 'Linux', label: 'Linux' }
            ]}
            onChange={val => setOsFilter(val)}
          />
          <CustomSelect
            value={statusFilter}
            options={[
              { value: 'Status: All', label: 'Status: All' },
              { value: 'Up to Date', label: 'Up to Date' },
              { value: 'Critical', label: 'Critical' },
              { value: 'Pending', label: 'Pending' }
            ]}
            onChange={val => setStatusFilter(val)}
          />
        </div>
          <button 
            onClick={() => loadPatches()} 
            className="p-1 rounded transition-colors"
            style={{ color: 'var(--text-muted)' }}
            title="Refresh"
          >
            <RefreshCw size={14} />
          </button>
      </section>

      {/* Fleet Table Display */}
      <div className="rounded overflow-hidden shadow-md" style={{ background: 'var(--bg-surface)', border: '1px solid var(--border)' }}>
        <div className="overflow-x-auto">
          <table className="w-full text-left border-collapse text-xs">
            <thead>
              <tr style={{ background: 'var(--bg-app)', borderBottom: '1px solid var(--border)' }}>
                <th className="px-3 py-2 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>Hostname / Serial</th>
                <th className="px-3 py-2 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>Serial Number</th>
                <th className="px-3 py-2 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>OS Version</th>
                <th className="px-3 py-2 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>Last Sync</th>
                <th className="px-3 py-2 font-medium font-label-mono uppercase" style={{ color: 'var(--text-muted)' }}>Status</th>
                <th className="px-3 py-2 font-medium font-label-mono uppercase text-right" style={{ color: 'var(--text-muted)' }}>Ops</th>
              </tr>
            </thead>
            <tbody>
              {filteredDevices.length === 0 ? (
                <tr>
                  <td colSpan={6} className="px-3 py-8 text-center" style={{ color: 'var(--text-muted)' }}>
                    No devices match current filters
                  </td>
                </tr>
              ) : (
                filteredDevices.map(dev => {
                  const asset = dev.asset;
                  const displayName = asset?.hostname || asset?.serial || dev.serialNumber || dev.deviceId;
                  const serialNum = asset?.serial || dev.serialNumber || dev.deviceId;
                  const osVer = asset?.specSummary?.split(',')[0] || 'macOS';
                  
                  const isOnline = getOnlineStatus(asset?.lastSeen) === 'Online';
                  const lastSync = asset?.lastSeen ? `${Math.max(1, Math.round((Date.now() - new Date(asset.lastSeen).getTime()) / 60000))}m ago` : '15m ago';
                  const pendingCount = dev.patches.filter(p => !p.isInstalled).length;
                  const hasCritical = dev.patches.some(p => !p.isInstalled && p.severity === 'Critical');
                  const devProgress = upgradeProgress[dev.deviceId];
                  const hasInProgressPatch = dev.patches.some(p => p.status === 'In Progress');
                  const inProgPatch = dev.patches.find(p => p.status === 'In Progress');
                  const isDevUpgrading = hasInProgressPatch || 
                                         upgrading === dev.deviceId ||
                                         Boolean(devProgress && devProgress.status !== 'Completed' && !devProgress.status.startsWith('Failed') && devProgress.status !== 'Idle' && devProgress.percent < 100);
                  const devPercent = devProgress?.percent ?? inProgPatch?.progressPercent ?? 10;
                  const devStatusText = devProgress?.status ?? inProgPatch?.progressStatus ?? 'Deploying...';

                  let statusLabel = 'HEALTHY';
                  let statusBadgeStyle = 'bg-green-900/20 text-green-400 border-green-800/30';

                  if (isDevUpgrading) {
                    statusLabel = `UPGRADING (${devPercent}%)`;
                    statusBadgeStyle = 'bg-sky-950/30 text-sky-400 border-sky-900/40 animate-pulse';
                  } else if (hasCritical) {
                    statusLabel = 'CRITICAL';
                    statusBadgeStyle = 'bg-rose-950/30 text-rose-400 border-rose-900/40';
                  } else if (pendingCount > 0) {
                    statusLabel = 'PENDING';
                    statusBadgeStyle = 'bg-blue-950/20 text-blue-400 border-blue-900/30';
                  }

                  return (
                    <tr 
                      key={dev.deviceId}
                      onClick={() => setFocusedDeviceId(dev.deviceId)}
                      className="cursor-pointer transition-colors"
                      style={{ borderBottom: '1px solid var(--border)' }}
                      onMouseEnter={e => (e.currentTarget.style.background = 'var(--bg-hover)')}
                      onMouseLeave={e => (e.currentTarget.style.background = '')}
                    >
                      <td className="px-3 py-2.5">
                        <div className="flex items-center gap-2">
                          <span 
                            className={`w-2 h-2 rounded-full shadow-sm relative shrink-0 ${
                              isOnline ? 'bg-green-500' : 'bg-rose-500'
                            }`}
                            title={isOnline ? "Device is Online" : "Device is Offline"}
                          >
                            {isOnline && (
                              <span className="absolute inset-0 rounded-full animate-ping opacity-50 bg-green-500"></span>
                            )}
                          </span>
                          <Laptop size={14} className="shrink-0 text-slate-400" />
                          <span className="font-semibold" style={{ color: 'var(--text-primary)' }}>{displayName}</span>
                        </div>
                      </td>
                      <td className="px-3 py-2.5 font-label-mono text-[10px]" style={{ color: 'var(--text-muted)' }}>{serialNum}</td>
                      <td className="px-3 py-2.5 font-label-mono text-[11px]" style={{ color: 'var(--text-primary)' }}>{osVer}</td>
                      <td className="px-3 py-2.5" style={{ color: 'var(--text-muted)' }}>{lastSync}</td>
                      <td className="px-3 py-2.5">
                        <span className={`px-1.5 py-0.5 rounded-full text-[9px] font-bold border uppercase tracking-tight ${statusBadgeStyle}`}>
                          {statusLabel}
                        </span>
                      </td>
                      <td className="px-3 py-2.5 text-right font-semibold" onClick={(e) => e.stopPropagation()}>
                        {isDevUpgrading ? (
                          <div className="flex flex-col items-end gap-0.5">
                            <span className="text-[10px] flex items-center gap-1 font-bold" style={{ color: 'var(--accent)' }}>
                              <RefreshCw size={10} className="animate-spin" />
                              {devPercent}%
                            </span>
                            <span className="text-[9px] max-w-[120px] truncate" style={{ color: 'var(--text-muted)' }} title={devStatusText}>
                              {devStatusText}
                            </span>
                          </div>
                        ) : completedDevices.includes(dev.deviceId) ? (
                          <span className="text-green-400 flex items-center justify-end gap-1 text-[10px] font-bold">
                            <CheckCircle size={12} /> Patch is completed
                          </span>
                        ) : pendingCount > 0 ? (
                          <button 
                            onClick={() => handleUpgrade(dev.deviceId)}
                            className="px-2.5 py-0.5 rounded text-[10px] font-bold transition-all"
                            style={{ background: 'var(--accent)', color: 'var(--accent-fg)' }}
                          >
                            PUSH
                          </button>
                        ) : null}
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </table>
        </div>

        {/* Pagination footer */}
        <div className="p-2 flex justify-between items-center" style={{ background: 'var(--bg-app)', borderTop: '1px solid var(--border)' }}>
          <span className="text-[11px] font-medium" style={{ color: 'var(--text-muted)' }}>
            Viewing 1-{filteredDevices.length} of {filteredDevices.length} nodes
          </span>
          <div className="flex gap-1">
            <button disabled className="p-1 rounded transition-colors opacity-50 cursor-not-allowed">
              <ChevronLeft size={16} style={{ color: 'var(--text-muted)' }} />
            </button>
            <button disabled className="p-1 rounded transition-colors opacity-50 cursor-not-allowed">
              <ChevronRight size={16} style={{ color: 'var(--text-muted)' }} />
            </button>
          </div>
        </div>
      </div>

    </div>
  );
}



