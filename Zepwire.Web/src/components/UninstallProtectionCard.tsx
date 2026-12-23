import { useEffect, useState } from 'react';
import { ShieldAlert, Check, Trash2 } from 'lucide-react';
import { Button, Card } from './ui';

interface UninstallProtectionState {
  enabled: boolean;
  hasToken: boolean;
  updatedAtUtc: string | null;
}

export default function UninstallProtectionCard() {
  const [state, setState] = useState<UninstallProtectionState>({
    enabled: false,
    hasToken: false,
    updatedAtUtc: null,
  });
  const [tokenInput, setTokenInput] = useState('');
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ type: 'ok' | 'err'; text: string } | null>(null);

  const getHeaders = () => {
    const headers: Record<string, string> = {
      'Content-Type': 'application/json',
      'X-Requested-With': 'XMLHttpRequest',
    };
    const activeOrgId = localStorage.getItem('activeOrgId');
    if (activeOrgId) {
      headers['X-OrganizationId'] = activeOrgId;
    }
    return headers;
  };

  const loadSettings = async () => {
    setLoading(true);
    setMessage(null);
    try {
      const res = await fetch('/api/UninstallProtection', {
        method: 'GET',
        headers: getHeaders(),
        credentials: 'include',
      });
      if (!res.ok) throw new Error('Failed to load uninstall protection settings.');
      const data = await res.json();
      setState({
        enabled: Boolean(data.enabled),
        hasToken: Boolean(data.hasToken),
        updatedAtUtc: data.updatedAtUtc || null,
      });
    } catch (err) {
      setMessage({ type: 'err', text: err instanceof Error ? err.message : 'Unable to load settings.' });
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadSettings();
    const onOrgSwitch = () => loadSettings();
    window.addEventListener('zepwire_org_switched', onOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', onOrgSwitch);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const handleSave = async (nextEnabled: boolean, clearToken: boolean = false) => {
    setSaving(true);
    setMessage(null);
    try {
      const res = await fetch('/api/UninstallProtection', {
        method: 'PUT',
        headers: getHeaders(),
        credentials: 'include',
        body: JSON.stringify({
          enabled: nextEnabled,
          token: clearToken ? '' : tokenInput.trim(),
          clearToken,
        }),
      });
      if (!res.ok) {
        const errText = await res.text();
        throw new Error(errText || 'Failed to save uninstall protection settings.');
      }
      const data = await res.json();
      setState({
        enabled: Boolean(data.enabled),
        hasToken: Boolean(data.hasToken),
        updatedAtUtc: data.updatedAtUtc || null,
      });
      setTokenInput('');
      setMessage({
        type: 'ok',
        text: clearToken
          ? 'Uninstall token cleared and protection disabled.'
          : 'Uninstall protection settings saved for this organization.',
      });
    } catch (err) {
      setMessage({ type: 'err', text: err instanceof Error ? err.message : 'Failed to save settings.' });
    } finally {
      setSaving(false);
    }
  };

  return (
    <Card className="p-5 space-y-4">
      <div className="flex items-start justify-between gap-4">
        <div className="flex items-start gap-3">
          <div className="p-2 rounded-lg bg-[var(--accent)]/10 text-[var(--accent)] shrink-0">
            <ShieldAlert size={18} />
          </div>
          <div>
            <h3 className="text-sm font-semibold text-[var(--text-primary)]">
              Agent Uninstall Protection (Tamper Guard)
            </h3>
            <p className="text-xs text-[var(--text-muted)] mt-0.5">
              Require an organization-specific uninstall password/token (plus macOS admin approval) for manual uninstalls via <span className="font-mono">Uninstall Zepwire.app</span>. Remote uninstall from the admin dashboard always works silently.
            </p>
          </div>
        </div>
        <label className="inline-flex items-center gap-2 text-xs font-medium text-[var(--text-primary)] cursor-pointer shrink-0">
          <input
            type="checkbox"
            checked={state.enabled}
            disabled={loading || saving}
            onChange={(e) => setState(prev => ({ ...prev, enabled: e.target.checked }))}
            className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4"
          />
          <span>{state.enabled ? 'Enabled' : 'Disabled'}</span>
        </label>
      </div>

      <div className="grid gap-3 sm:grid-cols-[1fr_auto_auto] items-end">
        <div>
          <label className="block text-xs font-medium text-[var(--text-secondary)] mb-1">
            {state.hasToken ? 'Rotate Uninstall Token / Password (min 8 chars)' : 'Set Uninstall Token / Password (min 8 chars)'}
          </label>
          <input
            type="password"
            value={tokenInput}
            onChange={(e) => setTokenInput(e.target.value)}
            placeholder={state.hasToken ? '•••••••• (already configured — enter new to rotate)' : 'Enter strong token or password'}
            disabled={loading || saving}
            className="w-full px-3 py-2 text-xs rounded-lg border border-[var(--border)] bg-[var(--bg-primary)] text-[var(--text-primary)] focus:outline-none focus:ring-2 focus:ring-[var(--ring)]"
          />
        </div>
        <Button
          variant="primary"
          size="sm"
          type="button"
          disabled={loading || saving}
          onClick={() => handleSave(state.enabled, false)}
        >
          <Check size={13} className="mr-1.5" />
          <span>{saving ? 'Saving...' : 'Save'}</span>
        </Button>
        {state.hasToken && (
          <Button
            variant="outline"
            size="sm"
            type="button"
            disabled={loading || saving}
            onClick={() => handleSave(false, true)}
          >
            <Trash2 size={13} className="mr-1.5" />
            <span>Clear</span>
          </Button>
        )}
      </div>

      {state.updatedAtUtc && (
        <p className="text-[11px] text-[var(--text-muted)]">
          Status: {state.hasToken ? 'Token configured (stored as salted PBKDF2-SHA256 hash)' : 'No token set'} · Last updated {new Date(state.updatedAtUtc).toLocaleString()}
        </p>
      )}

      {message && (
        <p className={`text-xs font-medium ${message.type === 'ok' ? 'text-emerald-600 dark:text-emerald-400' : 'text-red-600 dark:text-red-400'}`}>
          {message.text}
        </p>
      )}
    </Card>
  );
}
