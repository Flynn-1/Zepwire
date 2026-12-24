import React, { useState, useEffect, useCallback } from 'react';
import { RefreshCw, Check, X, ShieldCheck, History, Clock, CheckCircle2, XCircle } from 'lucide-react';
import { api } from '../lib/api';

interface AppSummary {
  id: string;
  name: string;
  targetOS?: string;
}

export function SelfServiceApprovalsPanel({ apps }: { apps: AppSummary[] }) {
  const [requests, setRequests] = useState<any[]>([]);
  const [policyIds, setPolicyIds] = useState<Set<string>>(new Set());
  const [statusFilter, setStatusFilter] = useState('All');
  const [loading, setLoading] = useState(true);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [reqs, policies] = await Promise.all([
        api.getSelfServiceApprovals(statusFilter),
        api.getSelfServiceApprovalPolicies(),
      ]);
      setRequests(reqs);
      setPolicyIds(new Set(policies.approvalRequiredAppIds || []));
    } catch (err: any) {
      setError(err?.message || 'Failed to load approvals.');
    } finally {
      setLoading(false);
    }
  }, [statusFilter]);

  useEffect(() => {
    load();
  }, [load]);

  const handleTogglePolicy = async (appId: string) => {
    const next = !policyIds.has(appId);
    try {
      await api.toggleSelfServiceApprovalPolicy(appId, next);
      setPolicyIds(prev => {
        const copy = new Set(prev);
        if (next) copy.add(appId);
        else copy.delete(appId);
        return copy;
      });
    } catch (err: any) {
      setError(err?.message || 'Failed to update approval rule.');
    }
  };

  const handleResolve = async (id: string, approve: boolean) => {
    setBusyId(id);
    setError(null);
    try {
      if (approve) await api.approveSelfServiceRequest(id);
      else await api.denySelfServiceRequest(id);
      await load();
    } catch (err: any) {
      setError(err?.message || 'Failed to update request.');
    } finally {
      setBusyId(null);
    }
  };

  return (
    <div className="space-y-4">
      <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-4 space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h3 className="text-sm font-semibold text-[var(--text-primary)] flex items-center gap-2">
              <ShieldCheck className="w-4 h-4 text-[var(--accent)]" />
              Approval Requests
            </h3>
            <p className="text-xs text-[var(--text-muted)]">Approve or deny end-user installation requests for gated apps.</p>
          </div>
          <div className="flex items-center gap-2">
            {['All', 'pending', 'approved', 'denied'].map(s => (
              <button
                key={s}
                type="button"
                onClick={() => setStatusFilter(s)}
                className={`px-2.5 py-1 rounded text-xs font-medium capitalize cursor-pointer border ${
                  statusFilter === s
                    ? 'bg-[var(--accent)] text-black border-transparent font-semibold'
                    : 'bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]'
                }`}
              >
                {s}
              </button>
            ))}
            <button
              type="button"
              onClick={load}
              className="p-1.5 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
              title="Refresh"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            </button>
          </div>
        </div>

        {error && (
          <div className="text-xs px-3 py-2 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-400">{error}</div>
        )}

        {requests.length === 0 ? (
          <div className="text-center py-8 text-xs text-[var(--text-muted)]">
            {loading ? 'Loading approval requests...' : 'No approval requests yet.'}
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-xs">
              <thead>
                <tr className="border-b border-[var(--border)] text-[var(--text-muted)] text-left">
                  <th className="py-2 pr-3 font-medium">App</th>
                  <th className="py-2 pr-3 font-medium">Device</th>
                  <th className="py-2 pr-3 font-medium">Requested By</th>
                  <th className="py-2 pr-3 font-medium">Requested</th>
                  <th className="py-2 pr-3 font-medium">Status</th>
                  <th className="py-2 font-medium text-right">Action</th>
                </tr>
              </thead>
              <tbody>
                {requests.map(r => (
                  <tr key={r.id} className="border-b border-[var(--border)]/50">
                    <td className="py-2.5 pr-3 font-medium text-[var(--text-primary)]">{r.appName}</td>
                    <td className="py-2.5 pr-3 text-[var(--text-muted)]">{r.deviceName || r.deviceId}</td>
                    <td className="py-2.5 pr-3 text-[var(--text-muted)]">{r.requestedBy}</td>
                    <td className="py-2.5 pr-3 text-[var(--text-muted)] font-mono text-[11px]">{new Date(r.createdAtUtc).toLocaleString()}</td>
                    <td className="py-2.5 pr-3">
                      <span className={`px-2 py-0.5 rounded-full text-[10px] font-semibold capitalize ${
                        r.status === 'approved' ? 'bg-emerald-500/10 text-emerald-400' :
                        r.status === 'denied' ? 'bg-rose-500/10 text-rose-400' :
                        'bg-amber-500/10 text-amber-400'
                      }`}>
                        {r.status}
                      </span>
                    </td>
                    <td className="py-2.5 text-right">
                      {r.status === 'pending' ? (
                        <div className="inline-flex items-center gap-1.5">
                          <button
                            type="button"
                            disabled={busyId === r.id}
                            onClick={() => handleResolve(r.id, true)}
                            className="inline-flex items-center gap-1 px-2.5 py-1 rounded bg-emerald-600 hover:bg-emerald-500 text-white text-[11px] font-semibold cursor-pointer disabled:opacity-50"
                          >
                            <Check className="w-3 h-3" />
                            Approve
                          </button>
                          <button
                            type="button"
                            disabled={busyId === r.id}
                            onClick={() => handleResolve(r.id, false)}
                            className="inline-flex items-center gap-1 px-2.5 py-1 rounded bg-rose-600 hover:bg-rose-500 text-white text-[11px] font-semibold cursor-pointer disabled:opacity-50"
                          >
                            <X className="w-3 h-3" />
                            Deny
                          </button>
                        </div>
                      ) : (
                        <span className="text-[11px] text-[var(--text-muted)]">{r.resolvedBy || '-'}</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-4 space-y-3">
        <div>
          <h4 className="text-xs font-semibold text-[var(--text-primary)]">Per-App Approval Policy</h4>
          <p className="text-[11px] text-[var(--text-muted)]">Toggle which published apps require admin approval before end-users can install them.</p>
        </div>
        {apps.length === 0 ? (
          <p className="text-xs text-[var(--text-muted)]">No apps published in this organization yet.</p>
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-2">
            {apps.map(app => {
              const required = policyIds.has(app.id);
              return (
                <button
                  key={app.id}
                  type="button"
                  onClick={() => handleTogglePolicy(app.id)}
                  className={`flex items-center justify-between px-3 py-2 rounded-lg border text-left text-xs cursor-pointer transition-colors ${
                    required
                      ? 'border-amber-500/40 bg-amber-500/10 text-[var(--text-primary)]'
                      : 'border-[var(--border)] bg-[var(--input-bg)] text-[var(--text-muted)]'
                  }`}
                >
                  <span className="truncate font-medium">{app.name}</span>
                  <span className={`text-[10px] font-semibold px-2 py-0.5 rounded-full shrink-0 ml-2 ${
                    required ? 'bg-amber-500/20 text-amber-300' : 'bg-[var(--bg-surface)] text-[var(--text-muted)]'
                  }`}>
                    {required ? 'Approval On' : 'Auto'}
                  </span>
                </button>
              );
            })}
          </div>
        )}
      </div>
    </div>
  );
}

export function SelfServiceHistoryPanel() {
  const [events, setEvents] = useState<any[]>([]);
  const [statusFilter, setStatusFilter] = useState('All');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await api.getSelfServiceHistory(statusFilter, 200);
      setEvents(data);
    } catch (err: any) {
      setError(err?.message || 'Failed to load deployment history.');
    } finally {
      setLoading(false);
    }
  }, [statusFilter]);

  useEffect(() => {
    load();
  }, [load]);

  return (
    <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-4 space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h3 className="text-sm font-semibold text-[var(--text-primary)] flex items-center gap-2">
            <History className="w-4 h-4 text-[var(--accent)]" />
            Deployment Audit History
          </h3>
          <p className="text-xs text-[var(--text-muted)]">Every install and uninstall attempt across your organization.</p>
        </div>
        <div className="flex items-center gap-2">
          {['All', 'installed', 'uninstalled', 'failed', 'queued'].map(s => (
            <button
              key={s}
              type="button"
              onClick={() => setStatusFilter(s)}
              className={`px-2.5 py-1 rounded text-xs font-medium capitalize cursor-pointer border ${
                statusFilter === s
                  ? 'bg-[var(--accent)] text-black border-transparent font-semibold'
                  : 'bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]'
              }`}
            >
              {s}
            </button>
          ))}
          <button
            type="button"
            onClick={load}
            className="p-1.5 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
            title="Refresh"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </div>

      {error && (
        <div className="text-xs px-3 py-2 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-400">{error}</div>
      )}

      {events.length === 0 ? (
        <div className="text-center py-8 text-xs text-[var(--text-muted)]">
          {loading ? 'Loading deployment history...' : 'No deployment events recorded yet.'}
        </div>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-xs">
            <thead>
              <tr className="border-b border-[var(--border)] text-[var(--text-muted)] text-left">
                <th className="py-2 pr-3 font-medium">App</th>
                <th className="py-2 pr-3 font-medium">Device</th>
                <th className="py-2 pr-3 font-medium">Action</th>
                <th className="py-2 pr-3 font-medium">Requested By</th>
                <th className="py-2 pr-3 font-medium">Status</th>
                <th className="py-2 pr-3 font-medium">Details</th>
                <th className="py-2 font-medium text-right">Updated</th>
              </tr>
            </thead>
            <tbody>
              {events.map(ev => (
                <tr key={ev.id} className="border-b border-[var(--border)]/50">
                  <td className="py-2.5 pr-3 font-medium text-[var(--text-primary)]">{ev.appName}</td>
                  <td className="py-2.5 pr-3 text-[var(--text-muted)]">{ev.deviceName || ev.deviceId}</td>
                  <td className="py-2.5 pr-3 capitalize text-[var(--text-muted)]">{ev.action}</td>
                  <td className="py-2.5 pr-3 text-[var(--text-muted)]">{ev.requestedBy}</td>
                  <td className="py-2.5 pr-3">
                    <span className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold capitalize ${
                      ev.state === 'installed' || ev.state === 'uninstalled' ? 'bg-emerald-500/10 text-emerald-400' :
                      ev.state === 'failed' ? 'bg-rose-500/10 text-rose-400' :
                      'bg-sky-500/10 text-sky-400'
                    }`}>
                      {ev.state === 'installed' || ev.state === 'uninstalled' ? <CheckCircle2 className="w-3 h-3" /> :
                       ev.state === 'failed' ? <XCircle className="w-3 h-3" /> :
                       <Clock className="w-3 h-3" />}
                      {ev.state}
                    </span>
                  </td>
                  <td className="py-2.5 pr-3 text-[11px] text-rose-400 max-w-[240px] truncate" title={ev.error || ''}>
                    {ev.error || '-'}
                  </td>
                  <td className="py-2.5 text-right font-mono text-[11px] text-[var(--text-muted)]">
                    {new Date(ev.updatedAtUtc).toLocaleString()}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
