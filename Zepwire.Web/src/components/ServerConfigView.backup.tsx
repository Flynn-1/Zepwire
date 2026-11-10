/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable react-hooks/immutability */
/* eslint-disable @typescript-eslint/no-unused-vars */

import { useState, useEffect } from 'react';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';
import { 
  Save, Server, Shield, Mail, Globe, Users, RefreshCw, AlertCircle, Sliders, Check, Ban,
  Plus, KeyRound, Copy, CheckCheck, UserCheck, UserX, Crown, ShieldAlert, Trash2, Lock, X,
  Download, Package
} from 'lucide-react';

export default function ServerConfigView() {
  const [config, setConfig] = useState<any>(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [testingSmtp, setTestingSmtp] = useState(false);
  const [message, setMessage] = useState<{ text: string, type: 'success' | 'error' } | null>(null);

  // Lists state
  const [newBannedIp, setNewBannedIp] = useState('');
  const [newProxy, setNewProxy] = useState('');
  const [newCors, setNewCors] = useState('');

  // Server Stats
  const [serverStats, setServerStats] = useState<{ devicesOnline: number; devicesOutdated: number; devicesTotal: number; activeUsers: number } | null>(null);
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
  const [createdOtpResult, setCreatedOtpResult] = useState<{ email: string; name?: string; temporaryPassword: string; expiresAt: string } | null>(null);
  const [copiedOtp, setCopiedOtp] = useState(false);
  const [actionLoadingId, setActionLoadingId] = useState<string | null>(null);

  // Revoke Admin Confirmation Modal
  const [revokeTarget, setRevokeTarget] = useState<{ id: string; email: string } | null>(null);

  useEffect(() => {
    loadConfig();
    loadServerStats();
    loadServerAdmins();
    api.getMe().then(me => {
      setCurrentUserId(me.id || '');
      setIsRootAdmin(!!me.isRootServerAdmin);
    }).catch(() => {});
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
        expiresAt: res.expiresAt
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
      [name]: type === 'checkbox' ? (e.target as HTMLInputElement).checked : value
    }));
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setMessage(null);
    try {
      await api.saveServerConfig(config);
      showMsg('Server configuration saved successfully.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to save configuration.', 'error');
    }
    setSaving(false);
  };

  const handleTestSmtp = async () => {
    setTestingSmtp(true);
    try {
      await api.testSmtpSettings(config);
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

  const filteredAdmins = serverAdmins
    .filter(u => {
      const q = adminSearchQuery.toLowerCase();
      if (!q) return true;
      return (u.userName || '').toLowerCase().includes(q) || (u.email || '').toLowerCase().includes(q);
    });

  if (loading) return <div className="p-8 text-center font-sans" style={{ color: 'var(--text-muted)' }}>Loading server configuration...</div>;
  if (!config) return null;

  return (
    <div className="w-full space-y-6 pb-16 font-sans">
      {/* Header */}
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h2 className="text-2xl font-bold tracking-tight" style={{ color: 'var(--text-primary)' }}>
            Server Configuration
          </h2>
          <p className="text-xs mt-1" style={{ color: 'var(--text-muted)' }}>
            Manage core server infrastructure, global security policies, and SMTP relays.
          </p>
        </div>
        <button
          type="button"
          onClick={handleSubmit}
          disabled={saving}
          className="px-5 py-2.5 bg-sky-600 hover:bg-sky-500 text-white rounded-xl font-bold text-xs transition-colors flex items-center gap-2 cursor-pointer shadow-xs disabled:opacity-50 shrink-0 self-start sm:self-auto"
        >
          <Save size={15} />
          <span>{saving ? 'Saving Changes...' : 'Save Configuration'}</span>
        </button>
      </div>

      {message && (
        <div className={`p-4 rounded-xl text-sm transition-all border ${
          message.type === 'success'
            ? 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 border-emerald-500/20'
            : 'bg-rose-500/10 text-rose-600 dark:text-rose-400 border-rose-500/20'
        }`}>
          {message.text}
        </div>
      )}

      {/* Row 1: Server Overview & Global Security Policies */}
      <div className="grid grid-cols-1 md:grid-cols-2 gap-6 items-stretch">
        {/* Card 1: Server Overview */}
        <div
          className="rounded-2xl p-6 shadow-sm flex flex-col justify-between"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
        >
          <div>
            <div className="flex items-center justify-between pb-3 mb-4" style={{ borderBottom: '1px solid var(--border)' }}>
              <div className="flex items-center gap-2.5">
                <Server size={18} className="text-sky-400" />
                <h3 className="font-bold text-sm sm:text-base tracking-tight" style={{ color: 'var(--text-primary)' }}>
                  Server Overview
                </h3>
              </div>
              <button
                type="button"
                onClick={loadServerStats}
                disabled={statsLoading}
                className="p-1.5 rounded-lg hover:bg-slate-500/10 transition-colors disabled:opacity-50 cursor-pointer"
                style={{ color: 'var(--text-muted)' }}
                title="Refresh live metrics"
              >
                <RefreshCw size={14} className={statsLoading ? 'animate-spin' : ''} />
              </button>
            </div>

            <div className="grid grid-cols-2 gap-3.5 pt-1">
              {[
                { label: 'Devices Online', value: serverStats?.devicesOnline ?? '—', color: 'text-emerald-400' },
                { label: 'Devices Total', value: serverStats?.devicesTotal ?? '—', color: 'text-sky-400' },
                { label: 'Active Users', value: serverStats?.activeUsers ?? '—', color: 'text-indigo-400' },
                { label: 'Outdated Devices', value: serverStats?.devicesOutdated ?? '—', color: 'text-amber-400', action: true },
              ].map(stat => (
                <div
                  key={stat.label}
                  className="rounded-xl p-3.5 border flex flex-col gap-1"
                  style={{ backgroundColor: 'var(--bg-app, rgba(0,0,0,0.1))', borderColor: 'var(--border)' }}
                >
                  <span className={`text-xl sm:text-2xl font-black font-mono ${stat.color}`}>{stat.value}</span>
                  <span className="text-[10px] font-bold uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                    {stat.label}
                  </span>
                  {stat.action && (serverStats?.devicesOutdated ?? 0) > 0 && (
                    <button
                      type="button"
                      onClick={handleUpdateAllOutdated}
                      disabled={updatingOutdated}
                      className="mt-1 text-[10px] px-2 py-0.5 bg-amber-500/20 text-amber-300 hover:bg-amber-500/30 rounded font-bold disabled:opacity-50 transition-colors cursor-pointer border border-amber-500/30 self-start"
                    >
                      {updatingOutdated ? 'Updating...' : 'Update All'}
                    </button>
                  )}
                </div>
              ))}
            </div>
          </div>
        </div>

        {/* Card 2: Global Security & Transport Policies */}
        <div
          className="rounded-2xl p-6 shadow-sm flex flex-col justify-between"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
        >
          <div>
            <div className="flex items-center gap-2.5 pb-3 mb-4" style={{ borderBottom: '1px solid var(--border)' }}>
              <Shield size={18} className="text-sky-400" />
              <h3 className="font-bold text-sm sm:text-base tracking-tight" style={{ color: 'var(--text-primary)' }}>
                Global Security &amp; Transport Policies
              </h3>
            </div>

            <div className="grid grid-cols-2 gap-x-4 gap-y-4 pt-1 text-xs">
              {/* Column 1 */}
              <div className="space-y-4">
                <label className="flex items-center gap-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    name="require2FA"
                    checked={config.require2FA || false}
                    onChange={handleChange}
                    className="rounded border-slate-600 text-sky-600 focus:ring-sky-500 w-4 h-4 cursor-pointer"
                  />
                  <span className="font-medium" style={{ color: 'var(--text-primary)' }}>Require 2FA (Global)</span>
                </label>

                <label className="flex items-center gap-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    name="enableWindowsEventLog"
                    checked={config.enableWindowsEventLog || false}
                    onChange={handleChange}
                    className="rounded border-slate-600 text-sky-600 focus:ring-sky-500 w-4 h-4 cursor-pointer"
                  />
                  <span className="font-medium" style={{ color: 'var(--text-primary)' }}>Enable Windows Event Log</span>
                </label>

                <label className="flex items-center gap-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    name="useHttpLogging"
                    checked={config.useHttpLogging || false}
                    onChange={handleChange}
                    className="rounded border-slate-600 text-sky-600 focus:ring-sky-500 w-4 h-4 cursor-pointer"
                  />
                  <span className="font-medium" style={{ color: 'var(--text-primary)' }}>Use HTTP Logging</span>
                </label>
              </div>

              {/* Column 2 */}
              <div className="space-y-4">
                <label className="flex items-center gap-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    name="forceClientHttps"
                    checked={config.forceClientHttps || false}
                    onChange={handleChange}
                    className="rounded border-slate-600 text-sky-600 focus:ring-sky-500 w-4 h-4 cursor-pointer"
                  />
                  <span className="font-medium" style={{ color: 'var(--text-primary)' }}>Force Client HTTPS</span>
                </label>

                <label className="flex items-center gap-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    name="redirectToHttps"
                    checked={config.redirectToHttps || false}
                    onChange={handleChange}
                    className="rounded border-slate-600 text-sky-600 focus:ring-sky-500 w-4 h-4 cursor-pointer"
                  />
                  <span className="font-medium" style={{ color: 'var(--text-primary)' }}>Redirect to HTTPS</span>
                </label>

                <label className="flex items-center gap-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    name="useHsts"
                    checked={config.useHsts || false}
                    onChange={handleChange}
                    className="rounded border-slate-600 text-sky-600 focus:ring-sky-500 w-4 h-4 cursor-pointer"
                  />
                  <span className="font-medium" style={{ color: 'var(--text-primary)' }}>Use HSTS (Strict SSL)</span>
                </label>
              </div>
            </div>

            {/* MSP Multi-Tenancy Feature Flag */}
            <div className="mt-4 pt-3 border-t border-slate-200 dark:border-slate-800">
              <label className="flex items-start gap-3 cursor-pointer select-none p-2.5 rounded-xl bg-sky-500/5 border border-sky-500/20 hover:bg-sky-500/10 transition-colors">
                <input
                  type="checkbox"
                  name="enableMspFeatures"
                  checked={config.enableMspFeatures ?? true}
                  onChange={handleChange}
                  className="rounded border-slate-600 text-sky-600 focus:ring-sky-500 w-4 h-4 mt-0.5 cursor-pointer"
                />
                <div className="flex-1 text-xs">
                  <div className="flex items-center gap-2">
                    <span className="font-bold text-slate-900 dark:text-white">Enable MSP Multi-Tenancy & Partner Portal</span>
                    <span className="px-1.5 py-0.5 rounded text-[10px] font-mono font-bold bg-sky-500/20 text-sky-400 border border-sky-500/30">
                      MVP TOGGLE
                    </span>
                  </div>
                  <p className="text-[11px] text-slate-500 dark:text-slate-400 mt-0.5">
                    When enabled, the public sign-in page displays the MSP Partner Portal tab and registration. When disabled, public registration is locked strictly to standard corporate accounts (existing MSP accounts continue operating safely).
                  </p>
                </div>
              </label>
            </div>
          </div>
        </div>
      </div>

      {/* Agent Distribution Packages & Raw Payloads (.zip) */}
      <div
        className="rounded-2xl p-6 shadow-sm"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
      >
        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-2 pb-3 mb-4" style={{ borderBottom: '1px solid var(--border)' }}>
          <div className="flex items-center gap-2.5">
            <Package size={18} className="text-sky-400" />
            <div>
              <h3 className="font-bold text-sm sm:text-base tracking-tight" style={{ color: 'var(--text-primary)' }}>
                Agent Distribution Packages &amp; Raw Payloads (.zip)
              </h3>
              <p className="text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>
                Direct access to raw agent update binaries and platform packages for administrative testing and custom deployments.
              </p>
            </div>
          </div>
          <span className="text-[11px] font-mono px-2.5 py-1 rounded-full bg-sky-500/10 text-sky-400 font-semibold border border-sky-500/20 self-start sm:self-auto">
            Server Admin Only
          </span>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3.5 pt-1">
          {/* Windows x64 */}
          <a
            href="/Content/Zepwire-Win-x64.zip"
            target="_blank"
            rel="noreferrer"
            className="rounded-xl p-3.5 border flex flex-col justify-between gap-3 hover:border-sky-500/50 hover:bg-sky-500/5 transition-all group cursor-pointer"
            style={{ backgroundColor: 'var(--bg-app, rgba(0,0,0,0.1))', borderColor: 'var(--border)' }}
          >
            <div>
              <div className="flex items-center justify-between">
                <span className="text-xs font-bold text-slate-900 dark:text-white group-hover:text-sky-400 transition-colors">
                  Windows x64
                </span>
                <Download size={14} className="text-slate-400 group-hover:text-sky-400 transition-colors" />
              </div>
              <span className="text-[10px] font-mono text-slate-400 block mt-1">Zepwire-Win-x64.zip</span>
            </div>
            <span className="text-[10px] font-semibold text-sky-500 dark:text-sky-400">Download Package &rarr;</span>
          </a>

          {/* Windows x86 */}
          <a
            href="/Content/Zepwire-Win-x86.zip"
            target="_blank"
            rel="noreferrer"
            className="rounded-xl p-3.5 border flex flex-col justify-between gap-3 hover:border-sky-500/50 hover:bg-sky-500/5 transition-all group cursor-pointer"
            style={{ backgroundColor: 'var(--bg-app, rgba(0,0,0,0.1))', borderColor: 'var(--border)' }}
          >
            <div>
              <div className="flex items-center justify-between">
                <span className="text-xs font-bold text-slate-900 dark:text-white group-hover:text-sky-400 transition-colors">
                  Windows x86
                </span>
                <Download size={14} className="text-slate-400 group-hover:text-sky-400 transition-colors" />
              </div>
              <span className="text-[10px] font-mono text-slate-400 block mt-1">Zepwire-Win-x86.zip</span>
            </div>
            <span className="text-[10px] font-semibold text-sky-500 dark:text-sky-400">Download Package &rarr;</span>
          </a>

          {/* Linux x64 */}
          <a
            href="/Content/Zepwire-Linux.zip"
            target="_blank"
            rel="noreferrer"
            className="rounded-xl p-3.5 border flex flex-col justify-between gap-3 hover:border-sky-500/50 hover:bg-sky-500/5 transition-all group cursor-pointer"
            style={{ backgroundColor: 'var(--bg-app, rgba(0,0,0,0.1))', borderColor: 'var(--border)' }}
          >
            <div>
              <div className="flex items-center justify-between">
                <span className="text-xs font-bold text-slate-900 dark:text-white group-hover:text-sky-400 transition-colors">
                  Linux x64
                </span>
                <Download size={14} className="text-slate-400 group-hover:text-sky-400 transition-colors" />
              </div>
              <span className="text-[10px] font-mono text-slate-400 block mt-1">Zepwire-Linux.zip</span>
            </div>
            <span className="text-[10px] font-semibold text-sky-500 dark:text-sky-400">Download Package &rarr;</span>
          </a>

          {/* macOS Apple Silicon */}
          <div
            className="rounded-xl p-3.5 border flex flex-col justify-between gap-3"
            style={{ backgroundColor: 'var(--bg-app, rgba(0,0,0,0.1))', borderColor: 'var(--border)' }}
          >
            <div>
              <div className="flex items-center justify-between">
                <span className="text-xs font-bold text-slate-900 dark:text-white">
                  macOS Apple Silicon (arm64)
                </span>
                <Download size={14} className="text-slate-400" />
              </div>
              <span className="text-[10px] font-mono text-slate-400 block mt-1">v7.8.0 · M1/M2/M3/M4</span>
            </div>
            <div className="flex flex-col gap-1 text-[11px] pt-1 border-t border-slate-200 dark:border-slate-800">
              <a href="/Content/Zepwire-7.8.0-macOS-arm64.pkg" download className="font-semibold text-sky-500 dark:text-sky-400 hover:underline">
                Download .PKG Installer &rarr;
              </a>
              <a href="/Content/Zepwire-7.8.0-macOS-arm64.dmg" download className="text-slate-500 hover:text-sky-400 hover:underline">
                Download .DMG Image
              </a>
              <a href="/Content/Zepwire-MacOS-arm64.zip" download className="text-[10px] text-slate-400 hover:underline">
                Raw Archive (.zip)
              </a>
            </div>
          </div>

          {/* macOS Intel x64 */}
          <div
            className="rounded-xl p-3.5 border flex flex-col justify-between gap-3"
            style={{ backgroundColor: 'var(--bg-app, rgba(0,0,0,0.1))', borderColor: 'var(--border)' }}
          >
            <div>
              <div className="flex items-center justify-between">
                <span className="text-xs font-bold text-slate-900 dark:text-white">
                  macOS Intel (x86_64)
                </span>
                <Download size={14} className="text-slate-400" />
              </div>
              <span className="text-[10px] font-mono text-slate-400 block mt-1">v7.8.0 · Intel Macs</span>
            </div>
            <div className="flex flex-col gap-1 text-[11px] pt-1 border-t border-slate-200 dark:border-slate-800">
              <a href="/Content/Zepwire-7.8.0-macOS-x64.pkg" download className="font-semibold text-sky-500 dark:text-sky-400 hover:underline">
                Download .PKG Installer &rarr;
              </a>
              <a href="/Content/Zepwire-7.8.0-macOS-x64.dmg" download className="text-slate-500 hover:text-sky-400 hover:underline">
                Download .DMG Image
              </a>
              <a href="/Content/Zepwire-MacOS-x64.zip" download className="text-[10px] text-slate-400 hover:underline">
                Raw Archive (.zip)
              </a>
            </div>
          </div>
        </div>
      </div>

      {/* Row 2: Server Administrators & General Parameters */}
      <div className="grid grid-cols-1 md:grid-cols-2 gap-6 items-stretch">
        {/* Card 3: Isolated Server Administrators */}
        <div
          className="rounded-2xl p-6 shadow-sm flex flex-col justify-between"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
        >
          <div>
            <div className="flex items-center justify-between gap-2 pb-3 mb-4" style={{ borderBottom: '1px solid var(--border)' }}>
              <div className="flex items-center gap-2.5">
                <Users size={18} className="text-sky-400" />
                <h3 className="font-bold text-sm sm:text-base tracking-tight" style={{ color: 'var(--text-primary)' }}>
                  Server Administrators
                </h3>
              </div>
              <div className="flex items-center gap-2">
                {adminsLoading && <span className="text-xs text-slate-400 animate-pulse">(syncing...)</span>}
                {isRootAdmin ? (
                  <button
                    type="button"
                    onClick={() => {
                      setCreatedOtpResult(null);
                      setNewAdminEmail('');
                      setNewAdminName('');
                      setIsAddModalOpen(true);
                    }}
                    className="px-3 py-1.5 bg-sky-600 hover:bg-sky-500 text-white rounded-lg text-xs font-bold transition-all flex items-center gap-1.5 shadow-xs cursor-pointer"
                  >
                    <Plus size={13} />
                    <span>Invite Server Admin</span>
                  </button>
                ) : (
                  <div title="Only the Root Server Administrator can invite Server Administrators.">
                    <button
                      type="button"
                      disabled
                      className="px-3 py-1.5 bg-slate-700/50 text-slate-400 rounded-lg text-xs font-bold transition-all flex items-center gap-1.5 shadow-xs cursor-not-allowed opacity-60"
                    >
                      <Plus size={13} />
                      <span>Invite Server Admin (Root Only)</span>
                    </button>
                  </div>
                )}
              </div>
            </div>

            <div className="mb-3">
              <input
                type="text"
                placeholder="Search server administrator by email..."
                value={adminSearchQuery}
                onChange={e => setAdminSearchQuery(e.target.value)}
                className="w-full rounded-xl px-3 py-1.5 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all"
                style={{
                  backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                  border: '1px solid var(--border)',
                  color: 'var(--text-primary)'
                }}
              />
            </div>

            <div className="overflow-x-auto border rounded-xl max-h-56 overflow-y-auto" style={{ borderColor: 'var(--border)' }}>
              <table className="w-full text-left text-xs">
                <thead style={{ backgroundColor: 'var(--bg-app, rgba(0,0,0,0.03))', borderBottom: '1px solid var(--border)' }}>
                  <tr>
                    <th className="px-3.5 py-2.5 font-semibold" style={{ color: 'var(--text-primary)' }}>Administrator</th>
                    <th className="px-2.5 py-2.5 font-semibold text-center" style={{ color: 'var(--text-primary)' }}>Status</th>
                    <th className="px-3 py-2.5 font-semibold text-right" style={{ color: 'var(--text-primary)' }}>Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y" style={{ borderColor: 'var(--border)' }}>
                  {filteredAdmins.length === 0 && !adminsLoading ? (
                    <tr>
                      <td colSpan={3} className="px-4 py-6 text-center text-xs" style={{ color: 'var(--text-muted)' }}>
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
                      const isExpired = admin.tempPasswordExpiresAt && new Date(admin.tempPasswordExpiresAt) < new Date();

                      return (
                        <tr key={admin.id} className="hover:bg-slate-500/5 transition-colors">
                          <td className="px-3.5 py-2.5 font-medium max-w-[170px]" style={{ color: 'var(--text-primary)' }}>
                            <div className="truncate font-semibold text-xs" title={admin.email || admin.userName}>
                              {admin.email || admin.userName}
                            </div>
                            <div className="flex items-center gap-1.5 mt-0.5">
                              {isSelf && <span className="text-[10px] text-sky-400 font-bold">(you)</span>}
                              {isRoot && (
                                <span className="inline-flex items-center gap-1 px-1.5 py-0.2 text-[9px] font-mono font-bold bg-amber-500/20 text-amber-300 border border-amber-500/30 rounded">
                                  <Crown size={10} /> ROOT
                                </span>
                              )}
                            </div>
                          </td>
                          <td className="px-2.5 py-2.5 text-center">
                            {isPendingApproval ? (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 text-[10px] font-bold bg-amber-500/15 text-amber-400 border border-amber-500/30 rounded-full animate-pulse" title="User entered OTP and is awaiting approval">
                                Pending Approval
                              </span>
                            ) : isAwaitingLogin ? (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 text-[10px] font-medium bg-sky-500/15 text-sky-300 border border-sky-500/30 rounded-full" title="OTP generated. Waiting for user's first login attempt">
                                Awaiting Login
                              </span>
                            ) : isExpired && hasTemp ? (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 text-[10px] font-bold bg-rose-500/15 text-rose-400 border border-rose-500/30 rounded-full">
                                OTP Expired
                              </span>
                            ) : (
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 text-[10px] font-bold bg-emerald-500/15 text-emerald-400 border border-emerald-500/30 rounded-full">
                                Active
                              </span>
                            )}
                          </td>
                          <td className="px-3 py-2.5 text-right whitespace-nowrap">
                            <div className="flex items-center justify-end gap-1.5">
                              {/* Pending Approval Actions - ONLY shown after user attempts first login */}
                              {isPendingApproval && (
                                <button
                                  type="button"
                                  disabled={actionLoadingId === admin.id}
                                  onClick={() => handleApproveAdmin(admin.id)}
                                  className="px-2 py-1 bg-emerald-600 hover:bg-emerald-500 text-white rounded text-[11px] font-bold transition-all flex items-center gap-1 cursor-pointer disabled:opacity-50"
                                  title="Approve Server Administrator access request"
                                >
                                  <UserCheck size={12} />
                                  <span>Approve</span>
                                </button>
                              )}

                              {/* Regenerate OTP if has temp password */}
                              {hasTemp && !isRoot && (
                                <button
                                  type="button"
                                  disabled={actionLoadingId === admin.id}
                                  onClick={() => handleRegenerateOtp(admin.id)}
                                  className="px-2 py-1 bg-sky-600/20 hover:bg-sky-600/30 text-sky-300 border border-sky-500/30 rounded text-[11px] font-semibold transition-all flex items-center gap-1 cursor-pointer disabled:opacity-50"
                                  title="Regenerate 1-Time Password"
                                >
                                  <RefreshCw size={11} className={actionLoadingId === admin.id ? 'animate-spin' : ''} />
                                  <span>New OTP</span>
                                </button>
                              )}

                              {/* Delete / Revoke Admin (Protected for Root and Self) */}
                              {isRoot ? (
                                <span className="inline-flex items-center gap-1 px-2 py-0.5 text-[10px] text-slate-500 bg-slate-800/50 rounded border border-slate-700 select-none" title="Protected Root Administrator">
                                  <Lock size={10} /> Protected
                                </span>
                              ) : isSelf ? (
                                <span className="text-[10px] text-slate-500 italic">(current)</span>
                              ) : (
                                <button
                                  type="button"
                                  disabled={actionLoadingId === admin.id}
                                  onClick={() => setRevokeTarget({ id: admin.id, email: admin.email || admin.userName })}
                                  className="p-1 text-slate-400 hover:text-rose-400 hover:bg-rose-500/10 rounded transition-colors cursor-pointer disabled:opacity-50"
                                  title="Revoke and delete administrator"
                                >
                                  <Trash2 size={13} />
                                </button>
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
          </div>
        </div>

        {/* Card 4: General Server Settings */}
        <div
          className="rounded-2xl p-6 shadow-sm flex flex-col justify-between"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
        >
          <div>
            <div className="flex items-center gap-2.5 pb-3 mb-4" style={{ borderBottom: '1px solid var(--border)' }}>
              <Sliders size={18} className="text-sky-400" />
              <h3 className="font-bold text-sm sm:text-base tracking-tight" style={{ color: 'var(--text-primary)' }}>
                General Server Settings
              </h3>
            </div>

            <div className="grid grid-cols-2 gap-4 text-xs">
              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  DATA RETENTION (DAYS)
                </label>
                <input
                  type="number"
                  name="dataRetentionInDays"
                  value={config.dataRetentionInDays}
                  onChange={handleChange}
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  MAX CONCURRENT UPDATES
                </label>
                <input
                  type="number"
                  name="maxConcurrentUpdates"
                  value={config.maxConcurrentUpdates}
                  onChange={handleChange}
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  MAX ORG COUNT
                </label>
                <input
                  type="number"
                  name="maxOrganizationCount"
                  value={config.maxOrganizationCount}
                  onChange={handleChange}
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  SYSTEM THEME
                </label>
                <CustomSelect
                  value={config.theme}
                  options={[
                    { value: 'Light', label: 'Light' },
                    { value: 'Dark', label: 'Dark' },
                    { value: 'System', label: 'System' }
                  ]}
                  onChange={val => setConfig({ ...config, theme: val })}
                />
              </div>

              <div className="col-span-2">
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  MESSAGE OF THE DAY (ANNOUNCEMENT)
                </label>
                <input
                  type="text"
                  name="messageOfTheDay"
                  value={config.messageOfTheDay}
                  onChange={handleChange}
                  placeholder="Broadcast message to technicians..."
                  className="w-full rounded-xl px-3.5 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>
            </div>
          </div>
        </div>
      </div>

      {/* Row 3: Network & Security Lists & SMTP Relay */}
      <div className="grid grid-cols-1 md:grid-cols-2 gap-6 items-stretch">
        {/* Card 5: Network & Security Lists */}
        <div
          className="rounded-2xl p-6 shadow-sm flex flex-col justify-between"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
        >
          <div>
            <div className="flex items-center gap-2.5 pb-3 mb-4" style={{ borderBottom: '1px solid var(--border)' }}>
              <Globe size={18} className="text-sky-400" />
              <h3 className="font-bold text-sm sm:text-base tracking-tight" style={{ color: 'var(--text-primary)' }}>
                Network &amp; Security Lists (Server-Wide)
              </h3>
            </div>

            <div className="space-y-4">
              {/* Global Banned IPs */}
              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  GLOBAL BANNED IPS &amp; SUBNETS (CIDR)
                </label>
                <div className="flex gap-2 mb-2">
                  <input
                    type="text"
                    value={newBannedIp}
                    onChange={e => setNewBannedIp(e.target.value)}
                    onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); addToList('bannedDevices', newBannedIp, setNewBannedIp); } }}
                    placeholder="e.g. 198.51.100.24 or 203.0.113.0/24"
                    className="flex-1 rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono min-w-0"
                    style={{
                      backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                      border: '1px solid var(--border)',
                      color: 'var(--text-primary)'
                    }}
                  />
                  <button
                    type="button"
                    onClick={() => addToList('bannedDevices', newBannedIp, setNewBannedIp)}
                    className="px-4 py-2 bg-rose-600 hover:bg-rose-500 text-white font-bold text-xs rounded-xl transition-colors cursor-pointer shrink-0 shadow-xs whitespace-nowrap flex items-center gap-1"
                  >
                    <Ban size={12} />
                    <span>Ban IP</span>
                  </button>
                </div>
                {config.bannedDevices && config.bannedDevices.length > 0 ? (
                  <ul className="border rounded-xl divide-y max-h-32 overflow-y-auto text-xs" style={{ borderColor: 'var(--border)' }}>
                    {config.bannedDevices.map((d: string, i: number) => (
                      <li key={i} className="flex justify-between items-center px-3 py-1.5 font-mono hover:bg-slate-500/5 transition-colors">
                        <span className="text-rose-400 font-semibold">{d}</span>
                        <button
                          type="button"
                          onClick={() => removeFromList('bannedDevices', i)}
                          className="text-slate-400 hover:text-rose-400 font-semibold hover:underline cursor-pointer"
                        >
                          Unban
                        </button>
                      </li>
                    ))}
                  </ul>
                ) : (
                  <p className="text-[11px] italic" style={{ color: 'var(--text-muted)' }}>No global IP addresses banned.</p>
                )}
              </div>

              {/* Known Proxies */}
              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  KNOWN REVERSE PROXIES (CLOUDFLARE, NGINX)
                </label>
                <div className="flex gap-2 mb-2">
                  <input
                    type="text"
                    value={newProxy}
                    onChange={e => setNewProxy(e.target.value)}
                    onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); addToList('knownProxies', newProxy, setNewProxy); } }}
                    placeholder="e.g. 10.0.0.1 or 172.16.0.0/12"
                    className="flex-1 rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono min-w-0"
                    style={{
                      backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                      border: '1px solid var(--border)',
                      color: 'var(--text-primary)'
                    }}
                  />
                  <button
                    type="button"
                    onClick={() => addToList('knownProxies', newProxy, setNewProxy)}
                    className="px-4 py-2 bg-sky-600 hover:bg-sky-500 text-white font-bold text-xs rounded-xl transition-colors cursor-pointer shrink-0 shadow-xs whitespace-nowrap"
                  >
                    Add
                  </button>
                </div>
                {config.knownProxies && config.knownProxies.length > 0 ? (
                  <ul className="border rounded-xl divide-y max-h-28 overflow-y-auto text-xs" style={{ borderColor: 'var(--border)' }}>
                    {config.knownProxies.map((p: string, i: number) => (
                      <li key={i} className="flex justify-between items-center px-3 py-1.5 font-mono hover:bg-slate-500/5 transition-colors">
                        <span style={{ color: 'var(--text-primary)' }}>{p}</span>
                        <button
                          type="button"
                          onClick={() => removeFromList('knownProxies', i)}
                          className="text-rose-400 hover:text-rose-300 font-semibold hover:underline cursor-pointer"
                        >
                          Remove
                        </button>
                      </li>
                    ))}
                  </ul>
                ) : (
                  <p className="text-[11px] italic" style={{ color: 'var(--text-muted)' }}>No reverse proxies configured.</p>
                )}
              </div>

              {/* Trusted CORS */}
              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  TRUSTED CORS ORIGINS
                </label>
                <div className="flex gap-2 mb-2">
                  <input
                    type="text"
                    value={newCors}
                    onChange={e => setNewCors(e.target.value)}
                    onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); addToList('trustedCorsOrigins', newCors, setNewCors); } }}
                    placeholder="e.g. https://portal.example.com"
                    className="flex-1 rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono min-w-0"
                    style={{
                      backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                      border: '1px solid var(--border)',
                      color: 'var(--text-primary)'
                    }}
                  />
                  <button
                    type="button"
                    onClick={() => addToList('trustedCorsOrigins', newCors, setNewCors)}
                    className="px-4 py-2 bg-sky-600 hover:bg-sky-500 text-white font-bold text-xs rounded-xl transition-colors cursor-pointer shrink-0 shadow-xs whitespace-nowrap"
                  >
                    Add
                  </button>
                </div>
                {config.trustedCorsOrigins && config.trustedCorsOrigins.length > 0 ? (
                  <ul className="border rounded-xl divide-y max-h-28 overflow-y-auto text-xs" style={{ borderColor: 'var(--border)' }}>
                    {config.trustedCorsOrigins.map((c: string, i: number) => (
                      <li key={i} className="flex justify-between items-center px-3 py-1.5 font-mono hover:bg-slate-500/5 transition-colors">
                        <span style={{ color: 'var(--text-primary)' }}>{c}</span>
                        <button
                          type="button"
                          onClick={() => removeFromList('trustedCorsOrigins', i)}
                          className="text-rose-400 hover:text-rose-300 font-semibold hover:underline cursor-pointer"
                        >
                          Remove
                        </button>
                      </li>
                    ))}
                  </ul>
                ) : (
                  <p className="text-[11px] italic" style={{ color: 'var(--text-muted)' }}>No custom CORS origins configured.</p>
                )}
              </div>
            </div>
          </div>
        </div>

        {/* Card 6: Global SMTP Relay Settings */}
        <div
          className="rounded-2xl p-6 shadow-sm flex flex-col justify-between"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
        >
          <div>
            <div className="flex items-center justify-between gap-2 pb-3 mb-4" style={{ borderBottom: '1px solid var(--border)' }}>
              <div className="flex items-center gap-2.5">
                <Mail size={18} className="text-sky-400" />
                <h3 className="font-bold text-sm sm:text-base tracking-tight" style={{ color: 'var(--text-primary)' }}>
                  Global SMTP Relay Settings
                </h3>
              </div>
              <button
                type="button"
                onClick={handleTestSmtp}
                disabled={testingSmtp}
                className="px-3 py-1.5 bg-sky-500/10 text-sky-400 hover:bg-sky-500/20 border border-sky-500/30 rounded-xl text-[11px] font-bold transition-colors cursor-pointer disabled:opacity-50 whitespace-nowrap"
              >
                {testingSmtp ? 'Testing...' : 'Test SMTP'}
              </button>
            </div>

            <div className="grid grid-cols-2 gap-4 text-xs">
              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  DISPLAY NAME
                </label>
                <input
                  type="text"
                  name="smtpDisplayName"
                  value={config.smtpDisplayName}
                  onChange={handleChange}
                  placeholder="Zepwire Notifications"
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  FROM EMAIL
                </label>
                <input
                  type="email"
                  name="smtpEmail"
                  value={config.smtpEmail}
                  onChange={handleChange}
                  placeholder="alerts@company.com"
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  SMTP HOST
                </label>
                <input
                  type="text"
                  name="smtpHost"
                  value={config.smtpHost}
                  onChange={handleChange}
                  placeholder="smtp.office365.com"
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  SMTP PORT
                </label>
                <input
                  type="number"
                  name="smtpPort"
                  value={config.smtpPort}
                  onChange={handleChange}
                  placeholder="587"
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  USERNAME
                </label>
                <input
                  type="text"
                  name="smtpUserName"
                  value={config.smtpUserName}
                  onChange={handleChange}
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  PASSWORD
                </label>
                <input
                  type="password"
                  name="smtpPassword"
                  value={config.smtpPassword}
                  onChange={handleChange}
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5" style={{ color: 'var(--text-muted)' }}>
                  LOCAL DOMAIN
                </label>
                <input
                  type="text"
                  name="smtpLocalDomain"
                  value={config.smtpLocalDomain}
                  onChange={handleChange}
                  placeholder="company.com"
                  className="w-full rounded-xl px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-mono"
                  style={{
                    backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                    border: '1px solid var(--border)',
                    color: 'var(--text-primary)'
                  }}
                />
              </div>

              <div className="flex items-center pt-5">
                <label className="flex items-center gap-2 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    name="smtpCheckCertificateRevocation"
                    checked={config.smtpCheckCertificateRevocation || false}
                    onChange={handleChange}
                    className="rounded border-slate-600 text-sky-600 focus:ring-sky-500 w-4 h-4 cursor-pointer"
                  />
                  <span className="font-semibold text-xs" style={{ color: 'var(--text-primary)' }}>
                    Check Revocation
                  </span>
                </label>
              </div>
            </div>
          </div>
        </div>
      </div>


      {/* Add Server Administrator Modal */}
      {isAddModalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-950/70 backdrop-blur-xs animate-in fade-in duration-200">
          <div 
            className="w-full max-w-md rounded-2xl p-6 shadow-2xl border flex flex-col gap-4 animate-in zoom-in-95 duration-200"
            style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
          >
            {/* Modal Header */}
            <div className="flex items-center justify-between pb-3 border-b border-slate-200 dark:border-slate-800">
              <div className="flex items-center gap-2.5">
                <div className="p-2 rounded-xl bg-sky-500/15 text-sky-400">
                  <KeyRound size={18} />
                </div>
                <div>
                  <h3 className="font-bold text-sm text-slate-900 dark:text-white">
                    {createdOtpResult ? '1-Time Password Generated' : 'Invite Server Administrator (Root Only)'}
                  </h3>
                  <p className="text-[11px] text-slate-500 dark:text-slate-400">
                    {createdOtpResult ? 'Share credentials with the new administrator' : 'Invite a new server administrator via Root Admin invitation and OTP provisioning'}
                  </p>
                </div>
              </div>
              <button
                type="button"
                onClick={() => {
                  setIsAddModalOpen(false);
                  setCreatedOtpResult(null);
                }}
                className="p-1 rounded-lg text-slate-400 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
              >
                <X size={16} />
              </button>
            </div>

            {/* Modal Body */}
            {createdOtpResult ? (
              <div className="space-y-4">
                <div className="p-4 rounded-xl bg-sky-500/10 border border-sky-500/30 text-xs text-sky-200 space-y-2">
                  <div className="flex items-center justify-between">
                    <span className="font-bold text-white text-xs">Administrator Email:</span>
                    <span className="font-mono text-sky-300 font-semibold">{createdOtpResult.email}</span>
                  </div>
                  <div className="pt-2 border-t border-sky-500/20">
                    <span className="text-[11px] text-slate-400 block mb-1">Generated 1-Time Password (OTP):</span>
                    <div className="flex items-center justify-between bg-slate-950/80 p-3 rounded-lg border border-sky-500/40">
                      <span className="font-mono text-base font-extrabold tracking-widest text-sky-400">
                        {createdOtpResult.temporaryPassword}
                      </span>
                      <button
                        type="button"
                        onClick={() => {
                          navigator.clipboard.writeText(
                            `Email: ${createdOtpResult.email}\nTemporary Password: ${createdOtpResult.temporaryPassword}`
                          );
                          setCopiedOtp(true);
                          setTimeout(() => setCopiedOtp(false), 2500);
                        }}
                        className="px-2.5 py-1.5 bg-sky-600 hover:bg-sky-500 text-white rounded-md text-[11px] font-bold transition-all flex items-center gap-1.5 cursor-pointer shadow-xs"
                      >
                        {copiedOtp ? <CheckCheck size={13} className="text-emerald-300" /> : <Copy size={13} />}
                        <span>{copiedOtp ? 'Copied!' : 'Copy'}</span>
                      </button>
                    </div>
                  </div>
                </div>

                <div className="p-3 bg-amber-500/10 border border-amber-500/25 rounded-xl text-[11px] text-amber-200/90 flex items-start gap-2">
                  <AlertCircle size={15} className="text-amber-400 shrink-0 mt-0.5" />
                  <div>
                    <strong className="text-amber-300">Security &amp; Approval Process:</strong>
                    <ul className="list-disc list-inside mt-1 space-y-0.5 text-[10px] text-amber-200/80">
                      <li>This 1-time password expires in <strong>24 hours</strong>.</li>
                      <li>When the user logs in, their credentials will be verified and placed in <strong>Pending Approval</strong>.</li>
                      <li>You will approve their account from the Server Administrators table. Once approved, they will choose their permanent password!</li>
                    </ul>
                  </div>
                </div>

                <div className="flex justify-end pt-2">
                  <button
                    type="button"
                    onClick={() => {
                      setIsAddModalOpen(false);
                      setCreatedOtpResult(null);
                    }}
                    className="px-5 py-2 bg-sky-600 hover:bg-sky-500 text-white rounded-xl text-xs font-bold transition-all cursor-pointer"
                  >
                    Done
                  </button>
                </div>
              </div>
            ) : (
              <form onSubmit={handleCreateAdmin} className="space-y-4 text-xs">
                <div>
                  <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5 text-slate-400">
                    ADMINISTRATOR EMAIL <span className="text-rose-400">*</span>
                  </label>
                  <input
                    type="email"
                    required
                    placeholder="secadmin@company.com"
                    value={newAdminEmail}
                    onChange={e => setNewAdminEmail(e.target.value)}
                    className="w-full rounded-xl px-3.5 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all"
                    style={{
                      backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                      border: '1px solid var(--border)',
                      color: 'var(--text-primary)'
                    }}
                  />
                </div>

                <div>
                  <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5 text-slate-400">
                    FULL NAME (OPTIONAL)
                  </label>
                  <input
                    type="text"
                    placeholder="Jane Doe"
                    value={newAdminName}
                    onChange={e => setNewAdminName(e.target.value)}
                    className="w-full rounded-xl px-3.5 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all"
                    style={{
                      backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
                      border: '1px solid var(--border)',
                      color: 'var(--text-primary)'
                    }}
                  />
                </div>

                <div className="p-3 bg-sky-500/10 border border-sky-500/20 rounded-xl text-[11px] text-sky-200">
                  A cryptographically random 1-Time Password will be generated immediately for this administrator.
                </div>

                <div className="flex items-center justify-end gap-2.5 pt-2">
                  <button
                    type="button"
                    onClick={() => setIsAddModalOpen(false)}
                    className="px-4 py-2 rounded-xl text-xs font-semibold text-slate-400 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
                  >
                    Cancel
                  </button>
                  <button
                    type="submit"
                    disabled={isSubmittingAdmin}
                    className="px-5 py-2 bg-sky-600 hover:bg-sky-500 text-white rounded-xl text-xs font-bold transition-all shadow-xs disabled:opacity-50 flex items-center gap-1.5 cursor-pointer"
                  >
                    {isSubmittingAdmin ? (
                      <>
                        <RefreshCw size={12} className="animate-spin" />
                        <span>Generating...</span>
                      </>
                    ) : (
                      <>
                        <KeyRound size={13} />
                        <span>Generate OTP &amp; Invite</span>
                      </>
                    )}
                  </button>
                </div>
              </form>
            )}
          </div>
        </div>
      )}

      {/* Revoke Server Administrator Custom Confirmation Modal */}
      {revokeTarget && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-950/75 backdrop-blur-xs animate-in fade-in duration-150">
          <div
            className="w-full max-w-md rounded-2xl p-6 shadow-2xl border flex flex-col gap-4 animate-in zoom-in-95 duration-150"
            style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
          >
            <div className="flex items-start gap-3.5">
              <div className="p-2.5 rounded-xl bg-rose-500/15 text-rose-400 shrink-0 border border-rose-500/20">
                <ShieldAlert size={22} />
              </div>
              <div className="flex-1">
                <h3 className="font-bold text-base text-slate-900 dark:text-white">
                  Revoke Server Administrator Access
                </h3>
                <p className="text-xs text-slate-400 mt-1 leading-relaxed">
                  Are you sure you want to permanently revoke server administrator privileges for <strong className="text-rose-300 font-semibold">{revokeTarget.email}</strong>?
                </p>
                <div className="mt-3 p-3 bg-rose-950/30 border border-rose-500/30 rounded-xl text-[11px] text-rose-200/90 leading-relaxed">
                  This user will immediately lose access to server configurations, multi-tenant workspace management, and administrative audit logs.
                </div>
              </div>
            </div>

            <div className="flex items-center justify-end gap-2.5 pt-2 border-t border-slate-200 dark:border-slate-800">
              <button
                type="button"
                onClick={() => setRevokeTarget(null)}
                className="px-4 py-2 rounded-xl text-xs font-semibold text-slate-400 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                disabled={actionLoadingId === revokeTarget.id}
                onClick={confirmRevokeAdmin}
                className="px-5 py-2 bg-rose-600 hover:bg-rose-500 text-white rounded-xl text-xs font-bold transition-all shadow-xs flex items-center gap-1.5 cursor-pointer disabled:opacity-50"
              >
                {actionLoadingId === revokeTarget.id ? (
                  <>
                    <RefreshCw size={13} className="animate-spin" />
                    <span>Revoking...</span>
                  </>
                ) : (
                  <>
                    <Trash2 size={13} />
                    <span>Revoke Access</span>
                  </>
                )}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
