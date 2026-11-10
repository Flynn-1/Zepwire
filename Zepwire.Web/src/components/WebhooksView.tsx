/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable react-hooks/immutability */

import React, { useState, useEffect } from 'react';
import { Plus, Trash2, Webhook } from 'lucide-react';
import { api } from '../lib/api';
import { WebhookEndpoint } from '../types';

export default function WebhooksView() {
  const [webhooks, setWebhooks] = useState<WebhookEndpoint[]>([]);
  const [loading, setLoading] = useState(true);
  const [newUrl, setNewUrl] = useState('');
  const [newSecret, setNewSecret] = useState('');

  useEffect(() => {
    loadWebhooks();
  }, []);

  useEffect(() => {
    const handleOrgSwitch = () => {
      loadWebhooks();
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, []);

  const loadWebhooks = async () => {
    try {
      setLoading(true);
      const data = await api.getWebhooks();
      setWebhooks(data);
    } catch (err) {
      console.error('Failed to load webhooks', err);
    } finally {
      setLoading(false);
    }
  };

  const handleAdd = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newUrl) return;
    try {
      await api.createWebhook({ url: newUrl, secretToken: newSecret, isEnabled: true } as WebhookEndpoint);
      api.addActivity({
        type: 'addition',
        text: `Created new webhook for URL: ${newUrl}`,
        entityName: 'Webhooks',
        statusLabel: 'Created'
      });
      setNewUrl('');
      setNewSecret('');
      loadWebhooks();
    } catch (err) {
      console.error('Failed to create webhook', err);
    }
  };

  const handleDelete = async (id: string, url: string) => {
    try {
      await api.deleteWebhook(id);
      api.addActivity({
        type: 'maintenance',
        text: `Deleted webhook: ${url}`,
        entityName: 'Webhooks',
        statusLabel: 'Deleted'
      });
      loadWebhooks();
    } catch (err) {
      console.error('Failed to delete webhook', err);
    }
  };

  if (loading) return <div className="p-4">Loading webhooks...</div>;

  return (
    <div className="space-y-6 max-w-4xl mx-auto pb-12">
      <div>
        <h2 className="text-xl font-bold flex items-center gap-2 text-[var(--text-primary)]">
          <Webhook className="w-6 h-6 text-indigo-500" />
          Integration Webhooks
        </h2>
        <p className="text-sm text-[var(--text-muted)] mt-1">Configure endpoints to receive real-time JSON events for alerts and device status changes.</p>
      </div>

      <div className="bg-[var(--bg-surface)] p-6 rounded-xl shadow-sm border border-[var(--border)] text-[var(--text-primary)]">
        <h3 className="font-semibold text-sm mb-4 text-[var(--text-primary)]">Add New Webhook</h3>
        <form onSubmit={handleAdd} className="flex gap-4 items-end">
          <div className="flex-1 space-y-1">
            <label className="text-xs font-medium text-[var(--text-muted)]">Endpoint URL *</label>
            <input 
              type="url" 
              required
              value={newUrl}
              onChange={e => setNewUrl(e.target.value)}
              className="w-full text-sm p-2 bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] rounded focus:border-indigo-500 outline-none" 
              placeholder="https://your-domain.com/webhook" 
            />
          </div>
          <div className="flex-1 space-y-1">
            <label className="text-xs font-medium text-[var(--text-muted)]">Secret Token (Optional)</label>
            <input 
              type="password"
              value={newSecret}
              onChange={e => setNewSecret(e.target.value)}
              className="w-full text-sm p-2 bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] rounded focus:border-indigo-500 outline-none" 
              placeholder="Used for X-Zepwire-Signature header" 
            />
          </div>
          <button type="submit" className="bg-indigo-600 hover:bg-indigo-700 text-white px-4 py-2 rounded text-sm font-medium flex items-center gap-2 transition-colors cursor-pointer shrink-0">
            <Plus size={16} />
            Add
          </button>
        </form>
      </div>

      <div className="bg-[var(--bg-surface)] rounded-xl shadow-sm border border-[var(--border)] overflow-x-auto overflow-y-hidden">
        <table className="w-full text-left text-sm whitespace-nowrap min-w-[600px]">
          <thead className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)]">
            <tr>
              <th className="p-4 font-semibold">URL</th>
              <th className="p-4 font-semibold">Status</th>
              <th className="p-4 font-semibold text-right">Actions</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-[var(--border)]">
            {webhooks.length === 0 ? (
              <tr>
                <td colSpan={3} className="p-8 text-center text-[var(--text-muted)]">No webhooks configured.</td>
              </tr>
            ) : webhooks.map(wh => (
              <tr key={wh.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                <td className="p-4 font-mono text-xs text-[var(--text-primary)]">{wh.url}</td>
                <td className="p-4">
                  <span className="inline-flex items-center gap-1.5 px-2 py-1 rounded-full text-xs font-medium bg-emerald-50 dark:bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 border border-emerald-200 dark:border-emerald-500/20">
                    <span className="w-1.5 h-1.5 rounded-full bg-emerald-500"></span>
                    Active
                  </span>
                </td>
                <td className="p-4 text-right">
                  <button onClick={() => handleDelete(wh.id, wh.url)} className="p-1 text-[var(--text-muted)] hover:text-red-500 rounded hover:bg-[var(--bg-hover)] transition-colors cursor-pointer">
                    <Trash2 className="w-4 h-4" />
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

