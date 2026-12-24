/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable react-hooks/immutability */
/* eslint-disable @typescript-eslint/no-unused-vars */

import { PageSkeleton, getSavedSubTab, saveSubTab } from './PageSkeleton';
import { useState, useEffect, useRef } from 'react';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';
import { Button, Badge, Input, Modal, Card, cn } from './ui';
import {
  Save, Server, Shield, Mail, Globe, Users, RefreshCw, AlertCircle, Sliders, Ban,
  Plus, KeyRound, Copy, CheckCheck, UserCheck, Crown, ShieldAlert, Trash2, Lock, X,
  Download, Package, Search, Activity, CheckCircle2, LockKeyhole, Radio, Eye, EyeOff, HardDrive, Upload, AlertTriangle, Clipboard, Check
} from 'lucide-react';

export type ServerConfigSubTab = 'overview' | 'security' | 'admins' | 'smtp' | 'storage' | 'packages';

export default function ServerConfigView({
  initialSubTab = 'overview'
}: {
  initialSubTab?: ServerConfigSubTab;
}) {
  const [activeSubTab, setActiveSubTab] = useState<ServerConfigSubTab>(() => {
    const saved = getSavedSubTab('server-config') as ServerConfigSubTab | undefined;
    return saved || initialSubTab;
  });

  useEffect(() => {
    saveSubTab('server-config', activeSubTab);
  }, [activeSubTab]);
  const [config, setConfig] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [testingSmtp, setTestingSmtp] = useState(false);
  const [showSmtpPassword, setShowSmtpPassword] = useState(false);
  const [showStorageSecretKey, setShowStorageSecretKey] = useState(false);
  const [message, setMessage] = useState<{ text: string; type: 'success' | 'error' } | null>(null);

  // Lists state
  const [newBannedIp, setNewBannedIp] = useState('');
  const [newProxy, setNewProxy] = useState('');
  const [newCors, setNewCors] = useState('');

  // Server Stats
  const [serverStats, setServerStats] = useState<{
    devicesOnline: number;
    devicesOutdated: number;
    devicesTotal: number;
    activeUsers: number;
  } | null>(null);
  const [statsLoading, setStatsLoading] = useState(false);
  const [updatingOutdated, setUpdatingOutdated] = useState(false);

  // Isolated Server Admins
  const [serverAdmins, setServerAdmins] = useState<any[]>([]);
  const [adminsLoading, setAdminsLoading] = useState(false);
  const [adminSearchQuery, setAdminSearchQuery] = useState('');
  const [currentUserId, setCurrentUserId] = useState('');
  const [isRootAdmin, setIsRootAdmin] = useState(false);

  // Add Server Admin Modal
  const [isAddModalOpen, setIsAddModalOpen] = useState(false);
  const [newAdminEmail, setNewAdminEmail] = useState('');
  const [newAdminName, setNewAdminName] = useState('');
  const [isSubmittingAdmin, setIsSubmittingAdmin] = useState(false);
  const [createdOtpResult, setCreatedOtpResult] = useState<{
    email: string;
    name?: string;
    temporaryPassword: string;
    expiresAt: string;
  } | null>(null);
  const [copiedOtp, setCopiedOtp] = useState(false);
  const [actionLoadingId, setActionLoadingId] = useState<string | null>(null);

  // Revoke Admin Confirmation Modal
  const [revokeTarget, setRevokeTarget] = useState<{ id: string; email: string } | null>(null);

  // Attended Support Binaries (custom signed Windows EXEs)
  const [uploadingArch, setUploadingArch] = useState<'x64' | 'x86' | null>(null);
  const [binaryMessage, setBinaryMessage] = useState<{ text: string; type: 'success' | 'error' } | null>(null);
  const [copiedBinaryId, setCopiedBinaryId] = useState<string | null>(null);
  const x64BinaryRef = useRef<HTMLInputElement>(null);
  const x86BinaryRef = useRef<HTMLInputElement>(null);
  const activeOrgIdForBinary = localStorage.getItem('activeOrgId') || '';
  const winX64BinaryUri = `${window.location.origin}/api/custom-binaries/win-x64/desktop/${activeOrgIdForBinary}`;
  const winX86BinaryUri = `${window.location.origin}/api/custom-binaries/win-x86/desktop/${activeOrgIdForBinary}`;

  const handleBinaryUpload = async (arch: 'x64' | 'x86', e: React.ChangeEvent<HTMLInputElement>) => {
    if (!e.target.files || !e.target.files[0]) return;
    const file = e.target.files[0];
    setUploadingArch(arch);
    setBinaryMessage(null);
    try {
      await api.uploadCustomBinary(arch, file);
      setBinaryMessage({ text: `Custom binary for ${arch} uploaded successfully.`, type: 'success' });
    } catch (err: any) {
      setBinaryMessage({ text: err.message || `Failed to upload ${arch} binary.`, type: 'error' });
    } finally {
      setUploadingArch(null);
      if (e.target) e.target.value = '';
    }
  };

  const handleCopyBinaryUri = async (text: string, id: string) => {
    try {
      await navigator.clipboard.writeText(text);
      setCopiedBinaryId(id);
      setTimeout(() => setCopiedBinaryId(null), 2000);
    } catch {
      // Clipboard API may be blocked in non-HTTPS contexts.
    }
  };

  useEffect(() => {
    loadConfig();
    loadServerStats();
    loadServerAdmins();
    api
      .getMe()
      .then(me => {
        setCurrentUserId(me.id || '');
        setIsRootAdmin(!!me.isRootServerAdmin);
      })
      .catch(() => {});
  }, []);

  const showMsg = (text: string, type: 'success' | 'error') => {
    setMessage({ text, type });
    setTimeout(() => setMessage(null), 4000);
  };

  const loadServerStats = async () => {
    setStatsLoading(true);
    try {
      const stats = await api.getServerStats();
      setServerStats(stats);
    } catch {
      // Non-fatal
    } finally {
      setStatsLoading(false);
    }
  };

  const handleUpdateAllOutdated = async () => {
    setUpdatingOutdated(true);
    try {
      await api.updateAllOutdatedDevices();
      showMsg('Update request sent to all outdated devices.', 'success');
      setTimeout(loadServerStats, 2000);
    } catch (err: any) {
      showMsg(err.message || 'Failed to trigger updates.', 'error');
    } finally {
      setUpdatingOutdated(false);
    }
  };

  const loadServerAdmins = async () => {
    setAdminsLoading(true);
    try {
      const admins = await api.getServerAdmins();
      setServerAdmins(admins);
    } catch {
      // Non-fatal
    } finally {
      setAdminsLoading(false);
    }
  };

  const handleCreateAdmin = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!isRootAdmin) {
      showMsg('Only the Root Server Administrator can invite Server Administrators.', 'error');
      return;
    }
    if (!newAdminEmail.trim()) {
      showMsg('Admin email is required.', 'error');
      return;
    }
    setIsSubmittingAdmin(true);
    try {
      const res = await api.createServerAdmin(newAdminEmail.trim(), newAdminName.trim());
      setCreatedOtpResult(res);
      setNewAdminEmail('');
      setNewAdminName('');
      loadServerAdmins();
      showMsg('Server administrator invited successfully. 1-Time Password generated.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to invite server administrator.', 'error');
    } finally {
      setIsSubmittingAdmin(false);
    }
  };

  const handleRegenerateOtp = async (userId: string) => {
    setActionLoadingId(userId);
    try {
      const res = await api.regenerateAdminOtp(userId);
      setCreatedOtpResult({
        email: serverAdmins.find(a => a.id === userId)?.email || '',
        temporaryPassword: res.temporaryPassword,
        expiresAt: res.expiresAt,
      });
      setIsAddModalOpen(true);
      loadServerAdmins();
      showMsg('New 1-Time Password generated successfully.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to regenerate OTP.', 'error');
    } finally {
      setActionLoadingId(null);
    }
  };

  const handleApproveAdmin = async (userId: string) => {
    setActionLoadingId(userId);
    try {
      await api.approveServerAdmin(userId);
      showMsg('Server Administrator approved successfully.', 'success');
      loadServerAdmins();
    } catch (err: any) {
      showMsg(err.message || 'Failed to approve server admin.', 'error');
    } finally {
      setActionLoadingId(null);
    }
  };

  const confirmRevokeAdmin = async () => {
    if (!revokeTarget) return;
    const { id, email } = revokeTarget;
    setActionLoadingId(id);
    try {
      await api.deleteServerAdmin(id);
      showMsg(`Revoked Server Administrator ${email}.`, 'success');
      setRevokeTarget(null);
      loadServerAdmins();
    } catch (err: any) {
      showMsg(err.message || 'Failed to revoke server admin.', 'error');
    } finally {
      setActionLoadingId(null);
    }
  };

  const loadConfig = async () => {
    setLoading(true);
    try {
      const data = await api.getServerConfig();
      // Server serializes Theme enum as a number (0=Dark, 1=Light, 2=System);
      // the dropdown uses string values, so map on load.
      const themeNames = ['Dark', 'Light', 'System'];
      if (typeof data.theme === 'number') {
        data.theme = themeNames[data.theme] ?? 'Dark';
      }
      setConfig(data);
    } catch (err) {
      console.error(err);
    }
    setLoading(false);
  };

  const handleChange = (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    const { name, value, type } = e.target;
    setConfig((prev: any) => ({
      ...prev,
      [name]: type === 'checkbox' ? (e.target as HTMLInputElement).checked : value,
    }));
  };

  const toggleBooleanConfig = (key: string) => {
    setConfig((prev: any) => ({
      ...prev,
      [key]: !prev?.[key],
    }));
  };

  // Server binds Theme enum from numbers only; map the dropdown string back.
  const toServerPayload = () => {
    const themeValues: Record<string, number> = { Dark: 0, Light: 1, System: 2 };
    return { ...config, theme: themeValues[config.theme] ?? config.theme };
  };

  const handleSubmit = async (e?: React.FormEvent) => {
    if (e) e.preventDefault();
    setSaving(true);
    setMessage(null);
    try {
      await api.saveServerConfig(toServerPayload());
      showMsg('Server configuration saved successfully.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to save configuration.', 'error');
    }
    setSaving(false);
  };

  const handleTestSmtp = async () => {
    setTestingSmtp(true);
    try {
      await api.testSmtpSettings(toServerPayload());
      showMsg('SMTP connection test succeeded! Test email sent.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'SMTP connection test failed.', 'error');
    } finally {
      setTestingSmtp(false);
    }
  };

  const addToList = (field: string, value: string, setter: any) => {
    if (!value.trim()) return;
    const item = value.trim();
    if (config[field]?.includes(item)) {
      showMsg('Item is already in this list.', 'error');
      return;
    }
    setConfig((prev: any) => ({ ...prev, [field]: [...(prev[field] || []), item] }));
    setter('');
  };

  const removeFromList = (field: string, index: number) => {
    setConfig((prev: any) => {
      const arr = [...(prev[field] || [])];
      arr.splice(index, 1);
      return { ...prev, [field]: arr };
    });
  };

  const filteredAdmins = serverAdmins.filter(u => {
    const q = adminSearchQuery.toLowerCase();
    if (!q) return true;
    return (
      (u.userName || '').toLowerCase().includes(q) ||
      (u.email || '').toLowerCase().includes(q)
    );
  });

  const pendingApprovalsCount = serverAdmins.filter(
    a => !a.isServerAdminApproved && a.hasAttemptedFirstLogin
  ).length;

  const networkRulesCount =
    (config?.bannedDevices?.length || 0) +
    (config?.knownProxies?.length || 0) +
    (config?.trustedCorsOrigins?.length || 0);

  if (loading) {
    return <PageSkeleton tab="server-config" subTab={activeSubTab} />;
  }
  if (!config) return null;

  return (
 <div className="w-full space-y-4 pb-16 font-sans">
      {/* Live Telemetry Summary Strip (Always visible at top for instant situational awareness) */}
 <Card className="p-4 sm:p-5">
 <div className="flex flex-wrap items-center justify-between gap-3 pb-3 mb-3.5 border-b border-[var(--border)]">
 <div className="flex items-center gap-2">
 <Activity size={16} className="text-[var(--accent)]" />
 <h3 className="font-medium text-xs sm:text-sm tracking-tight text-[var(--text-primary)]">
              Server Overview &amp; Live Fleet Telemetry
            </h3>
          </div>
 <div className="flex items-center gap-2.5 shrink-0">
            <Button
              type="button"
              variant="outline"
              size="sm"
              icon={RefreshCw}
              loading={statsLoading || adminsLoading}
              onClick={() => {
                loadConfig();
                loadServerStats();
                loadServerAdmins();
              }}
              title="Reload configuration from server"
            >
 <span className="hidden sm:inline">Reload</span>
            </Button>

            <Button
              type="button"
              variant="primary"
              size="sm"
              icon={Save}
              loading={saving}
              data-testid="server-config-save-btn"
              onClick={() => handleSubmit()}
            >
              <span>{saving ? 'Saving Changes...' : 'Save Configuration'}</span>
            </Button>
          </div>
        </div>

 <div className="grid grid-cols-2 lg:grid-cols-4 gap-3.5">
          {[
            {
              label: 'Devices Online',
              value: serverStats?.devicesOnline ?? '—',
              color: 'text-emerald-500 dark:text-emerald-400',
              sub: 'Connected to hub',
            },
            {
              label: 'Devices Total',
              value: serverStats?.devicesTotal ?? '—',
              color: 'text-[var(--accent)]',
              sub: 'Registered endpoints',
            },
            {
              label: 'Active Users',
              value: serverStats?.activeUsers ?? '—',
              color: 'text-indigo-500 ',
              sub: 'Authenticated sessions',
            },
            {
              label: 'Outdated Devices',
              value: serverStats?.devicesOutdated ?? '—',
              color: 'text-amber-500 dark:text-amber-400',
              sub: 'Pending agent update',
              action: true,
            },
          ].map(stat => (
            <div
              key={stat.label}
 className="rounded-xl p-3.5 border border-[var(--border)] bg-[var(--bg-app)] flex flex-col justify-between gap-1.5"
            >
 <div className="flex items-start justify-between gap-2">
                <div>
 <span className="text-xs font-medium block text-[var(--text-muted)]">
                    {stat.label}
                  </span>
 <span className={`text-xl sm:text-2xl font-semibold font-mono tabular-nums mt-0.5 block ${stat.color}`}>
                    {stat.value}
                  </span>
                </div>
                {stat.action && (serverStats?.devicesOutdated ?? 0) > 0 && (
                  <Button
                    type="button"
                    variant="danger"
                    size="sm"
                    loading={updatingOutdated}
                    onClick={handleUpdateAllOutdated}
 className="text-xs h-6 px-2 shrink-0"
                  >
                    Update All
                  </Button>
                )}
              </div>
 <span className="text-xs text-[var(--text-muted)]">
                {stat.sub}
              </span>
            </div>
          ))}
        </div>
      </Card>

      {/* Sub-Navigation Tab Bar */}
      <div
 className="flex flex-wrap items-center gap-2 border-b border-[var(--border)] pb-3"
        role="tablist"
        aria-label="Server Configuration sections"
      >
        <button
          type="button"
          role="tab"
          aria-selected={activeSubTab === 'overview'}
          data-testid="server-config-subtab-overview"
          onClick={() => setActiveSubTab('overview')}
          className={cn(
            'px-3.5 py-2 rounded-xl text-xs font-medium flex items-center gap-2 transition-colors cursor-pointer',
            activeSubTab === 'overview'
              ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
              : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          )}
        >
          <Sliders size={14} />
          <span>General &amp; Multi-Tenancy</span>
        </button>

        <button
          type="button"
          role="tab"
          aria-selected={activeSubTab === 'security'}
          data-testid="server-config-subtab-security"
          onClick={() => setActiveSubTab('security')}
          className={cn(
            'px-3.5 py-2 rounded-xl text-xs font-medium flex items-center gap-2 transition-colors cursor-pointer',
            activeSubTab === 'security'
              ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
              : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          )}
        >
          <Shield size={14} />
          <span>Security &amp; Network Access</span>
          {networkRulesCount > 0 && (
            <Badge variant={activeSubTab === 'security' ? 'neutral' : 'accent'} size="sm">
              {networkRulesCount}
            </Badge>
          )}
        </button>

        <button
          type="button"
          role="tab"
          aria-selected={activeSubTab === 'admins'}
          data-testid="server-config-subtab-admins"
          onClick={() => setActiveSubTab('admins')}
          className={cn(
            'px-3.5 py-2 rounded-xl text-xs font-medium flex items-center gap-2 transition-colors cursor-pointer',
            activeSubTab === 'admins'
              ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
              : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          )}
        >
          <Users size={14} />
          <span>Server Administrators</span>
          <Badge
            variant={pendingApprovalsCount > 0 ? 'warning' : 'neutral'}
            dot={pendingApprovalsCount > 0}
            dotPulse={pendingApprovalsCount > 0}
            size="sm"
          >
            {serverAdmins.length}
          </Badge>
        </button>

        <button
          type="button"
          role="tab"
          aria-selected={activeSubTab === 'smtp'}
          data-testid="server-config-subtab-smtp"
          onClick={() => setActiveSubTab('smtp')}
          className={cn(
            'px-3.5 py-2 rounded-xl text-xs font-medium flex items-center gap-2 transition-colors cursor-pointer',
            activeSubTab === 'smtp'
              ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
              : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          )}
        >
          <Mail size={14} />
          <span>SMTP Email Relay</span>
        </button>

        <button
          type="button"
          role="tab"
          aria-selected={activeSubTab === 'storage'}
          data-testid="server-config-subtab-storage"
          onClick={() => setActiveSubTab('storage')}
          className={cn(
            'px-3.5 py-2 rounded-xl text-xs font-medium flex items-center gap-2 transition-colors cursor-pointer',
            activeSubTab === 'storage'
              ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
              : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          )}
        >
          <HardDrive size={14} />
          <span>Object Storage</span>
        </button>

        <button
          type="button"
          role="tab"
          aria-selected={activeSubTab === 'packages'}
          data-testid="server-config-subtab-packages"
          onClick={() => setActiveSubTab('packages')}
          className={cn(
            'px-3.5 py-2 rounded-xl text-xs font-medium flex items-center gap-2 transition-colors cursor-pointer',
            activeSubTab === 'packages'
              ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
              : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          )}
        >
          <Package size={14} />
          <span>Agent Distribution Packages</span>
        </button>
      </div>

      {/* Feedback Banner */}
      {message && (
        <div
 className={`p-4 rounded-xl text-sm transition-colors border flex items-center justify-between ${
            message.type === 'success'
              ? 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 border-emerald-500/20'
              : 'bg-rose-500/10 text-rose-600 dark:text-rose-400 border-rose-500/20'
          }`}
        >
          <span>{message.text}</span>
          <button
            type="button"
            onClick={() => setMessage(null)}
 className="text-xs opacity-70 hover:opacity-100 cursor-pointer"
          >
            <X size={14} />
          </button>
        </div>
      )}

      {/* ────────────────────────────────────────────────────────────────────────
          SUB-TAB 1: GENERAL & MULTI-TENANCY
         ──────────────────────────────────────────────────────────────────────── */}
      {activeSubTab === 'overview' && (
 <div className="grid grid-cols-1 lg:grid-cols-2 gap-6 items-stretch">
          {/* Card A: General Server Settings */}
          <Card
            title="General Server Settings"
            subtitle="Configure retention lifecycle, concurrent agent update throttling, and default portal appearance."
            icon={Sliders}
          >
 <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 text-xs">
              <Input
                type="number"
                name="dataRetentionInDays"
                label="DATA RETENTION (DAYS)"
                labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
                helperText="Audit logs & historical script results cleanup window"
                helperClassName="text-xs text-[var(--text-muted)]"
                value={config.dataRetentionInDays}
                onChange={handleChange}
 className="font-mono tabular-nums"
              />

              <Input
                type="number"
                name="maxConcurrentUpdates"
                label="MAX CONCURRENT UPDATES"
                labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
                helperText="Simultaneous OTA agent binary streams"
                helperClassName="text-xs text-[var(--text-muted)]"
                value={config.maxConcurrentUpdates}
                onChange={handleChange}
 className="font-mono tabular-nums"
              />

              <Input
                type="number"
                name="maxOrganizationCount"
                label="MAX ORG COUNT"
                labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
                helperText="Maximum tenant workspaces allowed per MSP account"
                helperClassName="text-xs text-[var(--text-muted)]"
                value={config.maxOrganizationCount}
                onChange={handleChange}
 className="font-mono tabular-nums"
              />

              <div>
 <label className="block text-xs font-medium mb-1.5 text-[var(--text-muted)]">
                  SYSTEM THEME
                </label>
                <CustomSelect
                  value={config.theme}
                  options={[
                    { value: 'Light', label: 'Light' },
                    { value: 'Dark', label: 'Dark' },
                    { value: 'System', label: 'System' },
                  ]}
                  onChange={val => setConfig({ ...config, theme: val })}
                />
 <span className="text-xs mt-1 block text-[var(--text-muted)]">
                  Default fallback theme for new technician sessions
                </span>
              </div>
            </div>
          </Card>

          {/* Card B: Multi-Tenancy & Broadcast Announcement */}
          <Card
            title="Multi-Tenancy & Portal Broadcast"
            subtitle="Control MSP Partner Portal registration and global technician announcements."
            icon={Radio}
          >
 <div className="space-y-5">
              {/* MSP Multi-Tenancy Feature Flag */}
 <label className="flex items-start gap-3.5 cursor-pointer select-none p-4 rounded-xl bg-[var(--accent)]/5 border border-[var(--accent)]/20 hover:bg-[var(--accent)]/10 transition-colors">
                <input
                  type="checkbox"
                  name="enableMspFeatures"
                  checked={config.enableMspFeatures ?? true}
                  onChange={handleChange}
 className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] w-4 h-4 mt-0.5 cursor-pointer"
                />
 <div className="flex-1 text-xs">
 <div className="flex items-center gap-2 flex-wrap">
 <span className="font-medium text-[var(--text-primary)]">
                      Enable MSP Multi-Tenancy &amp; Partner Portal
                    </span>
                    <Badge variant="accent" size="sm">
                      MVP TOGGLE
                    </Badge>
                  </div>
 <p className="text-[11px] mt-1 leading-relaxed text-[var(--text-muted)]">
                    When enabled, the public sign-in page displays the MSP Partner Portal tab and multi-workspace registration. When disabled, public registration is locked strictly to single-tenant corporate accounts (existing MSP accounts continue operating safely).
                  </p>
                </div>
              </label>

              {/* Public Registration Feature Flag */}
 <label className="flex items-start gap-3.5 cursor-pointer select-none p-4 rounded-xl bg-[var(--accent)]/5 border border-[var(--accent)]/20 hover:bg-[var(--accent)]/10 transition-colors">
                <input
                  type="checkbox"
                  name="allowPublicRegistration"
                  checked={config.allowPublicRegistration ?? false}
                  onChange={handleChange}
 className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] w-4 h-4 mt-0.5 cursor-pointer"
                />
 <div className="flex-1 text-xs">
 <div className="flex items-center gap-2 flex-wrap">
 <span className="font-medium text-[var(--text-primary)]">
                      Allow Public Registration
                    </span>
                  </div>
 <p className="text-[11px] mt-1 leading-relaxed text-[var(--text-muted)]">
                    When enabled, anyone can create an operator account from the public sign-in page. When disabled, only the first (initial setup) account can self-register; all other accounts must be created by an administrator. Self-registration never creates a Server Admin.
                  </p>
                </div>
              </label>

              {/* Message of the Day (Announcement) */}
              <div>
 <div className="flex items-center justify-between mb-1.5">
 <label className="flex items-center gap-1.5 text-[11px] font-medium text-[var(--text-muted)]">
 <Radio size={12} className="text-[var(--accent)]" />
                    <span>MESSAGE OF THE DAY (ANNOUNCEMENT)</span>
                  </label>
                  {config.messageOfTheDay && (
                    <button
                      type="button"
                      onClick={() => setConfig({ ...config, messageOfTheDay: '' })}
 className="text-xs text-rose-500 hover:underline cursor-pointer"
                    >
                      Clear Banner
                    </button>
                  )}
                </div>
                <Input
                  type="text"
                  name="messageOfTheDay"
                  value={config.messageOfTheDay || ''}
                  onChange={handleChange}
                  placeholder="Broadcast message to technicians across all workspaces..."
                />
 <p className="text-xs mt-1.5 text-[var(--text-muted)]">
                  Displayed as a top banner across the portal for all authenticated users when non-empty.
                </p>
              </div>
            </div>
          </Card>
        </div>
      )}

      {/* ────────────────────────────────────────────────────────────────────────
          SUB-TAB 2: SECURITY & NETWORK ACCESS
         ──────────────────────────────────────────────────────────────────────── */}
      {activeSubTab === 'security' && (
 <div className="space-y-6">
          {/* Section 1: Global Security & Transport Policies */}
          <Card
            title="Global Security & Transport Policies"
            subtitle="Enforce server-wide authentication requirements, TLS transport hardening, and diagnostic event logging."
            icon={Shield}
          >
 <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4 text-xs">
              {[
                {
                  name: 'require2FA',
                  label: 'Require 2FA (Global)',
                  desc: 'Mandate multi-factor authentication for all portal accounts across all organizations.',
                },
                {
                  name: 'forceClientHttps',
                  label: 'Force Client HTTPS',
                  desc: 'Require encrypted TLS/WSS connections for all deployed endpoint agents.',
                },
                {
                  name: 'redirectToHttps',
                  label: 'Redirect to HTTPS',
                  desc: 'Automatically redirect incoming plaintext HTTP web traffic to secure HTTPS.',
                },
                {
                  name: 'useHsts',
                  label: 'Use HSTS (Strict SSL)',
                  desc: 'Send HTTP Strict-Transport-Security headers to enforce browser TLS pinning.',
                },
                {
                  name: 'enableWindowsEventLog',
                  label: 'Enable Windows Event Log',
                  desc: 'Write critical server events to the host Windows Application Event Log.',
                },
                {
                  name: 'useHttpLogging',
                  label: 'Use HTTP Logging',
                  desc: 'Record detailed HTTP request/response diagnostics in server logs.',
                },
              ].map(policy => (
                <label
                  key={policy.name}
                  className={cn(
                    'flex items-start gap-3 p-3.5 rounded-xl border cursor-pointer select-none transition-colors',
                    config[policy.name]
                      ? 'bg-[var(--accent)]/5 border-[var(--accent)]/30'
                      : 'bg-[var(--bg-app)] border-[var(--border)] hover:border-[var(--border-hover,var(--border))]'
                  )}
                >
                  <input
                    type="checkbox"
                    name={policy.name}
                    checked={config[policy.name] || false}
                    onChange={handleChange}
 className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] w-4 h-4 mt-0.5 cursor-pointer shrink-0"
                  />
                  <div>
 <span className="font-medium block text-[var(--text-primary)]">
                      {policy.label}
                    </span>
 <span className="text-[11px] mt-0.5 block leading-relaxed text-[var(--text-muted)]">
                      {policy.desc}
                    </span>
                  </div>
                </label>
              ))}
            </div>
          </Card>

          {/* Section 2: Network & Security Lists (3-Column Grid) */}
          <Card
            title="Network & Security Lists (Server-Wide)"
            subtitle="Manage IP blocklists, trusted reverse proxy gateways, and cross-origin resource sharing (CORS) policies."
            icon={Globe}
          >
 <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
              {/* List 1: Global Banned IPs */}
 <div className="rounded-xl p-4 border border-[var(--border)] bg-[var(--bg-app)] flex flex-col justify-between space-y-3">
 <div className="space-y-3">
 <div className="flex items-center justify-between">
 <label className="text-[11px] font-medium text-[var(--text-muted)]">
                      GLOBAL BANNED IPS &amp; SUBNETS (CIDR)
                    </label>
                    <Badge variant="danger">{config.bannedDevices?.length || 0}</Badge>
                  </div>

 <div className="flex gap-2">
                    <Input
                      type="text"
                      value={newBannedIp}
                      onChange={e => setNewBannedIp(e.target.value)}
                      onKeyDown={e => {
                        if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
                          e.preventDefault();
                          addToList('bannedDevices', newBannedIp, setNewBannedIp);
                        }
                      }}
                      placeholder="e.g. 198.51.100.24 or 203.0.113.0/24"
 className="font-mono tabular-nums min-w-0"
                      containerClassName="flex-1 min-w-0"
                    />
                    <Button
                      type="button"
                      variant="danger"
                      size="sm"
                      icon={Ban}
                      onClick={() => addToList('bannedDevices', newBannedIp, setNewBannedIp)}
 className="shrink-0 whitespace-nowrap"
                    >
                      Ban IP
                    </Button>
                  </div>

                  {config.bannedDevices && config.bannedDevices.length > 0 ? (
 <ul className="border border-[var(--border)] bg-[var(--bg-surface)] rounded-xl divide-y divide-[var(--border)] max-h-44 overflow-y-auto text-xs">
                      {config.bannedDevices.map((d: string, i: number) => (
                        <li
                          key={i}
 className="flex justify-between items-center px-3 py-2 font-mono tabular-nums hover:bg-[var(--bg-hover)] transition-colors"
                        >
 <span className="text-rose-500 dark:text-rose-400 font-semibold truncate">{d}</span>
                          <button
                            type="button"
                            onClick={() => removeFromList('bannedDevices', i)}
 className="text-[var(--text-muted)] hover:text-rose-500 font-semibold hover:underline cursor-pointer ml-2 shrink-0"
                          >
                            Unban
                          </button>
                        </li>
                      ))}
                    </ul>
                  ) : (
 <p className="text-[11px] italic py-4 text-center text-[var(--text-muted)]">
                      No global IP addresses banned.
                    </p>
                  )}
                </div>
              </div>

              {/* List 2: Known Reverse Proxies */}
 <div className="rounded-xl p-4 border border-[var(--border)] bg-[var(--bg-app)] flex flex-col justify-between space-y-3">
 <div className="space-y-3">
                  <div className="flex items-center justify-between">
                    <label className="text-[11px] font-medium text-[var(--text-muted)]">
                      Known reverse proxies (Cloudflare, Nginx)
                    </label>
                    <Badge variant="accent">{config.knownProxies?.length || 0}</Badge>
                  </div>

                  <div className="flex gap-2">
                    <Input
                      type="text"
                      value={newProxy}
                      onChange={e => setNewProxy(e.target.value)}
                      onKeyDown={e => {
                        if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
                          e.preventDefault();
                          addToList('knownProxies', newProxy, setNewProxy);
                        }
                      }}
                      placeholder="e.g. 10.0.0.1 or 172.16.0.0/12"
 className="font-mono tabular-nums min-w-0"
                      containerClassName="flex-1 min-w-0"
                    />
                    <Button
                      type="button"
                      variant="primary"
                      size="sm"
                      onClick={() => addToList('knownProxies', newProxy, setNewProxy)}
 className="shrink-0 whitespace-nowrap"
                    >
                      Add
                    </Button>
                  </div>

                  {config.knownProxies && config.knownProxies.length > 0 ? (
 <ul className="border border-[var(--border)] bg-[var(--bg-surface)] rounded-xl divide-y divide-[var(--border)] max-h-44 overflow-y-auto text-xs">
                      {config.knownProxies.map((p: string, i: number) => (
                        <li
                          key={i}
 className="flex justify-between items-center px-3 py-2 font-mono tabular-nums hover:bg-[var(--bg-hover)] transition-colors"
                        >
 <span className="truncate text-[var(--text-primary)]">
                            {p}
                          </span>
                          <button
                            type="button"
                            onClick={() => removeFromList('knownProxies', i)}
 className="text-rose-500 hover:text-rose-400 font-semibold hover:underline cursor-pointer ml-2 shrink-0"
                          >
                            Remove
                          </button>
                        </li>
                      ))}
                    </ul>
                  ) : (
 <p className="text-[11px] italic py-4 text-center text-[var(--text-muted)]">
                      No reverse proxies configured.
                    </p>
                  )}
                </div>
              </div>

              {/* List 3: Trusted CORS Origins */}
 <div className="rounded-xl p-4 border border-[var(--border)] bg-[var(--bg-app)] flex flex-col justify-between space-y-3">
 <div className="space-y-3">
                  <div className="flex items-center justify-between">
                    <label className="text-[11px] font-medium text-[var(--text-muted)]">
                      Trusted CORS origins
                    </label>
                    <Badge variant="info">{config.trustedCorsOrigins?.length || 0}</Badge>
                  </div>

                  <div className="flex gap-2">
                    <Input
                      type="text"
                      value={newCors}
                      onChange={e => setNewCors(e.target.value)}
                      onKeyDown={e => {
                        if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
                          e.preventDefault();
                          addToList('trustedCorsOrigins', newCors, setNewCors);
                        }
                      }}
                      placeholder="e.g. https://portal.example.com"
 className="font-mono tabular-nums min-w-0"
                      containerClassName="flex-1 min-w-0"
                    />
                    <Button
                      type="button"
                      variant="primary"
                      size="sm"
                      onClick={() => addToList('trustedCorsOrigins', newCors, setNewCors)}
 className="shrink-0 whitespace-nowrap"
                    >
                      Add
                    </Button>
                  </div>

                  {config.trustedCorsOrigins && config.trustedCorsOrigins.length > 0 ? (
 <ul className="border border-[var(--border)] bg-[var(--bg-surface)] rounded-xl divide-y divide-[var(--border)] max-h-44 overflow-y-auto text-xs">
                      {config.trustedCorsOrigins.map((c: string, i: number) => (
                        <li
                          key={i}
 className="flex justify-between items-center px-3 py-2 font-mono tabular-nums hover:bg-[var(--bg-hover)] transition-colors"
                        >
 <span className="truncate text-[var(--text-primary)]">
                            {c}
                          </span>
                          <button
                            type="button"
                            onClick={() => removeFromList('trustedCorsOrigins', i)}
 className="text-rose-500 hover:text-rose-400 font-semibold hover:underline cursor-pointer ml-2 shrink-0"
                          >
                            Remove
                          </button>
                        </li>
                      ))}
                    </ul>
                  ) : (
 <p className="text-[11px] italic py-4 text-center text-[var(--text-muted)]">
                      No custom CORS origins configured.
                    </p>
                  )}
                </div>
              </div>
            </div>
          </Card>
        </div>
      )}

      {/* ────────────────────────────────────────────────────────────────────────
          SUB-TAB 3: SERVER ADMINISTRATORS
         ──────────────────────────────────────────────────────────────────────── */}
      {activeSubTab === 'admins' && (
 <Card className="p-6 space-y-4">
 <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 pb-4 border-b border-[var(--border)]">
 <div className="flex items-start gap-2.5">
 <Users size={18} className="text-[var(--accent)] mt-0.5 shrink-0" />
              <div>
 <h3 className="font-medium text-sm sm:text-base tracking-tight text-[var(--text-primary)]">
                  Server Administrators
                </h3>
 <p className="text-xs mt-0.5 text-[var(--text-muted)]">
                  Manage isolated global server administrators, 1-Time Password (OTP) invitations, and root approval workflows.
                </p>
              </div>
            </div>

 <div className="flex items-center gap-2 self-start sm:self-auto">
 {adminsLoading && <span className="text-xs text-[var(--text-muted)]">(syncing...)</span>}
              {isRootAdmin ? (
                <Button
                  type="button"
                  variant="primary"
                  size="sm"
                  icon={Plus}
                  onClick={() => {
                    setCreatedOtpResult(null);
                    setNewAdminEmail('');
                    setNewAdminName('');
                    setIsAddModalOpen(true);
                  }}
                >
                  Invite Server Admin
                </Button>
              ) : (
                <div title="Only the Root Server Administrator can invite Server Administrators.">
                  <Button
                    type="button"
                    variant="secondary"
                    size="sm"
                    icon={Plus}
                    disabled
 className="opacity-60 cursor-not-allowed"
                  >
                    Invite Server Admin (Root Only)
                  </Button>
                </div>
              )}
            </div>
          </div>

 <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
            <Input
              type="text"
              leftIcon={Search}
              placeholder="Search server administrator by email..."
              value={adminSearchQuery}
              onChange={e => setAdminSearchQuery(e.target.value)}
              onClear={() => setAdminSearchQuery('')}
              containerClassName="w-full sm:w-80"
            />

 <div className="flex items-center gap-3 text-[11px] text-[var(--text-muted)]">
              <span>
 Total Admins: <strong className="text-[var(--text-primary)]">{serverAdmins.length}</strong>
              </span>
              {pendingApprovalsCount > 0 && (
                <Badge variant="warning" dot dotPulse>
                  {pendingApprovalsCount} Pending Approval
                </Badge>
              )}
            </div>
          </div>

 <div className="overflow-x-auto border border-[var(--border)] rounded-xl">
 <table className="w-full text-left text-xs">
 <thead className="bg-[var(--bg-app)] border-b border-[var(--border)]">
                <tr>
 <th className="px-4 py-3 font-semibold text-[var(--text-primary)]">
                    Administrator
                  </th>
 <th className="px-3 py-3 font-semibold text-center text-[var(--text-primary)]">
                    Privilege Tier
                  </th>
 <th className="px-3 py-3 font-semibold text-center text-[var(--text-primary)]">
                    Status
                  </th>
 <th className="px-4 py-3 font-semibold text-right text-[var(--text-primary)]">
                    Actions
                  </th>
                </tr>
              </thead>
 <tbody className="divide-y divide-[var(--border)]">
                {filteredAdmins.length === 0 && !adminsLoading ? (
                  <tr>
 <td colSpan={4} className="px-4 py-8 text-center text-xs text-[var(--text-muted)]">
                      No server administrators found.
                    </td>
                  </tr>
                ) : (
                  filteredAdmins.map(admin => {
                    const isSelf = admin.id === currentUserId;
                    const isRoot = admin.isRootServerAdmin || admin.userName === 'admin@zepwire.com';
                    const isAwaitingLogin = !admin.isServerAdminApproved && !admin.hasAttemptedFirstLogin;
                    const isPendingApproval = !admin.isServerAdminApproved && admin.hasAttemptedFirstLogin;
                    const hasTemp = admin.hasTempPassword;
                    const isExpired =
                      admin.tempPasswordExpiresAt && new Date(admin.tempPasswordExpiresAt) < new Date();

                    return (
 <tr key={admin.id} className="hover:bg-[var(--bg-hover)] transition-colors">
 <td className="px-4 py-3 font-medium text-[var(--text-primary)]">
 <div className="flex items-center gap-2">
 <span className="font-semibold text-xs truncate" title={admin.email || admin.userName}>
                              {admin.email || admin.userName}
                            </span>
 {isSelf && <span className="text-xs text-[var(--accent)] font-medium">(you)</span>}
                          </div>
                        </td>
 <td className="px-3 py-3 text-center">
                          {isRoot ? (
                            <Badge variant="warning">
 <Crown size={11} className="mr-1 inline" /> ROOT
                            </Badge>
                          ) : (
                            <Badge variant="neutral">
                              SERVER ADMIN
                            </Badge>
                          )}
                        </td>
 <td className="px-3 py-3 text-center">
                          {isPendingApproval ? (
                            <Badge variant="warning" dot dotPulse title="User entered OTP and is awaiting approval">
                              Pending Approval
                            </Badge>
                          ) : isAwaitingLogin ? (
                            <Badge variant="info" title="OTP generated. Waiting for user's first login attempt">
                              Awaiting Login
                            </Badge>
                          ) : isExpired && hasTemp ? (
                            <Badge variant="danger">
                              OTP Expired
                            </Badge>
                          ) : (
                            <Badge variant="success" dot>
                              Active
                            </Badge>
                          )}
                        </td>
 <td className="px-4 py-3 text-right whitespace-nowrap">
 <div className="flex items-center justify-end gap-2">
                            {isPendingApproval && (
                              <Button
                                type="button"
                                variant="primary"
                                size="sm"
                                icon={UserCheck}
                                loading={actionLoadingId === admin.id}
                                onClick={() => handleApproveAdmin(admin.id)}
                                title="Approve Server Administrator access request"
                              >
                                Approve
                              </Button>
                            )}

                            {hasTemp && !isRoot && (
                              <Button
                                type="button"
                                variant="outline"
                                size="sm"
                                icon={RefreshCw}
                                loading={actionLoadingId === admin.id}
                                onClick={() => handleRegenerateOtp(admin.id)}
                                title="Regenerate 1-Time Password"
                              >
                                New OTP
                              </Button>
                            )}

                            {isRoot ? (
                              <span
 className="inline-flex items-center gap-1 px-2.5 py-1 text-xs text-[var(--text-muted)] bg-[var(--bg-app)] rounded-lg border border-[var(--border)] select-none"
                                title="Protected Root Administrator"
                              >
                                <Lock size={10} /> Protected
                              </span>
                            ) : isSelf ? (
 <span className="text-xs text-[var(--text-muted)] italic">(current)</span>
                            ) : (
                              <Button
                                type="button"
                                variant="ghost"
                                size="sm"
                                icon={Trash2}
                                disabled={actionLoadingId === admin.id}
                                onClick={() => setRevokeTarget({ id: admin.id, email: admin.email || admin.userName })}
                                title="Revoke and delete administrator"
 className="p-1.5 text-[var(--text-muted)] hover:text-rose-500 hover:bg-rose-500/10"
                              />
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
        </Card>
      )}

      {/* ────────────────────────────────────────────────────────────────────────
          SUB-TAB 4: SMTP EMAIL RELAY
         ──────────────────────────────────────────────────────────────────────── */}
      {activeSubTab === 'smtp' && (
        <Card
          title="Global SMTP Relay Settings"
          subtitle="Configure outbound email delivery for user invitations, password resets, and automated alert notifications."
          icon={Mail}
          actions={
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={handleTestSmtp}
              loading={testingSmtp}
 className="whitespace-nowrap"
            >
              Test SMTP
            </Button>
          }
        >
 <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-5 text-xs">
            <Input
              label="DISPLAY NAME"
              labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
              type="text"
              name="smtpDisplayName"
              value={config.smtpDisplayName || ''}
              onChange={handleChange}
              placeholder="Zepwire Notifications"
            />

            <Input
              label="FROM EMAIL"
              labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
              type="email"
              name="smtpEmail"
              value={config.smtpEmail || ''}
              onChange={handleChange}
              placeholder="alerts@company.com"
            />

            <Input
              label="LOCAL DOMAIN"
              labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
              type="text"
              name="smtpLocalDomain"
              value={config.smtpLocalDomain || ''}
              onChange={handleChange}
              placeholder="company.com"
 className="font-mono tabular-nums"
            />

            <Input
              label="SMTP HOST"
              labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
              type="text"
              name="smtpHost"
              value={config.smtpHost || ''}
              onChange={handleChange}
              placeholder="smtp.office365.com"
 className="font-mono tabular-nums"
            />

            <Input
              label="SMTP PORT"
              labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
              type="number"
              name="smtpPort"
              value={config.smtpPort ?? 587}
              onChange={handleChange}
              placeholder="587"
 className="font-mono tabular-nums"
            />

            <Input
              label="USERNAME"
              labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
              type="text"
              name="smtpUserName"
              value={config.smtpUserName || ''}
              onChange={handleChange}
            />

            <div>
 <label className="block text-xs font-medium mb-1.5 text-[var(--text-muted)] select-none">
                PASSWORD
              </label>
 <div className="relative">
                <Input
                  type={showSmtpPassword ? 'text' : 'password'}
                  name="smtpPassword"
                  value={config.smtpPassword || ''}
                  onChange={handleChange}
 className="pr-9"
                />
                <button
                  type="button"
                  onClick={() => setShowSmtpPassword(v => !v)}
 className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                  title={showSmtpPassword ? 'Hide password' : 'Show password'}
                >
                  {showSmtpPassword ? <EyeOff size={14} /> : <Eye size={14} />}
                </button>
              </div>
            </div>

 <div className="sm:col-span-2 flex items-center pt-4">
 <label className="flex items-center gap-3 p-3 rounded-xl border border-[var(--border)] bg-[var(--bg-app)] cursor-pointer select-none w-full">
                <input
                  type="checkbox"
                  name="smtpCheckCertificateRevocation"
                  checked={config.smtpCheckCertificateRevocation || false}
                  onChange={handleChange}
 className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--accent)] w-4 h-4 cursor-pointer"
                />
                <div>
 <span className="font-medium text-xs block text-[var(--text-primary)]">
                    Check Certificate Revocation (CRL / OCSP)
                  </span>
 <span className="text-[11px] text-[var(--text-muted)]">
                    Verify TLS certificate revocation status when connecting to the outbound SMTP server.
                  </span>
                </div>
              </label>
            </div>
          </div>
        </Card>
      )}

      {/* ────────────────────────────────────────────────────────────────────────
          SUB-TAB 5: OBJECT STORAGE (RECORDINGS & BACKUPS)
         ──────────────────────────────────────────────────────────────────────── */}
      {activeSubTab === 'storage' && (
        <Card
          title="Object Storage (Recordings & Backups)"
          subtitle="Recordings and database backups are stored here. S3-compatible works with MinIO (self-hosted), Cloudflare R2, Backblaze B2, or AWS S3."
          icon={HardDrive}
        >
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-5 text-xs">
            <div>
              <label className="block text-xs font-medium mb-1.5 text-[var(--text-muted)]">
                STORAGE PROVIDER
              </label>
              <CustomSelect
                value={config.storageProvider || 'local'}
                options={[
                  { value: 'local', label: 'Local Disk' },
                  { value: 's3', label: 'S3-Compatible Object Storage' },
                ]}
                onChange={val => setConfig({ ...config, storageProvider: val })}
              />
              <span className="text-xs mt-1 block text-[var(--text-muted)]">
                Recordings and database backups are stored here. S3-compatible works with MinIO (self-hosted), Cloudflare R2, Backblaze B2, or AWS S3.
              </span>
            </div>

            {(config.storageProvider || 'local') === 's3' ? (
              <>
                <Input
                  label="BUCKET"
                  labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
                  type="text"
                  name="storageBucket"
                  value={config.storageBucket || ''}
                  onChange={handleChange}
                  placeholder="zepwire-recordings"
                  className="font-mono tabular-nums"
                />

                <Input
                  label="ENDPOINT URL"
                  labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
                  type="text"
                  name="storageEndpoint"
                  value={config.storageEndpoint || ''}
                  onChange={handleChange}
                  placeholder="https://s3.example.com — leave empty for AWS"
                  className="font-mono tabular-nums"
                />

                <Input
                  label="REGION"
                  labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
                  type="text"
                  name="storageRegion"
                  value={config.storageRegion || ''}
                  onChange={handleChange}
                  placeholder="us-east-1"
                  className="font-mono tabular-nums"
                />

                <Input
                  label="ACCESS KEY"
                  labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
                  type="text"
                  name="storageAccessKey"
                  value={config.storageAccessKey || ''}
                  onChange={handleChange}
                  className="font-mono tabular-nums"
                />

                <div>
                  <label className="block text-xs font-medium mb-1.5 text-[var(--text-muted)] select-none">
                    SECRET KEY
                  </label>
                  <div className="relative">
                    <Input
                      type={showStorageSecretKey ? 'text' : 'password'}
                      name="storageSecretKey"
                      value={config.storageSecretKey || ''}
                      onChange={handleChange}
                      className="pr-9"
                    />
                    <button
                      type="button"
                      onClick={() => setShowStorageSecretKey(v => !v)}
                      className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                      title={showStorageSecretKey ? 'Hide secret key' : 'Show secret key'}
                    >
                      {showStorageSecretKey ? <EyeOff size={14} /> : <Eye size={14} />}
                    </button>
                  </div>
                </div>
              </>
            ) : (
              <Input
                label="LOCAL ROOT PATH"
                labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
                type="text"
                name="storageLocalRoot"
                value={config.storageLocalRoot || ''}
                onChange={handleChange}
                placeholder="Default (AppData)"
                helperText="Optional override of the local storage root; leave empty for the default AppData location."
                helperClassName="text-xs text-[var(--text-muted)]"
                className="font-mono tabular-nums"
              />
            )}
          </div>
        </Card>
      )}

      {/* ────────────────────────────────────────────────────────────────────────
          SUB-TAB 6: AGENT DISTRIBUTION PACKAGES
         ──────────────────────────────────────────────────────────────────────── */}
      {activeSubTab === 'packages' && (
        <Card
          title="Agent Distribution Packages & Raw Payloads (.zip)"
          subtitle="Direct access to raw agent update binaries and platform packages for administrative testing and custom deployments."
          icon={Package}
          actions={<Badge variant="neutral">Server Admin Only</Badge>}
        >
 <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-4">
            {/* Windows x64 */}
            <a
              href="/Content/Zepwire-Win-x64.zip"
              target="_blank"
              rel="noreferrer"
 className="rounded-xl p-4 border border-[var(--border)] bg-[var(--bg-app)] flex flex-col justify-between gap-4 hover:border-[var(--accent)] hover:bg-[var(--accent)]/5 transition-colors group cursor-pointer"
            >
              <div>
 <div className="flex items-center justify-between">
 <span className="text-xs font-medium text-[var(--text-primary)] group-hover:text-[var(--accent)] transition-colors">
                    Windows x64
                  </span>
 <Download size={14} className="text-[var(--text-muted)] group-hover:text-[var(--accent)] transition-colors" />
                </div>
 <span className="text-xs font-mono tabular-nums text-[var(--text-muted)] block mt-1">Zepwire-Win-x64.zip</span>
              </div>
 <span className="text-[11px] font-semibold text-[var(--accent)]">
                Download Package &rarr;
              </span>
            </a>

            {/* Windows x86 */}
            <a
              href="/Content/Zepwire-Win-x86.zip"
              target="_blank"
              rel="noreferrer"
 className="rounded-xl p-4 border border-[var(--border)] bg-[var(--bg-app)] flex flex-col justify-between gap-4 hover:border-[var(--accent)] hover:bg-[var(--accent)]/5 transition-colors group cursor-pointer"
            >
              <div>
 <div className="flex items-center justify-between">
 <span className="text-xs font-medium text-[var(--text-primary)] group-hover:text-[var(--accent)] transition-colors">
                    Windows x86
                  </span>
 <Download size={14} className="text-[var(--text-muted)] group-hover:text-[var(--accent)] transition-colors" />
                </div>
 <span className="text-xs font-mono tabular-nums text-[var(--text-muted)] block mt-1">Zepwire-Win-x86.zip</span>
              </div>
 <span className="text-[11px] font-semibold text-[var(--accent)]">
                Download Package &rarr;
              </span>
            </a>

            {/* Linux x64 */}
            <a
              href="/Content/Zepwire-Linux.zip"
              target="_blank"
              rel="noreferrer"
 className="rounded-xl p-4 border border-[var(--border)] bg-[var(--bg-app)] flex flex-col justify-between gap-4 hover:border-[var(--accent)] hover:bg-[var(--accent)]/5 transition-colors group cursor-pointer"
            >
              <div>
 <div className="flex items-center justify-between">
 <span className="text-xs font-medium text-[var(--text-primary)] group-hover:text-[var(--accent)] transition-colors">
                    Linux x64
                  </span>
 <Download size={14} className="text-[var(--text-muted)] group-hover:text-[var(--accent)] transition-colors" />
                </div>
 <span className="text-xs font-mono tabular-nums text-[var(--text-muted)] block mt-1">Zepwire-Linux.zip</span>
              </div>
 <span className="text-[11px] font-semibold text-[var(--accent)]">
                Download Package &rarr;
              </span>
            </a>

            {/* macOS Universal */}
 <div className="rounded-xl p-4 border border-[var(--border)] bg-[var(--bg-app)] flex flex-col justify-between gap-3">
              <div>
 <div className="flex items-center justify-between">
 <span className="text-xs font-medium text-[var(--text-primary)]">
                    macOS Universal (Apple Silicon &amp; Intel)
                  </span>
 <Download size={14} className="text-[var(--text-muted)]" />
                </div>
 <span className="text-xs font-mono tabular-nums text-[var(--text-muted)] block mt-1">v7.8.0 · M1/M2/M3/M4 &amp; x86_64</span>
              </div>
 <div className="flex flex-col gap-1 text-[11px] pt-2 border-t border-[var(--border)]">
                <a
                  href="/Content/Zepwire-7.8.0-macOS-Universal.pkg"
                  download
 className="font-semibold text-[var(--accent)] hover:underline"
                >
                  Download Universal .PKG Installer &rarr;
                </a>
                <a
                  href="/Content/Zepwire-MacOS-arm64.zip"
                  download
 className="text-xs text-[var(--text-muted)] hover:underline"
                >
                  Raw Archive arm64 (.zip)
                </a>
                <a
                  href="/Content/Zepwire-MacOS-x64.zip"
                  download
 className="text-xs text-[var(--text-muted)] hover:underline"
                >
                  Raw Archive x64 (.zip)
                </a>
              </div>
            </div>
          </div>

          <div className="mt-6 pt-6 border-t border-[var(--border)] space-y-4">
            <div className="flex items-center gap-3">
              <div className="squircle w-9 h-9 rounded-[10px] bg-sky-500/10 text-sky-500 flex items-center justify-center shrink-0">
                <Upload size={18} />
              </div>
              <div>
                <h4 className="font-medium text-sm text-[var(--text-primary)]">Attended Support Binaries</h4>
                <p className="text-xs text-[var(--text-muted)]">
                  Optional: upload EV code-signed custom Windows attended support clients (Zepwire_Desktop.exe).
                </p>
              </div>
            </div>

            {binaryMessage && (
              <div
                className={`flex items-center justify-between gap-2 px-3 py-2 rounded-lg border text-xs font-medium ${
                  binaryMessage.type === 'success'
                    ? 'bg-emerald-500/10 border-emerald-500/25 text-emerald-600 dark:text-emerald-400'
                    : 'bg-rose-500/10 border-rose-500/25 text-rose-600 dark:text-rose-400'
                }`}
              >
                <span>{binaryMessage.text}</span>
                <button type="button" onClick={() => setBinaryMessage(null)} className="opacity-70 hover:opacity-100 cursor-pointer">
                  <X size={13} />
                </button>
              </div>
            )}

            <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
              <div className="p-4 rounded-xl border border-[var(--border)] bg-[var(--bg-app)] space-y-2.5">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-xs font-semibold text-[var(--text-primary)]">Windows 10/11 (64-bit)</span>
                  <input type="file" ref={x64BinaryRef} className="hidden" accept=".exe" onChange={(e) => handleBinaryUpload('x64', e)} />
                  <Button variant="secondary" size="sm" icon={Upload} onClick={() => x64BinaryRef.current?.click()} disabled={uploadingArch === 'x64'}>
                    {uploadingArch === 'x64' ? 'Uploading...' : 'Upload'}
                  </Button>
                </div>
                <div className="flex gap-2">
                  <input type="text" readOnly value={winX64BinaryUri} className="flex-1 min-w-0 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-1.5 text-xs font-mono tabular-nums text-[var(--text-muted)] outline-none" />
                  <Button variant={copiedBinaryId === 'x64' ? 'primary' : 'secondary'} size="sm" icon={copiedBinaryId === 'x64' ? Check : Clipboard} onClick={() => handleCopyBinaryUri(winX64BinaryUri, 'x64')}>
                    {copiedBinaryId === 'x64' ? 'Copied' : 'Copy'}
                  </Button>
                </div>
              </div>

              <div className="p-4 rounded-xl border border-[var(--border)] bg-[var(--bg-app)] space-y-2.5">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-xs font-semibold text-[var(--text-primary)]">Windows 10/11 (32-bit)</span>
                  <input type="file" ref={x86BinaryRef} className="hidden" accept=".exe" onChange={(e) => handleBinaryUpload('x86', e)} />
                  <Button variant="secondary" size="sm" icon={Upload} onClick={() => x86BinaryRef.current?.click()} disabled={uploadingArch === 'x86'}>
                    {uploadingArch === 'x86' ? 'Uploading...' : 'Upload'}
                  </Button>
                </div>
                <div className="flex gap-2">
                  <input type="text" readOnly value={winX86BinaryUri} className="flex-1 min-w-0 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-1.5 text-xs font-mono tabular-nums text-[var(--text-muted)] outline-none" />
                  <Button variant={copiedBinaryId === 'x86' ? 'primary' : 'secondary'} size="sm" icon={copiedBinaryId === 'x86' ? Check : Clipboard} onClick={() => handleCopyBinaryUri(winX86BinaryUri, 'x86')}>
                    {copiedBinaryId === 'x86' ? 'Copied' : 'Copy'}
                  </Button>
                </div>
              </div>
            </div>

            <div className="flex items-start gap-2.5 p-3 rounded-lg border border-amber-500/25 bg-amber-500/10 text-amber-600 dark:text-amber-400 text-[11px] leading-relaxed">
              <AlertTriangle size={14} className="shrink-0 mt-0.5" />
              <span>Custom attended binaries must be re-uploaded whenever a new server Docker image is deployed.</span>
            </div>
          </div>
        </Card>
      )}

      {/* Add Server Administrator Modal */}
      <Modal
        isOpen={isAddModalOpen}
        onClose={() => {
          setIsAddModalOpen(false);
          setCreatedOtpResult(null);
        }}
        title={createdOtpResult ? '1-Time Password Generated' : 'Invite Server Administrator (Root Only)'}
        description={
          createdOtpResult
            ? 'Share credentials with the new administrator'
            : 'Invite a new server administrator via Root Admin invitation and OTP provisioning'
        }
        icon={KeyRound}
        maxWidth="md"
        footer={
          createdOtpResult ? (
            <Button
              type="button"
              variant="primary"
              onClick={() => {
                setIsAddModalOpen(false);
                setCreatedOtpResult(null);
              }}
            >
              Done
            </Button>
          ) : undefined
        }
      >
        {createdOtpResult ? (
 <div className="space-y-4">
 <div className="p-4 rounded-xl bg-[var(--accent)]/10 border border-[var(--accent)]/30 text-xs text-[var(--text-primary)] space-y-2">
 <div className="flex items-center justify-between">
 <span className="font-medium text-[var(--text-primary)] text-xs">Administrator Email:</span>
 <span className="font-mono tabular-nums text-[var(--accent)] font-semibold">{createdOtpResult.email}</span>
              </div>
 <div className="pt-2 border-t border-[var(--accent)]/20">
 <span className="text-[11px] text-[var(--text-muted)] block mb-1">Generated 1-Time Password (OTP):</span>
 <div className="flex items-center justify-between bg-[var(--bg-app)] p-3 rounded-lg border border-[var(--border)]">
 <span className="font-mono tabular-nums text-base font-semibold tracking-wider text-[var(--accent)]">
                    {createdOtpResult.temporaryPassword}
                  </span>
                  <Button
                    type="button"
                    variant="primary"
                    size="sm"
                    icon={copiedOtp ? CheckCheck : Copy}
                    onClick={() => {
                      navigator.clipboard.writeText(
                        `Email: ${createdOtpResult.email}\nTemporary Password: ${createdOtpResult.temporaryPassword}`
                      );
                      setCopiedOtp(true);
                      setTimeout(() => setCopiedOtp(false), 2500);
                    }}
                  >
                    {copiedOtp ? 'Copied!' : 'Copy'}
                  </Button>
                </div>
              </div>
            </div>

 <div className="p-3 bg-amber-500/10 border border-amber-500/25 rounded-xl text-[11px] text-amber-600 dark:text-amber-200/90 flex items-start gap-2">
 <AlertCircle size={15} className="text-amber-500 dark:text-amber-400 shrink-0 mt-0.5" />
              <div>
 <strong className="text-amber-600 dark:text-amber-300">Security &amp; Approval Process:</strong>
 <ul className="list-disc list-inside mt-1 space-y-0.5 text-xs text-amber-700/80 dark:text-amber-200/80">
                  <li>
                    This 1-time password expires in <strong>24 hours</strong>.
                  </li>
                  <li>
                    When the user logs in, their credentials will be verified and placed in{' '}
                    <strong>Pending Approval</strong>.
                  </li>
                  <li>
                    You will approve their account from the Server Administrators table. Once approved, they will
                    choose their permanent password!
                  </li>
                </ul>
              </div>
            </div>
          </div>
        ) : (
 <form onSubmit={handleCreateAdmin} className="space-y-4 text-xs">
            <Input
              label="ADMINISTRATOR EMAIL *"
              labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
              type="email"
              required
              placeholder="secadmin@company.com"
              value={newAdminEmail}
              onChange={e => setNewAdminEmail(e.target.value)}
            />

            <Input
              label="FULL NAME (OPTIONAL)"
              labelClassName="text-[11px] font-medium text-[var(--text-muted)]"
              type="text"
              placeholder="Jane Doe"
              value={newAdminName}
              onChange={e => setNewAdminName(e.target.value)}
            />

 <div className="p-3 bg-[var(--accent)]/10 border border-[var(--accent)]/20 rounded-xl text-[11px] text-[var(--text-muted)]">
              A cryptographically random 1-Time Password will be generated immediately for this administrator.
            </div>

 <div className="flex items-center justify-end gap-2.5 pt-2">
              <Button
                type="button"
                variant="outline"
                onClick={() => setIsAddModalOpen(false)}
              >
                Cancel
              </Button>
              <Button
                type="submit"
                variant="primary"
                loading={isSubmittingAdmin}
                icon={KeyRound}
              >
                Generate OTP &amp; Invite
              </Button>
            </div>
          </form>
        )}
      </Modal>

      {/* Revoke Server Administrator Custom Confirmation Modal */}
      <Modal
        isOpen={Boolean(revokeTarget)}
        onClose={() => setRevokeTarget(null)}
        title="Revoke Server Administrator Access"
        icon={ShieldAlert}
        maxWidth="md"
        footer={
 <div className="flex items-center justify-end gap-2.5">
            <Button
              type="button"
              variant="outline"
              onClick={() => setRevokeTarget(null)}
            >
              Cancel
            </Button>
            <Button
              type="button"
              variant="danger"
              loading={actionLoadingId === revokeTarget?.id}
              icon={Trash2}
              onClick={confirmRevokeAdmin}
            >
              Revoke Access
            </Button>
          </div>
        }
      >
        {revokeTarget && (
 <div className="space-y-3">
 <p className="text-xs text-[var(--text-muted)] leading-relaxed">
              Are you sure you want to permanently revoke server administrator privileges for{' '}
 <strong className="text-rose-500 font-semibold">{revokeTarget.email}</strong>?
            </p>
 <div className="p-3 bg-rose-500/10 border border-rose-500/20 rounded-xl text-[11px] text-rose-500 leading-relaxed">
              This user will immediately lose access to server configurations, multi-tenant workspace management,
              and administrative audit logs.
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}
