import { useEffect, useState } from 'react';
import { Check, Copy, RefreshCw, ShieldCheck, Trash2, UserCheck } from 'lucide-react';
import { Badge, Button, Card } from './ui';

interface PendingDeviceItem {
  id?: string;
  ID?: string;
  claimedDeviceID?: string;
  ClaimedDeviceID?: string;
  deviceName?: string;
  DeviceName?: string;
  manufacturer?: string;
  Manufacturer?: string;
  serialNumber?: string;
  SerialNumber?: string;
  platform?: string | number;
  Platform?: string | number;
  sourceIP?: string;
  SourceIP?: string;
  reason?: string;
  Reason?: string;
  firstSeenAt?: string;
  FirstSeenAt?: string;
  lastSeenAt?: string;
  LastSeenAt?: string;
  attemptCount?: number;
  AttemptCount?: number;
}

export default function DeviceEnrollmentView() {
  const [mode, setMode] = useState<'manual' | 'auto'>('manual');
  const [updatedAtUtc, setUpdatedAtUtc] = useState<string | null>(null);
  const [pending, setPending] = useState<PendingDeviceItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [savingMode, setSavingMode] = useState(false);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [issuedSecret, setIssuedSecret] = useState<{ deviceId: string; secret: string } | null>(null);
  const [copied, setCopied] = useState(false);
  const [message, setMessage] = useState<{ type: 'ok' | 'err'; text: string } | null>(null);

  const getHeaders = () => {
    const headers: Record<string, string> = {
      'Content-Type': 'application/json',
      'X-Requested-With': 'XMLHttpRequest',
    };
    const activeOrgId = localStorage.getItem('activeOrgId');
    if (activeOrgId) headers['X-OrganizationId'] = activeOrgId;
    return headers;
  };

  const loadAll = async () => {
    setLoading(true);
    setMessage(null);
    try {
      const [policyRes, pendingRes] = await Promise.all([
        fetch('/api/DeviceEnrollmentPolicy', { headers: getHeaders(), credentials: 'include' }),
        fetch('/api/Devices/pending-enrollments', { headers: getHeaders(), credentials: 'include' }),
      ]);
      if (policyRes.ok) {
        const policy = await policyRes.json();
        setMode(policy.mode === 'auto' ? 'auto' : 'manual');
        setUpdatedAtUtc(policy.updatedAtUtc || null);
      }
      if (pendingRes.ok) {
        const list = await pendingRes.json();
        setPending(Array.isArray(list) ? list : []);
      }
    } catch (err) {
      setMessage({ type: 'err', text: err instanceof Error ? err.message : 'Failed to load enrollment settings.' });
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadAll();
    const onOrgSwitch = () => loadAll();
    window.addEventListener('zepwire_org_switched', onOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', onOrgSwitch);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const handleModeChange = async (nextMode: 'manual' | 'auto') => {
    setSavingMode(true);
    setMessage(null);
    try {
      const res = await fetch('/api/DeviceEnrollmentPolicy', {
        method: 'PUT',
        headers: getHeaders(),
        credentials: 'include',
        body: JSON.stringify({ mode: nextMode }),
      });
      if (!res.ok) throw new Error((await res.text()) || 'Failed to update enrollment mode.');
      const data = await res.json();
      setMode(data.mode === 'auto' ? 'auto' : 'manual');
      setUpdatedAtUtc(data.updatedAtUtc || null);
      setMessage({
        type: 'ok',
        text: data.mode === 'auto'
          ? 'Auto-approve enabled for this organization.'
          : 'Manual approval enabled for this organization.',
      });
    } catch (err) {
      setMessage({ type: 'err', text: err instanceof Error ? err.message : 'Failed to save mode.' });
    } finally {
      setSavingMode(false);
    }
  };

  const handleApprove = async (id: string) => {
    setBusyId(id);
    setMessage(null);
    try {
      const res = await fetch(`/api/Devices/pending-enrollments/${encodeURIComponent(id)}/approve`, {
        method: 'POST',
        headers: getHeaders(),
        credentials: 'include',
      });
      if (!res.ok) throw new Error((await res.text()) || 'Failed to approve device.');
      const data = await res.json();
      setPending(prev => prev.filter(p => (p.id || p.ID) !== id));
      setIssuedSecret(null);
      setMessage({ type: 'ok', text: `Approved device ${data.deviceId}. It will automatically receive its token and come online on its next check-in.` });
    } catch (err) {
      setMessage({ type: 'err', text: err instanceof Error ? err.message : 'Approval failed.' });
    } finally {
      setBusyId(null);
    }
  };

  const handleDismiss = async (id: string) => {
    setBusyId(id);
    setMessage(null);
    try {
      const res = await fetch(`/api/Devices/pending-enrollments/${encodeURIComponent(id)}/dismiss`, {
        method: 'POST',
        headers: getHeaders(),
        credentials: 'include',
      });
      if (!res.ok) throw new Error((await res.text()) || 'Failed to dismiss request.');
      setPending(prev => prev.filter(p => (p.id || p.ID) !== id));
      setMessage({ type: 'ok', text: 'Pending request dismissed.' });
    } catch (err) {
      setMessage({ type: 'err', text: err instanceof Error ? err.message : 'Dismiss failed.' });
    } finally {
      setBusyId(null);
    }
  };

  const handleCopySecret = async () => {
    if (!issuedSecret) return;
    await navigator.clipboard.writeText(issuedSecret.secret);
    setCopied(true);
    setTimeout(() => setCopied(false), 2000);
  };

  return (
    <div className="space-y-6">
      <Card className="p-6 space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="flex items-start gap-3">
            <div className="p-2 rounded-lg bg-[var(--accent)]/10 text-[var(--accent)] shrink-0">
              <ShieldCheck size={18} />
            </div>
            <div>
              <h3 className="text-sm font-semibold text-[var(--text-primary)]">Device Enrollment Policy</h3>
              <p className="text-xs text-[var(--text-muted)] mt-0.5">
                Choose whether newly installed agents for this organization are approved manually or admitted automatically on first connect.
              </p>
            </div>
          </div>
          <Badge variant={mode === 'auto' ? 'success' : 'warning'}>
            {mode === 'auto' ? 'Auto-Approve' : 'Manual Approval'}
          </Badge>
        </div>

        <div className="grid gap-3 sm:grid-cols-2">
          <button
            type="button"
            disabled={loading || savingMode}
            onClick={() => handleModeChange('manual')}
            className={`text-left p-4 rounded-xl border transition-colors cursor-pointer ${
              mode === 'manual'
                ? 'border-[var(--accent)] bg-[var(--accent)]/5'
                : 'border-[var(--border)] hover:bg-[var(--bg-hover)]'
            }`}
          >
            <div className="flex items-center justify-between">
              <span className="text-xs font-semibold text-[var(--text-primary)]">Manual Approval (Recommended)</span>
              {mode === 'manual' && <Check size={14} className="text-[var(--accent)]" />}
            </div>
            <p className="text-[11px] text-[var(--text-muted)] mt-1">
              Unknown devices wait in the pending queue below until an admin approves or dismisses them.
            </p>
          </button>

          <button
            type="button"
            disabled={loading || savingMode}
            onClick={() => handleModeChange('auto')}
            className={`text-left p-4 rounded-xl border transition-colors cursor-pointer ${
              mode === 'auto'
                ? 'border-[var(--accent)] bg-[var(--accent)]/5'
                : 'border-[var(--border)] hover:bg-[var(--bg-hover)]'
            }`}
          >
            <div className="flex items-center justify-between">
              <span className="text-xs font-semibold text-[var(--text-primary)]">Auto-Approve</span>
              {mode === 'auto' && <Check size={14} className="text-[var(--accent)]" />}
            </div>
            <p className="text-[11px] text-[var(--text-muted)] mt-1">
              New installs targeting this organization are automatically enrolled and brought online immediately.
            </p>
          </button>
        </div>

        {updatedAtUtc && (
          <p className="text-[11px] text-[var(--text-muted)]">
            Last updated {new Date(updatedAtUtc).toLocaleString()}
          </p>
        )}

        {message && (
          <p className={`text-xs font-medium ${message.type === 'ok' ? 'text-emerald-600 dark:text-emerald-400' : 'text-red-600 dark:text-red-400'}`}>
            {message.text}
          </p>
        )}
      </Card>

      {issuedSecret && (
        <Card className="p-4 border border-emerald-500/30 bg-emerald-500/5 space-y-2">
          <p className="text-xs font-semibold text-emerald-700 dark:text-emerald-400">
            Enrollment secret issued for {issuedSecret.deviceId}
          </p>
          <div className="flex items-center gap-2">
            <code className="flex-1 px-3 py-1.5 rounded-lg bg-[var(--bg-primary)] border border-[var(--border)] text-[11px] font-mono break-all text-[var(--text-primary)]">
              {issuedSecret.secret}
            </code>
            <Button variant="outline" size="sm" type="button" onClick={handleCopySecret}>
              {copied ? <Check size={13} className="mr-1" /> : <Copy size={13} className="mr-1" />}
              <span>{copied ? 'Copied' : 'Copy'}</span>
            </Button>
          </div>
        </Card>
      )}

      <Card className="p-6 space-y-4">
        <div className="flex items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <UserCheck size={16} className="text-[var(--accent)]" />
            <h3 className="text-sm font-semibold text-[var(--text-primary)]">
              Pending Device Approvals ({pending.length})
            </h3>
          </div>
          <Button variant="outline" size="sm" type="button" disabled={loading} onClick={loadAll}>
            <RefreshCw size={13} className={`mr-1.5 ${loading ? 'animate-spin' : ''}`} />
            <span>Refresh</span>
          </Button>
        </div>

        {loading ? (
          <p className="text-xs text-[var(--text-muted)] py-6 text-center">Loading pending requests...</p>
        ) : pending.length === 0 ? (
          <p className="text-xs text-[var(--text-muted)] py-8 text-center">
            No pending device enrollment requests for this organization.
          </p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead>
                <tr className="border-b border-[var(--border)] text-[var(--text-muted)]">
                  <th className="py-2 pr-3 font-medium">Device</th>
                  <th className="py-2 pr-3 font-medium">Platform</th>
                  <th className="py-2 pr-3 font-medium">Source IP</th>
                  <th className="py-2 pr-3 font-medium">Last Seen</th>
                  <th className="py-2 text-right font-medium">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)]">
                {pending.map(item => {
                  const id = item.id || item.ID || '';
                  const deviceId = item.claimedDeviceID || item.ClaimedDeviceID || '';
                  const name = item.deviceName || item.DeviceName || 'Unknown Device';
                  const manufacturer = item.manufacturer || item.Manufacturer || '';
                  const serial = item.serialNumber || item.SerialNumber || '';
                  const platform = String(item.platform ?? item.Platform ?? '—');
                  const ip = item.sourceIP || item.SourceIP || '—';
                  const seen = item.lastSeenAt || item.LastSeenAt || item.firstSeenAt || item.FirstSeenAt;
                  return (
                    <tr key={id}>
                      <td className="py-3 pr-3">
                        <div className="font-semibold text-[var(--text-primary)]">{name}</div>
                        <div className="font-mono text-[10px] text-[var(--text-muted)]">{deviceId}</div>
                        {(manufacturer || serial) && (
                          <div className="text-[10px] text-[var(--text-muted)] mt-0.5">
                            {[manufacturer, serial ? `S/N: ${serial}` : ''].filter(Boolean).join(' · ')}
                          </div>
                        )}
                      </td>
                      <td className="py-3 pr-3 text-[var(--text-secondary)]">{platform}</td>
                      <td className="py-3 pr-3 font-mono text-[var(--text-secondary)]">{ip}</td>
                      <td className="py-3 pr-3 text-[var(--text-muted)]">{seen ? new Date(seen).toLocaleString() : '—'}</td>
                      <td className="py-3 text-right">
                        <div className="inline-flex items-center gap-2">
                          <Button
                            variant="primary"
                            size="sm"
                            type="button"
                            disabled={busyId === id}
                            onClick={() => handleApprove(id)}
                          >
                            <Check size={12} className="mr-1" />
                            <span>Approve</span>
                          </Button>
                          <Button
                            variant="outline"
                            size="sm"
                            type="button"
                            disabled={busyId === id}
                            onClick={() => handleDismiss(id)}
                          >
                            <Trash2 size={12} className="mr-1" />
                            <span>Dismiss</span>
                          </Button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  );
}
