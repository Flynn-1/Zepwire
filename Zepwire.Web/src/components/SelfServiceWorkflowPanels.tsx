import React, { useState, useEffect, useCallback } from 'react';
import { RefreshCw, Check, X, ShieldCheck, History, Clock, CheckCircle2, XCircle, Sparkles, ArrowUp, ArrowDown } from 'lucide-react';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';

interface AppSummary {
  id: string;
  name: string;
  targetOS?: string;
}

interface ApprovalRequest {
  id: string;
  appName: string;
  deviceId: string;
  deviceName?: string;
  requestedBy: string;
  createdAtUtc: string;
  status: string;
  resolvedBy?: string;
}

interface DeploymentEvent {
  id: string;
  appName: string;
  deviceId: string;
  deviceName?: string;
  action: string;
  requestedBy: string;
  state: string;
  error?: string;
  updatedAtUtc: string;
}

function getErrorMessage(err: unknown, fallback: string): string {
  return err instanceof Error && err.message ? err.message : fallback;
}

export function SelfServiceApprovalsPanel({ apps }: { apps: AppSummary[] }) {
  const [requests, setRequests] = useState<ApprovalRequest[]>([]);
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
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to load approvals.'));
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
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to update approval rule.'));
    }
  };

  const handleResolve = async (id: string, approve: boolean) => {
    setBusyId(id);
    setError(null);
    try {
      if (approve) await api.approveSelfServiceRequest(id);
      else await api.denySelfServiceRequest(id);
      await load();
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to update request.'));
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

const GRADIENT_PRESETS = [
  { name: 'Apple Blue', start: '#007AFF', end: '#0055D4' },
  { name: 'Midnight', start: '#1E293B', end: '#0F172A' },
  { name: 'Emerald', start: '#059669', end: '#065F46' },
  { name: 'Violet', start: '#7C3AED', end: '#4C1D95' },
  { name: 'Sunset', start: '#EA580C', end: '#9A3412' },
];

export function SelfServiceFeaturedPanel({ apps }: { apps: AppSummary[] }) {
  const [featuredIds, setFeaturedIds] = useState<string[]>([]);
  const [autoRotateSeconds, setAutoRotateSeconds] = useState<number>(6);
  const [badgeText, setBadgeText] = useState('FEATURED APP');
  const [gradientStart, setGradientStart] = useState('#007AFF');
  const [gradientEnd, setGradientEnd] = useState('#0055D4');
  const [backgroundImageUrl, setBackgroundImageUrl] = useState<string | null>(null);
  const [customBanners, setCustomBanners] = useState<Array<{
    id: string;
    badgeText: string;
    title: string;
    subtitle: string;
    buttonText?: string | null;
    actionUrl?: string | null;
  }>>([]);
  const [newBannerTitle, setNewBannerTitle] = useState('');
  const [newBannerSubtitle, setNewBannerSubtitle] = useState('');
  const [newBannerBadge, setNewBannerBadge] = useState('ANNOUNCEMENT');
  const [newBannerBtn, setNewBannerBtn] = useState('');
  const [newBannerUrl, setNewBannerUrl] = useState('');
  const [uploadingBg, setUploadingBg] = useState(false);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [savedMsg, setSavedMsg] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let mounted = true;
    (async () => {
      try {
        const cfg = await api.getSelfServiceFeatured();
        if (mounted) {
          setFeaturedIds(cfg.featuredAppIds || []);
          setAutoRotateSeconds(typeof cfg.autoRotateSeconds === 'number' ? cfg.autoRotateSeconds : 6);
          setBadgeText(cfg.badgeText || 'FEATURED APP');
          setGradientStart(cfg.gradientStart || '#007AFF');
          setGradientEnd(cfg.gradientEnd || '#0055D4');
          setBackgroundImageUrl(cfg.backgroundImageUrl || null);
          setCustomBanners(cfg.customBanners || []);
        }
      } catch (err: unknown) {
        if (mounted) setError(getErrorMessage(err, 'Failed to load featured config.'));
      } finally {
        if (mounted) setLoading(false);
      }
    })();
    return () => { mounted = false; };
  }, []);

  const toggleFeatured = (appId: string) => {
    setSavedMsg(null);
    setFeaturedIds(prev => prev.includes(appId) ? prev.filter(id => id !== appId) : [...prev, appId]);
  };

  const move = (idx: number, dir: -1 | 1) => {
    setSavedMsg(null);
    setFeaturedIds(prev => {
      const next = [...prev];
      const target = idx + dir;
      if (target < 0 || target >= next.length) return prev;
      [next[idx], next[target]] = [next[target], next[idx]];
      return next;
    });
  };

  const handleUploadBg = async (file: File | null) => {
    if (!file) return;
    setUploadingBg(true);
    setError(null);
    setSavedMsg(null);
    try {
      const res = await api.uploadFeaturedBackground(file);
      setBackgroundImageUrl(res.backgroundImageUrl);
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to upload background image.'));
    } finally {
      setUploadingBg(false);
    }
  };

  const addCustomBanner = () => {
    if (!newBannerTitle.trim()) return;
    setSavedMsg(null);
    setCustomBanners(prev => [...prev, {
      id: `banner-${Date.now()}`,
      badgeText: newBannerBadge.trim() || 'ANNOUNCEMENT',
      title: newBannerTitle.trim(),
      subtitle: newBannerSubtitle.trim(),
      buttonText: newBannerBtn.trim() || null,
      actionUrl: newBannerUrl.trim() || null,
    }]);
    setNewBannerTitle('');
    setNewBannerSubtitle('');
    setNewBannerBtn('');
    setNewBannerUrl('');
  };

  const handleSave = async () => {
    setSaving(true);
    setError(null);
    setSavedMsg(null);
    try {
      await api.saveSelfServiceFeatured({
        featuredAppIds: featuredIds,
        autoRotateSeconds,
        badgeText,
        gradientStart,
        gradientEnd,
        backgroundImageUrl,
        customBanners,
      });
      setSavedMsg('Saved! Endpoints update automatically on next open/sync — no reinstall required.');
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to save featured showcase.'));
    } finally {
      setSaving(false);
    }
  };

  const appById = new Map(apps.map(a => [a.id, a]));
  const previewTitle = featuredIds.length > 0
    ? (appById.get(featuredIds[0])?.name || 'Featured App')
    : (customBanners[0]?.title || apps[0]?.name || 'Featured App');
  const previewSubtitle = customBanners.length > 0 && featuredIds.length === 0
    ? customBanners[0].subtitle
    : 'Vertical stacked-card carousel preview';

  return (
    <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-5 space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="min-w-0 flex-1">
          <h3 className="text-sm font-semibold text-[var(--text-primary)] flex items-center gap-2">
            <Sparkles className="w-4 h-4 text-[var(--accent)]" />
            Featured App Showcase
          </h3>
          <p className="text-xs text-[var(--text-muted)]">
            Customize apps, announcement banners, colors, and background image live — zero reinstall required.
          </p>
        </div>
        <div className="flex items-center gap-2.5 shrink-0">
          <label className="text-xs text-[var(--text-muted)] whitespace-nowrap">Auto-rotate:</label>
          <CustomSelect
            value={String(autoRotateSeconds)}
            onChange={(val) => { setSavedMsg(null); setAutoRotateSeconds(Number(val)); }}
            searchable={false}
            className="w-[125px] shrink-0"
            options={[
              { value: '0', label: 'Off' },
              { value: '4', label: 'Every 4s' },
              { value: '6', label: 'Every 6s' },
              { value: '8', label: 'Every 8s' },
              { value: '12', label: 'Every 12s' },
            ]}
          />
          <button
            type="button"
            onClick={handleSave}
            disabled={saving || loading}
            className="h-9 px-4 rounded-[10px] bg-[var(--accent)] text-black text-xs font-semibold hover:opacity-90 disabled:opacity-50 cursor-pointer whitespace-nowrap shrink-0"
          >
            {saving ? 'Saving...' : 'Save'}
          </button>
        </div>
      </div>

      {error && <div className="text-xs px-3 py-2 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-400">{error}</div>}
      {savedMsg && <div className="text-xs px-3 py-2 rounded-lg bg-emerald-500/10 border border-emerald-500/20 text-emerald-400">{savedMsg}</div>}

      {/* Live Preview */}
      <div className="relative pt-1 pb-3">
        <div
          className="absolute inset-x-4 bottom-0 h-16 rounded-xl opacity-45 scale-[0.97]"
          style={{ background: `linear-gradient(135deg, ${gradientStart}, ${gradientEnd})` }}
        />
        <div
          className="relative rounded-xl p-5 overflow-hidden shadow-lg"
          style={{
            background: backgroundImageUrl
              ? `linear-gradient(90deg, rgba(0,0,0,0.68), rgba(0,0,0,0.35)), url(${backgroundImageUrl}) center/cover`
              : `linear-gradient(135deg, ${gradientStart}, ${gradientEnd})`,
          }}
        >
          <span className="inline-block px-2 py-0.5 rounded bg-white/20 text-[10px] font-bold tracking-wider text-white">
            {badgeText || 'FEATURED APP'}
          </span>
          <h4 className="text-lg font-bold text-white mt-2">{previewTitle}</h4>
          <p className="text-xs text-white/85 mt-0.5">{previewSubtitle}</p>
        </div>
      </div>

      {/* Theme & Background Controls */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-4 border-t border-[var(--border)] pt-4">
        <div className="space-y-1.5">
          <label className="text-xs font-medium text-[var(--text-muted)]">Badge Label</label>
          <input
            type="text"
            value={badgeText}
            onChange={(e) => { setSavedMsg(null); setBadgeText(e.target.value); }}
            placeholder="FEATURED APP"
            className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-2.5 py-1.5 text-xs text-[var(--text-primary)] outline-none"
          />
        </div>
        <div className="space-y-1.5">
          <label className="text-xs font-medium text-[var(--text-muted)]">Gradient Theme</label>
          <div className="flex flex-wrap items-center gap-1.5">
            {GRADIENT_PRESETS.map(p => (
              <button
                key={p.name}
                type="button"
                title={p.name}
                onClick={() => { setSavedMsg(null); setGradientStart(p.start); setGradientEnd(p.end); setBackgroundImageUrl(null); }}
                className="w-6 h-6 rounded-full border border-white/20 cursor-pointer"
                style={{ background: `linear-gradient(135deg, ${p.start}, ${p.end})` }}
              />
            ))}
            <input type="color" value={gradientStart} onChange={(e) => { setSavedMsg(null); setGradientStart(e.target.value); }} className="w-6 h-6 rounded cursor-pointer bg-transparent" title="Start color" />
            <input type="color" value={gradientEnd} onChange={(e) => { setSavedMsg(null); setGradientEnd(e.target.value); }} className="w-6 h-6 rounded cursor-pointer bg-transparent" title="End color" />
          </div>
        </div>
        <div className="space-y-1.5">
          <label className="text-xs font-medium text-[var(--text-muted)]">Custom Background Image (Optional)</label>
          <div className="flex items-center gap-2">
            <input
              type="file"
              accept=".png,.jpg,.jpeg,.webp"
              onChange={(e) => handleUploadBg(e.target.files?.[0] || null)}
              disabled={uploadingBg}
              className="flex-1 text-[11px] text-[var(--text-muted)] file:mr-2 file:py-1 file:px-2 file:rounded file:border-0 file:text-[11px] file:bg-[var(--input-bg)] file:text-[var(--text-primary)]"
            />
            {backgroundImageUrl && (
              <button type="button" onClick={() => { setSavedMsg(null); setBackgroundImageUrl(null); }} className="text-[11px] text-rose-400 hover:underline cursor-pointer">
                Clear
              </button>
            )}
          </div>
        </div>
      </div>

      {/* Featured Apps Selector */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-4 border-t border-[var(--border)] pt-4">
        <div className="space-y-2">
          <h4 className="text-xs font-semibold text-[var(--text-primary)]">App Slide Order ({featuredIds.length})</h4>
          {featuredIds.length === 0 ? (
            <p className="text-xs text-[var(--text-muted)] p-4 rounded-lg border border-dashed border-[var(--border)]">
              No custom featured apps selected — endpoints will default to the first app in the catalog.
            </p>
          ) : (
            <div className="space-y-1.5">
              {featuredIds.map((id, idx) => {
                const app = appById.get(id);
                return (
                  <div key={id} className="flex items-center justify-between px-3 py-2 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs">
                    <span className="truncate font-medium text-[var(--text-primary)]">{idx + 1}. {app ? app.name : id}</span>
                    <div className="flex items-center gap-1 shrink-0 ml-2">
                      <button type="button" onClick={() => move(idx, -1)} disabled={idx === 0} className="p-1 rounded hover:bg-[var(--border)]/40 disabled:opacity-30 cursor-pointer" title="Move up"><ArrowUp className="w-3.5 h-3.5" /></button>
                      <button type="button" onClick={() => move(idx, 1)} disabled={idx === featuredIds.length - 1} className="p-1 rounded hover:bg-[var(--border)]/40 disabled:opacity-30 cursor-pointer" title="Move down"><ArrowDown className="w-3.5 h-3.5" /></button>
                      <button type="button" onClick={() => toggleFeatured(id)} className="p-1 rounded text-rose-400 hover:bg-rose-500/10 cursor-pointer" title="Remove"><X className="w-3.5 h-3.5" /></button>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>

        <div className="space-y-2">
          <h4 className="text-xs font-semibold text-[var(--text-primary)]">Available Apps</h4>
          <div className="space-y-1.5 max-h-[240px] overflow-y-auto pr-1">
            {apps.map(app => {
              const selected = featuredIds.includes(app.id);
              return (
                <button
                  key={app.id}
                  type="button"
                  onClick={() => toggleFeatured(app.id)}
                  className={`w-full flex items-center justify-between px-3 py-2 rounded-lg border text-left text-xs cursor-pointer transition-colors ${
                    selected
                      ? 'border-[var(--accent)]/40 bg-[var(--accent)]/10 text-[var(--text-primary)]'
                      : 'border-[var(--border)] bg-[var(--input-bg)] text-[var(--text-muted)]'
                  }`}
                >
                  <span className="truncate font-medium">{app.name}</span>
                  <span className={`text-[10px] font-semibold px-2 py-0.5 rounded-full shrink-0 ml-2 ${
                    selected ? 'bg-[var(--accent)] text-black' : 'bg-[var(--bg-surface)] text-[var(--text-muted)]'
                  }`}>
                    {selected ? 'Featured' : '+ Feature'}
                  </span>
                </button>
              );
            })}
          </div>
        </div>
      </div>

      {/* Custom Announcement Banners */}
      <div className="space-y-3 border-t border-[var(--border)] pt-4">
        <div>
          <h4 className="text-xs font-semibold text-[var(--text-primary)]">Custom Announcement Banners (No App Required)</h4>
          <p className="text-[11px] text-[var(--text-muted)]">Add standalone IT notices or promo slides that rotate alongside your featured apps.</p>
        </div>
        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-5 gap-2">
          <input type="text" placeholder="Badge (e.g. IT NOTICE)" value={newBannerBadge} onChange={(e) => setNewBannerBadge(e.target.value)} className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-2.5 py-1.5 text-xs text-[var(--text-primary)] outline-none" />
          <input type="text" placeholder="Headline *" value={newBannerTitle} onChange={(e) => setNewBannerTitle(e.target.value)} className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-2.5 py-1.5 text-xs text-[var(--text-primary)] outline-none" />
          <input type="text" placeholder="Subtitle" value={newBannerSubtitle} onChange={(e) => setNewBannerSubtitle(e.target.value)} className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-2.5 py-1.5 text-xs text-[var(--text-primary)] outline-none" />
          <input type="text" placeholder="Button label (optional)" value={newBannerBtn} onChange={(e) => setNewBannerBtn(e.target.value)} className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-2.5 py-1.5 text-xs text-[var(--text-primary)] outline-none" />
          <div className="flex gap-1.5">
            <input type="url" placeholder="https://... (optional)" value={newBannerUrl} onChange={(e) => setNewBannerUrl(e.target.value)} className="flex-1 min-w-0 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-2.5 py-1.5 text-xs text-[var(--text-primary)] outline-none" />
            <button type="button" onClick={addCustomBanner} className="px-3 py-1.5 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] text-xs font-semibold hover:bg-[var(--border)]/40 cursor-pointer shrink-0">Add</button>
          </div>
        </div>
        {customBanners.length > 0 && (
          <div className="space-y-1.5">
            {customBanners.map(b => (
              <div key={b.id} className="flex items-center justify-between px-3 py-2 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs">
                <div className="min-w-0">
                  <span className="font-mono text-[10px] text-[var(--accent)] mr-2">{b.badgeText}</span>
                  <span className="font-medium text-[var(--text-primary)]">{b.title}</span>
                  {b.subtitle && <span className="text-[var(--text-muted)] ml-2">— {b.subtitle}</span>}
                </div>
                <button type="button" onClick={() => { setSavedMsg(null); setCustomBanners(prev => prev.filter(x => x.id !== b.id)); }} className="p-1 text-rose-400 hover:bg-rose-500/10 rounded cursor-pointer"><X className="w-3.5 h-3.5" /></button>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}

export function SelfServiceHistoryPanel() {
  const [events, setEvents] = useState<DeploymentEvent[]>([]);
  const [statusFilter, setStatusFilter] = useState('All');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await api.getSelfServiceHistory(statusFilter, 200);
      setEvents(data);
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to load deployment history.'));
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
