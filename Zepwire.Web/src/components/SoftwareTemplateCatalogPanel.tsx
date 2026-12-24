import React, { useState, useEffect, useCallback } from 'react';
import { Search, RefreshCw, Plus, Check, ShieldCheck, ExternalLink, Package } from 'lucide-react';
import { api } from '../lib/api';

interface TemplateItem {
  id: string;
  source: string;
  name: string;
  token?: string;
  description: string;
  version: string;
  platform: string;
  architecture: string;
  category: string;
  downloadUrl: string;
  sha256Hash?: string;
  homepage?: string;
  iconUrl?: string;
}

interface CatalogStatus {
  totalCount: number;
  macCount: number;
  windowsCount: number;
  linuxCount: number;
  isSyncing: boolean;
  lastSyncedAtUtc?: string;
  lastError?: string;
}

interface Props {
  onPublished: () => void;
  existingAppKeys: Set<string>;
  deviceGroups: Array<{ id: string; name: string }>;
}

const PLATFORM_TABS = ['All', 'MacOS', 'Windows', 'Linux'];

export default function SoftwareTemplateCatalogPanel({ onPublished, existingAppKeys, deviceGroups }: Props) {
  const [query, setQuery] = useState('');
  const [debouncedQuery, setDebouncedQuery] = useState('');
  const [platform, setPlatform] = useState('All');
  const [targetGroupId, setTargetGroupId] = useState('');
  const [page, setPage] = useState(1);
  const [items, setItems] = useState<TemplateItem[]>([]);
  const [total, setTotal] = useState(0);
  const [status, setStatus] = useState<CatalogStatus | null>(null);
  const [loading, setLoading] = useState(true);
  const [syncing, setSyncing] = useState(false);
  const [publishingId, setPublishingId] = useState<string | null>(null);
  const [publishedIds, setPublishedIds] = useState<Set<string>>(new Set());
  const [error, setError] = useState<string | null>(null);

  const pageSize = 24;

  useEffect(() => {
    const t = setTimeout(() => {
      setDebouncedQuery(query);
      setPage(1);
    }, 220);
    return () => clearTimeout(t);
  }, [query]);

  const loadTemplates = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await api.getSoftwareTemplates({ q: debouncedQuery, platform, page, pageSize });
      setItems(res.items);
      setTotal(res.total);
      setStatus(res.status);
    } catch (err: any) {
      setError(err?.message || 'Failed to load software template catalog.');
    } finally {
      setLoading(false);
    }
  }, [debouncedQuery, platform, page]);

  useEffect(() => {
    loadTemplates();
  }, [loadTemplates]);

  const handleSync = async () => {
    setSyncing(true);
    setError(null);
    try {
      const nextStatus = await api.syncSoftwareTemplates();
      setStatus(nextStatus);
      await loadTemplates();
    } catch (err: any) {
      setError(err?.message || 'Catalog sync failed.');
    } finally {
      setSyncing(false);
    }
  };

  const handlePublish = async (tpl: TemplateItem) => {
    setPublishingId(tpl.id);
    setError(null);
    try {
      await api.publishSoftwareTemplate(tpl.id, targetGroupId || undefined);
      setPublishedIds(prev => new Set(prev).add(tpl.id));
      onPublished();
    } catch (err: any) {
      setError(err?.message || `Failed to publish ${tpl.name}`);
    } finally {
      setPublishingId(null);
    }
  };

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  return (
    <div className="space-y-4">
      <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-4 flex flex-col gap-3">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h3 className="text-sm font-semibold text-[var(--text-primary)] flex items-center gap-2">
              <Package className="w-4 h-4 text-[var(--accent)]" />
              Global Software Template Library
              {status && status.totalCount > 0 && (
                <span className="text-[11px] font-mono px-2 py-0.5 rounded-full bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-muted)]">
                  {status.totalCount.toLocaleString()} apps
                </span>
              )}
              {status && status.totalCount > 0 && (
                <span className="text-[10px] font-mono text-[var(--text-muted)]">
                  macOS {status.macCount.toLocaleString()} · Win {status.windowsCount.toLocaleString()} · Linux {status.linuxCount.toLocaleString()}
                </span>
              )}
            </h3>
            <p className="text-xs text-[var(--text-muted)] mt-0.5">
              One-click publish verified apps from Homebrew Cask (macOS), Winget (Windows), and Flathub (Linux).
              {status?.lastSyncedAtUtc && (
                <> · Last synced {new Date(status.lastSyncedAtUtc).toLocaleString()}</>
              )}
            </p>
          </div>
          <button
            type="button"
            onClick={handleSync}
            disabled={syncing || status?.isSyncing}
            className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs font-medium text-[var(--text-primary)] hover:bg-[var(--border)]/40 disabled:opacity-50 cursor-pointer"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${syncing || status?.isSyncing ? 'animate-spin' : ''}`} />
            {syncing || status?.isSyncing ? 'Syncing...' : 'Sync Catalog'}
          </button>
        </div>

        <div className="flex flex-wrap items-center gap-2.5">
          <div className="relative flex-1 min-w-[220px]">
            <Search className="w-3.5 h-3.5 text-[var(--text-muted)] absolute left-3 top-1/2 -translate-y-1/2" />
            <input
              type="text"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="Search 7,500+ apps (e.g. Chrome, Slack, Figma, VLC, Zoom...)"
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg pl-8 pr-3 py-1.5 text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none"
            />
          </div>
          <div className="flex items-center gap-1 bg-[var(--input-bg)] p-1 rounded-lg border border-[var(--border)]">
            {PLATFORM_TABS.map(p => (
              <button
                key={p}
                type="button"
                onClick={() => { setPlatform(p); setPage(1); }}
                className={`px-2.5 py-1 rounded text-xs font-medium cursor-pointer transition-colors ${
                  platform === p
                    ? 'bg-[var(--accent)] text-black font-semibold'
                    : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                }`}
              >
                {p === 'MacOS' ? 'macOS' : p}
              </button>
            ))}
          </div>
          {deviceGroups.length > 0 && (
            <select
              value={targetGroupId}
              onChange={(e) => setTargetGroupId(e.target.value)}
              className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-2.5 py-1.5 text-xs text-[var(--text-primary)] outline-none"
              title="Target device group when publishing"
            >
              <option value="">Publish to: All Devices</option>
              {deviceGroups.map(g => (
                <option key={g.id} value={g.id}>Group: {g.name}</option>
              ))}
            </select>
          )}
        </div>

        {error && (
          <div className="text-xs px-3 py-2 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-400">
            {error}
          </div>
        )}
      </div>

      {loading ? (
        <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-10 text-center text-xs text-[var(--text-muted)]">
          Loading software templates...
        </div>
      ) : items.length === 0 ? (
        <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-10 text-center space-y-2">
          <p className="text-sm font-medium text-[var(--text-primary)]">
            {status?.totalCount === 0 ? 'Template catalog has not synced yet.' : 'No matching templates found.'}
          </p>
          <p className="text-xs text-[var(--text-muted)]">
            {status?.totalCount === 0 ? 'Click "Sync Catalog" above to fetch 7,500+ apps.' : 'Try a different search term or platform filter.'}
          </p>
        </div>
      ) : (
        <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-3">
          {items.map(tpl => {
            const key = `${tpl.name.toLowerCase()}::${tpl.platform.toLowerCase()}`;
            const alreadyPublished = publishedIds.has(tpl.id) || existingAppKeys.has(key);
            return (
              <div
                key={tpl.id}
                className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-4 flex flex-col justify-between gap-3 hover:border-[var(--accent)]/40 transition-colors"
              >
                <div className="space-y-1.5">
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <h4 className="text-xs font-semibold text-[var(--text-primary)] truncate">{tpl.name}</h4>
                      <div className="flex items-center gap-1.5 mt-0.5 flex-wrap">
                        <span className="text-[10px] font-mono px-1.5 py-0.5 rounded bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-muted)]">
                          {tpl.platform === 'MacOS' ? 'macOS' : tpl.platform}
                        </span>
                        <span className="text-[10px] font-mono px-1.5 py-0.5 rounded bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-muted)]">
                          {tpl.architecture === 'All' ? 'Universal' : tpl.architecture}
                        </span>
                        {tpl.version && (
                          <span className="text-[10px] font-mono text-[var(--text-muted)] truncate max-w-[110px]">
                            v{tpl.version}
                          </span>
                        )}
                        {tpl.sha256Hash && (
                          <span className="text-[10px] flex items-center gap-0.5 text-emerald-400" title={`SHA-256: ${tpl.sha256Hash}`}>
                            <ShieldCheck className="w-3 h-3" />
                            SHA-256
                          </span>
                        )}
                      </div>
                    </div>
                    {tpl.homepage && (
                      <a
                        href={tpl.homepage}
                        target="_blank"
                        rel="noreferrer"
                        className="text-[var(--text-muted)] hover:text-[var(--text-primary)] shrink-0"
                        title="Open vendor homepage"
                      >
                        <ExternalLink className="w-3.5 h-3.5" />
                      </a>
                    )}
                  </div>
                  <p className="text-[11px] text-[var(--text-muted)] line-clamp-2 min-h-[2.2em]">
                    {tpl.description || `${tpl.category} · ${tpl.source}`}
                  </p>
                </div>

                <div className="flex items-center justify-between gap-2 pt-2 border-t border-[var(--border)]/60">
                  <span className="text-[10px] text-[var(--text-muted)] truncate">{tpl.category} · {tpl.source}</span>
                  <button
                    type="button"
                    disabled={alreadyPublished || publishingId === tpl.id}
                    onClick={() => handlePublish(tpl)}
                    className={`flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-semibold shrink-0 cursor-pointer transition-colors ${
                      alreadyPublished
                        ? 'bg-emerald-500/10 text-emerald-400 border border-emerald-500/20 cursor-default'
                        : 'bg-[var(--accent)] text-black hover:opacity-90 disabled:opacity-50'
                    }`}
                  >
                    {alreadyPublished ? (
                      <>
                        <Check className="w-3 h-3" />
                        Published
                      </>
                    ) : (
                      <>
                        <Plus className="w-3 h-3" />
                        {publishingId === tpl.id ? 'Publishing...' : 'Publish to Org'}
                      </>
                    )}
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      )}

      {total > pageSize && (
        <div className="flex items-center justify-between text-xs text-[var(--text-muted)] pt-1">
          <span>
            Showing {((page - 1) * pageSize + 1).toLocaleString()}–{Math.min(page * pageSize, total).toLocaleString()} of {total.toLocaleString()}
          </span>
          <div className="flex items-center gap-2">
            <button
              type="button"
              disabled={page <= 1}
              onClick={() => setPage(p => Math.max(1, p - 1))}
              className="px-2.5 py-1 rounded border border-[var(--border)] bg-[var(--bg-surface)] disabled:opacity-40 cursor-pointer"
            >
              Prev
            </button>
            <span className="font-mono">
              {page} / {totalPages}
            </span>
            <button
              type="button"
              disabled={page >= totalPages}
              onClick={() => setPage(p => Math.min(totalPages, p + 1))}
              className="px-2.5 py-1 rounded border border-[var(--border)] bg-[var(--bg-surface)] disabled:opacity-40 cursor-pointer"
            >
              Next
            </button>
          </div>
        </div>
      )}
    </div>
  );
}
