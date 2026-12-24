/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */

import { useState, useEffect, useCallback } from 'react';
import { AdminUser } from '../types';
import { api } from '../lib/api';
import { Button, Badge } from './ui';
import {
  Clipboard,
  Check,
  KeyRound,
  Plus,
  Trash2,
  ShieldCheck,
  X,
  RefreshCw,
  Terminal,
} from 'lucide-react';

export default function DeployView({ adminUser }: { adminUser: AdminUser }) {
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );
  const [copiedId, setCopiedId] = useState<string | null>(null);
  const [message, setMessage] = useState<{ text: string; type: 'success' | 'error' } | null>(null);
  const [enrollmentTokens, setEnrollmentTokens] = useState<any[]>([]);
  const [pendingEnrollments, setPendingEnrollments] = useState<any[]>([]);
  const [newTokenLabel, setNewTokenLabel] = useState('');
  const [newTokenMaxUses, setNewTokenMaxUses] = useState('');
  const [newTokenExpiryDays, setNewTokenExpiryDays] = useState('');
  const [creatingToken, setCreatingToken] = useState(false);
  const [revealedToken, setRevealedToken] = useState<string | null>(null);
  const [selectedTokenId, setSelectedTokenId] = useState<string>('');
  const [selectedPlaintextToken, setSelectedPlaintextToken] = useState<string | null>(null);
  const [revealingTokenId, setRevealingTokenId] = useState<string | null>(null);
  const [approvedSecret, setApprovedSecret] = useState<{ deviceId: string; secret: string } | null>(null);
  const [loadingEnrollment, setLoadingEnrollment] = useState(false);

  const loadEnrollmentData = useCallback(async () => {
    setLoadingEnrollment(true);
    try {
      const [tokens, pending] = await Promise.all([
        api.getEnrollmentTokens().catch(() => []),
        api.getPendingEnrollments().catch(() => []),
      ]);
      setEnrollmentTokens(Array.isArray(tokens) ? tokens : []);
      setPendingEnrollments(Array.isArray(pending) ? pending : []);
    } finally {
      setLoadingEnrollment(false);
    }
  }, []);

  useEffect(() => {
    loadEnrollmentData();
  }, [activeOrgId, loadEnrollmentData]);

  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const newOrg = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setActiveOrgId(newOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

  const handleCreateToken = async (e: React.FormEvent) => {
    e.preventDefault();
    setCreatingToken(true);
    setMessage(null);
    try {
      const parsedMax = newTokenMaxUses.trim() ? parseInt(newTokenMaxUses.trim(), 10) : null;
      const parsedDays = newTokenExpiryDays.trim() ? parseInt(newTokenExpiryDays.trim(), 10) : null;
      const expiresAt = parsedDays && parsedDays > 0
        ? new Date(Date.now() + parsedDays * 24 * 60 * 60 * 1000).toISOString()
        : undefined;
      const res = await api.createEnrollmentToken({
        label: newTokenLabel.trim() || 'Reusable Installer Token',
        maxUses: parsedMax && parsedMax > 0 ? parsedMax : null,
        expiresAt,
      });
      setRevealedToken(res?.plaintextToken || null);
      if (res?.token?.id && res?.plaintextToken) {
        setSelectedTokenId(res.token.id);
        setSelectedPlaintextToken(res.plaintextToken);
      }
      setNewTokenLabel('');
      setNewTokenMaxUses('');
      setNewTokenExpiryDays('');
      await loadEnrollmentData();
      setMessage({ text: 'Enrollment token created. You can also copy its commands anytime using "Copy Commands" below.', type: 'success' });
    } catch (err: any) {
      setMessage({ text: err.message || 'Failed to create enrollment token.', type: 'error' });
    } finally {
      setCreatingToken(false);
    }
  };

  const handleRevokeToken = async (id: string) => {
    setMessage(null);
    try {
      await api.revokeEnrollmentToken(id);
      if (selectedTokenId === id) {
        setSelectedTokenId('');
        setSelectedPlaintextToken(null);
      }
      await loadEnrollmentData();
      setMessage({ text: 'Enrollment token revoked.', type: 'success' });
    } catch (err: any) {
      setMessage({ text: err.message || 'Failed to revoke enrollment token.', type: 'error' });
    }
  };

  const handleDeleteToken = async (id: string) => {
    setMessage(null);
    try {
      await api.deleteEnrollmentToken(id);
      await loadEnrollmentData();
      setMessage({ text: 'Revoked enrollment token deleted.', type: 'success' });
    } catch (err: any) {
      setMessage({ text: err.message || 'Failed to delete enrollment token.', type: 'error' });
    }
  };

  const handleRevealToken = async (id: string) => {
    setRevealingTokenId(id);
    setMessage(null);
    try {
      const res = await api.revealEnrollmentToken(id);
      if (res?.token) {
        setRevealedToken(res.token);
        setSelectedTokenId(id);
        setSelectedPlaintextToken(res.token);
      }
    } catch (err: any) {
      setMessage({ text: err.message || 'Failed to reveal enrollment token.', type: 'error' });
    } finally {
      setRevealingTokenId(null);
    }
  };

  const handleSelectTokenForCommands = async (id: string) => {
    setSelectedTokenId(id);
    if (!id) {
      setSelectedPlaintextToken(null);
      return;
    }
    try {
      const res = await api.revealEnrollmentToken(id);
      setSelectedPlaintextToken(res?.token || null);
    } catch (err: any) {
      setSelectedTokenId('');
      setSelectedPlaintextToken(null);
      setMessage({ text: err.message || 'Failed to load enrollment token.', type: 'error' });
    }
  };

  const handleApprovePending = async (id: string) => {
    setMessage(null);
    try {
      const res = await api.approvePendingEnrollment(id);
      setApprovedSecret({ deviceId: res.deviceId, secret: res.enrollmentSecret });
      await loadEnrollmentData();
    } catch (err: any) {
      setMessage({ text: err.message || 'Failed to approve pending enrollment.', type: 'error' });
    }
  };

  const handleDismissPending = async (id: string) => {
    setMessage(null);
    try {
      await api.dismissPendingEnrollment(id);
      await loadEnrollmentData();
    } catch (err: any) {
      setMessage({ text: err.message || 'Failed to dismiss pending enrollment.', type: 'error' });
    }
  };

  const orgId = activeOrgId || adminUser?.organizationId || '';
  const baseUrl = window.location.origin + '/';

  const windowsScript = selectedPlaintextToken
    ? `$env:ZEPWIRE_ENROLLMENT_TOKEN="${selectedPlaintextToken}"; irm '${baseUrl}api/ClientDownloads/WindowsInstaller/${orgId}' | iex`
    : `irm '${baseUrl}api/ClientDownloads/WindowsInstaller/${orgId}'|iex`;
  const linuxBinScript = selectedPlaintextToken
    ? `curl -fsSL ${baseUrl}api/ClientDownloads/LinuxInstaller-x64/${orgId} -o /tmp/Zepwire_LinuxAgent_x64.bin && sudo ZEPWIRE_ENROLLMENT_TOKEN="${selectedPlaintextToken}" bash /tmp/Zepwire_LinuxAgent_x64.bin`
    : `curl -fsSL ${baseUrl}api/ClientDownloads/LinuxInstaller-x64/${orgId} -o /tmp/Zepwire_LinuxAgent_x64.bin && sudo bash /tmp/Zepwire_LinuxAgent_x64.bin`;
  const macUniversalScript = selectedPlaintextToken
    ? `curl -fsSL ${baseUrl}api/ClientDownloads/MacOSInstaller-universal/${orgId} | sudo ZEPWIRE_ENROLLMENT_TOKEN="${selectedPlaintextToken}" bash`
    : `curl -fsSL ${baseUrl}api/ClientDownloads/MacOSInstaller-universal/${orgId} | sudo bash`;

  const handleCopy = async (text: string, id: string) => {
    try {
      await navigator.clipboard.writeText(text);
      setCopiedId(id);
      setTimeout(() => setCopiedId(null), 2000);
    } catch (err) {
      console.error('Failed to copy', err);
    }
  };

  const agentScripts = [
    { id: 'win', label: 'Windows 10/11 (32-bit & 64-bit)', cmd: windowsScript },
    { id: 'linux', label: 'Universal Linux (Ubuntu, Debian, RHEL, Arch, etc.)', cmd: linuxBinScript },
    { id: 'mac-universal', label: 'macOS Universal (Apple Silicon & Intel)', cmd: macUniversalScript },
  ];

  return (
    <div className="w-full space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h2 className="font-sans text-2xl font-semibold tracking-tight text-[var(--text-primary)]">Deploy</h2>
          <p className="font-sans text-xs mt-1 text-[var(--text-muted)]">
            Install agents with one-line commands and manage device enrollment.
          </p>
        </div>
        <Button
          variant="secondary"
          size="sm"
          icon={RefreshCw}
          onClick={loadEnrollmentData}
          disabled={loadingEnrollment}
        >
          Refresh
        </Button>
      </div>

      {message && (
        <div
          className={`flex items-center justify-between gap-3 px-4 py-3 rounded-lg border text-xs font-medium ${
            message.type === 'success'
              ? 'bg-emerald-500/10 border-emerald-500/25 text-emerald-600 dark:text-emerald-400'
              : 'bg-rose-500/10 border-rose-500/25 text-rose-600 dark:text-rose-400'
          }`}
        >
          <span>{message.text}</span>
          <button
            type="button"
            onClick={() => setMessage(null)}
            className="opacity-70 hover:opacity-100 cursor-pointer"
          >
            <X size={14} />
          </button>
        </div>
      )}

      <div className="p-6 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] shadow-sm space-y-5">
        <div className="flex flex-wrap items-center justify-between gap-4 pb-4 border-b border-[var(--border)]">
          <div className="flex items-center gap-3.5">
            <div className="squircle w-10 h-10 rounded-[12px] bg-[var(--accent)]/10 text-[var(--accent)] flex items-center justify-center shrink-0">
              <Terminal size={20} />
            </div>
            <div>
              <h3 className="font-medium text-base text-[var(--text-primary)]">Persistent Agents</h3>
              <p className="text-xs text-[var(--text-muted)] mt-0.5">
                Copy and run on a remote computer to install the unattended agent.
              </p>
            </div>
          </div>
          {enrollmentTokens.some((t) => t.canReveal) && (
            <div className="flex items-center gap-2">
              <label className="text-[11px] font-medium text-[var(--text-muted)] whitespace-nowrap">Enrollment Token</label>
              <select
                value={selectedTokenId}
                onChange={(e) => handleSelectTokenForCommands(e.target.value)}
                className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-2.5 py-1.5 text-xs text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--input-focus-ring)]"
              >
                <option value="">None (Standard)</option>
                {enrollmentTokens
                  .filter((t) => t.canReveal)
                  .map((t) => (
                    <option key={t.id} value={t.id}>
                      {t.label} ({t.tokenPrefix}...)
                    </option>
                  ))}
              </select>
            </div>
          )}
        </div>

        <div className="space-y-4">
          {agentScripts.map((item) => (
            <div key={item.id} className="space-y-1.5">
              <label className="block text-xs font-medium text-[var(--text-muted)]">{item.label}</label>
              <div className="flex gap-2">
                <input
                  type="text"
                  readOnly
                  value={item.cmd}
                  className="flex-1 min-w-0 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-2 text-xs font-mono tabular-nums text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--input-focus-ring)]"
                />
                <Button
                  variant={copiedId === item.id ? 'primary' : 'secondary'}
                  size="sm"
                  icon={copiedId === item.id ? Check : Clipboard}
                  onClick={() => handleCopy(item.cmd, item.id)}
                  className="shrink-0 min-w-[82px]"
                >
                  {copiedId === item.id ? 'Copied' : 'Copy'}
                </Button>
              </div>
            </div>
          ))}
        </div>
      </div>

      <div className="p-6 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] shadow-sm space-y-5">
        <div className="flex items-center gap-3.5 pb-4 border-b border-[var(--border)]">
          <div className="squircle w-10 h-10 rounded-[12px] bg-emerald-500/10 text-emerald-500 flex items-center justify-center shrink-0">
            <KeyRound size={20} />
          </div>
          <div>
            <h3 className="font-medium text-base text-[var(--text-primary)]">Reusable Enrollment Tokens</h3>
            <p className="text-xs text-[var(--text-muted)] mt-0.5">
              Use one token across unlimited devices (or set a cap). Each device exchanges it for a unique credential on first boot.
            </p>
          </div>
        </div>

        <form onSubmit={handleCreateToken} className="grid grid-cols-1 md:grid-cols-[1fr_140px_140px_auto] gap-3 items-end">
          <div>
            <label className="block text-xs font-medium text-[var(--text-muted)] mb-1">Label</label>
            <input
              type="text"
              value={newTokenLabel}
              onChange={(e) => setNewTokenLabel(e.target.value)}
              placeholder="e.g. HQ Windows Rollout"
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-2 text-xs text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--input-focus-ring)]"
            />
          </div>
          <div>
            <label className="block text-xs font-medium text-[var(--text-muted)] mb-1">Max Devices</label>
            <input
              type="number"
              min={1}
              value={newTokenMaxUses}
              onChange={(e) => setNewTokenMaxUses(e.target.value)}
              placeholder="Unlimited"
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-2 text-xs text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--input-focus-ring)]"
            />
          </div>
          <div>
            <label className="block text-xs font-medium text-[var(--text-muted)] mb-1">Expires (Days)</label>
            <input
              type="number"
              min={1}
              value={newTokenExpiryDays}
              onChange={(e) => setNewTokenExpiryDays(e.target.value)}
              placeholder="Never"
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-2 text-xs text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--input-focus-ring)]"
            />
          </div>
          <Button type="submit" variant="primary" size="sm" icon={Plus} disabled={creatingToken} className="h-[34px]">
            {creatingToken ? 'Creating...' : 'Create Token'}
          </Button>
        </form>

        {revealedToken && (
          <div className="p-4 rounded-lg border border-emerald-500/30 bg-emerald-500/10 space-y-3">
            <div className="flex items-center justify-between gap-2">
              <span className="text-xs font-semibold text-emerald-600 dark:text-emerald-400">
                Copy this enrollment token or a ready-to-run install command (shown once)
              </span>
              <button
                type="button"
                onClick={() => setRevealedToken(null)}
                className="text-emerald-600 dark:text-emerald-400 hover:opacity-75 cursor-pointer"
              >
                <X size={14} />
              </button>
            </div>
            <div className="flex gap-2">
              <input
                type="text"
                readOnly
                value={revealedToken}
                className="flex-1 min-w-0 bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg px-3 py-1.5 text-xs font-mono text-[var(--text-primary)] outline-none"
              />
              <Button
                variant="primary"
                size="sm"
                icon={copiedId === 'revealed-token' ? Check : Clipboard}
                onClick={() => handleCopy(revealedToken, 'revealed-token')}
              >
                {copiedId === 'revealed-token' ? 'Copied' : 'Copy'}
              </Button>
            </div>

            <div className="pt-2 border-t border-emerald-500/20 space-y-2">
              {[
                {
                  id: 'tok-win',
                  label: 'Windows (PowerShell as Admin)',
                  cmd: `$env:ZEPWIRE_ENROLLMENT_TOKEN="${revealedToken}"; irm '${baseUrl}api/ClientDownloads/WindowsInstaller/${orgId}' | iex`,
                },
                {
                  id: 'tok-linux',
                  label: 'Linux Universal (Terminal)',
                  cmd: `curl -fsSL ${baseUrl}api/ClientDownloads/LinuxInstaller-x64/${orgId} -o /tmp/Zepwire_LinuxAgent_x64.bin && sudo ZEPWIRE_ENROLLMENT_TOKEN="${revealedToken}" bash /tmp/Zepwire_LinuxAgent_x64.bin`,
                },
                {
                  id: 'tok-mac',
                  label: 'macOS Universal (Terminal)',
                  cmd: `curl -fsSL ${baseUrl}api/ClientDownloads/MacOSInstaller-universal/${orgId} | sudo ZEPWIRE_ENROLLMENT_TOKEN="${revealedToken}" bash`,
                },
              ].map((entry) => (
                <div key={entry.id} className="space-y-1">
                  <label className="block text-[11px] font-medium text-[var(--text-muted)]">{entry.label}</label>
                  <div className="flex gap-2">
                    <input
                      type="text"
                      readOnly
                      value={entry.cmd}
                      className="flex-1 min-w-0 bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg px-3 py-1.5 text-[11px] font-mono text-[var(--text-primary)] outline-none"
                    />
                    <Button
                      variant={copiedId === entry.id ? 'primary' : 'secondary'}
                      size="sm"
                      icon={copiedId === entry.id ? Check : Clipboard}
                      onClick={() => handleCopy(entry.cmd, entry.id)}
                      className="shrink-0 min-w-[82px]"
                    >
                      {copiedId === entry.id ? 'Copied' : 'Copy'}
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          </div>
        )}

        <div className="border border-[var(--border)] rounded-lg overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)]">
              <tr>
                <th className="py-2.5 px-3 font-medium">Label</th>
                <th className="py-2.5 px-3 font-medium">Prefix</th>
                <th className="py-2.5 px-3 font-medium">Usage</th>
                <th className="py-2.5 px-3 font-medium">Expires</th>
                <th className="py-2.5 px-3 font-medium">Status</th>
                <th className="py-2.5 px-3 font-medium text-right">Action</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[var(--border)]">
              {enrollmentTokens.length === 0 ? (
                <tr>
                  <td colSpan={6} className="py-8 text-center text-[var(--text-muted)]">
                    No reusable enrollment tokens created yet.
                  </td>
                </tr>
              ) : (
                enrollmentTokens.map((t) => (
                  <tr key={t.id} className="hover:bg-[var(--bg-app)]/50 transition-colors">
                    <td className="py-2.5 px-3 font-medium text-[var(--text-primary)]">{t.label}</td>
                    <td className="py-2.5 px-3 font-mono text-[var(--text-muted)]">{t.tokenPrefix}...</td>
                    <td className="py-2.5 px-3 font-mono tabular-nums text-[var(--text-primary)]">
                      {t.usedCount} / {t.maxUses ?? '∞'}
                    </td>
                    <td className="py-2.5 px-3 text-[var(--text-muted)]">
                      {t.expiresAt ? new Date(t.expiresAt).toLocaleDateString() : 'Never'}
                    </td>
                    <td className="py-2.5 px-3">
                      <Badge variant={t.isRevoked ? 'danger' : 'success'} size="sm" dot>
                        {t.isRevoked ? 'Revoked' : 'Active'}
                      </Badge>
                    </td>
                    <td className="py-2.5 px-3 text-right">
                      {t.isRevoked ? (
                        <button
                          type="button"
                          onClick={() => handleDeleteToken(t.id)}
                          className="text-[var(--text-muted)] hover:text-rose-400 font-medium inline-flex items-center gap-1 cursor-pointer"
                        >
                          <Trash2 size={13} />
                          Delete
                        </button>
                      ) : (
                        <div className="inline-flex items-center gap-3">
                          {t.canReveal && (
                            <button
                              type="button"
                              onClick={() => handleRevealToken(t.id)}
                              disabled={revealingTokenId === t.id}
                              className="text-[var(--accent)] hover:opacity-80 font-medium inline-flex items-center gap-1 cursor-pointer disabled:opacity-50"
                            >
                              <Clipboard size={13} />
                              {revealingTokenId === t.id ? 'Loading...' : 'Copy Commands'}
                            </button>
                          )}
                          <button
                            type="button"
                            onClick={() => handleRevokeToken(t.id)}
                            className="text-rose-500 hover:text-rose-400 font-medium inline-flex items-center gap-1 cursor-pointer"
                          >
                            <Trash2 size={13} />
                            Revoke
                          </button>
                        </div>
                      )}
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      <div className="p-6 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] shadow-sm space-y-5">
        <div className="flex items-center justify-between gap-4 pb-4 border-b border-[var(--border)]">
          <div className="flex items-center gap-3.5">
            <div className="squircle w-10 h-10 rounded-[12px] bg-amber-500/10 text-amber-500 flex items-center justify-center shrink-0">
              <ShieldCheck size={20} />
            </div>
            <div>
              <h3 className="font-medium text-base text-[var(--text-primary)] flex items-center gap-2">
                Pending Enrollments
                <Badge variant={pendingEnrollments.length > 0 ? 'warning' : 'neutral'} size="sm">
                  {pendingEnrollments.length}
                </Badge>
              </h3>
              <p className="text-xs text-[var(--text-muted)] mt-0.5">
                Unknown or stale agents awaiting administrator approval or dismissal.
              </p>
            </div>
          </div>
        </div>

        {approvedSecret && (
          <div className="p-4 rounded-lg border border-sky-500/30 bg-sky-500/10 space-y-2">
            <div className="flex items-center justify-between gap-2">
              <span className="text-xs font-semibold text-sky-600 dark:text-sky-400">
                Approved {approvedSecret.deviceId} — one-time enrollment secret
              </span>
              <button
                type="button"
                onClick={() => setApprovedSecret(null)}
                className="text-sky-600 dark:text-sky-400 hover:opacity-75 cursor-pointer"
              >
                <X size={14} />
              </button>
            </div>
            <div className="flex gap-2">
              <input
                type="text"
                readOnly
                value={approvedSecret.secret}
                className="flex-1 min-w-0 bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg px-3 py-1.5 text-xs font-mono text-[var(--text-primary)] outline-none"
              />
              <Button
                variant="primary"
                size="sm"
                icon={copiedId === 'approved-secret' ? Check : Clipboard}
                onClick={() => handleCopy(approvedSecret.secret, 'approved-secret')}
              >
                {copiedId === 'approved-secret' ? 'Copied' : 'Copy'}
              </Button>
            </div>
          </div>
        )}

        <div className="border border-[var(--border)] rounded-lg overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)]">
              <tr>
                <th className="py-2.5 px-3 font-medium">Device ID</th>
                <th className="py-2.5 px-3 font-medium">Hostname</th>
                <th className="py-2.5 px-3 font-medium">Reason</th>
                <th className="py-2.5 px-3 font-medium text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[var(--border)]">
              {pendingEnrollments.length === 0 ? (
                <tr>
                  <td colSpan={4} className="py-8 text-center text-[var(--text-muted)]">
                    No pending enrollment requests.
                  </td>
                </tr>
              ) : (
                pendingEnrollments.map((p) => (
                  <tr key={p.id} className="hover:bg-[var(--bg-app)]/50 transition-colors">
                    <td className="py-2.5 px-3 font-mono text-[var(--text-primary)]">{p.claimedDeviceID || p.deviceId}</td>
                    <td className="py-2.5 px-3 text-[var(--text-primary)]">{p.deviceName || '-'}</td>
                    <td className="py-2.5 px-3 text-[var(--text-muted)]">{p.reason || 'Unknown device'}</td>
                    <td className="py-2.5 px-3 text-right">
                      <div className="inline-flex items-center gap-2">
                        <Button variant="primary" size="sm" onClick={() => handleApprovePending(p.id)}>
                          Approve
                        </Button>
                        <Button variant="secondary" size="sm" onClick={() => handleDismissPending(p.id)}>
                          Dismiss
                        </Button>
                      </div>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
