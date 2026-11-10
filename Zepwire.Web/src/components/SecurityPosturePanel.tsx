/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */

import React, { useState, useEffect, useRef, useCallback } from 'react';
import { 
  Shield, 
  ShieldCheck, 
  ShieldAlert, 
  ShieldX, 
  Key, 
  Lock, 
  Unlock, 
  HardDrive, 
  Cpu, 
  Flame, 
  RotateCw, 
  Loader2, 
  ChevronLeft, 
  Eye, 
  EyeOff, 
  Copy, 
  Check, 
  X, 
  AlertTriangle, 
  CheckCircle2, 
  XCircle,
  FileKey,
  Laptop
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface VolumeEncryptionItem {
  mountPoint?: string;
  volumeType?: string;
  encryptionMethod?: string;
  protectionStatus?: string; // 'ON', 'OFF'
  lockStatus?: string; // 'Unlocked', 'Locked'
  percent?: number;
  hasRecoveryKey?: boolean;
}

interface AntivirusProductItem {
  name?: string;
  path?: string;
  state?: any;
  realtime?: boolean;
  upToDate?: boolean;
}

interface FirewallProfileItem {
  profile?: string;
  enabled?: boolean;
}

interface HardwareSecurityData {
  tpmPresent?: boolean;
  tpmReady?: boolean;
  tpmVersion?: string;
  secureBoot?: boolean;
  uacEnabled?: boolean;
}

interface SecurityPostureData {
  score?: number;
  volumes?: VolumeEncryptionItem[];
  antivirus?: AntivirusProductItem[];
  firewall?: FirewallProfileItem[];
  hardwareSecurity?: HardwareSecurityData;
  error?: string;
}

interface SecurityPosturePanelProps {
  deviceId: string;
  deviceOS: string;
  deviceName: string;
  deviceGroup?: string;
  onClose: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

const AUTO_REFRESH_OPTIONS = [
  { value: 'off', label: 'Auto-Refresh: Off' },
  { value: '15', label: 'Every 15s' },
  { value: '30', label: 'Every 30s' },
  { value: '60', label: 'Every 60s' }
];

export default function SecurityPosturePanel({
  deviceId,
  deviceOS,
  deviceName,
  deviceGroup,
  onClose,
  onTabChange,
  onSearchChange
}: SecurityPosturePanelProps) {
  const [posture, setPosture] = useState<SecurityPostureData | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  const [autoRefreshInterval, setAutoRefreshInterval] = useState('off');

  // Recovery Key Modal
  const [selectedDriveForKey, setSelectedDriveForKey] = useState<string | null>(null);
  const [fetchingKey, setFetchingKey] = useState(false);
  const [recoveryKeyData, setRecoveryKeyData] = useState<{ key: string; keyId?: string; retrievedAt?: string } | null>(null);
  const [revealedKey, setRevealedKey] = useState(false);
  const [copiedKey, setCopiedKey] = useState(false);

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();
  const activeRequestId = useRef(0);

  const loadSecurityPosture = useCallback(async (isSilentRefresh: boolean = false) => {
    const currentReqId = ++activeRequestId.current;

    try {
      if (!isSilentRefresh) {
        setLoading(true);
        setError(null);
      }

      const res = await api.getSecurityPosture(deviceId);

      if (currentReqId === activeRequestId.current) {
        if (res && (res.volumes || res.antivirus || res.hardwareSecurity || typeof res.score === 'number')) {
          setPosture(res);
          setError(null);
        } else if (res && res.error) {
          setError({ message: res.error, type: 'generic' });
        } else {
          setPosture(null);
        }
      }
    } catch (err: any) {
      if (currentReqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to fetch security posture.';
        if (msg.includes('504') || msg.includes('timed out')) {
          setError({ message: 'Request timed out waiting for security audit. Ensure the Zepwire agent is running.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log in again.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You do not have permissions to view security posture.', type: 'auth' });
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
    loadSecurityPosture();
  }, [loadSecurityPosture]);

  // Auto-refresh
  useEffect(() => {
    if (autoRefreshInterval === 'off') return;
    const sec = parseInt(autoRefreshInterval, 10);
    if (isNaN(sec) || sec <= 0) return;

    const timer = setInterval(() => {
      loadSecurityPosture(true);
    }, sec * 1000);

    return () => clearInterval(timer);
  }, [autoRefreshInterval, loadSecurityPosture]);

  const handleOpenRecoveryKeyModal = async (drive: string) => {
    setSelectedDriveForKey(drive);
    setFetchingKey(true);
    setRevealedKey(false);
    setRecoveryKeyData(null);

    try {
      const res = await api.getBitLockerRecoveryKey(deviceId, drive);
      if (res.success && res.recoveryKey) {
        setRecoveryKeyData({
          key: res.recoveryKey,
          keyId: res.keyId,
          retrievedAt: res.retrievedAt
        });
      } else {
        addToast({ message: res.error || 'No BitLocker recovery key was found on this volume.', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to retrieve recovery key.', type: 'error' });
    } finally {
      setFetchingKey(false);
    }
  };

  const handleCopyRecoveryKey = () => {
    if (!recoveryKeyData?.key) return;
    navigator.clipboard.writeText(recoveryKeyData.key);
    setCopiedKey(true);
    setTimeout(() => setCopiedKey(false), 2000);
    addToast({ message: 'BitLocker recovery key copied to clipboard', type: 'info' });
  };

  const getScoreColor = (score: number) => {
    if (score >= 85) return 'text-emerald-500 border-emerald-500/30 bg-emerald-500/10';
    if (score >= 60) return 'text-amber-500 border-amber-500/30 bg-amber-500/10';
    return 'text-rose-500 border-rose-500/30 bg-rose-500/10';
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
        <span className="text-purple-500 dark:text-purple-400 font-bold">Security Posture</span>
      </div>

      {/* Page Header matching Services & TaskManager Panels */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <ShieldCheck size={24} className="text-purple-500" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Security Posture
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-purple-500/10 text-purple-500 border-purple-500/20">
                BitLocker &amp; EDR
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName} • Endpoint Protection
            </p>
          </div>
        </div>

        {/* Top Actions */}
        <div className="flex items-center gap-2 flex-wrap">
          <CustomSelect
            value={autoRefreshInterval}
            onChange={(val) => setAutoRefreshInterval(val)}
            options={AUTO_REFRESH_OPTIONS}
            className="w-40"
          />

          <button
            onClick={() => loadSecurityPosture()}
            disabled={loading}
            className="px-3 py-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
          >
            <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
            <span>Refresh</span>
          </button>
        </div>
      </div>

      {loading && !posture ? (
        <div className="flex flex-col items-center justify-center py-20 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] gap-3 shadow-sm">
          <Loader2 size={32} className="animate-spin text-purple-500" />
          <span className="text-xs font-mono text-[var(--text-muted)]">Auditing BitLocker volumes, antivirus, and hardware security...</span>
        </div>
      ) : error ? (
        <div className="flex flex-col items-center justify-center py-16 px-4 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] text-center gap-3 shadow-sm">
          <ShieldAlert size={36} className="text-rose-500" />
          <div className="max-w-md">
            <h3 className="text-sm font-bold text-[var(--text-primary)]">Unable to audit security posture</h3>
            <p className="text-xs text-[var(--text-muted)] mt-1">{error.message}</p>
          </div>
          <button
            onClick={() => loadSecurityPosture()}
            className="mt-2 px-4 py-1.5 bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold hover:bg-[var(--border)] transition-colors"
          >
            Retry Audit
          </button>
        </div>
      ) : (
        <div className="space-y-6">
          {/* Security Posture Banner */}
          <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm flex flex-col md:flex-row items-center justify-between gap-6">
            <div className="flex items-center gap-5">
              {/* Score Badge */}
              <div className={`flex flex-col items-center justify-center w-20 h-20 rounded-2xl border-2 font-black tracking-tight ${getScoreColor(posture?.score || 0)}`}>
                <span className="text-2xl">{posture?.score || 0}</span>
                <span className="text-[9px] font-mono uppercase font-bold tracking-widest">Score</span>
              </div>

              <div>
                <h2 className="text-base font-bold text-[var(--text-primary)]">
                  {(posture?.score || 0) >= 85 ? 'Excellent Endpoint Protection' : (posture?.score || 0) >= 60 ? 'Moderate Security Posture' : 'Critical Security Warnings'}
                </h2>
                <p className="text-xs text-[var(--text-muted)] mt-0.5">
                  {(posture?.score || 0) >= 85 ? 'BitLocker encryption, real-time threat protection, and hardware isolation are all verified active.' : 'One or more security protections (BitLocker, Antivirus, Firewall, or TPM) require attention.'}
                </p>
              </div>
            </div>

            {/* Quick Status Badges */}
            <div className="flex items-center gap-2 flex-wrap justify-end">
              <span className={`px-2.5 py-1 rounded-lg text-xs font-mono font-bold flex items-center gap-1.5 ${
                posture?.volumes?.some(v => v.protectionStatus === 'ON') ? 'bg-emerald-500/10 text-emerald-500 border border-emerald-500/20' : 'bg-rose-500/10 text-rose-500 border border-rose-500/20'
              }`}>
                {posture?.volumes?.some(v => v.protectionStatus === 'ON') ? <Lock size={12} /> : <Unlock size={12} />}
                <span>BitLocker: {posture?.volumes?.some(v => v.protectionStatus === 'ON') ? 'Protected' : 'Off'}</span>
              </span>

              <span className={`px-2.5 py-1 rounded-lg text-xs font-mono font-bold flex items-center gap-1.5 ${
                posture?.antivirus && posture.antivirus.length > 0 ? 'bg-emerald-500/10 text-emerald-500 border border-emerald-500/20' : 'bg-rose-500/10 text-rose-500 border border-rose-500/20'
              }`}>
                <ShieldCheck size={12} />
                <span>AV: {posture?.antivirus && posture.antivirus.length > 0 ? 'Active' : 'Missing'}</span>
              </span>

              <span className={`px-2.5 py-1 rounded-lg text-xs font-mono font-bold flex items-center gap-1.5 ${
                posture?.hardwareSecurity?.tpmReady ? 'bg-emerald-500/10 text-emerald-500 border border-emerald-500/20' : 'bg-slate-500/10 text-slate-400 border border-slate-500/20'
              }`}>
                <Cpu size={12} />
                <span>TPM: {posture?.hardwareSecurity?.tpmReady ? 'Ready' : 'Disabled'}</span>
              </span>
            </div>
          </div>

          {/* BitLocker & Drive Encryption Vault */}
          <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm space-y-4">
            <div className="flex items-center justify-between border-b border-[var(--border)] pb-3">
              <div className="flex items-center gap-2">
                <FileKey size={18} className="text-purple-500" />
                <h3 className="text-sm font-bold text-[var(--text-primary)] tracking-tight">
                  BitLocker &amp; Drive Encryption Volumes
                </h3>
              </div>
              <span className="text-xs text-[var(--text-muted)] font-mono">Full-Disk Encryption &amp; Key Escrow</span>
            </div>

            {posture?.volumes && posture.volumes.length > 0 ? (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                {posture.volumes.map((vol, idx) => {
                  const isProtected = vol.protectionStatus === 'ON';
                  return (
                    <div key={idx} className="p-4 bg-[var(--input-bg)] rounded-xl border border-[var(--border)] space-y-3">
                      <div className="flex items-start justify-between gap-3">
                        <div>
                          <div className="font-bold text-sm text-[var(--text-primary)] flex items-center gap-1.5">
                            <HardDrive size={15} className="text-purple-500" />
                            <span>Volume {vol.mountPoint || `Drive #${idx + 1}`}</span>
                          </div>
                          <div className="text-xs font-mono text-[var(--text-muted)] mt-0.5">
                            {vol.volumeType || 'Fixed Drive'} • {vol.encryptionMethod || 'XTS-AES 128'}
                          </div>
                        </div>

                        <span className={`px-2 py-0.5 rounded text-[10px] font-mono font-bold uppercase tracking-wider ${
                          isProtected ? 'bg-emerald-500/15 text-emerald-500 border border-emerald-500/30' : 'bg-rose-500/15 text-rose-500 border border-rose-500/30'
                        }`}>
                          Protection {vol.protectionStatus || 'OFF'}
                        </span>
                      </div>

                      <div className="grid grid-cols-2 gap-2 pt-2 border-t border-[var(--border)] text-xs font-mono">
                        <div>
                          <div className="text-[10px] text-[var(--text-muted)] uppercase">Lock Status</div>
                          <div className="font-bold text-[var(--text-primary)] mt-0.5 flex items-center gap-1">
                            {vol.lockStatus === 'Unlocked' ? <Unlock size={11} className="text-emerald-500" /> : <Lock size={11} className="text-rose-500" />}
                            <span>{vol.lockStatus || 'Unlocked'}</span>
                          </div>
                        </div>

                        <div>
                          <div className="text-[10px] text-[var(--text-muted)] uppercase">Encryption Progress</div>
                          <div className="font-bold text-[var(--text-primary)] mt-0.5">{vol.percent || 100}%</div>
                        </div>
                      </div>

                      {/* Recovery Key Action */}
                      <div className="pt-2 border-t border-[var(--border)] flex justify-end">
                        <button
                          onClick={() => handleOpenRecoveryKeyModal(vol.mountPoint || 'C:')}
                          className="px-3 py-1.5 bg-purple-500/10 hover:bg-purple-500/20 text-purple-500 border border-purple-500/30 rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors cursor-pointer"
                        >
                          <Key size={13} />
                          <span>View Recovery Key</span>
                        </button>
                      </div>
                    </div>
                  );
                })}
              </div>
            ) : (
              <div className="py-8 text-center text-xs text-[var(--text-muted)] font-mono">
                No encrypted BitLocker/FileVault drives detected on this host.
              </div>
            )}
          </div>

          {/* Antivirus & Hardware Security Grid */}
          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            {/* Antivirus & EDR Card */}
            <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm space-y-3">
              <div className="flex items-center justify-between border-b border-[var(--border)] pb-3">
                <span className="text-xs font-mono font-bold text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                  <ShieldCheck size={15} className="text-emerald-500" /> Antivirus &amp; Threat Defense
                </span>
                <span className="text-[10px] font-mono text-[var(--text-muted)]">Real-Time Protection</span>
              </div>

              {posture?.antivirus && posture.antivirus.length > 0 ? (
                <div className="space-y-2">
                  {posture.antivirus.map((av, idx) => (
                    <div key={idx} className="p-3 bg-[var(--input-bg)] rounded-lg border border-[var(--border)] flex items-center justify-between text-xs">
                      <div>
                        <div className="font-bold text-[var(--text-primary)]">{av.name}</div>
                        <div className="text-[10px] font-mono text-[var(--text-muted)] truncate max-w-[200px]">{av.path || 'System Integrated'}</div>
                      </div>
                      <span className="px-2 py-0.5 rounded text-[10px] font-mono font-bold bg-emerald-500/15 text-emerald-500 border border-emerald-500/30 flex items-center gap-1">
                        <CheckCircle2 size={11} /> Active
                      </span>
                    </div>
                  ))}
                </div>
              ) : (
                <div className="py-4 text-center text-xs text-[var(--text-muted)] font-mono">
                  No active third-party or Windows Defender AV detected.
                </div>
              )}
            </div>

            {/* Hardware Isolation & TPM Card */}
            <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm space-y-3">
              <div className="flex items-center justify-between border-b border-[var(--border)] pb-3">
                <span className="text-xs font-mono font-bold text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                  <Cpu size={15} className="text-cyan-500" /> Hardware Security &amp; TPM
                </span>
                <span className="text-[10px] font-mono text-[var(--text-muted)]">Silicon Isolation</span>
              </div>

              <div className="grid grid-cols-2 gap-3 text-xs">
                <div className="p-3 bg-[var(--input-bg)] rounded-lg border border-[var(--border)] space-y-1">
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">TPM 2.0 Security Chip</div>
                  <div className="font-bold text-[var(--text-primary)] flex items-center gap-1">
                    {posture?.hardwareSecurity?.tpmReady ? (
                      <span className="text-emerald-500 flex items-center gap-1"><CheckCircle2 size={12} /> Ready ({posture.hardwareSecurity.tpmVersion})</span>
                    ) : (
                      <span className="text-slate-400">Not Present / Disabled</span>
                    )}
                  </div>
                </div>

                <div className="p-3 bg-[var(--input-bg)] rounded-lg border border-[var(--border)] space-y-1">
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">UEFI Secure Boot</div>
                  <div className="font-bold text-[var(--text-primary)] flex items-center gap-1">
                    {posture?.hardwareSecurity?.secureBoot ? (
                      <span className="text-emerald-500 flex items-center gap-1"><CheckCircle2 size={12} /> Enabled</span>
                    ) : (
                      <span className="text-amber-500 flex items-center gap-1"><AlertTriangle size={12} /> Disabled / Legacy</span>
                    )}
                  </div>
                </div>

                <div className="p-3 bg-[var(--input-bg)] rounded-lg border border-[var(--border)] space-y-1">
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">User Account Control</div>
                  <div className="font-bold text-[var(--text-primary)]">
                    {posture?.hardwareSecurity?.uacEnabled ? (
                      <span className="text-emerald-500">Enforced (LUA Active)</span>
                    ) : (
                      <span className="text-rose-500">Disabled</span>
                    )}
                  </div>
                </div>

                <div className="p-3 bg-[var(--input-bg)] rounded-lg border border-[var(--border)] space-y-1">
                  <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">Network Firewall</div>
                  <div className="font-bold text-[var(--text-primary)]">
                    {posture?.firewall?.some(f => f.enabled) ? (
                      <span className="text-emerald-500">Profiles Active</span>
                    ) : (
                      <span className="text-rose-500">Disabled</span>
                    )}
                  </div>
                </div>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* BitLocker Recovery Key Modal */}
      {selectedDriveForKey && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl w-full max-w-lg shadow-2xl overflow-hidden animate-in fade-in zoom-in-95 duration-150">
            {/* Header */}
            <div className="flex items-center justify-between px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-hover)]">
              <div className="flex items-center gap-2">
                <Key size={16} className="text-purple-500" />
                <h3 className="text-sm font-bold text-[var(--text-primary)]">
                  BitLocker Recovery Key ({selectedDriveForKey})
                </h3>
              </div>
              <button
                onClick={() => setSelectedDriveForKey(null)}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--border)] transition-colors"
              >
                <X size={16} />
              </button>
            </div>

            {/* Body */}
            <div className="p-5 space-y-4 text-xs">
              {fetchingKey ? (
                <div className="flex flex-col items-center justify-center py-10 gap-2">
                  <Loader2 size={24} className="animate-spin text-purple-500" />
                  <span className="font-mono text-[var(--text-muted)]">Querying BitLocker key escrow from host...</span>
                </div>
              ) : recoveryKeyData ? (
                <>
                  <div className="p-3 bg-purple-500/10 border border-purple-500/20 rounded-lg text-purple-500 flex items-start gap-2.5">
                    <Key size={16} className="shrink-0 mt-0.5" />
                    <div>
                      <div className="font-bold">48-Digit Numerical Recovery Password</div>
                      <div className="text-[11px] opacity-90 mt-0.5">Use this password if prompted by Windows Boot Manager to unlock the encrypted drive.</div>
                    </div>
                  </div>

                  {recoveryKeyData.keyId && (
                    <div>
                      <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase mb-1 font-bold">Key Identifier</div>
                      <div className="p-2 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg font-mono text-xs text-[var(--text-primary)] select-all">
                        {recoveryKeyData.keyId}
                      </div>
                    </div>
                  )}

                  <div>
                    <div className="flex items-center justify-between mb-1">
                      <span className="text-[10px] font-mono text-[var(--text-muted)] uppercase font-bold">Recovery Key</span>
                      <button
                        onClick={() => setRevealedKey(!revealedKey)}
                        className="text-[11px] text-purple-500 hover:underline flex items-center gap-1 font-semibold"
                      >
                        {revealedKey ? <EyeOff size={12} /> : <Eye size={12} />}
                        <span>{revealedKey ? 'Hide Key' : 'Reveal Key'}</span>
                      </button>
                    </div>
                    <div className="p-3 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg font-mono text-sm font-bold text-center tracking-wider select-all text-[var(--text-primary)]">
                      {revealedKey ? recoveryKeyData.key : '••••••-••••••-••••••-••••••-••••••-••••••-••••••-••••••'}
                    </div>
                  </div>
                </>
              ) : (
                <div className="py-6 text-center text-[var(--text-muted)] font-mono">
                  No recovery password found for drive {selectedDriveForKey}.
                </div>
              )}
            </div>

            {/* Footer */}
            <div className="flex items-center justify-between px-5 py-3 border-t border-[var(--border)] bg-[var(--bg-hover)]">
              <button
                onClick={handleCopyRecoveryKey}
                disabled={!recoveryKeyData?.key}
                className="px-3.5 py-1.5 bg-purple-500 hover:bg-purple-600 text-white rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
              >
                {copiedKey ? <Check size={13} /> : <Copy size={13} />}
                <span>{copiedKey ? 'Copied to Clipboard' : 'Copy Recovery Key'}</span>
              </button>

              <button
                onClick={() => setSelectedDriveForKey(null)}
                className="px-4 py-1.5 bg-[var(--border)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] rounded-lg text-xs font-bold transition-colors cursor-pointer"
              >
                Close
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
