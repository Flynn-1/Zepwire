/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
 
/* eslint-disable react-hooks/immutability */
/* eslint-disable react-hooks/exhaustive-deps */
 
 
 
 

import React, { useState, useEffect } from 'react';
import { Key, Plus, Trash2, Edit2, Copy, HelpCircle, Check, X, ShieldAlert } from 'lucide-react';
import { AdminUser } from '../types';
import { api } from '../lib/api';
import { usePermissionProps } from '../hooks/usePermission';
import { PERMISSIONS, isOrganizationAdmin } from '../lib/permissions';
import { Button, Input, Modal, Card } from './ui';

interface ApiToken {
  id: string;
  name: string;
  lastUsed: string | null;
}

export default function ApiKeysView({
  adminUser,
  activeOrgId: propActiveOrgId,
}: {
  adminUser?: AdminUser | null;
  activeOrgId?: string;
} = {}) {
  const [effectiveOrgId, setEffectiveOrgId] = useState<string>(
    () => propActiveOrgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );
  const [apiKeys, setApiKeys] = useState<ApiToken[]>([]);
  const [newKeyName, setNewKeyName] = useState<string>('');
  const [newKeyScope, setNewKeyScope] = useState<number>(1);
  const [newKeyExpiryDays, setNewKeyExpiryDays] = useState<string>('90');
  const [createdSecret, setCreatedSecret] = useState<string | null>(null);
  const [copied, setCopied] = useState<boolean>(false);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [showHelp, setShowHelp] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  // Permission & organization admin guards
  const isOrgAdmin = !adminUser || isOrganizationAdmin(adminUser);
  const { allowed: canCreatePermission, disabledProps: createProps } = usePermissionProps(PERMISSIONS.API_KEYS_CREATE);
  const { allowed: canDeletePermission, disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.API_KEYS_DELETE);
  const canCreateKey = isOrgAdmin && canCreatePermission;
  const canDeleteKey = isOrgAdmin && canDeletePermission;

  // Rename states
  const [renamingKeyId, setRenamingKeyId] = useState<string | null>(null);
  const [renameValue, setRenameValue] = useState<string>('');

  // Delete states
  const [deleteTargetId, setDeleteTargetId] = useState<string | null>(null);
  const [deleteTargetName, setDeleteTargetName] = useState<string>('');

  useEffect(() => {
    if (propActiveOrgId && propActiveOrgId !== effectiveOrgId) {
      setEffectiveOrgId(propActiveOrgId);
    }
  }, [propActiveOrgId]);

  useEffect(() => {
    setCreatedSecret(null);
    fetchKeys(effectiveOrgId);
  }, [effectiveOrgId]);

  useEffect(() => {
    const handleOrgSwitch = (e: Event) => {
      const customEvent = e as CustomEvent<{ orgId?: string }>;
      const nextOrg = customEvent.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setCreatedSecret(null);
      setEffectiveOrgId(nextOrg);
      fetchKeys(nextOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

  const fetchKeys = async (orgId = effectiveOrgId) => {
    try {
      setIsLoading(true);
      const keys = await api.getApiKeys(orgId || undefined);
      setApiKeys(keys);
    } catch (err: any) {
      setError(err.message || 'Failed to fetch API keys');
    } finally {
      setIsLoading(false);
    }
  };

  const handleCreateKey = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canCreateKey || !newKeyName.trim()) return;

    try {
      let expiresAt: string | null = null;
      const days = Number(newKeyExpiryDays);
      if (Number.isFinite(days) && days > 0) {
        expiresAt = new Date(Date.now() + days * 86400 * 1000).toISOString();
      }
      const result = await api.createApiKey(newKeyName.trim(), effectiveOrgId || undefined, newKeyScope, expiresAt);
      api.addActivity({
        type: 'addition',
        text: `Created new API key: ${newKeyName.trim()}`,
        entityName: 'API Keys',
        statusLabel: 'Created'
      });
      setCreatedSecret(result.secret ?? result.Secret);
      setNewKeyName('');
      fetchKeys(effectiveOrgId);
    } catch (err: any) {
      setError(err.message || 'Failed to create API key');
    }
  };

  const handleRename = async (id: string) => {
    if (!canCreateKey || !renameValue.trim()) return;
    try {
      await api.renameApiKey(id, renameValue.trim(), effectiveOrgId || undefined);
      api.addActivity({
        type: 'maintenance',
        text: `Renamed API key to: ${renameValue.trim()}`,
        entityName: 'API Keys',
        statusLabel: 'Renamed'
      });
      setRenamingKeyId(null);
      setRenameValue('');
      fetchKeys(effectiveOrgId);
    } catch (err: any) {
      setError(err.message || 'Failed to rename API key');
    }
  };

  const handleDelete = async () => {
    if (!canDeleteKey || !deleteTargetId) return;
    try {
      await api.deleteApiKey(deleteTargetId, effectiveOrgId || undefined);
      api.addActivity({
        type: 'maintenance',
        text: `Deleted API key`,
        entityName: 'API Keys',
        statusLabel: 'Deleted'
      });
      setDeleteTargetId(null);
      fetchKeys(effectiveOrgId);
    } catch (err: any) {
      setError(err.message || 'Failed to delete API key');
    }
  };

  const copyToClipboard = (text: string) => {
    navigator.clipboard.writeText(text);
    setCopied(true);
    setTimeout(() => setCopied(false), 2000);
  };

  return (
    <div className="w-full space-y-6">
      {/* Header */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 pb-4">
        <div>
          <h2 className="font-sans text-2xl font-bold tracking-tight flex items-center gap-2 text-[var(--text-primary)]">
            <Key size={26} className="text-[var(--text-primary)]" />
            <span>API Keys</span>
          </h2>
          <p className="font-sans text-xs text-[var(--text-muted)] mt-1">
            Generate and manage API keys to authenticate external integrations with the Zepwire API.
          </p>
        </div>

        <Button
          type="button"
          variant="outline"
          onClick={() => setShowHelp(!showHelp)}
          icon={HelpCircle}
        >
          Using API Keys
        </Button>
      </div>

      {/* Help Panel */}
      {showHelp && (
        <div className="bg-[var(--input-bg)] border border-[var(--border)] rounded-xl p-5 shadow-xs text-xs text-[var(--text-primary)] space-y-2 animate-in slide-in-from-top-2">
          <div className="flex justify-between items-center pb-2 border-b border-[var(--border)]">
            <h4 className="font-bold text-[var(--text-primary)] ">How to use API keys</h4>
            <button
              type="button"
              onClick={() => setShowHelp(false)}
              className="text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
            >
              <X size={16} />
            </button>
          </div>
          <p>
            API keys should be added to the request header when making API calls. The header key should be{' '}
            <code className="bg-[var(--bg-surface)] border border-[var(--border)] px-1 py-0.5 rounded font-mono text-[11px]">X-Api-Key</code>, and value should
            be <code className="bg-[var(--bg-surface)] border border-[var(--border)] px-1 py-0.5 rounded font-mono text-[11px]">{"{key-id}:{key-secret}"}</code>. Note
            the colon in between.
          </p>
          <p className="font-mono text-[10px] text-[var(--text-muted)] bg-[var(--bg-surface)] border border-[var(--border)] p-2 rounded">
            Example header:<br />
            X-Api-Key: e5da1c09-e851-4bd4-a8c1-532144b3f894:7uY6h5zBYm4+90pZVek4lD6ewbQ83nKcDpghBfG00hhZu6Ew
          </p>
        </div>
      )}

      {/* Secret Warning Banner */}
      {createdSecret && (
        <div className="bg-amber-500/10 border-2 border-amber-500 rounded-xl p-5 shadow-sm space-y-3">
          <div className="flex items-center gap-2 text-amber-800 dark:text-amber-300">
            <ShieldAlert size={20} className="text-amber-700 dark:text-amber-300 shrink-0" />
            <h4 className="font-bold text-sm">Warning: Save your API Key Secret now!</h4>
          </div>
          <p className="text-xs text-amber-800 dark:text-amber-300">
            This secret will only be shown once. If you navigate away or refresh, you will not be able to retrieve it again.
          </p>
          <div className="flex items-center gap-2 bg-[var(--input-bg)] border border-amber-500/30 rounded p-2.5 max-w-xl">
            <input
              type="text"
              readOnly
              value={createdSecret}
              className="w-full bg-transparent border-none text-xs text-[var(--text-primary)] outline-none font-mono"
            />
            <button
              type="button"
              onClick={() => copyToClipboard(createdSecret)}
              className="p-1.5 hover:bg-[var(--bg-hover)] rounded text-[var(--text-muted)] transition-colors relative shrink-0 cursor-pointer"
              title="Copy secret"
            >
              {copied ? <Check size={16} className="text-emerald-500" /> : <Copy size={16} />}
            </button>
          </div>
          <Button
            type="button"
            variant="primary"
            size="sm"
            onClick={() => setCreatedSecret(null)}
            className="bg-amber-600 hover:bg-amber-700 active:bg-amber-800 text-white border-transparent"
          >
            I have saved the secret
          </Button>
        </div>
      )}

      {/* Create Form & Keys list */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
        {/* Create Card */}
        <Card title="Generate API Key" className="h-fit">
          <form onSubmit={handleCreateKey} className="space-y-4">
            <Input
              label="Token Name"
              labelClassName="text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase"
              type="text"
              placeholder="e.g. Monitoring Integration"
              required
              disabled={!canCreateKey}
              value={newKeyName}
              onChange={(e) => setNewKeyName(e.target.value)}
            />
            <div className="space-y-1.5">
              <label className="block text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase">
                Permission Scope
              </label>
              <select
                value={newKeyScope}
                disabled={!canCreateKey}
                onChange={(e) => setNewKeyScope(Number(e.target.value))}
                className="w-full rounded-lg border border-[var(--border)] bg-[var(--input-bg)] px-3 py-2 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--accent)]"
              >
                <option value={1}>Devices (Read-only)</option>
                <option value={3}>Devices (Read &amp; Write)</option>
                <option value={5}>Devices &amp; Scripts (Read)</option>
                <option value={15}>Devices &amp; Scripts (Execute)</option>
                <option value={-1}>Full Access (Admin)</option>
              </select>
            </div>
            <div className="space-y-1.5">
              <label className="block text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase">
                Expiration
              </label>
              <select
                value={newKeyExpiryDays}
                disabled={!canCreateKey}
                onChange={(e) => setNewKeyExpiryDays(e.target.value)}
                className="w-full rounded-lg border border-[var(--border)] bg-[var(--input-bg)] px-3 py-2 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--accent)]"
              >
                <option value="30">30 days</option>
                <option value="90">90 days</option>
                <option value="365">1 year</option>
                <option value="0">Never expires</option>
              </select>
            </div>
            <Button
              type="submit"
              variant="primary"
              fullWidth
              icon={Plus}
              {...createProps}
              disabled={!canCreateKey}
            >
              Create Token
            </Button>
          </form>
        </Card>

        {/* Tokens List */}
        <Card title="Active API Keys" className="lg:col-span-2 overflow-hidden" bodyClassName="p-0">
          {isLoading ? (
            <div className="p-12 text-center text-[var(--text-muted)] text-xs">Loading keys...</div>
          ) : apiKeys.length === 0 ? (
            <div className="p-12 text-center text-[var(--text-muted)] text-xs italic">
              No API keys configured yet.
            </div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left border-collapse text-xs whitespace-nowrap min-w-[700px]">
                <thead>
                  <tr className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-mono uppercase text-[10px]">
                    <th className="p-4 font-bold">Name</th>
                    <th className="p-4 font-bold">Key ID</th>
                    <th className="p-4 font-bold">Last Used</th>
                    <th className="p-4 font-bold text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
                  {apiKeys.map((key) => {
                    const isEditing = renamingKeyId === key.id;

                    return (
                      <tr key={key.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                        <td className="p-4 font-bold max-w-[200px] truncate">
                          {isEditing ? (
                            <div className="flex items-center gap-1.5">
                              <input
                                type="text"
                                className="bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-primary)] rounded px-1.5 py-1 text-xs outline-none focus:border-[var(--accent)]"
                                value={renameValue}
                                onChange={(e) => setRenameValue(e.target.value)}
                                autoFocus
                              />
                              <button
                                type="button"
                                onClick={() => handleRename(key.id)}
                                className="p-1 text-emerald-500 hover:bg-emerald-500/10 rounded cursor-pointer"
                              >
                                <Check size={14} />
                              </button>
                              <button
                                type="button"
                                onClick={() => setRenamingKeyId(null)}
                                className="p-1 text-rose-500 hover:bg-rose-500/10 rounded cursor-pointer"
                              >
                                <X size={14} />
                              </button>
                            </div>
                          ) : (
                            key.name
                          )}
                        </td>
                        <td className="p-4 font-mono text-[11px] text-[var(--text-muted)] select-all">{key.id}</td>
                        <td className="p-4 text-[var(--text-muted)]">
                          {key.lastUsed ? new Date(key.lastUsed).toLocaleString() : 'Never'}
                        </td>
                        <td className="p-4 text-right space-x-1 shrink-0">
                          {!isEditing && (
                            <>
                              <button
                                type="button"
                                onClick={() => {
                                  if (!canCreateKey) return;
                                  setRenamingKeyId(key.id);
                                  setRenameValue(key.name);
                                }}
                                disabled={!canCreateKey}
                                className="p-1.5 text-[var(--text-muted)] hover:text-[var(--accent)] hover:bg-[var(--bg-hover)] rounded inline-flex cursor-pointer transition-colors disabled:opacity-50"
                                title="Rename key"
                              >
                                <Edit2 size={13} />
                              </button>
                              <button
                                type="button"
                                onClick={() => {
                                  if (!canDeleteKey) return;
                                  setDeleteTargetId(key.id);
                                  setDeleteTargetName(key.name);
                                }}
                                className="p-1.5 text-[var(--text-muted)] hover:text-rose-500 hover:bg-rose-500/10 rounded inline-flex cursor-pointer transition-colors disabled:opacity-50"
                                title="Delete key"
                                {...deleteProps}
                                disabled={!canDeleteKey}
                              >
                                <Trash2 size={13} />
                              </button>
                            </>
                          )}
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

      {/* Global Error Message Modal */}
      <Modal
        isOpen={Boolean(error)}
        onClose={() => setError(null)}
        title="Notice"
        icon={ShieldAlert}
        maxWidth="sm"
        footer={
          <Button
            type="button"
            variant="primary"
            fullWidth
            onClick={() => setError(null)}
          >
            Dismiss
          </Button>
        }
      >
        <p className="text-xs text-[var(--text-muted)] text-center">{error}</p>
      </Modal>

      {/* Delete Confirmation Modal */}
      <Modal
        isOpen={Boolean(deleteTargetId)}
        onClose={() => setDeleteTargetId(null)}
        title="Delete API Key"
        icon={Trash2}
        maxWidth="sm"
        footer={
          <div className="flex items-center justify-end gap-2.5">
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => setDeleteTargetId(null)}
            >
              Cancel
            </Button>
            <Button
              type="button"
              variant="danger"
              size="sm"
              onClick={handleDelete}
            >
              Delete Key
            </Button>
          </div>
        }
      >
        <p className="text-xs text-[var(--text-muted)]">
          Are you sure you want to delete the API key{' '}
          <span className="font-bold text-[var(--text-primary)]">&quot;{deleteTargetName}&quot;</span>? This will instantly
          revoke access for any client using this token.
        </p>
      </Modal>
    </div>
  );
}



