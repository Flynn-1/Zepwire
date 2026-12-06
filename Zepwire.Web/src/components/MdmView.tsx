/* eslint-disable @typescript-eslint/no-explicit-any */
import React, { useState, useEffect, useCallback, useMemo, useRef } from 'react';
import {
  ShieldCheck,
  Download,
  Upload,
  RefreshCw,
  Lock,
  Trash2,
  KeyRound,
  History,
  Search,
  Laptop,
  CheckCircle2,
  AlertTriangle,
  FilePlus2,
  RotateCcw,
  UserMinus,
  Sliders,
  Wifi,
  Shield,
  ArrowUpCircle,
  MoreHorizontal,
  Copy,
  Check,
  X,
  ChevronRight,
} from 'lucide-react';
import { api } from '../lib/api';
import { AdminUser } from '../types';
import { Button, Modal, Drawer, Input, Badge } from './ui';
import CustomSelect from './CustomSelect';

interface MdmConfigSummary {
  hasPushCert: boolean;
  pushTopic?: string | null;
  pushCertSubject?: string | null;
  pushCertExpiresAt?: string | null;
  hasIdentityCa: boolean;
  autoPushPppcOnEnroll?: boolean;
}

interface MdmDeviceRecord {
  udid: string;
  organizationID?: string | null;
  serialNumber?: string | null;
  deviceName?: string | null;
  modelName?: string | null;
  model?: string | null;
  osVersion?: string | null;
  buildVersion?: string | null;
  fileVaultEnabled?: boolean;
  fileVaultRecoveryKey?: string | null;
  installedProfilesJson?: string | null;
  availableUpdatesJson?: string | null;
  status: string;
  enrolledAt: string;
  lastCheckIn: string;
}

interface MdmCommandRecord {
  id: string;
  requestType: string;
  displayLabel: string;
  status: string;
  errorMessage?: string | null;
  createdAt: string;
  completedAt?: string | null;
}

function MacSwitch({
  checked,
  onChange,
  label,
  description,
  disabled = false,
}: {
  checked: boolean;
  onChange: (next: boolean) => void;
  label: string;
  description?: string;
  disabled?: boolean;
}) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      disabled={disabled}
      onClick={() => onChange(!checked)}
      className="w-full flex items-center justify-between gap-3 p-3 rounded-[10px] border border-[var(--border)] bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] transition-[background-color,border-color] duration-150 ease-out text-left cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
    >
      <div className="min-w-0">
        <div className="text-xs font-medium text-[var(--text-primary)]">{label}</div>
        {description && (
          <div className="text-[11px] text-[var(--text-muted)] mt-0.5">{description}</div>
        )}
      </div>
      <span
        aria-hidden="true"
        className={`relative inline-flex h-5 w-9 shrink-0 items-center rounded-full border transition-colors duration-150 ease-out motion-reduce:transition-none ${
          checked
            ? 'bg-[var(--accent)] border-transparent'
            : 'bg-[var(--bg-surface)] border-[var(--border)]'
        }`}
      >
        <span
          className={`inline-block h-3.5 w-3.5 rounded-full shadow-xs transition-transform duration-150 ease-out motion-reduce:transition-none ${
            checked
              ? 'translate-x-4 bg-[var(--accent-fg)]'
              : 'translate-x-0.5 bg-[var(--text-muted)]'
          }`}
        />
      </span>
    </button>
  );
}

function formatCompactDateTime(iso: string) {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return '—';
  return date.toLocaleString(undefined, {
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
  });
}

function formatShortDate(iso?: string | null) {
  if (!iso) return 'Unknown';
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return 'Unknown';
  return date.toLocaleDateString(undefined, {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
  });
}

function DeviceActionMenu({
  device,
  onPushPppc,
  onEnforceFileVault,
  onRestart,
  onLock,
  onDisenroll,
  onErase,
}: {
  device: MdmDeviceRecord;
  onPushPppc: () => void;
  onEnforceFileVault: () => void;
  onRestart: () => void;
  onLock: () => void;
  onDisenroll: () => void;
  onErase: () => void;
}) {
  const [open, setOpen] = useState(false);
  const [flipUp, setFlipUp] = useState(false);
  const containerRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);

  const closeMenu = useCallback((restoreFocus = false) => {
    setOpen(false);
    if (restoreFocus) {
      requestAnimationFrame(() => triggerRef.current?.focus());
    }
  }, []);

  useEffect(() => {
    if (!open) return;

    if (triggerRef.current) {
      const rect = triggerRef.current.getBoundingClientRect();
      setFlipUp(window.innerHeight - rect.bottom < 280);
    }

    const handlePointerDown = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        closeMenu(false);
      }
    };

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        e.preventDefault();
        closeMenu(true);
        return;
      }
      if (!menuRef.current) return;
      const items = Array.from(
        menuRef.current.querySelectorAll<HTMLButtonElement>('button[role="menuitem"]')
      );
      if (items.length === 0) return;
      const currentIdx = items.indexOf(document.activeElement as HTMLButtonElement);
      if (e.key === 'ArrowDown') {
        e.preventDefault();
        items[(currentIdx + 1) % items.length]?.focus();
      } else if (e.key === 'ArrowUp') {
        e.preventDefault();
        items[(currentIdx - 1 + items.length) % items.length]?.focus();
      } else if (e.key === 'Home') {
        e.preventDefault();
        items[0]?.focus();
      } else if (e.key === 'End') {
        e.preventDefault();
        items[items.length - 1]?.focus();
      } else if (e.key === 'Tab') {
        closeMenu(false);
      }
    };

    document.addEventListener('mousedown', handlePointerDown);
    window.addEventListener('keydown', handleKeyDown);
    return () => {
      document.removeEventListener('mousedown', handlePointerDown);
      window.removeEventListener('keydown', handleKeyDown);
    };
  }, [open, closeMenu]);

  const handleToggle = () => {
    setOpen(prev => {
      const next = !prev;
      if (next) {
        requestAnimationFrame(() => {
          const first = menuRef.current?.querySelector<HTMLButtonElement>('button[role="menuitem"]');
          first?.focus();
        });
      }
      return next;
    });
  };

  const runItem = (fn: () => void) => {
    closeMenu(false);
    fn();
  };

  return (
    <div ref={containerRef} className="relative inline-block">
      <button
        ref={triggerRef}
        type="button"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-label={`More actions for ${device.deviceName || 'Mac'}`}
        onClick={handleToggle}
        className={`squircle inline-flex items-center justify-center h-8 w-8 rounded-[10px] border transition-[background-color,border-color,color,transform] duration-150 ease-out cursor-pointer active:scale-[0.97] motion-reduce:transition-none motion-reduce:active:scale-100 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)] ${
          open
            ? 'bg-[var(--bg-hover)] border-[var(--input-focus-border)] text-[var(--text-primary)]'
            : 'bg-[var(--input-bg)] border-[var(--border)] text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
        }`}
      >
        <MoreHorizontal size={15} />
      </button>

      {open && (
        <div
          ref={menuRef}
          role="menu"
          aria-label={`Actions for ${device.deviceName || 'Mac'}`}
          className={`absolute right-0 z-40 w-56 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] shadow-xl p-1.5 text-left animate-in fade-in duration-100 motion-reduce:animate-none ${
            flipUp ? 'bottom-full mb-1.5' : 'top-full mt-1.5'
          }`}
        >
          <button
            type="button"
            role="menuitem"
            onClick={() => runItem(onPushPppc)}
            className="w-full flex items-center gap-2.5 px-2.5 py-2 rounded-lg text-xs font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] focus:bg-[var(--bg-hover)] focus:outline-none cursor-pointer transition-colors duration-100"
          >
            <ShieldCheck size={14} className="text-[var(--text-muted)] shrink-0" />
            <span>Push PPPC Permissions</span>
          </button>
          <button
            type="button"
            role="menuitem"
            onClick={() => runItem(onEnforceFileVault)}
            className="w-full flex items-center gap-2.5 px-2.5 py-2 rounded-lg text-xs font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] focus:bg-[var(--bg-hover)] focus:outline-none cursor-pointer transition-colors duration-100"
          >
            <KeyRound size={14} className="text-[var(--text-muted)] shrink-0" />
            <span>Enforce FileVault</span>
          </button>

          <hr className="my-1 border-[var(--border)]" />

          <button
            type="button"
            role="menuitem"
            onClick={() => runItem(onRestart)}
            className="w-full flex items-center gap-2.5 px-2.5 py-2 rounded-lg text-xs font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] focus:bg-[var(--bg-hover)] focus:outline-none cursor-pointer transition-colors duration-100"
          >
            <RotateCcw size={14} className="text-[var(--text-muted)] shrink-0" />
            <span>Restart Mac…</span>
          </button>
          <button
            type="button"
            role="menuitem"
            onClick={() => runItem(onLock)}
            className="w-full flex items-center gap-2.5 px-2.5 py-2 rounded-lg text-xs font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] focus:bg-[var(--bg-hover)] focus:outline-none cursor-pointer transition-colors duration-100"
          >
            <Lock size={14} className="text-[var(--text-muted)] shrink-0" />
            <span>Lock Mac…</span>
          </button>
          <button
            type="button"
            role="menuitem"
            onClick={() => runItem(onDisenroll)}
            className="w-full flex items-center gap-2.5 px-2.5 py-2 rounded-lg text-xs font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] focus:bg-[var(--bg-hover)] focus:outline-none cursor-pointer transition-colors duration-100"
          >
            <UserMinus size={14} className="text-[var(--text-muted)] shrink-0" />
            <span>Disenroll Device…</span>
          </button>

          <hr className="my-1 border-[var(--border)]" />

          <button
            type="button"
            role="menuitem"
            onClick={() => runItem(onErase)}
            className="w-full flex items-center gap-2.5 px-2.5 py-2 rounded-lg text-xs font-medium text-rose-600 dark:text-rose-400 hover:bg-rose-500/10 focus:bg-rose-500/10 focus:outline-none cursor-pointer transition-colors duration-100"
          >
            <Trash2 size={14} className="shrink-0" />
            <span>Erase Mac…</span>
          </button>
        </div>
      )}
    </div>
  );
}

export default function MdmView({ adminUser }: { adminUser?: AdminUser }) {
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );
  const [config, setConfig] = useState<MdmConfigSummary | null>(null);
  const [devices, setDevices] = useState<MdmDeviceRecord[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [searchText, setSearchText] = useState('');
  const [statusFilter, setStatusFilter] = useState('All');
  const [banner, setBanner] = useState<{ text: string; type: 'success' | 'error' } | null>(null);
  const [copiedId, setCopiedId] = useState<string | null>(null);

  // Push Cert Upload Modal
  const [showCertModal, setShowCertModal] = useState(false);
  const [certFile, setCertFile] = useState<File | null>(null);
  const [certPassword, setCertPassword] = useState('');
  const [isUploadingCert, setIsUploadingCert] = useState(false);

  // Confirm Restart / Disenroll Modals
  const [confirmAction, setConfirmAction] = useState<{
    type: 'restart' | 'disenroll';
    device: MdmDeviceRecord;
  } | null>(null);

  // Lock Device Modal
  const [lockTarget, setLockTarget] = useState<MdmDeviceRecord | null>(null);
  const [lockPin, setLockPin] = useState('');
  const [lockMessage, setLockMessage] = useState('This Mac has been locked by IT.');

  // Erase Device Modal
  const [eraseTarget, setEraseTarget] = useState<MdmDeviceRecord | null>(null);
  const [erasePin, setErasePin] = useState('');

  // Custom Profile & Policy Builder Modal
  const [profileTarget, setProfileTarget] = useState<MdmDeviceRecord | null>(null);
  const [policyTab, setPolicyTab] = useState<'security' | 'restrictions' | 'wifi' | 'custom'>('security');
  const [customProfileFile, setCustomProfileFile] = useState<File | null>(null);

  // Security Policy Builder States
  const [enableFirewall, setEnableFirewall] = useState(true);
  const [enableStealthMode, setEnableStealthMode] = useState(true);
  const [enforceGatekeeper, setEnforceGatekeeper] = useState(true);
  const [lockAgentLoginItem, setLockAgentLoginItem] = useState(true);
  const [minPasscodeLength, setMinPasscodeLength] = useState(8);
  const [maxInactivityMinutes, setMaxInactivityMinutes] = useState(15);

  // Restrictions Builder States
  const [allowAirDrop, setAllowAirDrop] = useState(true);
  const [allowCloudDocumentSync, setAllowCloudDocumentSync] = useState(true);
  const [allowCamera, setAllowCamera] = useState(true);
  const [allowSafariAutoFill, setAllowSafariAutoFill] = useState(true);
  const [osUpdateDeferralDays, setOsUpdateDeferralDays] = useState(0);

  // Wi-Fi Builder States
  const [wifiSsid, setWifiSsid] = useState('');
  const [wifiEncryption, setWifiEncryption] = useState('WPA2');
  const [wifiPassword, setWifiPassword] = useState('');
  const [wifiAutoJoin, setWifiAutoJoin] = useState(true);
  const [wifiHidden, setWifiHidden] = useState(false);

  // Command History & Device Inspector Drawer
  const [historyDevice, setHistoryDevice] = useState<MdmDeviceRecord | null>(null);
  const [commands, setCommands] = useState<MdmCommandRecord[]>([]);
  const [isLoadingCommands, setIsLoadingCommands] = useState(false);

  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const nextOrg = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setActiveOrgId(nextOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

  const loadData = useCallback(async () => {
    try {
      setIsLoading(true);
      const org = activeOrgId || adminUser?.organizationId;
      const [cfg, devs] = await Promise.all([
        api.getMdmConfig(org),
        api.getMdmDevices(org),
      ]);
      setConfig(cfg);
      setDevices(devs);
      setHistoryDevice(prev => (prev ? devs.find(d => d.udid === prev.udid) || prev : null));
    } catch (err: any) {
      setBanner({ text: err.message || 'Failed to load MDM state', type: 'error' });
    } finally {
      setIsLoading(false);
    }
  }, [activeOrgId, adminUser?.organizationId]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const handleCopy = (key: string, value: string) => {
    navigator.clipboard?.writeText(value);
    setCopiedId(key);
    setTimeout(() => setCopiedId(prev => (prev === key ? null : prev)), 1500);
  };

  const handleUploadPushCert = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!certFile) return;
    try {
      setIsUploadingCert(true);
      const org = activeOrgId || adminUser?.organizationId;
      const res = await api.uploadMdmPushCert(certFile, certPassword, org);
      setConfig(res);
      setShowCertModal(false);
      setCertFile(null);
      setCertPassword('');
      setBanner({ text: `APNs Push Certificate installed (Topic: ${res.pushTopic})`, type: 'success' });
    } catch (err: any) {
      setBanner({ text: err.message || 'Failed to upload push certificate', type: 'error' });
    } finally {
      setIsUploadingCert(false);
    }
  };

  const handleDownloadEnrollProfile = () => {
    const org = activeOrgId || adminUser?.organizationId || '';
    const query = org ? `?organizationId=${encodeURIComponent(org)}` : '';
    window.open(`/api/Mdm/enroll-profile${query}`, '_blank', 'noreferrer');
  };

  const runDeviceAction = async (fn: () => Promise<any>) => {
    try {
      const res = await fn();
      setBanner({ text: res?.message || 'MDM command queued.', type: res?.pushed === false ? 'error' : 'success' });
      loadData();
      if (historyDevice) {
        const cmds = await api.getMdmDeviceCommands(historyDevice.udid);
        setCommands(cmds);
      }
    } catch (err: any) {
      setBanner({ text: err.message || 'MDM action failed', type: 'error' });
    }
  };

  const openHistoryDrawer = async (device: MdmDeviceRecord) => {
    setHistoryDevice(device);
    setIsLoadingCommands(true);
    try {
      const cmds = await api.getMdmDeviceCommands(device.udid);
      setCommands(cmds);
    } catch (err: any) {
      setBanner({ text: err.message || 'Failed to load command history', type: 'error' });
    } finally {
      setIsLoadingCommands(false);
    }
  };

  const filteredDevices = useMemo(() => {
    return devices.filter(d => {
      if (statusFilter !== 'All' && d.status !== statusFilter) return false;
      if (!searchText.trim()) return true;
      const q = searchText.toLowerCase().trim();
      return (
        (d.deviceName && d.deviceName.toLowerCase().includes(q)) ||
        (d.serialNumber && d.serialNumber.toLowerCase().includes(q)) ||
        d.udid.toLowerCase().includes(q)
      );
    });
  }, [devices, searchText, statusFilter]);

  const isHttps = typeof window !== 'undefined' && window.location.protocol === 'https:';

  const policyTabs: Array<{ id: 'security' | 'restrictions' | 'wifi' | 'custom'; label: string; icon: React.ComponentType<any> }> = [
    { id: 'security', label: 'Security & Firewall', icon: Shield },
    { id: 'restrictions', label: 'Restrictions', icon: Sliders },
    { id: 'wifi', label: 'Wi-Fi', icon: Wifi },
    { id: 'custom', label: 'Custom Profile', icon: FilePlus2 },
  ];

  return (
    <div className="w-full space-y-5">
      {/* Header & Primary Controls */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4">
        <div>
          <h2 className="font-sans text-2xl font-semibold tracking-[-0.02em] text-[var(--text-primary)]">
            Apple MDM
          </h2>
          <p className="font-sans text-xs mt-1 text-[var(--text-muted)]">
            Enroll Macs, push zero-touch Full Disk Access and FileVault policies, and manage remote device actions
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2.5">
          <Button
            variant="secondary"
            icon={Upload}
            onClick={() => setShowCertModal(true)}
          >
            {config?.hasPushCert ? 'Update Push Cert…' : 'Upload Push Cert…'}
          </Button>
          <Button
            variant="primary"
            icon={Download}
            disabled={!config?.hasPushCert}
            onClick={handleDownloadEnrollProfile}
          >
            Download Enrollment Profile
          </Button>
        </div>
      </div>

      {/* HTTPS Requirement Banner */}
      {!isHttps && (
        <div className="p-3.5 rounded-xl border border-amber-500/25 bg-amber-500/8 text-amber-700 dark:text-amber-400 text-xs flex items-start gap-2.5">
          <AlertTriangle size={16} className="shrink-0 mt-0.5" />
          <div>
            <span className="font-semibold">HTTPS required for macOS enrollment:</span> Viewing over{' '}
            <code className="font-mono">{window.location.protocol}</code>. macOS requires a trusted HTTPS endpoint (such as{' '}
            <code className="font-mono">https://api.zepwire.com</code> or a Cloudflare Tunnel) to enroll MDM profiles.
          </div>
        </div>
      )}

      {/* Feedback Banner */}
      {banner && (
        <div
          role="alert"
          className={`px-3.5 py-2.5 rounded-xl border text-xs font-medium flex items-center justify-between gap-3 ${
            banner.type === 'success'
              ? 'bg-emerald-500/10 border-emerald-500/25 text-emerald-700 dark:text-emerald-400'
              : 'bg-rose-500/10 border-rose-500/25 text-rose-700 dark:text-rose-400'
          }`}
        >
          <span>{banner.text}</span>
          <button
            type="button"
            aria-label="Dismiss notification"
            onClick={() => setBanner(null)}
            className="p-1 rounded-md opacity-70 hover:opacity-100 transition-opacity cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
          >
            <X size={14} />
          </button>
        </div>
      )}

      {/* APNs Status Summary Card */}
      <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-4 flex flex-col lg:flex-row lg:items-center justify-between gap-4">
        <div className="flex items-center gap-3.5 min-w-0">
          <div
            className={`squircle w-10 h-10 rounded-[11px] flex items-center justify-center shrink-0 ${
              config?.hasPushCert ? 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400' : 'bg-amber-500/10 text-amber-600 dark:text-amber-400'
            }`}
          >
            {config?.hasPushCert ? <CheckCircle2 size={20} /> : <ShieldCheck size={20} />}
          </div>
          <div className="min-w-0">
            <div className="text-xs font-semibold text-[var(--text-primary)] flex flex-wrap items-center gap-2">
              <span>Apple Push Notification Service (APNs)</span>
              <Badge variant={config?.hasPushCert ? 'success' : 'warning'} dot>
                {config?.hasPushCert ? 'Configured' : 'Setup Required'}
              </Badge>
            </div>
            {config?.hasPushCert ? (
              <div className="text-[11px] text-[var(--text-muted)] mt-1 font-mono tabular-nums flex flex-wrap items-center gap-x-2 gap-y-0.5">
                <span className="truncate max-w-[360px]" title={config.pushTopic || ''}>
                  {config.pushTopic}
                </span>
                {config.pushTopic && (
                  <button
                    type="button"
                    aria-label="Copy APNs topic"
                    onClick={() => handleCopy('apns-topic', config.pushTopic!)}
                    className="inline-flex items-center text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer transition-colors"
                  >
                    {copiedId === 'apns-topic' ? <Check size={12} className="text-emerald-500" /> : <Copy size={12} />}
                  </button>
                )}
                <span aria-hidden="true">·</span>
                <span>Expires {formatShortDate(config.pushCertExpiresAt)}</span>
              </div>
            ) : (
              <div className="text-[11px] text-[var(--text-muted)] mt-0.5">
                Upload your Apple MDM Push Certificate (.p12) issued from the Apple Push Certificates Portal to enable enrollment
              </div>
            )}
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-3 shrink-0">
          {config?.hasPushCert && (
            <button
              type="button"
              role="switch"
              aria-checked={config.autoPushPppcOnEnroll ?? true}
              onClick={async () => {
                const nextVal = !(config.autoPushPppcOnEnroll ?? true);
                try {
                  const org = activeOrgId || adminUser?.organizationId;
                  await api.updateMdmSettings(nextVal, org);
                  setConfig(prev => (prev ? { ...prev, autoPushPppcOnEnroll: nextVal } : prev));
                  setBanner({ text: `Auto-push PPPC on enroll ${nextVal ? 'enabled' : 'disabled'}.`, type: 'success' });
                } catch (err: any) {
                  setBanner({ text: err.message || 'Failed to update setting', type: 'error' });
                }
              }}
              className="inline-flex items-center gap-2.5 px-3 py-1.5 rounded-[10px] border border-[var(--border)] bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] text-xs text-[var(--text-primary)] transition-colors duration-150 cursor-pointer select-none focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
            >
              <span>Auto-push PPPC on Enroll</span>
              <span
                aria-hidden="true"
                className={`relative inline-flex h-4 w-7 shrink-0 items-center rounded-full transition-colors duration-150 ease-out motion-reduce:transition-none ${
                  (config.autoPushPppcOnEnroll ?? true)
                    ? 'bg-[var(--accent)]'
                    : 'bg-[var(--border)]'
                }`}
              >
                <span
                  className={`inline-block h-3 w-3 rounded-full transition-transform duration-150 ease-out motion-reduce:transition-none ${
                    (config.autoPushPppcOnEnroll ?? true)
                      ? 'translate-x-3.5 bg-[var(--accent-fg)]'
                      : 'translate-x-0.5 bg-[var(--bg-surface)]'
                  }`}
                />
              </span>
            </button>
          )}
          <Button variant="secondary" size="sm" icon={RefreshCw} onClick={loadData}>
            Refresh
          </Button>
        </div>
      </div>

      {/* Enrolled Devices Table */}
      <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-xs overflow-hidden">
        <div className="p-4 border-b border-[var(--border)] bg-[var(--input-bg)] flex flex-col sm:flex-row sm:items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <Laptop size={15} className="text-[var(--text-muted)]" />
            <h3 id="mdm-devices-heading" className="text-xs font-semibold text-[var(--text-primary)]">
              Enrolled Macs
            </h3>
            <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
              ({filteredDevices.length})
            </span>
          </div>

          <div className="flex items-center gap-2 w-full sm:w-auto">
            <div className="w-36 shrink-0">
              <CustomSelect
                value={statusFilter}
                options={[
                  { value: 'All', label: 'All Statuses' },
                  { value: 'Enrolled', label: 'Enrolled' },
                  { value: 'Disenrolled', label: 'Disenrolled' },
                ]}
                onChange={setStatusFilter}
              />
            </div>
            <div className="relative flex-1 sm:w-56">
              <Search className="absolute left-2.5 top-2.5 text-[var(--text-muted)]" size={13} />
              <input
                type="search"
                placeholder="Search name, serial, UDID"
                aria-label="Search enrolled Macs"
                value={searchText}
                onChange={(e) => setSearchText(e.target.value)}
                className="w-full h-9 pl-8 pr-3 bg-[var(--bg-surface)] border border-[var(--border)] rounded-[10px] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--input-focus-border)]"
              />
            </div>
          </div>
        </div>

        {isLoading ? (
          <div className="p-12 text-center text-xs text-[var(--text-muted)]">Loading MDM devices…</div>
        ) : filteredDevices.length === 0 ? (
          <div className="p-12 text-center space-y-2">
            <p className="text-xs font-medium text-[var(--text-primary)]">No MDM-enrolled Macs yet</p>
            <p className="text-[11px] text-[var(--text-muted)] max-w-md mx-auto">
              Upload your APNs Push Certificate (.p12), then click <strong>Download Enrollment Profile</strong> and install{' '}
              <code className="font-mono">Zepwire-MDM-Enroll.mobileconfig</code> in macOS System Settings.
            </p>
          </div>
        ) : (
          <div
            tabIndex={0}
            role="region"
            aria-labelledby="mdm-devices-heading"
            className="overflow-x-auto overscroll-contain focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
          >
            <table className="w-full text-left border-collapse text-xs">
              <thead>
                <tr className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] text-[11px]">
                  <th scope="col" className="py-2.5 px-4 font-medium">Device</th>
                  <th scope="col" className="py-2.5 px-4 font-medium">macOS &amp; Security</th>
                  <th scope="col" className="py-2.5 px-4 font-medium">Status &amp; Check-In</th>
                  <th scope="col" className="py-2.5 px-4 font-medium text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
                {filteredDevices.map(dev => {
                  const isEnrolled = dev.status === 'Enrolled';
                  return (
                    <tr
                      key={dev.udid}
                      className="hover:bg-[var(--bg-hover)] transition-colors duration-150"
                    >
                      <td className="py-3.5 px-4 align-middle">
                        <div className="flex items-center gap-2">
                          <button
                            type="button"
                            onClick={() => openHistoryDrawer(dev)}
                            className="font-medium text-xs text-[var(--text-primary)] hover:text-[var(--accent)] transition-colors cursor-pointer text-left focus-visible:outline-none focus-visible:underline"
                          >
                            {dev.deviceName || dev.modelName || 'Mac'}
                          </button>
                        </div>
                        <div className="text-[11px] text-[var(--text-muted)] font-mono tabular-nums mt-0.5 flex flex-wrap items-center gap-x-1.5">
                          <span>{dev.serialNumber || 'Pending sync'}</span>
                          <span aria-hidden="true">·</span>
                          <span>{dev.modelName || dev.model || 'Apple Mac'}</span>
                        </div>
                        <div className="text-[10px] text-[var(--text-muted)] font-mono tabular-nums mt-0.5 inline-flex items-center gap-1.5">
                          <span className="truncate max-w-[220px]" title={dev.udid}>
                            {dev.udid}
                          </span>
                          <button
                            type="button"
                            aria-label={`Copy UDID for ${dev.deviceName || 'Mac'}`}
                            onClick={() => handleCopy(dev.udid, dev.udid)}
                            className="p-0.5 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer transition-colors"
                          >
                            {copiedId === dev.udid ? <Check size={11} className="text-emerald-500" /> : <Copy size={11} />}
                          </button>
                        </div>
                      </td>

                      <td className="py-3.5 px-4 align-middle">
                        <div className="text-xs font-mono tabular-nums text-[var(--text-primary)] whitespace-nowrap">
                          macOS {dev.osVersion || '—'} {dev.buildVersion ? `(${dev.buildVersion})` : ''}
                        </div>
                        <div className="flex items-center gap-2 mt-1">
                          <Badge variant={dev.fileVaultEnabled ? 'success' : 'neutral'} size="sm" dot>
                            {dev.fileVaultEnabled ? 'FileVault On' : 'FileVault Unknown'}
                          </Badge>
                          {dev.fileVaultRecoveryKey && (
                            <button
                              type="button"
                              onClick={() => openHistoryDrawer(dev)}
                              className="text-[11px] font-medium text-[var(--accent)] hover:underline cursor-pointer inline-flex items-center gap-1"
                            >
                              <KeyRound size={11} /> Key Escrowed
                            </button>
                          )}
                        </div>
                      </td>

                      <td className="py-3.5 px-4 align-middle">
                        <div>
                          <Badge variant={isEnrolled ? 'success' : 'danger'} size="sm" dot>
                            {dev.status}
                          </Badge>
                        </div>
                        <div
                          className="text-[11px] text-[var(--text-muted)] font-mono tabular-nums mt-1 whitespace-nowrap"
                          title={new Date(dev.lastCheckIn).toLocaleString()}
                        >
                          {formatCompactDateTime(dev.lastCheckIn)}
                        </div>
                      </td>

                      <td className="py-3.5 px-4 align-middle text-right">
                        <div className="inline-flex items-center justify-end gap-1.5 whitespace-nowrap">
                          {isEnrolled && (
                            <>
                              <Button
                                size="sm"
                                variant="secondary"
                                icon={RefreshCw}
                                onClick={() => runDeviceAction(() => api.syncMdmDevice(dev.udid))}
                              >
                                Sync
                              </Button>
                              <Button
                                size="sm"
                                variant="secondary"
                                icon={Sliders}
                                onClick={() => {
                                  setProfileTarget(dev);
                                  setPolicyTab('security');
                                }}
                              >
                                Policies…
                              </Button>
                            </>
                          )}
                          <Button
                            size="sm"
                            variant="ghost"
                            icon={History}
                            onClick={() => openHistoryDrawer(dev)}
                          >
                            Inspect
                          </Button>
                          {isEnrolled ? (
                            <DeviceActionMenu
                              device={dev}
                              onPushPppc={() => runDeviceAction(() => api.pushMdmPppc(dev.udid))}
                              onEnforceFileVault={() => runDeviceAction(() => api.pushMdmFileVault(dev.udid))}
                              onRestart={() => setConfirmAction({ type: 'restart', device: dev })}
                              onLock={() => {
                                setLockTarget(dev);
                                setLockPin('');
                              }}
                              onDisenroll={() => setConfirmAction({ type: 'disenroll', device: dev })}
                              onErase={() => {
                                setEraseTarget(dev);
                                setErasePin('');
                              }}
                            />
                          ) : (
                            <Button
                              size="sm"
                              variant="ghost"
                              icon={Trash2}
                              onClick={() =>
                                runDeviceAction(async () => {
                                  await api.deleteMdmDevice(dev.udid);
                                  return { message: 'Removed disenrolled device record.' };
                                })
                              }
                            >
                              Remove
                            </Button>
                          )}
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* Upload APNs Push Cert Modal */}
      <Modal
        isOpen={showCertModal}
        onClose={() => setShowCertModal(false)}
        title="Upload Apple APNs MDM Push Certificate"
        description="Upload the .p12 file created from your Apple Push Certificates Portal (.pem + private key)."
        maxWidth="md"
      >
        <form onSubmit={handleUploadPushCert} className="space-y-4">
          <div className="space-y-1.5">
            <label className="block text-xs font-medium text-[var(--text-primary)]">
              Push Certificate (.p12 / .pfx)
            </label>
            <input
              type="file"
              accept=".p12,.pfx"
              required
              onChange={(e) => setCertFile(e.target.files?.[0] || null)}
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-3 py-2 text-xs text-[var(--text-primary)]"
            />
          </div>
          <Input
            label="Certificate Password"
            type="password"
            placeholder="Password used when exporting .p12"
            value={certPassword}
            onChange={(e) => setCertPassword(e.target.value)}
          />
          <div className="flex justify-end gap-2 pt-2">
            <Button variant="secondary" onClick={() => setShowCertModal(false)}>Cancel</Button>
            <Button type="submit" variant="primary" loading={isUploadingCert}>Save Certificate</Button>
          </div>
        </form>
      </Modal>

      {/* Confirm Restart / Disenroll Modal */}
      <Modal
        isOpen={Boolean(confirmAction)}
        onClose={() => setConfirmAction(null)}
        title={
          confirmAction?.type === 'restart'
            ? `Restart ${confirmAction.device.deviceName || 'Mac'}?`
            : `Disenroll ${confirmAction?.device.deviceName || 'Mac'}?`
        }
        description={
          confirmAction?.type === 'restart'
            ? 'The Mac will restart immediately if online, or as soon as it checks in.'
            : 'This removes the Zepwire MDM enrollment profile from the Mac and stops remote management.'
        }
        maxWidth="sm"
      >
        <div className="flex justify-end gap-2 pt-2">
          <Button variant="secondary" onClick={() => setConfirmAction(null)}>Cancel</Button>
          <Button
            variant={confirmAction?.type === 'disenroll' ? 'danger' : 'primary'}
            onClick={() => {
              if (!confirmAction) return;
              const { type, device } = confirmAction;
              setConfirmAction(null);
              if (type === 'restart') {
                runDeviceAction(() => api.restartMdmDevice(device.udid));
              } else {
                runDeviceAction(() => api.disenrollMdmDevice(device.udid));
              }
            }}
          >
            {confirmAction?.type === 'restart' ? 'Restart Mac' : 'Disenroll Device'}
          </Button>
        </div>
      </Modal>

      {/* Lock Device Modal */}
      <Modal
        isOpen={Boolean(lockTarget)}
        onClose={() => setLockTarget(null)}
        title={`Lock ${lockTarget?.deviceName || 'Mac'}`}
        description="Mac will immediately lock to the recovery screen requiring this 6-digit PIN."
        maxWidth="sm"
      >
        <div className="space-y-4">
          <Input
            label="6-Digit Unlock PIN"
            inputMode="numeric"
            maxLength={6}
            placeholder="e.g. 482910"
            value={lockPin}
            onChange={(e) => setLockPin(e.target.value.replace(/\D/g, '').slice(0, 6))}
          />
          <Input
            label="Lock Screen Message (Optional)"
            value={lockMessage}
            onChange={(e) => setLockMessage(e.target.value)}
          />
          <div className="flex justify-end gap-2 pt-2">
            <Button variant="secondary" onClick={() => setLockTarget(null)}>Cancel</Button>
            <Button
              variant="danger"
              disabled={lockPin.length !== 6}
              onClick={() => {
                if (!lockTarget) return;
                const target = lockTarget;
                setLockTarget(null);
                runDeviceAction(() => api.lockMdmDevice(target.udid, lockPin, lockMessage));
              }}
            >
              Lock Mac
            </Button>
          </div>
        </div>
      </Modal>

      {/* Erase Device Modal */}
      <Modal
        isOpen={Boolean(eraseTarget)}
        onClose={() => setEraseTarget(null)}
        title={`Erase ${eraseTarget?.deviceName || 'Mac'}`}
        description="Warning: This will remotely factory-wipe all data on this Mac. This action cannot be undone."
        maxWidth="sm"
      >
        <div className="space-y-4">
          <Input
            label="6-Digit Confirmation PIN"
            inputMode="numeric"
            maxLength={6}
            placeholder="e.g. 918273"
            value={erasePin}
            onChange={(e) => setErasePin(e.target.value.replace(/\D/g, '').slice(0, 6))}
          />
          <div className="flex justify-end gap-2 pt-2">
            <Button variant="secondary" onClick={() => setEraseTarget(null)}>Cancel</Button>
            <Button
              variant="danger"
              disabled={erasePin.length !== 6}
              onClick={() => {
                if (!eraseTarget) return;
                const target = eraseTarget;
                setEraseTarget(null);
                runDeviceAction(() => api.eraseMdmDevice(target.udid, erasePin));
              }}
            >
              Erase Mac Now
            </Button>
          </div>
        </div>
      </Modal>

      {/* Policy & Profile Builder Modal */}
      <Modal
        isOpen={Boolean(profileTarget)}
        onClose={() => {
          setProfileTarget(null);
          setCustomProfileFile(null);
        }}
        title={`Push Policy & Profiles — ${profileTarget?.deviceName || 'Mac'}`}
        description="Configure built-in macOS security, restrictions, Wi-Fi, or upload a custom .mobileconfig."
        maxWidth="lg"
      >
        <div className="space-y-4">
          {/* Single-row scrollable tablist */}
          <div
            role="tablist"
            aria-label="Policy profile categories"
            className="flex items-center gap-1 overflow-x-auto border-b border-[var(--border)]"
            onKeyDown={(e) => {
              if (e.key !== 'ArrowRight' && e.key !== 'ArrowLeft') return;
              const idx = policyTabs.findIndex(t => t.id === policyTab);
              const nextIdx =
                e.key === 'ArrowRight'
                  ? (idx + 1) % policyTabs.length
                  : (idx - 1 + policyTabs.length) % policyTabs.length;
              setPolicyTab(policyTabs[nextIdx].id);
            }}
          >
            {policyTabs.map(tab => {
              const TabIcon = tab.icon;
              const active = policyTab === tab.id;
              return (
                <button
                  key={tab.id}
                  id={`mdm-tab-${tab.id}`}
                  role="tab"
                  type="button"
                  aria-selected={active}
                  tabIndex={active ? 0 : -1}
                  onClick={() => setPolicyTab(tab.id)}
                  className={`relative shrink-0 h-9 px-3 text-xs font-medium inline-flex items-center gap-1.5 cursor-pointer transition-colors duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)] ${
                    active
                      ? 'text-[var(--text-primary)] after:content-[""] after:absolute after:inset-x-0 after:bottom-0 after:h-[2px] after:bg-[var(--accent)]'
                      : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                  }`}
                >
                  <TabIcon size={14} />
                  <span>{tab.label}</span>
                </button>
              );
            })}
          </div>

          {policyTab === 'security' && (
            <div role="tabpanel" aria-labelledby="mdm-tab-security" className="space-y-4">
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                <MacSwitch
                  label="macOS Firewall"
                  description="Block incoming unauthorized connections"
                  checked={enableFirewall}
                  onChange={setEnableFirewall}
                />
                <MacSwitch
                  label="Firewall Stealth Mode"
                  description="Ignore unauthenticated ICMP & port scans"
                  checked={enableStealthMode}
                  onChange={setEnableStealthMode}
                />
                <MacSwitch
                  label="Enforce Gatekeeper"
                  description="Allow App Store & identified developers"
                  checked={enforceGatekeeper}
                  onChange={setEnforceGatekeeper}
                />
                <MacSwitch
                  label="Lock Zepwire Login Item"
                  description="Prevent users from disabling background agent"
                  checked={lockAgentLoginItem}
                  onChange={setLockAgentLoginItem}
                />
              </div>
              <div className="grid grid-cols-2 gap-3">
                <Input
                  label="Min Passcode Length"
                  type="number"
                  min={0}
                  max={32}
                  value={String(minPasscodeLength)}
                  onChange={e => setMinPasscodeLength(Number(e.target.value) || 0)}
                />
                <Input
                  label="Auto-Lock Idle (minutes)"
                  type="number"
                  min={0}
                  max={120}
                  value={String(maxInactivityMinutes)}
                  onChange={e => setMaxInactivityMinutes(Number(e.target.value) || 0)}
                />
              </div>
              <div className="flex justify-end gap-2 pt-2">
                <Button variant="secondary" onClick={() => setProfileTarget(null)}>Cancel</Button>
                <Button
                  variant="primary"
                  onClick={() => {
                    if (!profileTarget) return;
                    const target = profileTarget;
                    setProfileTarget(null);
                    runDeviceAction(() =>
                      api.pushMdmSecurityPolicy(target.udid, {
                        enableFirewall,
                        enableStealthMode,
                        enforceGatekeeper,
                        minPasscodeLength,
                        maxInactivityMinutes,
                        lockAgentLoginItem,
                      })
                    );
                  }}
                >
                  Push Security Policy
                </Button>
              </div>
            </div>
          )}

          {policyTab === 'restrictions' && (
            <div role="tabpanel" aria-labelledby="mdm-tab-restrictions" className="space-y-4">
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                <MacSwitch
                  label="Allow AirDrop"
                  description="Permit local peer-to-peer file sharing"
                  checked={allowAirDrop}
                  onChange={setAllowAirDrop}
                />
                <MacSwitch
                  label="Allow iCloud Drive Sync"
                  description="Sync Desktop & Documents to iCloud"
                  checked={allowCloudDocumentSync}
                  onChange={setAllowCloudDocumentSync}
                />
                <MacSwitch
                  label="Allow Camera"
                  description="Permit built-in FaceTime & continuity cameras"
                  checked={allowCamera}
                  onChange={setAllowCamera}
                />
                <MacSwitch
                  label="Allow Safari AutoFill"
                  description="Permit credential & form autofill in Safari"
                  checked={allowSafariAutoFill}
                  onChange={setAllowSafariAutoFill}
                />
              </div>
              <Input
                label="Defer macOS Software Updates (Days, 0 = No Delay)"
                type="number"
                min={0}
                max={90}
                value={String(osUpdateDeferralDays)}
                onChange={e => setOsUpdateDeferralDays(Number(e.target.value) || 0)}
              />
              <div className="flex justify-end gap-2 pt-2">
                <Button variant="secondary" onClick={() => setProfileTarget(null)}>Cancel</Button>
                <Button
                  variant="primary"
                  onClick={() => {
                    if (!profileTarget) return;
                    const target = profileTarget;
                    setProfileTarget(null);
                    runDeviceAction(() =>
                      api.pushMdmRestrictions(target.udid, {
                        allowAirDrop,
                        allowCloudDocumentSync,
                        allowCamera,
                        allowSafariAutoFill,
                        osUpdateDeferralDays,
                      })
                    );
                  }}
                >
                  Push Restrictions
                </Button>
              </div>
            </div>
          )}

          {policyTab === 'wifi' && (
            <div role="tabpanel" aria-labelledby="mdm-tab-wifi" className="space-y-4">
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <Input
                  label="Network Name (SSID)"
                  placeholder="Corp-WiFi"
                  value={wifiSsid}
                  onChange={e => setWifiSsid(e.target.value)}
                />
                <div className="space-y-1.5">
                  <label className="block text-xs font-semibold text-[var(--text-primary)]">Security</label>
                  <CustomSelect
                    value={wifiEncryption}
                    options={[
                      { value: 'WPA2', label: 'WPA2 Personal' },
                      { value: 'WPA3', label: 'WPA3 Personal' },
                      { value: 'Any', label: 'WPA / WPA2 / WPA3' },
                      { value: 'None', label: 'Open (None)' },
                    ]}
                    onChange={setWifiEncryption}
                  />
                </div>
              </div>
              {wifiEncryption !== 'None' && (
                <Input
                  label="Wi-Fi Password"
                  type="password"
                  value={wifiPassword}
                  onChange={e => setWifiPassword(e.target.value)}
                />
              )}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                <MacSwitch label="Auto-Join" checked={wifiAutoJoin} onChange={setWifiAutoJoin} />
                <MacSwitch label="Hidden Network" checked={wifiHidden} onChange={setWifiHidden} />
              </div>
              <div className="flex justify-end gap-2 pt-2">
                <Button variant="secondary" onClick={() => setProfileTarget(null)}>Cancel</Button>
                <Button
                  variant="primary"
                  disabled={!wifiSsid.trim()}
                  onClick={() => {
                    if (!profileTarget || !wifiSsid.trim()) return;
                    const target = profileTarget;
                    setProfileTarget(null);
                    runDeviceAction(() =>
                      api.pushMdmWifi(target.udid, {
                        ssid: wifiSsid.trim(),
                        encryptionType: wifiEncryption,
                        password: wifiPassword,
                        autoJoin: wifiAutoJoin,
                        isHidden: wifiHidden,
                      })
                    );
                  }}
                >
                  Push Wi-Fi Profile
                </Button>
              </div>
            </div>
          )}

          {policyTab === 'custom' && (
            <div role="tabpanel" aria-labelledby="mdm-tab-custom" className="space-y-4">
              <div className="space-y-1.5">
                <label className="block text-xs font-medium text-[var(--text-primary)]">
                  Configuration Profile (.mobileconfig)
                </label>
                <input
                  type="file"
                  accept=".mobileconfig"
                  onChange={(e) => setCustomProfileFile(e.target.files?.[0] || null)}
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-3 py-2 text-xs text-[var(--text-primary)]"
                />
              </div>
              <div className="flex justify-end gap-2 pt-2">
                <Button
                  variant="secondary"
                  onClick={() => {
                    setProfileTarget(null);
                    setCustomProfileFile(null);
                  }}
                >
                  Cancel
                </Button>
                <Button
                  variant="primary"
                  disabled={!customProfileFile}
                  onClick={() => {
                    if (!profileTarget || !customProfileFile) return;
                    const target = profileTarget;
                    const file = customProfileFile;
                    setProfileTarget(null);
                    setCustomProfileFile(null);
                    runDeviceAction(() => api.pushMdmCustomProfile(target.udid, file));
                  }}
                >
                  Push Custom Profile
                </Button>
              </div>
            </div>
          )}
        </div>
      </Modal>

      {/* Device Inspector Drawer */}
      <Drawer
        isOpen={Boolean(historyDevice)}
        onClose={() => setHistoryDevice(null)}
        title={historyDevice?.deviceName || 'Mac Inspector'}
        subtitle={
          historyDevice
            ? `${historyDevice.serialNumber || 'Pending sync'} · macOS ${historyDevice.osVersion || '—'}`
            : undefined
        }
        size="lg"
      >
        {historyDevice && (
          <div className="space-y-5">
            {/* Device Overview */}
            <div className="p-3.5 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] grid grid-cols-2 gap-3 text-xs">
              <div>
                <div className="text-[11px] text-[var(--text-muted)]">Model</div>
                <div className="font-medium text-[var(--text-primary)] mt-0.5">
                  {historyDevice.modelName || historyDevice.model || 'Apple Mac'}
                </div>
              </div>
              <div>
                <div className="text-[11px] text-[var(--text-muted)]">Last Check-In</div>
                <div className="font-mono tabular-nums text-[var(--text-primary)] mt-0.5">
                  {formatCompactDateTime(historyDevice.lastCheckIn)}
                </div>
              </div>
              <div className="col-span-2">
                <div className="text-[11px] text-[var(--text-muted)]">Hardware UDID</div>
                <div className="flex items-center justify-between gap-2 mt-0.5">
                  <code className="text-[11px] font-mono tabular-nums text-[var(--text-primary)] truncate">
                    {historyDevice.udid}
                  </code>
                  <button
                    type="button"
                    onClick={() => handleCopy(`drawer-${historyDevice.udid}`, historyDevice.udid)}
                    className="inline-flex items-center gap-1 text-[11px] text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer shrink-0"
                  >
                    {copiedId === `drawer-${historyDevice.udid}` ? (
                      <>
                        <Check size={12} className="text-emerald-500" />
                        <span>Copied</span>
                      </>
                    ) : (
                      <>
                        <Copy size={12} />
                        <span>Copy</span>
                      </>
                    )}
                  </button>
                </div>
              </div>
            </div>

            {/* FileVault & Recovery Key */}
            <div className="p-3.5 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] space-y-2.5">
              <div className="flex items-center justify-between gap-2">
                <div className="flex items-center gap-2">
                  <span className="text-xs font-semibold text-[var(--text-primary)]">FileVault &amp; Encryption</span>
                  <Badge variant={historyDevice.fileVaultEnabled ? 'success' : 'neutral'} size="sm" dot>
                    {historyDevice.fileVaultEnabled ? 'Enabled' : 'Unknown'}
                  </Badge>
                </div>
                <Button
                  size="sm"
                  variant="secondary"
                  icon={KeyRound}
                  onClick={() => runDeviceAction(() => api.pushMdmFileVault(historyDevice.udid))}
                >
                  Enforce FileVault
                </Button>
              </div>
              <div className="flex items-center justify-between gap-2 p-2.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)]">
                <code className="text-[11px] font-mono tabular-nums text-[var(--text-primary)] select-all truncate">
                  {historyDevice.fileVaultRecoveryKey || 'Not escrowed yet (click Enforce FileVault + Sync)'}
                </code>
                {historyDevice.fileVaultRecoveryKey && (
                  <button
                    type="button"
                    onClick={() => handleCopy('fv-key', historyDevice.fileVaultRecoveryKey!)}
                    className="inline-flex items-center gap-1 text-[11px] text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer shrink-0"
                  >
                    {copiedId === 'fv-key' ? <Check size={12} className="text-emerald-500" /> : <Copy size={12} />}
                  </button>
                )}
              </div>
            </div>

            {/* Installed Profiles Section */}
            <div className="p-3.5 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] space-y-2.5">
              <div className="flex items-center justify-between">
                <span className="text-xs font-semibold text-[var(--text-primary)]">Installed Profiles</span>
                <Button
                  size="sm"
                  variant="secondary"
                  icon={RefreshCw}
                  onClick={() => runDeviceAction(() => api.refreshMdmProfiles(historyDevice.udid))}
                >
                  Refresh List
                </Button>
              </div>
              {(() => {
                let profiles: any[] = [];
                try {
                  profiles = historyDevice.installedProfilesJson ? JSON.parse(historyDevice.installedProfilesJson) : [];
                } catch {
                  profiles = [];
                }
                if (profiles.length === 0) {
                  return (
                    <div className="text-[11px] text-[var(--text-muted)]">
                      No profile inventory synced yet. Click Refresh List.
                    </div>
                  );
                }
                return (
                  <div className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-lg overflow-hidden bg-[var(--bg-surface)]">
                    {profiles.map((p: any, idx: number) => (
                      <div key={p.identifier || idx} className="p-2.5 flex items-center justify-between gap-2">
                        <div className="min-w-0">
                          <div className="text-xs font-medium text-[var(--text-primary)] truncate">
                            {p.displayName || p.identifier}
                          </div>
                          <div className="text-[10px] font-mono text-[var(--text-muted)] truncate">{p.identifier}</div>
                        </div>
                        {p.identifier && p.identifier !== 'com.zepwire.mdm.profile' && (
                          <Button
                            size="sm"
                            variant="ghost"
                            onClick={() => runDeviceAction(() => api.removeMdmProfile(historyDevice.udid, p.identifier))}
                          >
                            Remove
                          </Button>
                        )}
                      </div>
                    ))}
                  </div>
                );
              })()}
            </div>

            {/* macOS Software Updates Section */}
            <div className="p-3.5 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] space-y-2.5">
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs font-semibold text-[var(--text-primary)]">macOS Software Updates</span>
                <div className="flex items-center gap-1.5">
                  <Button
                    size="sm"
                    variant="secondary"
                    icon={RefreshCw}
                    onClick={() => runDeviceAction(() => api.checkMdmUpdates(historyDevice.udid))}
                  >
                    Check Updates
                  </Button>
                  <Button
                    size="sm"
                    variant="primary"
                    icon={ArrowUpCircle}
                    onClick={() => runDeviceAction(() => api.installMdmUpdates(historyDevice.udid))}
                  >
                    Update All
                  </Button>
                </div>
              </div>
              {(() => {
                let updates: any[] = [];
                try {
                  updates = historyDevice.availableUpdatesJson ? JSON.parse(historyDevice.availableUpdatesJson) : [];
                } catch {
                  updates = [];
                }
                if (updates.length === 0) {
                  return (
                    <div className="text-[11px] text-[var(--text-muted)]">
                      No pending updates reported (click Check Updates to scan).
                    </div>
                  );
                }
                return (
                  <div className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-lg overflow-hidden bg-[var(--bg-surface)]">
                    {updates.map((u: any, idx: number) => (
                      <div key={u.productKey || idx} className="p-2.5 flex items-center justify-between gap-2">
                        <div className="min-w-0">
                          <div className="text-xs font-medium text-[var(--text-primary)] truncate">
                            {u.humanReadableName || `macOS ${u.version}`}
                          </div>
                          <div className="text-[10px] font-mono tabular-nums text-[var(--text-muted)]">
                            {u.version} ({u.build}) · {u.productKey}
                          </div>
                        </div>
                        <Button
                          size="sm"
                          variant="secondary"
                          onClick={() => runDeviceAction(() => api.installMdmUpdates(historyDevice.udid, u.productKey))}
                        >
                          Install
                        </Button>
                      </div>
                    ))}
                  </div>
                );
              })()}
            </div>

            {/* Command Queue & History */}
            <div className="space-y-2">
              <div className="flex items-center justify-between">
                <h4 className="text-xs font-semibold text-[var(--text-primary)]">Command Queue &amp; History</h4>
                <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                  {commands.length} {commands.length === 1 ? 'command' : 'commands'}
                </span>
              </div>
              {isLoadingCommands ? (
                <p className="text-xs text-[var(--text-muted)]">Loading commands…</p>
              ) : commands.length === 0 ? (
                <p className="text-xs text-[var(--text-muted)]">No MDM commands sent to this device yet.</p>
              ) : (
                <div className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-xl overflow-hidden">
                  {commands.map(cmd => (
                    <div key={cmd.id} className="p-3 bg-[var(--bg-surface)] flex items-start justify-between gap-3">
                      <div className="min-w-0">
                        <div className="text-xs font-medium text-[var(--text-primary)] flex items-center gap-1.5">
                          <ChevronRight size={12} className="text-[var(--text-muted)] shrink-0" />
                          <span className="truncate">{cmd.displayLabel}</span>
                        </div>
                        <div className="text-[11px] font-mono tabular-nums text-[var(--text-muted)] mt-0.5 pl-4">
                          {cmd.requestType} · {formatCompactDateTime(cmd.createdAt)}
                        </div>
                        {cmd.errorMessage && (
                          <div className="text-[11px] text-rose-500 mt-1 pl-4">{cmd.errorMessage}</div>
                        )}
                      </div>
                      <Badge
                        size="sm"
                        dot
                        variant={
                          cmd.status === 'Acknowledged'
                            ? 'success'
                            : cmd.status === 'Error'
                              ? 'danger'
                              : 'warning'
                        }
                      >
                        {cmd.status}
                      </Badge>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>
        )}
      </Drawer>
    </div>
  );
}
