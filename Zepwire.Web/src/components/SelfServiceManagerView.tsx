/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable react-hooks/immutability */
/* eslint-disable react-hooks/exhaustive-deps */
 
 
 
 
 

import React, { useState, useEffect, useRef, useMemo } from 'react';
import { Package, Plus, Trash2, Edit2, Check, X, ShieldAlert, Link, RefreshCw, Search, Building, Info } from 'lucide-react';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';
import SoftwareTemplateCatalogPanel from './SoftwareTemplateCatalogPanel';
import { SelfServiceApprovalsPanel, SelfServiceHistoryPanel, SelfServiceFeaturedPanel } from './SelfServiceWorkflowPanels';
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
  targetOS?: string;
  targetArchitecture?: string;
  organizationID?: string;
}

const ACCEPTED_INSTALLER_EXTENSIONS =
  '.exe,.msi,.dmg,.pkg,.deb,.rpm,.appimage,.AppImage,.sh,.zip,.tar,.gz,.tar.gz,.xz,.tar.xz';

const OS_OPTIONS = [
  { value: 'All', label: 'All Platforms' },
  { value: 'Windows', label: 'Windows' },
  { value: 'MacOS', label: 'macOS' },
  { value: 'Linux', label: 'Linux' },
];

function getArchOptionsForOs(os: string) {
  switch (os) {
    case 'MacOS':
      return [
        { value: 'All', label: 'Universal (Intel & Apple Silicon)' },
        { value: 'arm64', label: 'Apple Silicon (M-Series / arm64)' },
        { value: 'x64', label: 'Intel-based Mac (x64)' },
      ];
    case 'Windows':
      return [
        { value: 'All', label: 'All (x64 & ARM64)' },
        { value: 'x64', label: '64-bit (x64)' },
        { value: 'arm64', label: 'ARM64' },
        { value: 'x86', label: '32-bit (x86)' },
      ];
    case 'Linux':
      return [
        { value: 'All', label: 'All Architectures' },
        { value: 'x64', label: 'x86_64 / amd64 (x64)' },
        { value: 'arm64', label: 'ARM64 / aarch64 (arm64)' },
        { value: 'x86', label: '32-bit (x86)' },
        { value: 'arm', label: 'ARM (armhf / armv7)' },
      ];
    default:
      return [{ value: 'All', label: 'All Architectures' }];
  }
}

function inferPlatformFromFileName(fileName: string): { os?: string; arch?: string } {
  const lower = fileName.toLowerCase();
  let os: string | undefined;
  let arch: string | undefined;

  if (lower.endsWith('.exe') || lower.endsWith('.msi')) {
    os = 'Windows';
  } else if (lower.endsWith('.dmg') || lower.endsWith('.pkg')) {
    os = 'MacOS';
  } else if (
    lower.endsWith('.deb') ||
    lower.endsWith('.rpm') ||
    lower.endsWith('.appimage') ||
    lower.endsWith('.tar.xz')
  ) {
    os = 'Linux';
  }

  if (lower.includes('arm64') || lower.includes('aarch64') || lower.includes('apple-silicon') || lower.includes('applesilicon')) {
    arch = 'arm64';
  } else if (lower.includes('x86_64') || lower.includes('amd64') || lower.includes('x64') || lower.includes('intel')) {
    arch = 'x64';
  } else if (lower.includes('universal')) {
    arch = 'All';
  }

  return { os, arch };
}

function formatTargetPlatformBadge(os?: string, arch?: string): { text: string; colorClass: string } {
  const normOs = os || 'All';
  const normArch = arch || 'All';

  if (normOs === 'All') {
    return {
      text: normArch !== 'All' ? `All OS · ${normArch}` : 'All Platforms',
      colorClass: 'bg-slate-500/10 text-[var(--text-muted)] border border-[var(--border)]',
    };
  }

  let archLabel = '';
  if (normOs === 'MacOS') {
    if (normArch === 'arm64') archLabel = 'Apple Silicon';
    else if (normArch === 'x64') archLabel = 'Intel (x64)';
    else archLabel = 'Universal';
    return {
      text: `macOS · ${archLabel}`,
      colorClass: 'bg-purple-500/10 text-purple-600 dark:text-purple-400 border border-purple-500/20',
    };
  }

  if (normOs === 'Windows') {
    archLabel = normArch === 'All' ? 'All Arch' : normArch;
    return {
      text: `Windows · ${archLabel}`,
      colorClass: 'bg-sky-500/10 text-sky-600 dark:text-sky-400 border border-sky-500/20',
    };
  }

  if (normOs === 'Linux') {
    archLabel = normArch === 'All' ? 'All Arch' : normArch;
    return {
      text: `Linux · ${archLabel}`,
      colorClass: 'bg-amber-500/10 text-amber-600 dark:text-amber-400 border border-amber-500/20',
    };
  }

  return {
    text: `${normOs}${normArch !== 'All' ? ` · ${normArch}` : ''}`,
    colorClass: 'bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)]',
  };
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
 className="absolute inset-0 flex items-center justify-center font-mono tabular-nums font-medium"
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
  
  // Search & Filter States
  const [searchText, setSearchText] = useState<string>('');
  const [osFilter, setOsFilter] = useState<string>('All');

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
  const [targetOS, setTargetOS] = useState<string>('All');
  const [targetArchitecture, setTargetArchitecture] = useState<string>('All');
  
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
  const [editTargetOS, setEditTargetOS] = useState<string>('All');
  const [editTargetArchitecture, setEditTargetArchitecture] = useState<string>('All');
  
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [isSaving, setIsSaving] = useState<boolean>(false);
  const [uploadProgress, setUploadProgress] = useState<number | null>(null);
  const [showSupportedFormatsInfo, setShowSupportedFormatsInfo] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  // Delete states
  const [deleteTargetId, setDeleteTargetId] = useState<string | null>(null);
  const [deleteTargetName, setDeleteTargetName] = useState<string>('');
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );

  const fileInputRef = useRef<HTMLInputElement>(null);
  const editFileInputRef = useRef<HTMLInputElement>(null);
  const formatsCloseTimerRef = useRef<number | null>(null);

  const clearFormatsCloseTimer = () => {
    if (formatsCloseTimerRef.current !== null) {
      window.clearTimeout(formatsCloseTimerRef.current);
      formatsCloseTimerRef.current = null;
    }
  };

  const scheduleFormatsClose = () => {
    clearFormatsCloseTimer();
    formatsCloseTimerRef.current = window.setTimeout(() => {
      setShowSupportedFormatsInfo(false);
      formatsCloseTimerRef.current = null;
    }, 600);
  };

  useEffect(() => {
    return () => clearFormatsCloseTimer();
  }, []);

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
        targetOS: targetOS || 'All',
        targetArchitecture: targetOS === 'All' ? 'All' : (targetArchitecture || 'All'),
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
      setTargetOS('All');
      setTargetArchitecture('All');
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
    setEditTargetOS(app.targetOS || 'All');
    setEditTargetArchitecture(app.targetArchitecture || 'All');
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
        targetOS: editTargetOS || 'All',
        targetArchitecture: editTargetOS === 'All' ? 'All' : (editTargetArchitecture || 'All'),
        organizationID: activeOrgId || adminUser?.organizationId || null,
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

  // Filtered Apps list based on search query and OS filter
  const filteredApps = useMemo(() => {
    return apps.filter(app => {
      if (osFilter !== 'All') {
        const appOs = app.targetOS || 'All';
        if (appOs !== osFilter) return false;
      }
      if (!searchText.trim()) return true;
      const query = searchText.toLowerCase().trim();
      return (
        app.name.toLowerCase().includes(query) ||
        (app.description && app.description.toLowerCase().includes(query)) ||
        (app.category && app.category.toLowerCase().includes(query))
      );
    });
  }, [apps, searchText, osFilter]);

  const [activeTab, setActiveTab] = useState<'apps' | 'catalog' | 'featured' | 'approvals' | 'history'>('apps');

  const existingAppKeys = useMemo(() => {
    const set = new Set<string>();
    for (const a of apps) {
      set.add(`${(a.name || '').toLowerCase()}::${(a.targetOS || 'All').toLowerCase()}`);
    }
    return set;
  }, [apps]);

  return (
 <div className="w-full space-y-4">
      <div className="flex items-center gap-1 bg-[var(--bg-surface)] p-1 rounded-xl border border-[var(--border)] w-fit">
        <button
          type="button"
          onClick={() => setActiveTab('apps')}
          className={`px-3.5 py-1.5 rounded-lg text-xs font-medium cursor-pointer transition-colors ${
            activeTab === 'apps'
              ? 'bg-[var(--accent)] text-black font-semibold'
              : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
          }`}
        >
          Org Apps ({apps.length})
        </button>
        <button
          type="button"
          onClick={() => setActiveTab('catalog')}
          className={`px-3.5 py-1.5 rounded-lg text-xs font-medium cursor-pointer transition-colors ${
            activeTab === 'catalog'
              ? 'bg-[var(--accent)] text-black font-semibold'
              : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
          }`}
        >
          Template Catalog
        </button>
        <button
          type="button"
          onClick={() => setActiveTab('featured')}
          className={`px-3.5 py-1.5 rounded-lg text-xs font-medium cursor-pointer transition-colors ${
            activeTab === 'featured'
              ? 'bg-[var(--accent)] text-black font-semibold'
              : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
          }`}
        >
          Featured
        </button>
        <button
          type="button"
          onClick={() => setActiveTab('approvals')}
          className={`px-3.5 py-1.5 rounded-lg text-xs font-medium cursor-pointer transition-colors ${
            activeTab === 'approvals'
              ? 'bg-[var(--accent)] text-black font-semibold'
              : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
          }`}
        >
          Approvals
        </button>
        <button
          type="button"
          onClick={() => setActiveTab('history')}
          className={`px-3.5 py-1.5 rounded-lg text-xs font-medium cursor-pointer transition-colors ${
            activeTab === 'history'
              ? 'bg-[var(--accent)] text-black font-semibold'
              : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
          }`}
        >
          History
        </button>
      </div>

      {activeTab === 'catalog' ? (
        <SoftwareTemplateCatalogPanel
          onPublished={fetchApps}
          existingAppKeys={existingAppKeys}
          deviceGroups={deviceGroups}
        />
      ) : activeTab === 'featured' ? (
        <SelfServiceFeaturedPanel apps={apps} />
      ) : activeTab === 'approvals' ? (
        <SelfServiceApprovalsPanel apps={apps} />
      ) : activeTab === 'history' ? (
        <SelfServiceHistoryPanel />
      ) : (
      <>
      {/* Main Side-by-Side Grid (The requested layout style, fully organized) */}
 <div className="grid grid-cols-1 lg:grid-cols-[336px_minmax(0,1fr)] gap-4">
        
        {/* Left Column: Form Card */}
 <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] p-4 shadow-xs h-fit space-y-3.5">
 <h3 className="font-sans text-xs font-semibold text-[var(--text-primary)] border-b border-[var(--border)] pb-2.5">
            Register New App
          </h3>
 <form onSubmit={handleCreateApp} className="space-y-3.5">
            
            {/* Name & Category fields side-by-side for compactness */}
 <div className="grid grid-cols-2 gap-3">
 <div className="space-y-1.5">
 <label className="block text-[11px] font-medium font-mono tabular-nums text-[var(--text-muted)]">App Name</label>
                <input
                  type="text"
                  placeholder="e.g. Chrome"
                  required
 className="w-full h-9 bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-3 text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none"
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                />
              </div>
              
 <div className="space-y-1.5">
 <label className="block text-[11px] font-medium font-mono tabular-nums text-[var(--text-muted)]">Category</label>
                <input
                  type="text"
                  placeholder="e.g. Browser"
 className="w-full h-9 bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-3 text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none"
                  value={category}
                  onChange={(e) => setCategory(e.target.value)}
                />
              </div>
            </div>

 <div className="space-y-1.5">
 <label className="block text-[11px] font-medium font-mono tabular-nums text-[var(--text-muted)]">Description</label>
              <textarea
                placeholder="e.g. Popular web browser developed by Google."
                rows={1}
 className="block w-full h-9 bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-3 py-2 text-xs leading-5 text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none resize-none overflow-y-auto"
                value={description}
                onChange={(e) => setDescription(e.target.value)}
              />
            </div>

 <div className="space-y-2">
 <label className="block text-xs font-medium font-mono tabular-nums text-[var(--text-muted)] ">Installer Source</label>
 <div className="flex gap-4">
 <label className="flex items-center gap-1.5 text-xs text-[var(--text-primary)] cursor-pointer">
                  <input
                    type="radio"
                    name="sourceType"
                    value="url"
                    checked={sourceType === 'url'}
                    onChange={() => setSourceType('url')}
 className="accent-[var(--accent)]"
                  />
                  <span>Download URL</span>
                </label>
 <label className="flex items-center gap-1.5 text-xs text-[var(--text-primary)] cursor-pointer">
                  <input
                    type="radio"
                    name="sourceType"
                    value="file"
                    checked={sourceType === 'file'}
                    onChange={() => setSourceType('file')}
 className="accent-[var(--accent)]"
                  />
                  <span>Upload File</span>
                </label>
              </div>
            </div>

            {sourceType === 'url' ? (
 <div className="space-y-1.5">
 <label className="block text-[11px] font-medium font-mono tabular-nums text-[var(--text-muted)]">Direct Download URL</label>
                <input
                  type="url"
                  placeholder="https://..."
                  required={sourceType === 'url'}
 className="w-full h-9 bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-3 text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none"
                  value={downloadUrl}
                  onChange={(e) => setDownloadUrl(e.target.value)}
                />
              </div>
            ) : (
 <div className="space-y-1.5">
 <div className="flex items-center gap-1.5">
 <label className="block text-[11px] font-medium font-mono tabular-nums text-[var(--text-muted)]">Upload Installer Binary</label>
 <div
   className="relative inline-flex items-center"
   onMouseEnter={clearFormatsCloseTimer}
   onMouseLeave={scheduleFormatsClose}
 >
   <button
     type="button"
     onClick={() => {
       clearFormatsCloseTimer();
       setShowSupportedFormatsInfo((prev) => !prev);
     }}
     aria-label="Supported installer formats"
     aria-expanded={showSupportedFormatsInfo}
     className="inline-flex items-center justify-center w-4 h-4 rounded-full text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--input-bg)] transition-colors cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
   >
     <Info size={12} />
   </button>
   {showSupportedFormatsInfo && (
     <div
       role="tooltip"
       className="absolute left-0 bottom-full mb-2 z-30 w-64 rounded-[10px] border border-[var(--border)] bg-[var(--bg-surface)] p-2.5 text-[11px] leading-relaxed text-[var(--text-muted)] shadow-xl"
     >
       <p className="font-medium text-[var(--text-primary)] mb-1">Supported formats</p>
       <p>Windows (.exe, .msi) · macOS (.dmg, .pkg) · Linux (.deb, .rpm, .AppImage, .tar.gz, .tar.xz, .sh)</p>
     </div>
   )}
 </div>
 </div>
 <div className="flex items-center gap-2">
                  <input
                    type="file"
                    accept={ACCEPTED_INSTALLER_EXTENSIONS}
                    ref={fileInputRef}
                    required={sourceType === 'file'}
                    onChange={(e) => {
                      const file = e.target.files ? e.target.files[0] : null;
                      setInstallerFile(file);
                      if (file) {
                        const inferred = inferPlatformFromFileName(file.name);
                        if (inferred.os) {
                          setTargetOS(inferred.os);
                          setTargetArchitecture(inferred.arch || 'All');
                        } else if (inferred.arch) {
                          setTargetArchitecture(inferred.arch);
                        }
                      }
                    }}
 className="flex-1 h-9 bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-2 py-1 text-xs text-[var(--text-muted)] focus:outline-none file:mr-2 file:py-1 file:px-2 file:rounded-[6px] file:border-0 file:text-xs file:font-semibold file:bg-indigo-50 dark:file:bg-indigo-950/30 file:text-[var(--accent)] dark:file:text-indigo-400 hover:file:bg-indigo-100"
                  />
                  {uploadProgress !== null && (
                    <UploadProgressRing progress={uploadProgress} />
                  )}
                </div>
                {uploadProgress !== null && (
 <p className="text-[11px] text-[var(--text-muted)] mt-1">
                    Uploading… {uploadProgress}%
                  </p>
                )}
              </div>
            )}

 <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
 <div className="space-y-1.5">
 <label className="block text-[11px] font-medium font-mono tabular-nums text-[var(--text-muted)]">Target OS</label>
                <CustomSelect
                  value={targetOS}
                  options={OS_OPTIONS}
                  searchable={false}
                  onChange={(val) => {
                    setTargetOS(val);
                    const validArches = getArchOptionsForOs(val).map(o => o.value);
                    if (!validArches.includes(targetArchitecture)) {
                      setTargetArchitecture('All');
                    }
                  }}
                />
              </div>

 <div className="space-y-1.5">
 <label className="block text-[11px] font-medium font-mono tabular-nums text-[var(--text-muted)]">Architecture</label>
                <CustomSelect
                  value={targetOS === 'All' ? 'All' : targetArchitecture}
                  options={getArchOptionsForOs(targetOS)}
                  searchable={false}
                  onChange={val => setTargetArchitecture(val)}
                />
              </div>
            </div>

 <div className="space-y-1.5">
 <label className="block text-[11px] font-medium font-mono tabular-nums text-[var(--text-muted)]">Target Device Group (Optional)</label>
              <CustomSelect
                value={targetGroupId}
                searchable={false}
                options={[
                  { value: '', label: 'Global (All Groups)' },
                  ...deviceGroups.map(g => ({ value: g.id, label: g.name }))
                ]}
                onChange={val => setTargetGroupId(val)}
              />
            </div>

            {/* Uninstall Settings under a collapsible divider */}
            <details className="border-t border-[var(--border)] pt-2.5 group">
              <summary className="text-xs font-medium text-[var(--text-muted)] cursor-pointer select-none hover:text-[var(--text-primary)]">
                Uninstall Settings (Optional)
              </summary>
              <div className="pt-2.5 space-y-2.5">
                <div className="space-y-1">
                  <label className="block text-xs font-medium font-mono tabular-nums text-[var(--text-muted)]">Uninstall Path</label>
                  <input
                    type="text"
                    placeholder={
                      targetOS === 'MacOS'
                        ? 'e.g. /Applications/Google Chrome.app'
                        : targetOS === 'Linux'
                          ? 'e.g. /usr/bin/apt-get'
                          : 'e.g. C:\\Program Files\\Chrome\\uninstall.exe'
                    }
                    className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded px-2.5 py-1.5 text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none"
                    value={uninstallPath}
                    onChange={(e) => setUninstallPath(e.target.value)}
                  />
                </div>

                <div className="space-y-1">
                  <label className="block text-xs font-medium font-mono tabular-nums text-[var(--text-muted)]">Quiet Arguments</label>
                  <input
                    type="text"
                    placeholder="e.g. --uninstall --silent"
                    className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded px-2.5 py-1.5 text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none"
                    value={uninstallArguments}
                    onChange={(e) => setUninstallArguments(e.target.value)}
                  />
                </div>
              </div>
            </details>

            <button
              type="submit"
              disabled={isSaving}
              className="squircle w-full h-9 flex items-center justify-center gap-2 bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 active:scale-[0.98] font-sans text-xs font-medium rounded-[10px] transition-[opacity,transform] duration-150 ease-[var(--ease-out)] shadow-sm cursor-pointer disabled:opacity-50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)] focus-visible:ring-offset-2 focus-visible:ring-offset-[var(--bg-surface)]"
            >
 {isSaving ? <RefreshCw size={14} className="animate-spin" /> : <Plus size={14} />}
              <span>{isSaving ? 'Uploading & Registering...' : 'Register App'}</span>
            </button>
          </form>
        </div>

        {/* Right Column: Approved Apps List & Table */}
 <div className="min-w-0 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-xs overflow-hidden h-fit">
          
          {/* List Header with Search bar */}
          <div className="px-4 py-3 border-b border-[var(--border)] flex flex-col md:flex-row md:items-center justify-between gap-2.5 bg-[var(--input-bg)]">
            <div className="flex items-center gap-2.5 min-w-0">
              <h3 className="font-sans text-sm font-semibold text-[var(--text-primary)] whitespace-nowrap">
                Approved Apps
              </h3>
            </div>
            
            {/* Integrated OS Filter + Search Box */}
            <div className="flex items-center gap-2 w-full md:w-auto shrink-0">
              <div className="w-32 shrink-0">
                <CustomSelect
                  value={osFilter}
                  options={OS_OPTIONS}
                  searchable={false}
                  onChange={val => setOsFilter(val)}
                />
              </div>
              <div className="relative flex-1 md:w-52">
                <Search className="absolute left-3 top-2.5 text-[var(--text-muted)] pointer-events-none" size={14} />
                <input
                  type="search"
                  autoComplete="off"
                  placeholder="Search approved apps..."
                  value={searchText}
                  onChange={(e) => setSearchText(e.target.value)}
                  className="w-full h-9 pl-8 pr-3 bg-[var(--bg-surface)] border border-[var(--border)] rounded-[var(--radius-control)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none"
                />
              </div>
            </div>
          </div>

          {isLoading ? (
 <div className="p-12 text-center text-[var(--text-muted)] text-xs">Loading approved apps...</div>
          ) : filteredApps.length === 0 ? (
 <div className="p-12 text-center text-[var(--text-muted)] text-xs italic">
              {searchText ? 'No apps match your search.' : 'No apps registered in the self service portal yet.'}
            </div>
          ) : (
 <div className="overflow-x-auto overflow-y-auto overscroll-contain max-h-[600px] custom-scrollbar">
 <table className="w-full text-left border-collapse text-xs">
                <thead>
 <tr className="sticky top-0 bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-mono tabular-nums text-[11px] z-10">
 <th className="p-3.5 font-medium">App Info</th>
 <th className="p-3.5 font-medium">Details & Targeting</th>
 <th className="p-3.5 font-medium">Download URL / Path</th>
 <th className="p-3.5 font-medium text-right">Actions</th>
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
 className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded px-2 py-1 text-xs text-[var(--text-primary)]"
                                value={editName}
                                onChange={(e) => setEditName(e.target.value)}
                                placeholder="App name"
                              />
                              <textarea
 className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded px-2 py-1 text-[11px] text-[var(--text-primary)] resize-none"
                                rows={2}
                                value={editDescription}
                                onChange={(e) => setEditDescription(e.target.value)}
                                placeholder="App description"
                              />
                            </div>
                          ) : (
                            <div className="min-w-0">
                              <div className="font-medium text-xs text-[var(--text-primary)] flex items-center gap-1.5">
                                <Package size={13} className="text-[var(--text-muted)] shrink-0" />
                                <span className="truncate">{app.name}</span>
                              </div>
                              <div className="text-[11px] text-[var(--text-muted)] mt-0.5 line-clamp-1" title={app.description || ''}>
                                {app.description || 'No description provided.'}
                              </div>
                            </div>
                          )}
                        </td>

                        {/* Details & Targeting Column */}
 <td className="p-3.5 max-w-[200px] align-top space-y-1.5">
                          {isEditing ? (
 <div className="space-y-1.5">
                              <input
                                type="text"
 className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded px-2 py-1 text-[11px] text-[var(--text-primary)]"
                                value={editCategory}
                                onChange={(e) => setEditCategory(e.target.value)}
                                placeholder="Category"
                              />
                              <CustomSelect
                                value={editTargetOS}
                                options={OS_OPTIONS}
                                onChange={(val) => {
                                  setEditTargetOS(val);
                                  const validArches = getArchOptionsForOs(val).map(o => o.value);
                                  if (!validArches.includes(editTargetArchitecture)) {
                                    setEditTargetArchitecture('All');
                                  }
                                }}
                              />
                              <CustomSelect
                                value={editTargetOS === 'All' ? 'All' : editTargetArchitecture}
                                options={getArchOptionsForOs(editTargetOS)}
                                onChange={val => setEditTargetArchitecture(val)}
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
 className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded px-2 py-1 text-[11px] text-[var(--text-primary)]"
                                value={editUninstallPath}
                                onChange={(e) => setEditUninstallPath(e.target.value)}
                                placeholder="Uninstall path (opt)"
                              />
                              <input
                                type="text"
 className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded px-2 py-1 text-[11px] text-[var(--text-primary)]"
                                value={editUninstallArguments}
                                onChange={(e) => setEditUninstallArguments(e.target.value)}
                                placeholder="Uninstall args (opt)"
                              />
                            </div>
                          ) : (
 <div className="space-y-1 text-xs">
                              {(() => {
                                const badge = formatTargetPlatformBadge(app.targetOS, app.targetArchitecture);
                                return (
                                  <div>
                                    <span className={`inline-flex items-center px-1.5 py-0.5 rounded text-[11px] font-mono tabular-nums font-semibold ${badge.colorClass}`}>
                                      {badge.text}
                                    </span>
                                  </div>
                                );
                              })()}
                              <div>
 <span className="font-semibold text-[var(--text-muted)]">Category:</span>{' '}
 <span className="bg-[var(--input-bg)] px-1.5 py-0.5 rounded text-[11px] font-semibold text-[var(--text-primary)]">
                                  {app.category || 'Utility'}
                                </span>
                              </div>
                              <div>
 <span className="font-semibold text-[var(--text-muted)]">Target Group:</span>{' '}
 <span className="text-xs text-[var(--text-muted)]">
                                  {deviceGroups.find(g => g.id === app.targetGroupId)?.name || 'Global'}
                                </span>
                              </div>
                              {app.uninstallPath && (
 <div className="text-[11px] text-[var(--text-muted)] truncate" title={app.uninstallPath}>
 <span className="font-semibold text-[var(--text-muted)]">Uninstall:</span> {app.uninstallPath}
                                </div>
                              )}
                            </div>
                          )}
                        </td>

                        {/* Download URL / Path Column */}
 <td className="p-3.5 max-w-[200px] align-top font-mono tabular-nums text-xs">
                          {isEditing ? (
 <div className="space-y-2">
 <div className="flex gap-2">
 <label className="flex items-center gap-1 text-[11px] text-[var(--text-muted)] dark:text-[var(--text-muted)] cursor-pointer">
                                  <input
                                    type="radio"
                                    name={`editSourceType-${app.id}`}
                                    value="url"
                                    checked={editSourceType === 'url'}
                                    onChange={() => setEditSourceType('url')}
                                  />
                                  <span>URL</span>
                                </label>
 <label className="flex items-center gap-1 text-[11px] text-[var(--text-muted)] cursor-pointer">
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
 className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded px-2 py-1 text-[11px] text-[var(--text-primary)]"
                                  value={editDownloadUrl}
                                  onChange={(e) => setEditDownloadUrl(e.target.value)}
                                  placeholder="https://..."
                                />
                              ) : (
 <div className="flex items-center gap-1.5">
                                  <input
                                    type="file"
                                    accept={ACCEPTED_INSTALLER_EXTENSIONS}
                                    ref={editFileInputRef}
                                    onChange={(e) => {
                                      const file = e.target.files ? e.target.files[0] : null;
                                      setEditInstallerFile(file);
                                      if (file) {
                                        const inferred = inferPlatformFromFileName(file.name);
                                        if (inferred.os) {
                                          setEditTargetOS(inferred.os);
                                          setEditTargetArchitecture(inferred.arch || 'All');
                                        } else if (inferred.arch) {
                                          setEditTargetArchitecture(inferred.arch);
                                        }
                                      }
                                    }}
 className="w-full text-[11px] file:text-[11px] file:py-0.5 file:px-1"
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
 className="flex items-center gap-1 text-[var(--accent)] hover:underline max-w-full"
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
                                type="button"
                                onClick={() => handleUpdateApp(app.id)}
                                disabled={isSaving}
                                aria-label="Save changes"
 className="squircle inline-flex items-center justify-center min-w-[28px] min-h-[28px] p-1 text-emerald-600 dark:text-emerald-400 hover:bg-emerald-500/10 active:scale-[0.95] rounded-[8px] disabled:opacity-50 cursor-pointer transition-[background-color,transform] duration-100 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
                                title="Save changes"
                              >
                                <Check size={14} strokeWidth={1.75} />
                              </button>
                              <button
                                type="button"
                                onClick={() => setEditingAppId(null)}
                                aria-label="Cancel editing"
 className="squircle inline-flex items-center justify-center min-w-[28px] min-h-[28px] p-1 text-rose-600 dark:text-rose-400 hover:bg-rose-500/10 active:scale-[0.95] rounded-[8px] cursor-pointer transition-[background-color,transform] duration-100 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
                                title="Cancel editing"
                              >
                                <X size={14} strokeWidth={1.75} />
                              </button>
                            </div>
                          ) : (
 <div className="inline-flex gap-1">
                              <button
                                type="button"
                                onClick={() => handleStartEdit(app)}
                                aria-label={`Edit ${app.name}`}
 className="squircle inline-flex items-center justify-center min-w-[28px] min-h-[28px] p-1 text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--input-bg)] active:scale-[0.95] rounded-[8px] cursor-pointer transition-[color,background-color,transform] duration-100 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
                                title="Edit App"
                              >
                                <Edit2 size={13} strokeWidth={1.5} />
                              </button>
                              <button
                                type="button"
                                onClick={() => {
                                  setDeleteTargetId(app.id);
                                  setDeleteTargetName(app.name);
                                }}
                                aria-label={`Delete ${app.name}`}
 className="squircle inline-flex items-center justify-center min-w-[28px] min-h-[28px] p-1 text-[var(--text-muted)] hover:text-rose-500 hover:bg-rose-500/10 active:scale-[0.95] rounded-[8px] cursor-pointer transition-[color,background-color,transform] duration-100 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
                                title="Delete App"
                              >
                                <Trash2 size={13} strokeWidth={1.5} />
                              </button>
                            </div>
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
 <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200">
 <div className="w-12 h-12 rounded-full bg-rose-500/10 text-rose-500 flex items-center justify-center mx-auto">
              <ShieldAlert size={24} />
            </div>
            <div>
 <h4 className="text-base font-medium text-[var(--text-primary)]">Notice</h4>
 <p className="text-xs text-[var(--text-muted)] mt-1">{error}</p>
            </div>
 <div className="pt-2">
              <button
                type="button"
                onClick={() => setError(null)}
 className="squircle w-full py-2 bg-[var(--accent)] text-[var(--accent-fg)] rounded-[10px] text-xs font-medium hover:opacity-90 active:scale-[0.98] transition-[opacity,transform] duration-100 cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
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
 <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-5 space-y-4 animate-in zoom-in-95 duration-200">
 <h4 className="text-sm font-medium text-[var(--text-primary)]">Delete Self Service App</h4>
 <p className="text-xs text-[var(--text-muted)]">
 Are you sure you want to delete <span className="font-medium text-[var(--text-primary)] ">"{deleteTargetName}"</span>? This will instantly remove it from the Self Service list on all agent devices.
            </p>
 <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                onClick={() => setDeleteTargetId(null)}
 className="squircle px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--input-bg)] active:scale-[0.98] rounded-[10px] text-xs font-medium cursor-pointer transition-[background-color,transform] duration-100 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleDelete}
 className="squircle px-3.5 py-1.5 bg-rose-600 text-white rounded-[10px] text-xs font-medium hover:bg-rose-500 active:scale-[0.98] transition-[background-color,transform] duration-100 cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-rose-500"
              >
                Delete App
              </button>
            </div>
          </div>
        </div>
      )}
      </>
      )}
    </div>
  );
}



