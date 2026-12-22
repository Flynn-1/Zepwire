/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
 
 
 
 
 

import { useState, useRef, useEffect, useCallback } from 'react';
import { AdminUser } from '../types';
import { api } from '../lib/api';
import { Clipboard, Check, Upload, KeyRound, Plus, Trash2, ShieldCheck, X, RefreshCw } from 'lucide-react';

export default function DeployView({ adminUser }: { adminUser: AdminUser }) {
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );
  const [copiedId, setCopiedId] = useState<string | null>(null);
  const [uploadingArch, setUploadingArch] = useState<'x64' | 'x86' | null>(null);
  const [message, setMessage] = useState<{ text: string, type: 'success' | 'error' } | null>(null);
  const x64FileRef = useRef<HTMLInputElement>(null);
  const x86FileRef = useRef<HTMLInputElement>(null);
  const [enrollmentTokens, setEnrollmentTokens] = useState<any[]>([]);
  const [pendingEnrollments, setPendingEnrollments] = useState<any[]>([]);
  const [newTokenLabel, setNewTokenLabel] = useState('');
  const [newTokenMaxUses, setNewTokenMaxUses] = useState('');
  const [newTokenExpiryDays, setNewTokenExpiryDays] = useState('');
  const [creatingToken, setCreatingToken] = useState(false);
  const [revealedToken, setRevealedToken] = useState<string | null>(null);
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
      setNewTokenLabel('');
      setNewTokenMaxUses('');
      setNewTokenExpiryDays('');
      await loadEnrollmentData();
      setMessage({ text: 'Enrollment token created. Copy it now — it will not be shown again.', type: 'success' });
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
      await loadEnrollmentData();
      setMessage({ text: 'Enrollment token revoked.', type: 'success' });
    } catch (err: any) {
      setMessage({ text: err.message || 'Failed to revoke enrollment token.', type: 'error' });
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
  
  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const newOrg = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setActiveOrgId(newOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

  const orgId = activeOrgId || adminUser?.organizationId || '';
  const baseUrl = window.location.origin + '/';

  const windowsScript = `irm '${baseUrl}api/ClientDownloads/WindowsInstaller/${orgId}'|iex`;
  
  const linuxBinScript = `curl -fsSL ${baseUrl}api/ClientDownloads/LinuxInstaller-x64/${orgId} -o /tmp/Zepwire_LinuxAgent_x64.bin && sudo bash /tmp/Zepwire_LinuxAgent_x64.bin`;
  const macArmScript = `curl -fsSL ${baseUrl}api/ClientDownloads/MacOSInstaller-arm64/${orgId} | sudo bash`;
  const macIntelScript = `curl -fsSL ${baseUrl}api/ClientDownloads/MacOSInstaller-x64/${orgId} | sudo bash`;
  const ubuntuScript = linuxBinScript;
  const manjaroScript = linuxBinScript;

  const winX64Uri = `${baseUrl}api/custom-binaries/win-x64/desktop/${orgId}`;
  const winX86Uri = `${baseUrl}api/custom-binaries/win-x86/desktop/${orgId}`;

  const handleCopy = async (text: string, id: string) => {
    try {
      await navigator.clipboard.writeText(text);
      setCopiedId(id);
      setTimeout(() => setCopiedId(null), 2000);
    } catch (err) {
      console.error("Failed to copy", err);
    }
  };

  const handleUpload = async (arch: 'x64' | 'x86', e: React.ChangeEvent<HTMLInputElement>) => {
    if (!e.target.files || !e.target.files[0]) return;
    const file = e.target.files[0];
    
    setUploadingArch(arch);
    setMessage(null);
    try {
      await api.uploadCustomBinary(arch, file);
      setMessage({ text: `Custom binary for ${arch} uploaded successfully.`, type: 'success' });
    } catch (err: any) {
      setMessage({ text: err.message || `Failed to upload ${arch} binary.`, type: 'error' });
    } finally {
      setUploadingArch(null);
      if (e.target) {
        e.target.value = '';
      }
    }
  };

  return (
 <div className="max-w-4xl mx-auto space-y-8">
      <div>
 <h2 className="font-sans text-2xl font-semibold text-[var(--text-primary)] tracking-tight">Deploy</h2>
 <p className="font-sans text-xs text-[var(--text-muted)] mt-1">Copy and paste on a remote computer to install the agent.</p>
      </div>

      {message && (
 <div className={`p-4 rounded-md font-sans text-sm ${message.type === 'success' ? 'bg-emerald-50 text-emerald-700 border border-emerald-200' : 'bg-red-50 text-red-700 border border-red-200'}`}>
          {message.text}
        </div>
      )}

      <div className="bg-[var(--bg-surface)] p-8 rounded-xl border border-[var(--border)] shadow-sm space-y-6">
        <div className="flex items-center justify-between gap-4">
          <div>
            <h3 className="font-medium text-lg text-[var(--text-primary)] flex items-center gap-2">
              <KeyRound size={18} className="text-sky-500" />
              Reusable Enrollment Tokens
            </h3>
            <p className="text-xs text-[var(--text-muted)] mt-1">
              Use one token across unlimited devices (or set a max device cap). Each machine exchanges it for its own unique device credential on first boot.
            </p>
          </div>
          <button
            type="button"
            onClick={loadEnrollmentData}
            disabled={loadingEnrollment}
            className="px-3 py-1.5 text-xs font-medium rounded-lg border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] flex items-center gap-1.5 cursor-pointer"
          >
            <RefreshCw size={13} className={loadingEnrollment ? 'animate-spin' : ''} />
            Refresh
          </button>
        </div>

        <form onSubmit={handleCreateToken} className="grid grid-cols-1 md:grid-cols-[1fr_140px_140px_auto] gap-3 items-end">
          <div>
            <label className="block text-xs font-medium text-[var(--text-muted)] mb-1">Label</label>
            <input
              type="text"
              value={newTokenLabel}
              onChange={(e) => setNewTokenLabel(e.target.value)}
              placeholder="e.g. HQ Windows Rollout"
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-primary)] outline-none"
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
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-primary)] outline-none"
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
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-primary)] outline-none"
            />
          </div>
          <button
            type="submit"
            disabled={creatingToken}
            className="px-4 py-2 bg-sky-600 hover:bg-sky-700 disabled:opacity-60 text-white rounded-md text-sm font-medium flex items-center justify-center gap-1.5 cursor-pointer"
          >
            <Plus size={16} />
            {creatingToken ? 'Creating...' : 'Create Token'}
          </button>
        </form>

        {revealedToken && (
          <div className="p-4 rounded-lg border border-emerald-500/40 bg-emerald-500/10 space-y-2">
            <div className="flex items-center justify-between gap-2">
              <span className="text-xs font-semibold text-emerald-700 dark:text-emerald-300">
                Copy this enrollment token now (shown once)
              </span>
              <button
                type="button"
                onClick={() => setRevealedToken(null)}
                className="text-emerald-700 dark:text-emerald-300 hover:opacity-75 cursor-pointer"
              >
                <X size={14} />
              </button>
            </div>
            <div className="flex gap-2">
              <input
                type="text"
                readOnly
                value={revealedToken}
                className="flex-1 bg-[var(--bg-surface)] border border-[var(--border)] rounded-md px-3 py-1.5 text-xs font-mono text-[var(--text-primary)] outline-none"
              />
              <button
                type="button"
                onClick={() => handleCopy(revealedToken, 'revealed-token')}
                className="px-3 py-1.5 bg-emerald-600 hover:bg-emerald-700 text-white rounded-md text-xs font-medium flex items-center gap-1.5 cursor-pointer"
              >
                {copiedId === 'revealed-token' ? <Check size={14} /> : <Clipboard size={14} />}
                Copy
              </button>
            </div>
            <div className="text-[11px] font-mono text-[var(--text-muted)] break-all pt-1">
              POST {baseUrl}api/Devices/enroll — body: &#123;&quot;enrollmentToken&quot;:&quot;{revealedToken}&quot;&#125;
            </div>
          </div>
        )}

        <div className="border border-[var(--border)] rounded-lg overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)]">
              <tr>
                <th className="py-2.5 px-3">Label</th>
                <th className="py-2.5 px-3">Prefix</th>
                <th className="py-2.5 px-3">Usage</th>
                <th className="py-2.5 px-3">Expires</th>
                <th className="py-2.5 px-3">Status</th>
                <th className="py-2.5 px-3 text-right">Action</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[var(--border)]">
              {enrollmentTokens.length === 0 ? (
                <tr>
                  <td colSpan={6} className="py-6 text-center text-[var(--text-muted)]">
                    No reusable enrollment tokens created yet.
                  </td>
                </tr>
              ) : (
                enrollmentTokens.map((t) => (
                  <tr key={t.id}>
                    <td className="py-2.5 px-3 font-medium text-[var(--text-primary)]">{t.label}</td>
                    <td className="py-2.5 px-3 font-mono text-[var(--text-muted)]">{t.tokenPrefix}...</td>
                    <td className="py-2.5 px-3 font-mono tabular-nums text-[var(--text-primary)]">
                      {t.usedCount} / {t.maxUses ?? '∞'}
                    </td>
                    <td className="py-2.5 px-3 text-[var(--text-muted)]">
                      {t.expiresAt ? new Date(t.expiresAt).toLocaleDateString() : 'Never'}
                    </td>
                    <td className="py-2.5 px-3">
                      <span className={`px-2 py-0.5 rounded-full text-[11px] font-medium ${t.isRevoked ? 'bg-rose-500/15 text-rose-500' : 'bg-emerald-500/15 text-emerald-600 dark:text-emerald-400'}`}>
                        {t.isRevoked ? 'Revoked' : 'Active'}
                      </span>
                    </td>
                    <td className="py-2.5 px-3 text-right">
                      {!t.isRevoked && (
                        <button
                          type="button"
                          onClick={() => handleRevokeToken(t.id)}
                          className="text-rose-500 hover:text-rose-600 font-medium inline-flex items-center gap-1 cursor-pointer"
                        >
                          <Trash2 size={13} />
                          Revoke
                        </button>
                      )}
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      <div className="bg-[var(--bg-surface)] p-8 rounded-xl border border-[var(--border)] shadow-sm space-y-4">
        <div>
          <h3 className="font-medium text-lg text-[var(--text-primary)] flex items-center gap-2">
            <ShieldCheck size={18} className="text-amber-500" />
            Pending Enrollments ({pendingEnrollments.length})
          </h3>
          <p className="text-xs text-[var(--text-muted)] mt-1">
            Unknown or stale agents rejected by DeviceCameOnline appear here for admin approval or dismissal.
          </p>
        </div>

        {approvedSecret && (
          <div className="p-4 rounded-lg border border-sky-500/40 bg-sky-500/10 space-y-2">
            <div className="flex items-center justify-between gap-2">
              <span className="text-xs font-semibold text-sky-700 dark:text-sky-300">
                Approved {approvedSecret.deviceId} — one-time enrollment secret
              </span>
              <button
                type="button"
                onClick={() => setApprovedSecret(null)}
                className="text-sky-700 dark:text-sky-300 hover:opacity-75 cursor-pointer"
              >
                <X size={14} />
              </button>
            </div>
            <div className="flex gap-2">
              <input
                type="text"
                readOnly
                value={approvedSecret.secret}
                className="flex-1 bg-[var(--bg-surface)] border border-[var(--border)] rounded-md px-3 py-1.5 text-xs font-mono text-[var(--text-primary)] outline-none"
              />
              <button
                type="button"
                onClick={() => handleCopy(approvedSecret.secret, 'approved-secret')}
                className="px-3 py-1.5 bg-sky-600 hover:bg-sky-700 text-white rounded-md text-xs font-medium flex items-center gap-1.5 cursor-pointer"
              >
                {copiedId === 'approved-secret' ? <Check size={14} /> : <Clipboard size={14} />}
                Copy
              </button>
            </div>
          </div>
        )}

        <div className="border border-[var(--border)] rounded-lg overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)]">
              <tr>
                <th className="py-2.5 px-3">Device ID</th>
                <th className="py-2.5 px-3">Hostname</th>
                <th className="py-2.5 px-3">Reason</th>
                <th className="py-2.5 px-3 text-right">Actions</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[var(--border)]">
              {pendingEnrollments.length === 0 ? (
                <tr>
                  <td colSpan={4} className="py-6 text-center text-[var(--text-muted)]">
                    No pending enrollment requests.
                  </td>
                </tr>
              ) : (
                pendingEnrollments.map((p) => (
                  <tr key={p.id}>
                    <td className="py-2.5 px-3 font-mono text-[var(--text-primary)]">{p.claimedDeviceID || p.deviceId}</td>
                    <td className="py-2.5 px-3 text-[var(--text-primary)]">{p.deviceName || '-'}</td>
                    <td className="py-2.5 px-3 text-[var(--text-muted)]">{p.reason || 'Unknown device'}</td>
                    <td className="py-2.5 px-3 text-right space-x-2">
                      <button
                        type="button"
                        onClick={() => handleApprovePending(p.id)}
                        className="px-2.5 py-1 bg-emerald-600 hover:bg-emerald-700 text-white rounded text-xs font-medium cursor-pointer"
                      >
                        Approve
                      </button>
                      <button
                        type="button"
                        onClick={() => handleDismissPending(p.id)}
                        className="px-2.5 py-1 bg-rose-600/15 hover:bg-rose-600/25 text-rose-500 rounded text-xs font-medium cursor-pointer"
                      >
                        Dismiss
                      </button>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      <div className="bg-[var(--bg-surface)] p-8 rounded-xl border border-[var(--border)] shadow-sm space-y-6">
 <h3 className="font-medium text-lg text-emerald-600 mb-2">Persistent Agents</h3>
        
 <div className="space-y-4">
          <div>
 <label className="block text-sm font-semibold text-[var(--text-primary)] mb-1">Windows 10/11 (32-Bit and 64-Bit)</label>
 <div className="flex gap-2">
 <input type="text" readOnly value={windowsScript} className="flex-1 bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-muted)] font-mono tabular-nums outline-none" />
 <button onClick={() => handleCopy(windowsScript, 'win')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'win' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>

          <div>
 <label className="block text-sm font-semibold text-[var(--text-primary)] mb-1">Universal Linux (Ubuntu, Debian, RHEL, CentOS, Fedora, Arch, Manjaro, etc.)</label>
 <div className="flex gap-2">
 <input type="text" readOnly value={linuxBinScript} className="flex-1 bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-muted)] font-mono tabular-nums outline-none" />
 <button onClick={() => handleCopy(linuxBinScript, 'linux')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'linux' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>

          <div>
 <label className="block text-sm font-semibold text-[var(--text-primary)] mb-1">macOS Apple Silicon (M1/M2/M3/M4)</label>
 <div className="flex gap-2">
 <input type="text" readOnly value={macArmScript} className="flex-1 bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-muted)] font-mono tabular-nums outline-none" />
 <button onClick={() => handleCopy(macArmScript, 'mac-arm')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'mac-arm' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>

          <div>
 <label className="block text-sm font-semibold text-[var(--text-primary)] mb-1">macOS Intel (x64)</label>
 <div className="flex gap-2">
 <input type="text" readOnly value={macIntelScript} className="flex-1 bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-muted)] font-mono tabular-nums outline-none" />
 <button onClick={() => handleCopy(macIntelScript, 'mac-intel')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'mac-intel' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>
        </div>
      </div>

 <div className="bg-[var(--bg-surface)] p-8 rounded-xl border border-[var(--border)] shadow-sm space-y-6">
        <div>
 <h3 className="font-medium text-lg text-emerald-600 mb-2">Attended Support</h3>
 <p className="text-sm text-[var(--text-muted)] mb-2">
            You can upload custom versions of the attended support client (i.e. "Zepwire_Desktop.exe") 
            and send the download link to end-users when they need support. For example, you could sign 
            the EXE with a commercial certificate so the end-user (hopefully) doesn't see a SmartScreen warning about the file.
          </p>
 <p className="text-sm text-amber-600 font-semibold">
            NOTE: These binaries must be manually updated each time a new Docker image is pulled.
          </p>
        </div>

 <div className="space-y-6">
 <div className="space-y-2 border border-[var(--border)] rounded-lg p-4 bg-[var(--input-bg)]">
 <div className="flex items-center justify-between">
 <label className="block text-sm font-semibold text-[var(--text-primary)]">Windows 10/11 (64-Bit)</label>
              {adminUser.isServerAdmin && (
 <div className="flex items-center gap-2">
 <input type="file" ref={x64FileRef} className="hidden" accept=".exe" onChange={e => handleUpload('x64', e)} />
 <button onClick={() => x64FileRef.current?.click()} disabled={uploadingArch === 'x64'} className="text-xs px-3 py-1.5 bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-muted)] font-semibold rounded hover:bg-[var(--input-bg)] transition-colors flex items-center gap-1">
                    <Upload size={14} /> {uploadingArch === 'x64' ? 'Uploading...' : 'Upload Binary'}
                  </button>
                </div>
              )}
            </div>
 <div className="flex gap-2">
 <input type="text" readOnly value={winX64Uri} className="flex-1 bg-[var(--bg-surface)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-muted)] font-mono tabular-nums outline-none" />
 <button onClick={() => handleCopy(winX64Uri, 'win64-uri')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'win64-uri' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>

 <div className="space-y-2 border border-[var(--border)] rounded-lg p-4 bg-[var(--input-bg)]">
 <div className="flex items-center justify-between">
 <label className="block text-sm font-semibold text-[var(--text-primary)]">Windows 10/11 (32-Bit)</label>
              {adminUser.isServerAdmin && (
 <div className="flex items-center gap-2">
 <input type="file" ref={x86FileRef} className="hidden" accept=".exe" onChange={e => handleUpload('x86', e)} />
 <button onClick={() => x86FileRef.current?.click()} disabled={uploadingArch === 'x86'} className="text-xs px-3 py-1.5 bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-muted)] font-semibold rounded hover:bg-[var(--input-bg)] transition-colors flex items-center gap-1">
                    <Upload size={14} /> {uploadingArch === 'x86' ? 'Uploading...' : 'Upload Binary'}
                  </button>
                </div>
              )}
            </div>
 <div className="flex gap-2">
 <input type="text" readOnly value={winX86Uri} className="flex-1 bg-[var(--bg-surface)] border border-[var(--border)] rounded-md px-3 py-2 text-sm text-[var(--text-muted)] font-mono tabular-nums outline-none" />
 <button onClick={() => handleCopy(winX86Uri, 'win86-uri')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'win86-uri' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}



