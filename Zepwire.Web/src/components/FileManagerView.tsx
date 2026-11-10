/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
 
/* eslint-disable react-hooks/exhaustive-deps */
 
 

/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useEffect } from 'react';
import {
  Folder,
  FileText,
  HardDrive,
  FolderUp,
  RotateCw,
  Upload,
  Download,
  Trash2,
  FileCode,
  FileSpreadsheet,
  FileImage,
  FileArchive,
  Search,
  CheckCircle2,
  ShieldAlert,
  ChevronLeft,
  ChevronRight,
  Edit3,
  ExternalLink,
  Copy,
  FolderPlus,
  FilePlus
} from 'lucide-react';
import { api } from '../lib/api';

interface FileManagerViewProps {
  deviceId: string;
  deviceName?: string;
  deviceSerial?: string;
  deviceOS?: string;
  deviceGroup?: string;
  onBack?: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

interface FileItem {
  name: string;
  isDirectory: boolean;
  size?: number;
  lastModified?: string;
}

export default function FileManagerView({ deviceId, deviceName, deviceSerial, deviceOS, deviceGroup, onBack, onTabChange, onSearchChange }: FileManagerViewProps) {
  const [currentPath, setCurrentPath] = useState<string>('');
  const [pathInput, setPathInput] = useState<string>('');
  const [items, setItems] = useState<FileItem[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  const [searchTerm, setSearchTerm] = useState<string>('');
  const [selectedItem, setSelectedItem] = useState<FileItem | null>(null);
  const [isUploading, setIsUploading] = useState<boolean>(false);
  const [uploadProgress, setUploadProgress] = useState<string | null>(null);

  // Inline Renaming State
  const [renamingItemName, setRenamingItemName] = useState<string | null>(null);
  const [renameValue, setRenameValue] = useState<string>('');
  const renameInputRef = React.useRef<HTMLInputElement>(null);

  // Inline Creation State (Folder & File)
  const [creatingType, setCreatingType] = useState<'folder' | 'file' | null>(null);
  const [creatingName, setCreatingName] = useState<string>('');
  const createInputRef = React.useRef<HTMLInputElement>(null);

  // Move / Copy Modal State
  const [pathModal, setPathModal] = useState<{
    type: 'move' | 'copy';
    item: FileItem;
    destPath: string;
  } | null>(null);

  // Auto-focus and File Explorer style selection for Inline Rename
  useEffect(() => {
    if (renamingItemName && renameInputRef.current) {
      renameInputRef.current.focus();
      const isDir = items.find(i => i.name === renamingItemName)?.isDirectory;
      const dotIndex = renamingItemName.lastIndexOf('.');
      if (!isDir && dotIndex > 0) {
        renameInputRef.current.setSelectionRange(0, dotIndex);
      } else {
        renameInputRef.current.select();
      }
    }
  }, [renamingItemName]);

  // Auto-focus and File Explorer style selection for Inline Creation
  useEffect(() => {
    if (creatingType && createInputRef.current) {
      createInputRef.current.focus();
      if (creatingType === 'file') {
        const dotIndex = creatingName.lastIndexOf('.');
        if (dotIndex > 0) {
          createInputRef.current.setSelectionRange(0, dotIndex);
        } else {
          createInputRef.current.select();
        }
      } else {
        createInputRef.current.select();
      }
    }
  }, [creatingType]);

  // F2 Shortcut for inline rename
  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'F2' && selectedItem && !renamingItemName && !creatingType) {
        e.preventDefault();
        setRenamingItemName(selectedItem.name);
        setRenameValue(selectedItem.name);
      }
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [selectedItem, renamingItemName, creatingType]);

  // Pagination
  const [currentPage, setCurrentPage] = useState<number>(1);
  const itemsPerPage = 25;

  const fetchDirectory = async (path: string) => {
    try {
      setLoading(true);
      setError(null);
      setSelectedItem(null);
      setRenamingItemName(null);
      setCreatingType(null);
      const data = await api.getRemoteDirectory(deviceId, path);
      setCurrentPath(data.currentPath || '');
      setPathInput(data.currentPath || '');
      const rawItems = Array.isArray(data.items) ? data.items : ((data.items as any)?.$values || []);
      const formattedItems = rawItems.map((x: any) => ({
        name: x.name ?? x.Name ?? '',
        isDirectory: x.isDirectory ?? x.IsDirectory ?? false,
        size: x.size ?? x.Size ?? 0,
        lastModified: x.lastModified ?? x.LastModified ?? ''
      }));
      setItems(formattedItems);
    } catch (err: any) {
      console.error(err);
      const msg: string = err.message || 'Failed to fetch directory contents.';
      if (msg.includes('504') || msg.includes('timed out') || msg.toLowerCase().includes('offline') || msg.toLowerCase().includes('not online')) {
        setError({
          message: 'Device is not connected to the server right now. The agent may need a moment to reconnect — try again in a few seconds.',
          type: 'offline'
        });
      } else if (msg.includes('401') || msg.includes('403')) {
        setError({
          message: 'Access Denied: You do not have permissions to access remote files on this host.',
          type: 'auth'
        });
      } else {
        setError({ message: msg, type: 'generic' });
      }
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    setCurrentPage(1);
    fetchDirectory('');
  }, [deviceId]);

  const osLower = (deviceOS || '').toLowerCase();
  const isUnix = osLower.includes('mac') || osLower.includes('darwin') || osLower.includes('apple') || osLower.includes('linux') || osLower.includes('ubuntu') || osLower.includes('debian') || osLower.includes('fedora') || osLower.includes('centos') || osLower.includes('redhat') || osLower.includes('arch');
  const pathSep = isUnix ? '/' : '\\';

  const handleNavigate = (path: string) => {
    setCurrentPage(1);
    fetchDirectory(path);
  };

  const handleUpDirectory = () => {
    if (!currentPath || currentPath === '') return;
    const parts = currentPath.replace(/[/\\]$/, '').split(/[/\\]/);
    if (parts.length <= 1) {
      handleNavigate(isUnix ? '/' : '');
    } else {
      parts.pop();
      const parent = parts.join(pathSep) || (isUnix ? '/' : '\\');
      handleNavigate(parent.endsWith(':') ? parent + pathSep : parent);
    }
  };

  const handlePathSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    handleNavigate(pathInput);
  };

  const handleDownload = async (item: FileItem) => {
    const fullPath = currentPath ? `${currentPath.replace(/[/\\]$/, '')}${pathSep}${item.name}` : item.name;
    try {
      if (item.isDirectory) {
        setUploadProgress(`Zipping & downloading folder "${item.name}"...`);
      } else {
        setUploadProgress(`Downloading ${item.name} (0%)...`);
      }
      await api.downloadRemoteFile(deviceId, fullPath, (evt) => {
        if (evt.lengthComputable && !item.isDirectory) {
          const percent = Math.round((evt.loaded / evt.total) * 100);
          setUploadProgress(`Downloading ${item.name} (${percent}%)...`);
        } else if (!item.isDirectory) {
          setUploadProgress(`Downloading ${item.name}...`);
        }
      });
      setUploadProgress(null);
    } catch (err: any) {
      setError({ message: err.message || 'Failed to download item.', type: 'generic' });
      setUploadProgress(null);
    }
  };

  const handleDelete = async (item: FileItem) => {
    if (!window.confirm(`Are you sure you want to delete ${item.name}?`)) return;
    const fullPath = currentPath ? `${currentPath.replace(/[/\\]$/, '')}${pathSep}${item.name}` : item.name;
    try {
      setLoading(true);
      await api.deleteRemoteItem(deviceId, fullPath);
      fetchDirectory(currentPath);
    } catch (err: any) {
      setError({ message: err.message || 'Failed to delete item.', type: 'generic' });
      setLoading(false);
    }
  };

  const handleStartCreateFolder = () => {
    setCreatingType('folder');
    setCreatingName('New folder');
  };

  const handleStartCreateFile = () => {
    setCreatingType('file');
    setCreatingName('New Text Document.txt');
  };

  const submitCreate = async () => {
    const name = creatingName.trim();
    const type = creatingType;
    setCreatingType(null);
    if (!name || !type) return;

    const fullPath = currentPath ? `${currentPath.replace(/[/\\]$/, '')}${pathSep}${name}` : name;
    try {
      setLoading(true);
      if (type === 'folder') {
        await api.createRemoteDirectory(deviceId, fullPath);
      } else {
        await api.createRemoteFile(deviceId, fullPath);
      }
      fetchDirectory(currentPath);
    } catch (err: any) {
      setError({ message: err.message || `Failed to create ${type}.`, type: 'generic' });
      setLoading(false);
    }
  };

  const handleStartRename = (item: FileItem) => {
    setRenamingItemName(item.name);
    setRenameValue(item.name);
  };

  const submitInlineRename = async (item: FileItem) => {
    const newName = renameValue.trim();
    const oldName = item.name;
    setRenamingItemName(null);

    if (!newName || newName === oldName) return;

    const fullPath = currentPath ? `${currentPath.replace(/[/\\]$/, '')}${pathSep}${oldName}` : oldName;
    try {
      setLoading(true);
      await api.renameRemoteItem(deviceId, fullPath, newName);
      fetchDirectory(currentPath);
    } catch (err: any) {
      setError({ message: err.message || 'Failed to rename item.', type: 'generic' });
      setLoading(false);
    }
  };

  const handleMove = (item: FileItem) => {
    const fullPath = currentPath ? `${currentPath.replace(/[/\\]$/, '')}${pathSep}${item.name}` : item.name;
    setPathModal({ type: 'move', item, destPath: fullPath });
  };

  const handleCopy = (item: FileItem) => {
    const fullPath = currentPath ? `${currentPath.replace(/[/\\]$/, '')}${pathSep}${item.name}` : item.name;
    setPathModal({ type: 'copy', item, destPath: fullPath });
  };

  const handleConfirmPathModal = async () => {
    if (!pathModal || !pathModal.destPath.trim()) return;
    const { type, item, destPath } = pathModal;
    const fullPath = currentPath ? `${currentPath.replace(/[/\\]$/, '')}${pathSep}${item.name}` : item.name;
    setPathModal(null);

    if (destPath.trim() === fullPath) return;

    try {
      setLoading(true);
      if (type === 'move') {
        await api.moveRemoteItem(deviceId, fullPath, destPath.trim());
      } else {
        await api.copyRemoteItem(deviceId, fullPath, destPath.trim());
      }
      fetchDirectory(currentPath);
    } catch (err: any) {
      setError({ message: err.message || `Failed to ${type} item.`, type: 'generic' });
      setLoading(false);
    }
  };

  const handleFileUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const files = e.target.files;
    if (!files || files.length === 0) return;
    const file = files[0];
    try {
      setIsUploading(true);
      setUploadProgress(`Uploading ${file.name} (0%)...`);
      await api.uploadRemoteFile(deviceId, currentPath, file, (evt) => {
        if (evt.lengthComputable) {
          const percent = Math.round((evt.loaded / evt.total) * 100);
          setUploadProgress(`Uploading ${file.name} (${percent}%)...`);
        } else {
          setUploadProgress(`Uploading ${file.name}...`);
        }
      });
      setUploadProgress(`Upload complete! Processing...`);
      setTimeout(() => {
        setIsUploading(false);
        setUploadProgress(null);
        fetchDirectory(currentPath);
      }, 1500);
    } catch (err: any) {
      setError({ message: err.message || 'Failed to upload file.', type: 'generic' });
      setIsUploading(false);
      setUploadProgress(null);
    }
  };

  const formatSize = (bytes?: number) => {
    if (bytes === undefined || bytes === 0) return '-';
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    if (bytes < 1024 * 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    return `${(bytes / (1024 * 1024 * 1024)).toFixed(2)} GB`;
  };

  const getFileIcon = (item: FileItem) => {
    if (item.isDirectory) {
      if (!currentPath) return <HardDrive size={18} className="text-sky-500 shrink-0" />;
      return <Folder size={18} className="text-amber-500 fill-amber-400/20 shrink-0" />;
    }
    const ext = item.name.split('.').pop()?.toLowerCase() || '';
    if (['exe', 'msi', 'bat', 'cmd', 'ps1', 'sh', 'vbs'].includes(ext)) {
      return <FileCode size={18} className="text-emerald-500 shrink-0" />;
    }
    if (['xls', 'xlsx', 'csv'].includes(ext)) {
      return <FileSpreadsheet size={18} className="text-emerald-600 shrink-0" />;
    }
    if (['jpg', 'jpeg', 'png', 'gif', 'bmp', 'svg', 'webp'].includes(ext)) {
      return <FileImage size={18} className="text-purple-500 shrink-0" />;
    }
    if (['zip', 'rar', '7z', 'tar', 'gz', 'iso'].includes(ext)) {
      return <FileArchive size={18} className="text-rose-500 shrink-0" />;
    }
    return <FileText size={18} style={{ color: 'var(--text-muted)' }} className="shrink-0" />;
  };

  // Filtering & Pagination Math
  const filteredItems = items.filter(item =>
    item.name.toLowerCase().includes(searchTerm.toLowerCase())
  );
  const totalItems = filteredItems.length;
  const totalPages = Math.ceil(totalItems / itemsPerPage) || 1;
  const startIndex = (currentPage - 1) * itemsPerPage;
  const endIndex = Math.min(startIndex + itemsPerPage, totalItems);
  const paginatedItems = filteredItems.slice(startIndex, endIndex);

  return (
    <div className="w-full space-y-6" style={{ color: 'var(--text-primary)' }}>
      
      {/* Interactive Breadcrumb Trail Navigation */}
      {onBack && (
        <div className="flex items-center gap-2 text-xs font-semibold pb-1 select-none" style={{ color: 'var(--text-muted)' }}>
          <button
            onClick={() => {
              localStorage.removeItem('zepwire_target_group');
              if (onTabChange) onTabChange('groups');
              else onBack();
            }}
            className="hover:underline transition-colors cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
            title="Open Device Groups Tab"
          >
            Group
          </button>
          <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
          <button
            onClick={() => {
              const grp = deviceGroup || 'Unassigned';
              localStorage.setItem('zepwire_target_group', grp);
              if (onTabChange) onTabChange('groups');
              else onBack();
            }}
            className="hover:underline transition-colors cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
            title={`Open group view for: ${deviceGroup || 'Unassigned'}`}
          >
            {deviceGroup || 'Unassigned'}
          </button>
          <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
          <button onClick={onBack} className="hover:underline transition-colors cursor-pointer font-bold" style={{ color: 'var(--text-primary)' }}>
            {deviceName || deviceSerial || deviceId}
          </button>
          <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
          <span className="text-amber-500 dark:text-amber-400 font-bold">Remote Files</span>
        </div>
      )}

      {/* Page Header */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <HardDrive size={24} className="text-amber-500" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Remote Files
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-amber-500/10 text-amber-500 border-amber-500/20">
                Remote Explorer
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceSerial || deviceName || deviceId} • File Explorer
            </p>
          </div>
        </div>
      </div>

      {/* Main Content Card Container */}
      <div
        className="rounded-xl shadow-3xs overflow-hidden flex flex-col transition-all"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
      >
        
        {/* Filter & Action Bar */}
        <div
          className="p-4 flex flex-wrap items-center justify-between gap-3 shrink-0"
          style={{ backgroundColor: 'var(--input-bg)', borderBottom: '1px solid var(--border)' }}
        >
          <div className="flex items-center gap-2 flex-1 min-w-[240px]">
            <form onSubmit={handlePathSubmit} className="flex-1 flex items-center gap-2">
              <span className="text-xs font-mono shrink-0" style={{ color: 'var(--text-muted)' }}>Path:</span>
              <input
                type="text"
                value={pathInput}
                onChange={e => setPathInput(e.target.value)}
                placeholder={
                  isUnix
                    ? "Type remote path (e.g. / or /System)..."
                    : "Type remote path (e.g. C:\\ or C:\\Windows)..."
                }
                className="w-full rounded-lg px-3 py-1.5 text-xs font-mono outline-none transition-colors"
                style={{
                  backgroundColor: 'var(--bg-surface)',
                  border: '1px solid var(--border)',
                  color: 'var(--text-primary)'
                }}
              />
            </form>

            <button
              onClick={() => fetchDirectory(currentPath)}
              disabled={loading}
              className="p-2 rounded-lg transition-colors disabled:opacity-50 cursor-pointer"
              style={{ color: 'var(--text-muted)' }}
              title="Refresh Directory"
            >
              <RotateCw size={14} className={loading ? 'animate-spin' : ''} />
            </button>
          </div>

          <div className="flex items-center gap-2">
            <div className="relative w-44 sm:w-56">
              <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2" style={{ color: 'var(--text-muted)' }} />
              <input
                type="text"
                value={searchTerm}
                onChange={e => {
                  setSearchTerm(e.target.value);
                  setCurrentPage(1);
                }}
                placeholder="Search files..."
                className="w-full rounded-lg pl-8 pr-3 py-1.5 text-xs outline-none transition-colors"
                style={{
                  backgroundColor: 'var(--bg-surface)',
                  border: '1px solid var(--border)',
                  color: 'var(--text-primary)'
                }}
              />
            </div>

            <button
              onClick={handleUpDirectory}
              disabled={!currentPath}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold disabled:opacity-40 cursor-pointer transition-all"
              style={{
                backgroundColor: 'var(--bg-surface)',
                border: '1px solid var(--border)',
                color: 'var(--text-primary)'
              }}
              title="Up to Parent Directory"
            >
              <FolderUp size={14} />
              <span>Up</span>
            </button>

            <button
              onClick={handleStartCreateFolder}
              disabled={loading || !!creatingType}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer transition-all border border-amber-500/30 text-amber-500 hover:bg-amber-500/10"
              title="Create New Folder"
            >
              <FolderPlus size={14} />
              <span>New Folder</span>
            </button>

            <button
              onClick={handleStartCreateFile}
              disabled={loading || !!creatingType}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold cursor-pointer transition-all border border-sky-500/30 text-sky-500 hover:bg-sky-500/10"
              title="Create New File"
            >
              <FilePlus size={14} />
              <span>New File</span>
            </button>

            <label
              className="flex items-center gap-1.5 px-3.5 py-1.5 rounded-lg text-xs font-semibold cursor-pointer transition-all shadow-2xs"
              style={{
                backgroundColor: 'var(--text-primary)',
                color: 'var(--bg-surface)'
              }}
            >
              <Upload size={14} />
              <span>Upload File</span>
              <input type="file" onChange={handleFileUpload} className="hidden" disabled={isUploading} />
            </label>
          </div>
        </div>

        {/* Status / Alert Bar */}
        {uploadProgress && (
          <div
            className="px-4 py-2 text-xs flex items-center gap-2 font-medium"
            style={{
              backgroundColor: 'rgba(59,130,246,0.1)',
              borderBottom: '1px solid var(--border)',
              color: '#3b82f6'
            }}
          >
            <CheckCircle2 size={14} className="animate-spin" />
            <span>{uploadProgress}</span>
          </div>
        )}

        {/* Content Table / Error Area */}
        <div className="overflow-x-auto min-h-[350px]" style={{ backgroundColor: 'var(--bg-surface)' }}>
          {loading ? (
            <div className="py-20 flex flex-col items-center justify-center gap-3" style={{ color: 'var(--text-muted)' }}>
              <RotateCw size={28} className="animate-spin text-sky-500" />
              <span className="text-xs font-semibold">Scanning remote file system...</span>
            </div>
          ) : error ? (
            <div className="py-16 flex flex-col items-center justify-center gap-3 px-8 text-center">
              <ShieldAlert size={38} className={error.type === 'auth' ? 'text-rose-500' : 'text-amber-500'} />
              <div>
                <p className="text-xs font-bold mb-1" style={{ color: 'var(--text-primary)' }}>
                  {error.type === 'auth' ? 'Permission Denied' : error.type === 'offline' ? 'Device Offline' : 'Error Accessing Files'}
                </p>
                <p className="text-xs max-w-md" style={{ color: 'var(--text-muted)' }}>{error.message}</p>
              </div>
              <button
                onClick={() => fetchDirectory(currentPath)}
                className="mt-2 px-4 py-1.5 text-xs font-semibold rounded-lg transition-colors cursor-pointer"
                style={{
                  backgroundColor: 'var(--text-primary)',
                  color: 'var(--bg-surface)'
                }}
              >
                Retry
              </button>
            </div>
          ) : filteredItems.length === 0 ? (
            <div className="py-20 flex flex-col items-center justify-center gap-2" style={{ color: 'var(--text-muted)' }}>
              <Folder size={36} className="opacity-40" />
              <span className="text-sm font-semibold">Folder is empty</span>
              <span className="text-xs opacity-75">No files or subdirectories found matching filter criteria.</span>
            </div>
          ) : (
            <table className="w-full text-left border-collapse text-xs">
              <thead>
                <tr
                  className="font-mono text-[9px] font-black tracking-wider uppercase"
                  style={{
                    backgroundColor: 'var(--input-bg)',
                    borderBottom: '1px solid var(--border)',
                    color: 'var(--text-muted)'
                  }}
                >
                  <th className="px-5 py-2.5">Name</th>
                  <th className="px-5 py-2.5 text-right w-32">Size</th>
                  <th className="px-5 py-2.5 text-right w-48">Last Modified</th>
                  <th className="px-5 py-2.5 text-center w-24">Operations</th>
                </tr>
              </thead>
              <tbody className="divide-y font-sans" style={{ borderColor: 'var(--border)', color: 'var(--text-primary)' }}>
                {creatingType && (
                  <tr className="bg-sky-500/10 border-b border-sky-500/30">
                    <td className="px-5 py-2 flex items-center gap-2.5 min-h-[40px]">
                      {creatingType === 'folder' ? (
                        <Folder size={18} className="text-amber-500 fill-amber-400/20 shrink-0" />
                      ) : (
                        <FileText size={18} className="text-sky-500 shrink-0" />
                      )}
                      <form
                        onSubmit={e => {
                          e.preventDefault();
                          submitCreate();
                        }}
                        className="flex items-center gap-1.5 flex-1 max-w-md"
                      >
                        <input
                          ref={createInputRef}
                          type="text"
                          value={creatingName}
                          onChange={e => setCreatingName(e.target.value)}
                          onKeyDown={e => {
                            if (e.key === 'Escape') {
                              e.preventDefault();
                              setCreatingType(null);
                            }
                          }}
                          onBlur={submitCreate}
                          className="w-full font-mono text-xs px-2 py-0.5 rounded outline-none shadow-xs transition-all"
                          style={{
                            backgroundColor: 'var(--bg-surface)',
                            border: '1.5px solid #3b82f6',
                            boxShadow: '0 0 0 3px rgba(59,130,246,0.25)',
                            color: 'var(--text-primary)'
                          }}
                        />
                      </form>
                    </td>
                    <td className="px-5 py-2.5 font-mono text-right text-xs" style={{ color: 'var(--text-muted)' }}>-</td>
                    <td className="px-5 py-2.5 font-mono text-right text-xs" style={{ color: 'var(--text-muted)' }}>Now</td>
                    <td className="px-5 py-2.5 text-center text-xs text-sky-500 font-semibold">Creating...</td>
                  </tr>
                )}
                {paginatedItems.map((item, idx) => {
                  const isSelected = selectedItem?.name === item.name;
                  const fullPath = currentPath ? `${currentPath.replace(/[/\\]$/, '')}${pathSep}${item.name}` : item.name;

                  return (
                    <tr
                      key={idx}
                      onClick={() => setSelectedItem(item)}
                      onDoubleClick={() => {
                        if (item.isDirectory) {
                          handleNavigate(fullPath);
                        }
                      }}
                      className="transition-colors cursor-pointer hover:bg-[var(--bg-hover)]"
                      style={{
                        backgroundColor: isSelected ? 'rgba(59,130,246,0.12)' : 'transparent',
                        borderBottom: '1px solid var(--border)'
                      }}
                    >
                      <td className="px-5 py-2 flex items-center gap-2.5 min-h-[40px]">
                        {getFileIcon(item)}
                        {renamingItemName === item.name ? (
                          <div className="flex items-center gap-1 flex-1 max-w-md" onClick={e => e.stopPropagation()}>
                            <form
                              onSubmit={e => {
                                e.preventDefault();
                                submitInlineRename(item);
                              }}
                              className="flex items-center gap-1.5 flex-1"
                            >
                              <input
                                ref={renameInputRef}
                                type="text"
                                value={renameValue}
                                onChange={e => setRenameValue(e.target.value)}
                                onKeyDown={e => {
                                  if (e.key === 'Escape') {
                                    e.preventDefault();
                                    e.stopPropagation();
                                    setRenamingItemName(null);
                                  }
                                }}
                                onBlur={() => submitInlineRename(item)}
                                className="w-full font-mono text-xs px-2 py-0.5 rounded outline-none shadow-xs transition-all"
                                style={{
                                  backgroundColor: 'var(--bg-surface)',
                                  border: '1.5px solid #3b82f6',
                                  boxShadow: '0 0 0 3px rgba(59,130,246,0.25)',
                                  color: 'var(--text-primary)'
                                }}
                              />
                            </form>
                          </div>
                        ) : (
                          <span
                            onDoubleClick={e => {
                              e.stopPropagation();
                              handleStartRename(item);
                            }}
                            className={`font-mono text-xs truncate max-w-md ${item.isDirectory ? 'font-bold' : ''}`}
                            title="Click edit button or double click text to rename (F2)"
                          >
                            {item.name}
                          </span>
                        )}
                      </td>
                      <td className="px-5 py-2.5 font-mono text-right" style={{ color: 'var(--text-muted)' }}>
                        {formatSize(item.size)}
                      </td>
                      <td className="px-5 py-2.5 font-mono text-right" style={{ color: 'var(--text-muted)' }}>
                        {item.lastModified || '-'}
                      </td>
                      <td className="px-5 py-2.5">
                        <div className="flex items-center justify-center gap-1.5" onClick={e => e.stopPropagation()}>
                          {!item.isDirectory && (
                            <button
                              onClick={() => handleDownload(item)}
                              className="p-1 rounded transition-colors cursor-pointer hover:bg-[var(--bg-hover)]"
                              style={{ color: 'var(--text-muted)' }}
                              title="Download File"
                            >
                              <Download size={14} />
                            </button>
                          )}
                          <button
                            onClick={() => handleStartRename(item)}
                            className="p-1 rounded text-sky-500 hover:bg-sky-500/10 transition-colors cursor-pointer"
                            title="Rename (F2)"
                          >
                            <Edit3 size={14} />
                          </button>
                          <button
                            onClick={() => handleCopy(item)}
                            className="p-1 rounded text-indigo-500 hover:bg-indigo-500/10 transition-colors cursor-pointer"
                            title="Copy"
                          >
                            <Copy size={14} />
                          </button>
                          <button
                            onClick={() => handleMove(item)}
                            className="p-1 rounded text-amber-500 hover:bg-amber-500/10 transition-colors cursor-pointer"
                            title="Move"
                          >
                            <ExternalLink size={14} />
                          </button>
                          <button
                            onClick={() => handleDelete(item)}
                            className="p-1 rounded text-rose-500 hover:bg-rose-500/10 transition-colors cursor-pointer"
                            title="Delete Remote Item"
                          >
                            <Trash2 size={14} />
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          )}
        </div>

        {/* Card Footer with Item Count & Pagination */}
        <div
          className="p-4 flex flex-col sm:flex-row justify-between items-center gap-3 text-xs font-mono"
          style={{
            backgroundColor: 'var(--input-bg)',
            borderTop: '1px solid var(--border)',
            color: 'var(--text-muted)'
          }}
        >
          <div>
            Showing <span className="font-bold" style={{ color: 'var(--text-primary)' }}>{totalItems > 0 ? startIndex + 1 : 0}</span> to <span className="font-bold" style={{ color: 'var(--text-primary)' }}>{endIndex}</span> of <span className="font-bold" style={{ color: 'var(--text-primary)' }}>{totalItems}</span> items
          </div>

          <div className="flex items-center gap-2">
            <button
              onClick={() => setCurrentPage(prev => Math.max(prev - 1, 1))}
              disabled={currentPage === 1 || loading}
              className="p-1 rounded disabled:opacity-40 transition-colors cursor-pointer hover:bg-[var(--bg-hover)]"
            >
              <ChevronLeft size={15} />
            </button>
            <span>
              Page <strong style={{ color: 'var(--text-primary)' }}>{currentPage}</strong> of {totalPages}
            </span>
            <button
              onClick={() => setCurrentPage(prev => Math.min(prev + 1, totalPages))}
              disabled={currentPage === totalPages || loading}
              className="p-1 rounded disabled:opacity-40 transition-colors cursor-pointer hover:bg-[var(--bg-hover)]"
            >
              <ChevronRight size={15} />
            </button>
          </div>
        </div>

      </div>

      {/* Path Modal for Move & Copy */}
      {pathModal && (
        <div className="fixed inset-0 z-50 bg-black/60 backdrop-blur-xs flex items-center justify-center p-4">
          <div
            className="w-full max-w-md rounded-2xl p-6 shadow-2xl space-y-4 animate-in fade-in zoom-in-95 duration-150"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <div className="flex items-center justify-between">
              <h3 className="text-sm font-bold capitalize flex items-center gap-2" style={{ color: 'var(--text-primary)' }}>
                {pathModal.type === 'move' ? <ExternalLink size={16} className="text-amber-500" /> : <Copy size={16} className="text-indigo-500" />}
                {pathModal.type} "{pathModal.item.name}"
              </h3>
              <button
                onClick={() => setPathModal(null)}
                className="text-xs font-semibold px-2 py-1 rounded transition-colors"
                style={{ color: 'var(--text-muted)' }}
              >
                ✕
              </button>
            </div>

            <p className="text-xs" style={{ color: 'var(--text-muted)' }}>
              Enter target remote destination path for this {pathModal.item.isDirectory ? 'directory' : 'file'}:
            </p>

            <input
              type="text"
              value={pathModal.destPath}
              onChange={e => setPathModal({ ...pathModal, destPath: e.target.value })}
              onKeyDown={e => {
                if (e.key === 'Enter') handleConfirmPathModal();
                if (e.key === 'Escape') setPathModal(null);
              }}
              autoFocus
              className="w-full rounded-lg px-3 py-2 text-xs font-mono outline-none transition-colors"
              style={{
                backgroundColor: 'var(--input-bg)',
                border: '1px solid var(--border)',
                color: 'var(--text-primary)'
              }}
            />

            <div className="flex items-center justify-end gap-2 pt-2">
              <button
                onClick={() => setPathModal(null)}
                className="px-4 py-1.5 rounded-lg text-xs font-semibold cursor-pointer transition-colors"
                style={{ backgroundColor: 'var(--input-bg)', color: 'var(--text-muted)', border: '1px solid var(--border)' }}
              >
                Cancel
              </button>
              <button
                onClick={handleConfirmPathModal}
                className="px-4 py-1.5 rounded-lg text-xs font-semibold cursor-pointer transition-colors shadow-2xs"
                style={{
                  backgroundColor: pathModal.type === 'move' ? '#f59e0b' : '#6366f1',
                  color: '#ffffff'
                }}
              >
                {pathModal.type === 'move' ? 'Move Item' : 'Copy Item'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}



