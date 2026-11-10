/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
 
/* eslint-disable react-hooks/immutability */
 
 
 
 

import React, { useState, useEffect } from 'react';
import { ShieldAlert, Plus, Trash2, Activity, PlayCircle } from 'lucide-react';
import { api } from '../lib/api';
import { RemediationPolicy } from '../types';
import CustomSelect from './CustomSelect';

export default function RemediationView() {
  const [policies, setPolicies] = useState<RemediationPolicy[]>([]);
  const [loading, setLoading] = useState(true);
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [scripts, setScripts] = useState<any[]>([]);

  // Form State
  const [name, setName] = useState('');
  const [alertType, setAlertType] = useState('CPU');
  const [savedScriptId, setSavedScriptId] = useState('');
  const [targetOs, setTargetOs] = useState('');

  useEffect(() => {
    loadData();
  }, []);

  useEffect(() => {
    const handleOrgSwitch = () => {
      loadData();
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, []);

  const loadData = async () => {
    try {
      setLoading(true);
      const data = await api.getRemediationPolicies();
      setPolicies(data);

      // Retrieve scripts using the proper authenticated API endpoint
      const scriptsData = await api.getSavedScripts();
      setScripts(scriptsData);
    } catch (err) {
      console.error('Failed to load remediation policies/scripts', err);
    } finally {
      setLoading(false);
    }
  };

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!savedScriptId) return;
    try {
      await api.createRemediationPolicy({
        name,
        alertType,
        savedScriptId,
        isEnabled: true,
        targetOs: targetOs || null
      });
      setIsModalOpen(false);
      setName('');
      setSavedScriptId('');
      setTargetOs('');
      loadData();
    } catch (err) {
      console.error('Failed to create policy', err);
    }
  };

  const handleDelete = async (id: string) => {
    try {
      await api.deleteRemediationPolicy(id);
      loadData();
    } catch (err) {
      console.error('Failed to delete policy', err);
    }
  };

  if (loading) return <div className="p-8" style={{ color: 'var(--text-primary)' }}>Loading...</div>;

  return (
    <div className="w-full space-y-6 animate-fade-in p-6">
      <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-4 pb-2">
        <div>
          <h2 className="text-2xl font-extrabold tracking-tight leading-none flex items-center gap-2" style={{ color: 'var(--text-primary)' }}>
            <ShieldAlert size={24} style={{ color: 'var(--accent)' }} />
            Auto-Remediation
          </h2>
          <p className="text-xs font-semibold mt-1" style={{ color: 'var(--text-muted)' }}>
            Automatically trigger scripts when alerts occur.
          </p>
        </div>
        <button
          onClick={() => setIsModalOpen(true)}
          className="h-9 px-4 flex items-center gap-2 text-xs font-semibold rounded-lg transition-all shadow-sm"
          style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
          onMouseEnter={e => { (e.currentTarget as HTMLElement).style.opacity = '0.85'; }}
          onMouseLeave={e => { (e.currentTarget as HTMLElement).style.opacity = '1'; }}
        >
          <Plus size={14} />
          Create Policy
        </button>
      </div>

      <div className="rounded-xl overflow-hidden shadow-sm backdrop-blur-sm" style={{ backgroundColor: 'var(--surface-panel)', border: '1px solid var(--border)' }}>
        {policies.length === 0 ? (
          <div className="p-12 text-center" style={{ color: 'var(--text-muted)' }}>
            <Activity className="w-16 h-16 mx-auto mb-4 opacity-50" />
            <h3 className="text-sm font-bold mb-1" style={{ color: 'var(--text-primary)' }}>No Policies Found</h3>
            <p className="text-xs">Create a remediation policy to automate responses to alerts.</p>
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="border-b" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--surface-hover)' }}>
                <tr>
                  <th className="p-4 font-semibold" style={{ color: 'var(--text-secondary)' }}>Policy Name</th>
                  <th className="p-4 font-semibold" style={{ color: 'var(--text-secondary)' }}>Alert Type</th>
                  <th className="p-4 font-semibold" style={{ color: 'var(--text-secondary)' }}>Linked Script</th>
                  <th className="p-4 font-semibold" style={{ color: 'var(--text-secondary)' }}>Platform</th>
                  <th className="p-4 font-semibold" style={{ color: 'var(--text-secondary)' }}>Status</th>
                  <th className="p-4 font-semibold text-right" style={{ color: 'var(--text-secondary)' }}>Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y" style={{ borderColor: 'var(--border)' }}>
                {policies.map((policy) => (
                  <tr key={policy.id} className="transition-colors hover:bg-black/5">
                    <td className="p-4 font-medium" style={{ color: 'var(--text-primary)' }}>{policy.name || 'Unnamed Policy'}</td>
                    <td className="p-4">
                      <span className="px-2.5 py-1 rounded-md text-xs font-semibold border" style={{ color: 'var(--accent)', backgroundColor: 'var(--accent-transparent)', borderColor: 'var(--accent-transparent)' }}>
                        {policy.alertType}
                      </span>
                    </td>
                    <td className="p-4">
                      <div className="flex items-center gap-2" style={{ color: 'var(--text-primary)' }}>
                        <PlayCircle size={14} style={{ color: 'var(--text-secondary)' }} />
                        {scripts.find(s => s.id === policy.savedScriptId)?.name || 'Unknown Script'}
                      </div>
                    </td>
                    <td className="p-4" style={{ color: 'var(--text-primary)' }}>
                      {policy.targetOs || 'All Platforms'}
                    </td>
                    <td className="p-4">
                      <span className={`px-2.5 py-1 rounded-md text-xs font-semibold border`} style={{ color: policy.isEnabled ? '#10b981' : '#ef4444', backgroundColor: policy.isEnabled ? 'rgba(16, 185, 129, 0.1)' : 'rgba(239, 68, 68, 0.1)', borderColor: policy.isEnabled ? 'rgba(16, 185, 129, 0.2)' : 'rgba(239, 68, 68, 0.2)' }}>
                        {policy.isEnabled ? 'Active' : 'Disabled'}
                      </span>
                    </td>
                    <td className="p-4 text-right">
                      <button
                        onClick={() => handleDelete(policy.id)}
                        className="p-1.5 rounded-md transition-colors hover:bg-black/10"
                        style={{ color: '#ef4444' }}
                        title="Delete Policy"
                      >
                        <Trash2 size={16} />
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {isModalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-sm animate-fade-in">
          <div className="rounded-xl shadow-2xl p-6 w-full max-w-md animate-slide-up" style={{ backgroundColor: 'var(--surface-panel)', border: '1px solid var(--border)' }}>
            <h3 className="text-lg font-bold mb-6" style={{ color: 'var(--text-primary)' }}>Create Remediation Policy</h3>
            <form onSubmit={handleCreate} className="space-y-4">
              <div>
                <label className="block text-xs font-semibold mb-1.5" style={{ color: 'var(--text-secondary)' }}>Policy Name</label>
                <input
                  required
                  type="text"
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                  className="w-full rounded-md px-3 py-2 text-sm border focus:outline-none transition-all"
                  style={{ backgroundColor: 'var(--bg-app)', color: 'var(--text-primary)', borderColor: 'var(--border)' }}
                  placeholder="e.g., Auto Clean Disk"
                />
              </div>
              <div>
                <label className="block text-xs font-semibold mb-1.5" style={{ color: 'var(--text-secondary)' }}>Trigger Alert</label>
                <CustomSelect
                  value={alertType}
                  options={[
                    { value: 'CPU', label: 'High CPU Usage' },
                    { value: 'Memory', label: 'High Memory Usage' },
                    { value: 'Storage', label: 'Low Storage Space' },
                    { value: 'Offline', label: 'Device Offline' }
                  ]}
                  onChange={val => setAlertType(val)}
                />
              </div>
              <div>
                <label className="block text-xs font-semibold mb-1.5" style={{ color: 'var(--text-secondary)' }}>Target OS Platform</label>
                <CustomSelect
                  value={targetOs}
                  options={[
                    { value: '', label: 'All Platforms' },
                    { value: 'Windows', label: 'Windows' },
                    { value: 'macOS', label: 'macOS' },
                    { value: 'Linux', label: 'Linux' }
                  ]}
                  onChange={val => setTargetOs(val)}
                />
              </div>
              <div>
                <label className="block text-xs font-semibold mb-1.5" style={{ color: 'var(--text-secondary)' }}>Script to Execute</label>
                <CustomSelect
                  value={savedScriptId}
                  options={[
                    { value: '', label: 'Select a script...' },
                    ...scripts.map(s => ({ value: s.id, label: s.name }))
                  ]}
                  onChange={val => setSavedScriptId(val)}
                />
              </div>
              <div className="pt-4 flex justify-end gap-3">
                <button
                  type="button"
                  onClick={() => setIsModalOpen(false)}
                  className="px-4 py-2 text-xs font-semibold rounded-md transition-colors"
                  style={{ backgroundColor: 'transparent', color: 'var(--text-secondary)', border: '1px solid var(--border)' }}
                  onMouseEnter={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--surface-hover)'; }}
                  onMouseLeave={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'transparent'; }}
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  disabled={!savedScriptId}
                  className="px-4 py-2 text-xs font-semibold rounded-md transition-all shadow-sm disabled:opacity-50"
                  style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
                  onMouseEnter={e => { (e.currentTarget as HTMLElement).style.opacity = '0.85'; }}
                  onMouseLeave={e => { (e.currentTarget as HTMLElement).style.opacity = '1'; }}
                >
                  Create
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}



