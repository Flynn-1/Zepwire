/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable react-hooks/immutability */
/* eslint-disable react-hooks/exhaustive-deps */
 
 
 
 
 

import React, { useState, useEffect, useRef, useMemo } from 'react';
import { Package, Plus, Trash2, Edit2, Check, X, ShieldAlert, Link, HelpCircle, RefreshCw, Search, Building } from 'lucide-react';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';
import { AdminUser } from '../types';

interface SelfServiceApp {
  id: string;
  name: string;
  description: string;
  downloadUrl: string;
  category?: string;
  uninstallPath?: string;
  uninstallArguments?: string;
  targetGroupId?: string;
  organizationID?: string;
}

// ── Circular Upload Progress Ring ─────────────────────────────────
function UploadProgressRing({ progress }: { progress: number }) {
  const size = 32;
  const thickness = 3;
  const r = (size - thickness) / 2;
  const circumference = 2 * Math.PI * r;
  const dash = (progress / 100) * circumference;

  const isDone = progress >= 100;

  return (
    <div className="relative shrink-0" style={{ width: size, height: size }}>
      <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`} style={{ transform: 'rotate(-90deg)' }}>
        {/* Track */}
        <circle
          cx={size / 2} cy={size / 2} r={r}
          fill="none"
          stroke="rgba(99,102,241,0.15)"
          strokeWidth={thickness}
        />
        {/* Progress arc */}
        <circle
          cx={size / 2} cy={size / 2} r={r}
          fill="none"
          stroke={isDone ? '#10b981' : '#6366f1'}
          strokeWidth={thickness}
          strokeDasharray={`${dash} ${circumference - dash}`}
          strokeLinecap="round"
          style={{ transition: 'stroke-dasharray 0.25s ease, stroke 0.3s ease' }}
        />
      </svg>
      {/* Percentage label */}
      <div
        className="absolute inset-0 flex items-center justify-center font-mono font-bold"
        style={{ fontSize: 8, color: isDone ? '#10b981' : '#6366f1' }}
      >
        {isDone ? '✓' : `${progress}%`}
      </div>
    </div>
  );
}

export default function SelfServiceManagerView({ adminUser }: { adminUser?: AdminUser }) {
  const [apps, setApps] = useState<SelfServiceApp[]>([]);
  const [deviceGroups, setDeviceGroups] = useState<any[]>([]);
  
  // Search State
  const [searchText, setSearchText] = useState<string>('');

  // Create App states
  const [name, setName] = useState<string>('');
  const [description, setDescription] = useState<string>('');
  const [sourceType, setSourceType] = useState<'url' | 'file'>('url');
  const [downloadUrl, setDownloadUrl] = useState<string>('');
  const [installerFile, setInstallerFile] = useState<File | null>(null);
  const [category, setCategory] = useState<string>('Utility');
  const [uninstallPath, setUninstallPath] = useState<string>('');
  const [uninstallArguments, setUninstallArguments] = useState<string>('');
  const [targetGroupId, setTargetGroupId] = useState<string>('');
  
  const [editingAppId, setEditingAppId] = useState<string | null>(null);
  
  // Edit form states
  const [editName, setEditName] = useState<string>('');
  const [editDescription, setEditDescription] = useState<string>('');
  const [editSourceType, setEditSourceType] = useState<'url' | 'file'>('url');
  const [editDownloadUrl, setEditDownloadUrl] = useState<string>('');
  const [editInstallerFile, setEditInstallerFile] = useState<File | null>(null);
  const [editCategory, setEditCategory] = useState<string>('Utility');
  const [editUninstallPath, setEditUninstallPath] = useState<string>('');
  const [editUninstallArguments, setEditUninstallArguments] = useState<string>('');
  const [editTargetGroupId, setEditTargetGroupId] = useState<string>('');
  
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [isSaving, setIsSaving] = useState<boolean>(false);
  const [uploadProgress, setUploadProgress] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [showHelp, setShowHelp] = useState<boolean>(false);

  // Delete states
  const [deleteTargetId, setDeleteTargetId] = useState<string | null>(null);
  const [deleteTargetName, setDeleteTargetName] = useState<string>('');
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );

  const fileInputRef = useRef<HTMLInputElement>(null);
  const editFileInputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const newOrg = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setActiveOrgId(newOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

  useEffect(() => {
    fetchApps();
    fetchDeviceGroups();
  }, [activeOrgId, adminUser?.organizationId]);

  const fetchApps = async () => {
    try {
      setIsLoading(true);
      const data = await api.getSelfServiceApps(undefined, activeOrgId || adminUser?.organizationId);
      setApps(data);
    } catch (err: any) {
      setError(err.message || 'Failed to fetch self service apps');
    } finally {
      setIsLoading(false);
    }
  };

  const fetchDeviceGroups = async () => {
    try {
      const data = await api.getDeviceGroupsForOrg();
      setDeviceGroups(data);
    } catch (err) {
      console.error('Failed to load device groups:', err);
    }
  };

  const handleCreateApp = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!name.trim()) return;
    if (sourceType === 'url' && !downloadUrl.trim()) return;
    if (sourceType === 'file' && !installerFile) {
      setError('Please select an installer file to upload.');
      return;
    }

    try {
      setIsSaving(true);
      let finalDownloadUrl = downloadUrl.trim();
      let sha256Hash: string | null = null;

      if (sourceType === 'file' && installerFile) {
        const uploadRes = await api.uploadSelfServiceInstaller(installerFile, (pct) => {
          setUploadProgress(pct);
        });
        finalDownloadUrl = uploadRes.downloadUrl;
        sha256Hash = uploadRes.sha256Hash;
        setUploadProgress(null);
      }

      await api.addSelfServiceApp({
        name: name.trim(),
        description: description.trim(),
        downloadUrl: finalDownloadUrl,
        category: category.trim(),
        uninstallPath: uninstallPath.trim() || null,
        uninstallArguments: uninstallArguments.trim() || null,
        targetGroupId: targetGroupId || null,
        organizationID: activeOrgId || adminUser?.organizationId || null,
        sha256Hash
      });
      
      setName('');
      setDescription('');
      setDownloadUrl('');
      setCategory('Utility');
      setUninstallPath('');
      setUninstallArguments('');
      setTargetGroupId('');
      setInstallerFile(null);
      if (fileInputRef.current) fileInputRef.current.value = '';
      fetchApps();
    } catch (err: any) {
      setError(err.message || 'Failed to add self service app');
    } finally {
      setIsSaving(false);
      setUploadProgress(null);
    }
  };

  const handleStartEdit = (app: SelfServiceApp) => {
    setEditingAppId(app.id);
    setEditName(app.name);
    setEditDescription(app.description);
    setEditSourceType(app.downloadUrl?.startsWith('/Content/SelfServiceInstallers/') ? 'file' : 'url');
    setEditDownloadUrl(app.downloadUrl);
    setEditInstallerFile(null);
    setEditCategory(app.category || 'Utility');
    setEditUninstallPath(app.uninstallPath || '');
    setEditUninstallArguments(app.uninstallArguments || '');
    setEditTargetGroupId(app.targetGroupId || '');
  };

  const handleUpdateApp = async (id: string) => {
    if (!editName.trim()) return;
    if (editSourceType === 'url' && !editDownloadUrl.trim()) return;

    try {
      setIsSaving(true);
      let finalDownloadUrl = editDownloadUrl.trim();
      let sha256Hash: string | null = null;

      if (editSourceType === 'file' && editInstallerFile) {
        const uploadRes = await api.uploadSelfServiceInstaller(editInstallerFile, (pct) => {
          setUploadProgress(pct);
        });
        finalDownloadUrl = uploadRes.downloadUrl;
        sha256Hash = uploadRes.sha256Hash;
        setUploadProgress(null);
      }

      await api.updateSelfServiceApp(id, {
        name: editName.trim(),
        description: editDescription.trim(),
        downloadUrl: finalDownloadUrl,
        category: editCategory.trim(),
        uninstallPath: editUninstallPath.trim() || null,
        uninstallArguments: editUninstallArguments.trim() || null,
        targetGroupId: editTargetGroupId || null,
        organizationID: adminUser?.organizationId || null,
        sha256Hash
      });
      setEditingAppId(null);
      fetchApps();
    } catch (err: any) {
      setError(err.message || 'Failed to update self service app');
    } finally {
      setIsSaving(false);
      setUploadProgress(null);
    }
  };

  const handleDelete = async () => {
    if (!deleteTargetId) return;
    try {
      await api.deleteSelfServiceApp(deleteTargetId);
      setDeleteTargetId(null);
      fetchApps();
    } catch (err: any) {
      setError(err.message || 'Failed to delete self service app');
    }
  };

  // Filtered Apps list based on search query
  const filteredApps = useMemo(() => {
    if (!searchText.trim()) return apps;
    const query = searchText.toLowerCase().trim();
    return apps.filter(app => 
      app.name.toLowerCase().includes(query) || 
      (app.description && app.description.toLowerCase().includes(query)) ||
      (app.category && app.category.toLowerCase().includes(query))
    );
  }, [apps, searchText]);

  return (
    <div className="w-full space-y-6">
      {/* Header */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 pb-4">
        <div>
          <h2 className="font-sans text-2xl font-bold text-slate-900 dark:text-white tracking-tight flex items-center gap-2">
            <Package size={26} className="text-indigo-600 dark:text-indigo-400" />
            <span>Self Service Apps</span>
          </h2>
          <p className="font-sans text-xs text-slate-500 dark:text-slate-400 mt-1 flex items-center gap-2 flex-wrap">
            <span>Pre-approve installer downloads, targeted groups, and uninstall operations for client devices.</span>
            {(activeOrgId || adminUser?.organizationId) && (
              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded bg-indigo-500/10 text-indigo-600 dark:text-indigo-400 font-mono text-[10px] font-semibold border border-indigo-500/20">
                <Building size={11} /> Org: {activeOrgId || adminUser?.organizationId}
              </span>
            )}
          </p>
        </div>

        <button
          onClick={() => setShowHelp(!showHelp)}
          className="h-10 px-4 flex items-center gap-2 border border-slate-200 dark:border-slate-800 text-slate-700 dark:text-slate-300 hover:bg-slate-55 dark:hover:bg-slate-800 font-sans text-xs font-bold rounded transition-colors bg-white dark:bg-slate-900 shadow-xs cursor-pointer"
          type="button"
        >
          <HelpCircle size={16} />
          <span>Documentation</span>
        </button>
      </div>

      {/* Help Panel */}
      {showHelp && (
        <div className="bg-slate-50 dark:bg-slate-850/50 border border-slate-200 dark:border-slate-850 rounded-xl p-5 shadow-xs text-xs text-slate-755 dark:text-slate-300 space-y-2 animate-in slide-in-from-top-2">
          <div className="flex justify-between items-center pb-2 border-b border-slate-205 dark:border-slate-800">
            <h4 className="font-bold text-slate-900 dark:text-white uppercase tracking-wide">Self Service Integration</h4>
            <button onClick={() => setShowHelp(false)} className="text-slate-400 hover:text-slate-950 dark:hover:text-white cursor-pointer">
              <X size={16} />
            </button>
          </div>
          <p>
            When users access the <strong>Self Service Portal</strong>, they see apps targeted to their device group or marked as global.
          </p>
          <p>
            <strong>App Installer Upload:</strong> You can either provide a direct public download URL or upload an `.exe`/`.msi` file directly to the server.
          </p>
        </div>
      )}

      {/* Main Side-by-Side Grid (The requested layout style, fully organized) */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
        
        {/* Left Column: Form Card */}
        <div className="bg-white dark:bg-slate-900 rounded-xl border border-slate-200 dark:border-slate-850 p-5 shadow-xs h-fit space-y-4">
          <h3 className="font-sans text-xs font-bold text-slate-900 dark:text-white uppercase tracking-wide border-b border-slate-100 dark:border-slate-850 pb-2">
            Register New App
          </h3>
          <form onSubmit={handleCreateApp} className="space-y-4">
            
            {/* Name & Category fields side-by-side for compactness */}
            <div className="grid grid-cols-2 gap-3">
              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">App Name</label>
                <input
                  type="text"
                  placeholder="e.g. Google Chrome"
                  required
                  className="w-full bg-slate-50 dark:bg-slate-950 border border-slate-200 dark:border-slate-850 rounded px-2.5 py-1.5 text-xs text-slate-900 dark:text-white placeholder:text-slate-400 focus:ring-1 focus:ring-indigo-500 outline-none"
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                />
              </div>
              
              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">Category</label>
                <input
                  type="text"
                  placeholder="e.g. Browser"
                  className="w-full bg-slate-50 dark:bg-slate-950 border border-slate-200 dark:border-slate-850 rounded px-2.5 py-1.5 text-xs text-slate-900 dark:text-white placeholder:text-slate-400 focus:ring-1 focus:ring-indigo-500 outline-none"
                  value={category}
                  onChange={(e) => setCategory(e.target.value)}
                />
              </div>
            </div>

            <div className="space-y-1">
              <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">Description</label>
              <textarea
                placeholder="e.g. Popular web browser developed by Google."
                rows={2}
                className="w-full bg-slate-50 dark:bg-slate-950 border border-slate-200 dark:border-slate-850 rounded px-2.5 py-1.5 text-xs text-slate-900 dark:text-white placeholder:text-slate-400 focus:ring-1 focus:ring-indigo-500 outline-none resize-none"
                value={description}
                onChange={(e) => setDescription(e.target.value)}
              />
            </div>

            <div className="space-y-2">
              <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">Installer Source</label>
              <div className="flex gap-4">
                <label className="flex items-center gap-1.5 text-xs text-slate-700 dark:text-slate-350 cursor-pointer">
                  <input
                    type="radio"
                    name="sourceType"
                    value="url"
                    checked={sourceType === 'url'}
                    onChange={() => setSourceType('url')}
                    className="accent-indigo-650"
                  />
                  <span>Download URL</span>
                </label>
                <label className="flex items-center gap-1.5 text-xs text-slate-700 dark:text-slate-350 cursor-pointer">
                  <input
                    type="radio"
                    name="sourceType"
                    value="file"
                    checked={sourceType === 'file'}
                    onChange={() => setSourceType('file')}
                    className="accent-indigo-650"
                  />
                  <span>Upload File</span>
                </label>
              </div>
            </div>

            {sourceType === 'url' ? (
              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">Direct Download URL</label>
                <input
                  type="url"
                  placeholder="https://..."
                  required={sourceType === 'url'}
                  className="w-full bg-slate-50 dark:bg-slate-950 border border-slate-200 dark:border-slate-850 rounded px-2.5 py-1.5 text-xs text-slate-900 dark:text-white placeholder:text-slate-400 focus:ring-1 focus:ring-indigo-500 outline-none"
                  value={downloadUrl}
                  onChange={(e) => setDownloadUrl(e.target.value)}
                />
              </div>
            ) : (
              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">Upload Installer Binary</label>
                <div className="flex items-center gap-2">
                  <input
                    type="file"
                    accept=".exe,.msi"
                    ref={fileInputRef}
                    required={sourceType === 'file'}
                    onChange={(e) => setInstallerFile(e.target.files ? e.target.files[0] : null)}
                    className="flex-1 bg-slate-50 dark:bg-slate-950 border border-slate-200 dark:border-slate-850 rounded px-2 py-1 text-xs text-slate-650 dark:text-slate-400 focus:outline-none file:mr-2 file:py-0.5 file:px-1.5 file:rounded file:border-0 file:text-[10px] file:font-semibold file:bg-indigo-50 dark:file:bg-indigo-950/30 file:text-indigo-705 dark:file:text-indigo-400 hover:file:bg-indigo-100"
                  />
                  {uploadProgress !== null && (
                    <UploadProgressRing progress={uploadProgress} />
                  )}
                </div>
                {uploadProgress !== null && (
                  <p className="text-[9px] text-slate-500 dark:text-slate-400 mt-1">
                    Uploading… {uploadProgress}%
                  </p>
                )}
              </div>
            )}

            <div className="space-y-1">
              <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">Target Device Group (Optional)</label>
              <CustomSelect
                value={targetGroupId}
                options={[
                  { value: '', label: 'Global (All Groups)' },
                  ...deviceGroups.map(g => ({ value: g.id, label: g.name }))
                ]}
                onChange={val => setTargetGroupId(val)}
              />
            </div>

            {/* Uninstall Settings under a clean Divider */}
            <div className="border-t border-slate-100 dark:border-slate-850/80 pt-3 space-y-3">
              <span className="block text-[10px] font-bold text-slate-450 dark:text-slate-500 uppercase tracking-wide">Uninstall Settings (Optional)</span>
              
              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">Uninstall Path</label>
                <input
                  type="text"
                  placeholder="e.g. C:\Program Files\Chrome\uninstall.exe"
                  className="w-full bg-slate-50 dark:bg-slate-950 border border-slate-200 dark:border-slate-850 rounded px-2.5 py-1.5 text-xs text-slate-900 dark:text-white placeholder:text-slate-400 focus:ring-1 focus:ring-indigo-500 outline-none"
                  value={uninstallPath}
                  onChange={(e) => setUninstallPath(e.target.value)}
                />
              </div>

              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 dark:text-slate-400 uppercase">Quiet Arguments</label>
                <input
                  type="text"
                  placeholder="e.g. --uninstall --silent"
                  className="w-full bg-slate-50 dark:bg-slate-950 border border-slate-200 dark:border-slate-850 rounded px-2.5 py-1.5 text-xs text-slate-900 dark:text-white placeholder:text-slate-400 focus:ring-1 focus:ring-indigo-500 outline-none"
                  value={uninstallArguments}
                  onChange={(e) => setUninstallArguments(e.target.value)}
                />
              </div>
            </div>

            <button
              type="submit"
              disabled={isSaving}
              className="w-full h-9 flex items-center justify-center gap-2 bg-indigo-600 hover:bg-indigo-500 text-white font-sans text-xs font-bold rounded transition-colors shadow-sm cursor-pointer disabled:opacity-50"
            >
              {isSaving ? <RefreshCw size={14} className="animate-spin" /> : <Plus size={14} />}
              <span>{isSaving ? 'Uploading & Registering...' : 'Register App'}</span>
            </button>
          </form>
        </div>

        {/* Right Column: Approved Apps List & Table */}
        <div className="lg:col-span-2 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-xs overflow-hidden">
          
          {/* List Header with Search bar */}
          <div className="p-4 border-b border-[var(--border)] flex flex-col sm:flex-row sm:items-center justify-between gap-3 bg-[var(--input-bg)]">
            <h3 className="font-sans text-xs font-bold text-[var(--text-primary)] uppercase tracking-wide">
              Approved Apps
            </h3>
            
            {/* Integrated Search Box */}
            <div className="relative w-full sm:w-60">
              <Search className="absolute left-2.5 top-2 text-[var(--text-muted)]" size={13} />
              <input
                type="text"
                placeholder="Search approved apps..."
                value={searchText}
                onChange={(e) => setSearchText(e.target.value)}
                className="w-full pl-8 pr-2.5 py-1 bg-[var(--bg-surface)] border border-[var(--border)] rounded text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-1 focus:ring-indigo-500 outline-none"
              />
            </div>
          </div>

          {isLoading ? (
            <div className="p-12 text-center text-[var(--text-muted)] text-xs">Loading approved apps...</div>
          ) : filteredApps.length === 0 ? (
            <div className="p-12 text-center text-[var(--text-muted)] text-xs italic">
              {searchText ? 'No apps match your search.' : 'No apps registered in the self service portal yet.'}
            </div>
          ) : (
            <div className="overflow-x-auto overflow-y-auto max-h-[520px] custom-scrollbar">
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr className="sticky top-0 bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-mono uppercase text-[9px] z-10">
                    <th className="p-3.5 font-bold">App Info</th>
                    <th className="p-3.5 font-bold">Details & Targeting</th>
                    <th className="p-3.5 font-bold">Download URL / Path</th>
                    <th className="p-3.5 font-bold text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
                  {filteredApps.map((app) => {
                    const isEditing = editingAppId === app.id;

                    return (
                      <tr key={app.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                        
                        {/* App Info Column */}
                        <td className="p-3.5 max-w-[200px] align-top">
                          {isEditing ? (
                            <div className="space-y-2">
                              <input
                                type="text"
                                className="w-full bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded px-2 py-1 text-xs text-slate-900 dark:text-white"
                                value={editName}
                                onChange={(e) => setEditName(e.target.value)}
                                placeholder="App name"
                              />
                              <textarea
                                className="w-full bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded px-2 py-1 text-[11px] text-slate-900 dark:text-white resize-none"
                                rows={2}
                                value={editDescription}
                                onChange={(e) => setEditDescription(e.target.value)}
                                placeholder="App description"
                              />
                            </div>
                          ) : (
                            <div>
                              <div className="font-bold text-slate-900 dark:text-white flex items-center gap-1.5 flex-wrap">
                                <Package size={13} className="text-slate-400 dark:text-slate-500" />
                                <span>{app.name}</span>
                                <span className={`inline-flex items-center gap-0.5 px-1.5 py-0.25 rounded text-[8px] font-mono font-semibold uppercase ${
                                  app.organizationID 
                                    ? 'bg-indigo-500/10 text-indigo-600 dark:text-indigo-400 border border-indigo-500/20' 
                                    : 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 border border-emerald-500/20'
                                }`}>
                                  {app.organizationID ? 'Org App' : 'Global'}
                                </span>
                              </div>
                              <div className="text-[10px] text-slate-550 dark:text-slate-400 mt-1 max-h-16 overflow-y-auto leading-relaxed">
                                {app.description || 'No description provided.'}
                              </div>
                            </div>
                          )}
                        </td>

                        {/* Details & Targeting Column */}
                        <td className="p-3.5 max-w-[180px] align-top space-y-1.5">
                          {isEditing ? (
                            <div className="space-y-1.5">
                              <input
                                type="text"
                                className="w-full bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded px-2 py-1 text-[11px] text-slate-900 dark:text-white"
                                value={editCategory}
                                onChange={(e) => setEditCategory(e.target.value)}
                                placeholder="Category"
                              />
                              <CustomSelect
                                value={editTargetGroupId}
                                options={[
                                  { value: '', label: 'Global (All Groups)' },
                                  ...deviceGroups.map(g => ({ value: g.id, label: g.name }))
                                ]}
                                onChange={val => setEditTargetGroupId(val)}
                              />
                              <input
                                type="text"
                                className="w-full bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded px-2 py-1 text-[11px] text-slate-900 dark:text-white"
                                value={editUninstallPath}
                                onChange={(e) => setEditUninstallPath(e.target.value)}
                                placeholder="Uninstall path (opt)"
                              />
                              <input
                                type="text"
                                className="w-full bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded px-2 py-1 text-[11px] text-slate-900 dark:text-white"
                                value={editUninstallArguments}
                                onChange={(e) => setEditUninstallArguments(e.target.value)}
                                placeholder="Uninstall args (opt)"
                              />
                            </div>
                          ) : (
                            <div className="space-y-1 text-[10px]">
                              <div>
                                <span className="font-semibold text-slate-400 dark:text-slate-500">Category:</span>{' '}
                                <span className="bg-slate-100 dark:bg-slate-800/80 px-1.5 py-0.5 rounded text-[9px] font-semibold text-slate-700 dark:text-slate-350">
                                  {app.category || 'Utility'}
                                </span>
                              </div>
                              <div>
                                <span className="font-semibold text-slate-400 dark:text-slate-500">Target Group:</span>{' '}
                                <span className="text-[10px] text-slate-650 dark:text-slate-400">
                                  {deviceGroups.find(g => g.id === app.targetGroupId)?.name || 'Global'}
                                </span>
                              </div>
                              {app.uninstallPath && (
                                <div className="text-[9px] text-slate-450 dark:text-slate-500 truncate" title={app.uninstallPath}>
                                  <span className="font-semibold text-slate-400">Uninstall:</span> {app.uninstallPath}
                                </div>
                              )}
                            </div>
                          )}
                        </td>

                        {/* Download URL / Path Column */}
                        <td className="p-3.5 max-w-[200px] align-top font-mono text-[10px]">
                          {isEditing ? (
                            <div className="space-y-2">
                              <div className="flex gap-2">
                                <label className="flex items-center gap-1 text-[9px] text-slate-650 dark:text-slate-450 cursor-pointer">
                                  <input
                                    type="radio"
                                    name={`editSourceType-${app.id}`}
                                    value="url"
                                    checked={editSourceType === 'url'}
                                    onChange={() => setEditSourceType('url')}
                                  />
                                  <span>URL</span>
                                </label>
                                <label className="flex items-center gap-1 text-[9px] text-slate-655 dark:text-slate-455 cursor-pointer">
                                  <input
                                    type="radio"
                                    name={`editSourceType-${app.id}`}
                                    value="file"
                                    checked={editSourceType === 'file'}
                                    onChange={() => setEditSourceType('file')}
                                  />
                                  <span>Upload File</span>
                                </label>
                              </div>
                              {editSourceType === 'url' ? (
                                <input
                                  type="url"
                                  className="w-full bg-slate-50 dark:bg-slate-800 border border-slate-200 dark:border-slate-700 rounded px-2 py-1 text-[11px] text-slate-900 dark:text-white"
                                  value={editDownloadUrl}
                                  onChange={(e) => setEditDownloadUrl(e.target.value)}
                                  placeholder="https://..."
                                />
                              ) : (
                                <div className="flex items-center gap-1.5">
                                  <input
                                    type="file"
                                    accept=".exe,.msi"
                                    ref={editFileInputRef}
                                    onChange={(e) => setEditInstallerFile(e.target.files ? e.target.files[0] : null)}
                                    className="w-full text-[9px] file:text-[9px] file:py-0.5 file:px-1"
                                  />
                                  {uploadProgress !== null && (
                                    <UploadProgressRing progress={uploadProgress} />
                                  )}
                                </div>
                              )}
                            </div>
                          ) : (
                            <a 
                              href={app.downloadUrl ? (app.downloadUrl.startsWith('http') ? app.downloadUrl : `${window.location.origin}${app.downloadUrl}`) : '#'} 
                              target="_blank" 
                              rel="noopener noreferrer" 
                              className="flex items-center gap-1 text-indigo-650 dark:text-indigo-400 hover:underline max-w-full"
                            >
                              <Link size={11} className="shrink-0" />
                              <span className="truncate">{app.downloadUrl || 'No URL'}</span>
                            </a>
                          )}
                        </td>

                        {/* Actions Column */}
                        <td className="p-3.5 text-right align-top space-x-1 shrink-0 whitespace-nowrap">
                          {isEditing ? (
                            <div className="inline-flex gap-1">
                              <button
                                onClick={() => handleUpdateApp(app.id)}
                                disabled={isSaving}
                                className="p-1 text-emerald-600 dark:text-emerald-400 hover:bg-emerald-50 dark:hover:bg-emerald-950/20 rounded disabled:opacity-50 cursor-pointer"
                                title="Save changes"
                              >
                                <Check size={14} />
                              </button>
                              <button
                                onClick={() => setEditingAppId(null)}
                                className="p-1 text-rose-600 dark:text-rose-400 hover:bg-rose-50 dark:hover:bg-rose-950/20 rounded cursor-pointer"
                                title="Cancel editing"
                              >
                                <X size={14} />
                              </button>
                            </div>
                          ) : (
                            <>
                              <button
                                onClick={() => handleStartEdit(app)}
                                className="p-1 text-slate-400 hover:text-slate-900 dark:hover:text-white hover:bg-slate-100 dark:hover:bg-slate-800 rounded inline-flex cursor-pointer transition-colors"
                                title="Edit App"
                              >
                                <Edit2 size={12} />
                              </button>
                              <button
                                onClick={() => {
                                  setDeleteTargetId(app.id);
                                  setDeleteTargetName(app.name);
                                }}
                                className="p-1 text-slate-400 hover:text-rose-650 dark:hover:text-rose-400 hover:bg-rose-50 dark:hover:bg-rose-950/20 rounded inline-flex cursor-pointer transition-colors"
                                title="Delete App"
                              >
                                <Trash2 size={12} />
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
        </div>
      </div>

      {/* Global Error Message Modal */}
      {error && (
        <div className="fixed inset-0 bg-slate-950/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 rounded-xl shadow-2xl border border-slate-200 dark:border-slate-800 max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200">
            <div className="w-12 h-12 rounded-full bg-rose-50 dark:bg-rose-950/30 text-rose-600 dark:text-rose-450 flex items-center justify-center mx-auto">
              <ShieldAlert size={24} />
            </div>
            <div>
              <h4 className="text-base font-bold text-slate-900 dark:text-white">Notice</h4>
              <p className="text-xs text-slate-500 dark:text-slate-400 mt-1">{error}</p>
            </div>
            <div className="pt-2">
              <button
                type="button"
                onClick={() => setError(null)}
                className="w-full py-2 bg-slate-950 dark:bg-indigo-650 text-white rounded text-xs font-bold hover:bg-slate-800 dark:hover:bg-indigo-500 transition-colors cursor-pointer"
              >
                Dismiss
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Delete Confirmation Modal */}
      {deleteTargetId && (
        <div className="fixed inset-0 bg-slate-950/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-white dark:bg-slate-900 rounded-xl shadow-2xl border border-slate-200 dark:border-slate-800 max-w-sm w-full p-5 space-y-4 animate-in zoom-in-95 duration-200">
            <h4 className="text-sm font-bold text-slate-900 dark:text-white">Delete Self Service App</h4>
            <p className="text-xs text-slate-500 dark:text-slate-400">
              Are you sure you want to delete <span className="font-bold text-slate-800 dark:text-slate-200">"{deleteTargetName}"</span>? This will instantly remove it from the Self Service list on all agent devices.
            </p>
            <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                onClick={() => setDeleteTargetId(null)}
                className="px-3.5 py-1.5 border border-slate-200 dark:border-slate-800 text-slate-700 dark:text-slate-350 hover:bg-slate-55 dark:hover:bg-slate-800 rounded text-xs font-semibold cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleDelete}
                className="px-3.5 py-1.5 bg-rose-600 text-white rounded text-xs font-bold hover:bg-rose-500 transition-colors cursor-pointer"
              >
                Delete App
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}



