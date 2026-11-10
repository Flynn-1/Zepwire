/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/exhaustive-deps */

import React, { useState, useEffect, useRef, useCallback } from 'react';
import { 
  Search, 
  RotateCw, 
  Loader2, 
  ChevronLeft, 
  ShieldAlert, 
  Sliders, 
  AlertTriangle,
  X,
  Folder,
  FolderPlus,
  FilePlus,
  Trash2,
  Edit2,
  Copy,
  Check,
  ChevronRight,
  ArrowUp
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface RegistryValue {
  name: string;
  rawName: string;
  type: string;
  data: string;
}

interface RegistryPanelProps {
  deviceId: string;
  deviceOS: string;
  deviceName: string;
  deviceGroup?: string;
  onClose: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

const ROOT_HIVES = [
  'HKEY_CLASSES_ROOT',
  'HKEY_CURRENT_USER',
  'HKEY_LOCAL_MACHINE',
  'HKEY_USERS',
  'HKEY_CURRENT_CONFIG'
];

const VALUE_TYPES = [
  { value: 'REG_SZ', label: 'REG_SZ (String)' },
  { value: 'REG_DWORD', label: 'REG_DWORD (32-bit Integer)' },
  { value: 'REG_QWORD', label: 'REG_QWORD (64-bit Integer)' },
  { value: 'REG_EXPAND_SZ', label: 'REG_EXPAND_SZ (Expandable String)' },
  { value: 'REG_MULTI_SZ', label: 'REG_MULTI_SZ (Multi-String Array)' },
  { value: 'REG_BINARY', label: 'REG_BINARY (Binary / Hex)' }
];

export default function RegistryPanel({
  deviceId,
  deviceOS,
  deviceName,
  deviceGroup,
  onClose,
  onTabChange,
  onSearchChange
}: RegistryPanelProps) {
  const [currentPath, setCurrentPath] = useState<string>('HKEY_LOCAL_MACHINE\\SOFTWARE');
  const [pathInput, setPathInput] = useState<string>('HKEY_LOCAL_MACHINE\\SOFTWARE');
  const [subKeys, setSubKeys] = useState<string[]>([]);
  const [values, setValues] = useState<RegistryValue[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  
  // Search Filters
  const [subKeySearch, setSubKeySearch] = useState<string>('');
  const [valueSearch, setValueSearch] = useState<string>('');
  const [copied, setCopied] = useState<boolean>(false);

  // Modals
  const [showNewKeyModal, setShowNewKeyModal] = useState<boolean>(false);
  const [newKeyName, setNewKeyName] = useState<string>('');

  const [showValueModal, setShowValueModal] = useState<boolean>(false);
  const [editingValue, setEditingValue] = useState<RegistryValue | null>(null);
  const [valName, setValName] = useState<string>('');
  const [valType, setValType] = useState<string>('REG_SZ');
  const [valData, setValData] = useState<string>('');

  const [showDeleteKeyModal, setShowDeleteKeyModal] = useState<boolean>(false);
  const [showDeleteValueModal, setShowDeleteValueModal] = useState<boolean>(false);
  const [targetDeleteValue, setTargetDeleteValue] = useState<RegistryValue | null>(null);

  const [actionPending, setActionPending] = useState<boolean>(false);

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();
  const activeRequestId = useRef(0);

  const isWindows = !deviceOS || deviceOS.toLowerCase().includes('win') || (!deviceOS.toLowerCase().includes('linux') && !deviceOS.toLowerCase().includes('mac'));

  const loadKey = useCallback(async (targetKeyPath: string, isSilent: boolean = false) => {
    const reqId = ++activeRequestId.current;
    const abortController = new AbortController();
    const safetyTimeout = setTimeout(() => abortController.abort(), 25000);

    try {
      if (!isSilent) {
        setLoading(true);
        setError(null);
      }
      const data = await api.getRegistryKey(deviceId, targetKeyPath, abortController.signal);
      if (reqId === activeRequestId.current) {
        if (data.error) {
          setError({ message: data.error, type: 'generic' });
          setSubKeys([]);
          setValues([]);
        } else {
          setCurrentPath(data.keyPath || targetKeyPath);
          setPathInput(data.keyPath || targetKeyPath);
          setSubKeys(Array.isArray(data.subKeys) ? data.subKeys : []);
          setValues(Array.isArray(data.values) ? data.values : []);
          setError(null);
        }
      }
    } catch (err: any) {
      if (reqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to read registry key.';
        if (err.name === 'AbortError' || msg.includes('504') || msg.includes('timed out')) {
          setError({ message: 'Request timed out waiting for agent response.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log in again.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You do not have permissions to view the registry.', type: 'auth' });
        } else {
          setError({ message: msg, type: 'generic' });
        }
      }
    } finally {
      clearTimeout(safetyTimeout);
      if (reqId === activeRequestId.current && !isSilent) {
        setLoading(false);
      }
    }
  }, [deviceId]);

  useEffect(() => {
    loadKey(currentPath);
  }, [loadKey]);

  const handleNavigatePath = (path: string) => {
    const trimmed = path.trim().replace(/\/+/g, '\\').replace(/^\\+|\\+$/g, '');
    loadKey(trimmed);
  };

  const handleGoUp = () => {
    if (!currentPath) return;
    const parts = currentPath.split('\\');
    if (parts.length <= 1) {
      loadKey('');
    } else {
      parts.pop();
      loadKey(parts.join('\\'));
    }
  };

  const handleSubKeyClick = (sub: string) => {
    const nextPath = currentPath ? `${currentPath}\\${sub}` : sub;
    loadKey(nextPath);
  };

  const handleCopyPath = () => {
    if (navigator.clipboard) {
      navigator.clipboard.writeText(currentPath);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
      addToast({ message: 'Path copied to clipboard', type: 'info' });
    }
  };

  // Create Key
  const handleCreateKey = async () => {
    if (!newKeyName.trim()) return;
    setActionPending(true);
    try {
      const res = await api.createRegistryKey(deviceId, currentPath, newKeyName.trim());
      if (res.success) {
        addToast({ message: res.message || `Key '${newKeyName}' created successfully.`, type: 'success' });
        setShowNewKeyModal(false);
        setNewKeyName('');
        await loadKey(currentPath, true);
      } else {
        addToast({ message: res.message || 'Failed to create registry key.', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to create registry key.', type: 'error' });
    } finally {
      setActionPending(false);
    }
  };

  // Delete Key
  const handleDeleteKey = async () => {
    if (!currentPath) return;
    setActionPending(true);
    try {
      const res = await api.deleteRegistryKey(deviceId, currentPath);
      if (res.success) {
        addToast({ message: res.message || 'Key deleted successfully.', type: 'success' });
        setShowDeleteKeyModal(false);
        handleGoUp();
      } else {
        addToast({ message: res.message || 'Failed to delete registry key.', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to delete registry key.', type: 'error' });
    } finally {
      setActionPending(false);
    }
  };

  // Save Value (Create or Edit)
  const handleSaveValue = async () => {
    setActionPending(true);
    try {
      const res = await api.setRegistryValue(deviceId, currentPath, valName, valType, valData);
      if (res.success) {
        addToast({ message: res.message || 'Value saved successfully.', type: 'success' });
        setShowValueModal(false);
        setEditingValue(null);
        await loadKey(currentPath, true);
      } else {
        addToast({ message: res.message || 'Failed to save value.', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to save value.', type: 'error' });
    } finally {
      setActionPending(false);
    }
  };

  // Delete Value
  const handleDeleteValue = async () => {
    if (!targetDeleteValue) return;
    setActionPending(true);
    try {
      const res = await api.deleteRegistryValue(deviceId, currentPath, targetDeleteValue.rawName);
      if (res.success) {
        addToast({ message: res.message || 'Value deleted successfully.', type: 'success' });
        setShowDeleteValueModal(false);
        setTargetDeleteValue(null);
        await loadKey(currentPath, true);
      } else {
        addToast({ message: res.message || 'Failed to delete value.', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to delete value.', type: 'error' });
    } finally {
      setActionPending(false);
    }
  };

  const filteredSubKeys = subKeys.filter(k => 
    !subKeySearch || k.toLowerCase().includes(subKeySearch.toLowerCase().trim())
  );

  const filteredValues = values.filter(v => 
    !valueSearch || 
    v.name.toLowerCase().includes(valueSearch.toLowerCase().trim()) ||
    v.data.toLowerCase().includes(valueSearch.toLowerCase().trim()) ||
    v.type.toLowerCase().includes(valueSearch.toLowerCase().trim())
  );

  const getTypeBadgeStyle = (type: string) => {
    switch (type) {
      case 'REG_SZ':
        return 'bg-blue-50 dark:bg-blue-500/10 text-blue-700 dark:text-blue-400 border-blue-200 dark:border-blue-500/20';
      case 'REG_DWORD':
        return 'bg-emerald-50 dark:bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 border-emerald-200 dark:border-emerald-500/20';
      case 'REG_QWORD':
        return 'bg-violet-50 dark:bg-violet-500/10 text-violet-700 dark:text-violet-400 border-violet-200 dark:border-violet-500/20';
      case 'REG_EXPAND_SZ':
        return 'bg-cyan-50 dark:bg-cyan-500/10 text-cyan-700 dark:text-cyan-400 border-cyan-200 dark:border-cyan-500/20';
      case 'REG_MULTI_SZ':
        return 'bg-amber-50 dark:bg-amber-500/10 text-amber-700 dark:text-amber-400 border-amber-200 dark:border-amber-500/20';
      case 'REG_BINARY':
        return 'bg-purple-50 dark:bg-purple-500/10 text-purple-700 dark:text-purple-400 border-purple-200 dark:border-purple-500/20';
      default:
        return 'bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]';
    }
  };

  return (
    <div ref={panelRef} className="w-full space-y-6 font-sans">
      {/* Interactive Breadcrumb Trail Navigation */}
      <div className="flex items-center gap-2 text-xs font-semibold pb-1 select-none" style={{ color: 'var(--text-muted)' }}>
        <button
          onClick={() => {
            localStorage.removeItem('zepwire_target_group');
            if (onTabChange) onTabChange('groups');
            else onClose();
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
            else onClose();
          }}
          className="hover:underline transition-colors cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
          title={`Open group view for: ${deviceGroup || 'Unassigned'}`}
        >
          {deviceGroup || 'Unassigned'}
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <button onClick={onClose} className="hover:underline transition-colors cursor-pointer font-bold" style={{ color: 'var(--text-primary)' }}>
          {deviceName || deviceId}
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <span className="text-indigo-500 dark:text-indigo-400 font-bold">Registry Editor</span>
      </div>

      {/* Page Header matching TaskManagerPanel */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <Sliders size={24} className="text-indigo-600" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Registry Editor
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-indigo-50 dark:bg-indigo-500/10 text-indigo-700 dark:text-indigo-400 border-indigo-200 dark:border-indigo-500/20">
                Windows Registry
              </span>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-mono font-bold tracking-wider uppercase border bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]">
                {subKeys.length} Subkeys
              </span>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-mono font-bold tracking-wider uppercase border bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]">
                {values.length} Values
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName || deviceId} &bull; Remote registry inspection &amp; value management
            </p>
          </div>
        </div>
      </div>

      {/* Quick Hive Jump Bar */}
      <div className="flex items-center gap-1.5 overflow-x-auto pb-1 text-xs">
        <span className="text-[11px] font-bold uppercase tracking-wider font-mono text-[var(--text-muted)] mr-1 shrink-0">Hives:</span>
        {ROOT_HIVES.map(hive => {
          const isSelected = currentPath.startsWith(hive);
          const shortName = hive.replace('HKEY_', '');
          return (
            <button
              key={hive}
              onClick={() => handleNavigatePath(hive)}
              className={`px-2.5 py-1 rounded text-xs font-mono font-semibold transition-colors cursor-pointer shrink-0 border ${
                isSelected 
                  ? 'bg-indigo-600 text-white border-indigo-600 shadow-2xs' 
                  : 'bg-[var(--bg-surface)] text-[var(--text-primary)] border-[var(--border)] hover:bg-[var(--bg-hover)]'
              }`}
            >
              {shortName}
            </button>
          );
        })}
      </div>

      {/* Address / Path Navigation Bar */}
      <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-3 shadow-3xs flex items-center gap-2">
        <button
          onClick={handleGoUp}
          disabled={!currentPath || loading}
          className="p-1.5 rounded-lg border border-[var(--border)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] disabled:opacity-40 disabled:hover:bg-transparent transition-colors cursor-pointer"
          title="Go to parent key"
        >
          <ArrowUp size={15} />
        </button>

        <div className="relative flex-1">
          <input
            type="text"
            className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg py-1.5 px-3 text-xs font-mono text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none focus:border-indigo-500 transition-all"
            value={pathInput}
            onChange={(e) => setPathInput(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter') handleNavigatePath(pathInput);
            }}
            placeholder="e.g. HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft"
          />
        </div>

        <button
          onClick={() => handleNavigatePath(pathInput)}
          disabled={loading}
          className="px-3 py-1.5 bg-indigo-600 text-white rounded-lg text-xs font-semibold hover:bg-indigo-500 transition-colors disabled:opacity-50 cursor-pointer"
        >
          Go
        </button>

        <button
          onClick={handleCopyPath}
          className="p-1.5 rounded-lg border border-[var(--border)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] transition-colors cursor-pointer"
          title="Copy path to clipboard"
        >
          {copied ? <Check size={15} className="text-emerald-500" /> : <Copy size={15} />}
        </button>

        <button
          onClick={() => loadKey(currentPath, false)}
          disabled={loading}
          className="p-1.5 rounded-lg border border-[var(--border)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] transition-colors disabled:opacity-50 cursor-pointer"
          title="Refresh current key"
        >
          <RotateCw size={15} className={loading ? 'animate-spin text-indigo-500' : ''} />
        </button>
      </div>

      {/* Main Two-Pane Container */}
      <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-3xs overflow-hidden flex flex-col md:flex-row min-h-[480px]">
        
        {/* Left Pane: Subkeys Explorer */}
        <div className="w-full md:w-72 border-r border-[var(--border)] flex flex-col bg-[var(--bg-surface)] shrink-0">
          <div className="p-3 border-b border-[var(--border)] flex items-center justify-between gap-2 bg-[var(--input-bg)]">
            <div className="relative flex-1">
              <Search size={12} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
              <input
                type="text"
                placeholder="Filter subkeys..."
                className="w-full bg-[var(--bg-surface)] border border-[var(--border)] rounded-md py-1 pl-7 pr-2 text-xs outline-none focus:border-indigo-400 font-mono text-[var(--text-primary)] placeholder:text-[var(--text-muted)]"
                value={subKeySearch}
                onChange={(e) => setSubKeySearch(e.target.value)}
              />
            </div>
            <button
              onClick={() => {
                setNewKeyName('');
                setShowNewKeyModal(true);
              }}
              disabled={!currentPath}
              className="p-1.5 bg-indigo-50 dark:bg-indigo-500/10 border border-indigo-200 dark:border-indigo-500/20 text-indigo-700 dark:text-indigo-400 hover:bg-indigo-600 hover:text-white rounded-md text-xs transition-colors cursor-pointer disabled:opacity-40"
              title="Add New Subkey"
            >
              <FolderPlus size={14} />
            </button>
          </div>

          <div className="overflow-y-auto flex-1 p-2 space-y-0.5">
            {loading ? (
              <div className="py-12 text-center text-xs text-[var(--text-muted)] flex flex-col items-center gap-2">
                <Loader2 size={16} className="animate-spin text-indigo-600" />
                <span>Loading subkeys...</span>
              </div>
            ) : filteredSubKeys.length === 0 ? (
              <div className="py-12 text-center text-xs text-[var(--text-muted)]">
                {subKeySearch ? 'No matching subkeys' : 'No subkeys under this key'}
              </div>
            ) : (
              filteredSubKeys.map((sub) => (
                <button
                  key={sub}
                  onClick={() => handleSubKeyClick(sub)}
                  className="w-full flex items-center justify-between px-2.5 py-1.5 rounded-lg text-left text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] hover:text-indigo-400 transition-colors group cursor-pointer"
                >
                  <div className="flex items-center gap-2 truncate">
                    <Folder size={13} className="text-amber-500 shrink-0" />
                    <span className="truncate font-mono text-xs">{sub}</span>
                  </div>
                  <ChevronRight size={12} className="text-[var(--text-muted)] opacity-0 group-hover:opacity-100 transition-opacity" />
                </button>
              ))
            )}
          </div>

          {/* Subkeys Pane Footer with Delete Key Button */}
          {currentPath && !ROOT_HIVES.includes(currentPath) && (
            <div className="p-2 border-t border-[var(--border)] bg-[var(--bg-surface)]">
              <button
                onClick={() => setShowDeleteKeyModal(true)}
                className="w-full flex items-center justify-center gap-1.5 px-2.5 py-1.5 text-xs text-rose-500 hover:bg-rose-500/10 border border-rose-500/30 rounded-lg font-semibold transition-colors cursor-pointer"
              >
                <Trash2 size={13} />
                <span>Delete This Key</span>
              </button>
            </div>
          )}
        </div>

        {/* Right Pane: Registry Values Table */}
        <div className="flex-1 flex flex-col min-w-0 bg-[var(--bg-surface)]">
          <div className="p-3 border-b border-[var(--border)] bg-[var(--input-bg)] flex flex-wrap items-center justify-between gap-3">
            <div className="relative flex-1 min-w-[200px]">
              <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
              <input
                type="text"
                placeholder="Search values by name, data, or type..."
                className="w-full bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg py-1.5 pl-8 pr-3 text-xs outline-none focus:border-indigo-400 text-[var(--text-primary)] placeholder:text-[var(--text-muted)] font-mono"
                value={valueSearch}
                onChange={(e) => setValueSearch(e.target.value)}
              />
            </div>

            <div className="flex items-center gap-2">
              <button
                onClick={() => {
                  setEditingValue(null);
                  setValName('');
                  setValType('REG_SZ');
                  setValData('');
                  setShowValueModal(true);
                }}
                disabled={!currentPath}
                className="flex items-center gap-1.5 px-3 py-1.5 bg-indigo-600 text-white rounded-lg text-xs font-semibold hover:bg-indigo-500 transition-colors shadow-2xs cursor-pointer disabled:opacity-40"
              >
                <FilePlus size={13} />
                <span>New Value</span>
              </button>
            </div>
          </div>

          <div className="overflow-x-auto flex-1">
            {loading ? (
              <div className="py-20 flex flex-col items-center justify-center gap-2 text-[var(--text-muted)]">
                <Loader2 size={24} className="animate-spin text-indigo-600" />
                <span className="text-xs font-semibold">Reading registry values from agent...</span>
              </div>
            ) : error ? (
              <div className="py-16 flex flex-col items-center justify-center gap-3 px-8 text-center">
                <ShieldAlert size={36} className={error.type === 'auth' ? 'text-rose-400' : 'text-amber-400'} />
                <div>
                  <p className="text-xs font-bold text-[var(--text-primary)] mb-1">
                    {error.type === 'auth' ? 'Permission Denied' : error.type === 'offline' ? 'Device Offline' : 'Error Reading Key'}
                  </p>
                  <p className="text-xs text-[var(--text-muted)] max-w-md">{error.message}</p>
                </div>
                <button
                  onClick={() => loadKey(currentPath, false)}
                  className="mt-2 px-4 py-1.5 text-xs font-semibold bg-indigo-600 text-white rounded-lg hover:bg-indigo-500 transition-colors cursor-pointer"
                >
                  Retry
                </button>
              </div>
            ) : filteredValues.length === 0 ? (
              <div className="py-20 text-center text-xs text-[var(--text-muted)] font-sans">
                {valueSearch ? 'No values matching search filter' : 'No values in this registry key'}
              </div>
            ) : (
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-mono text-[9px] font-black tracking-wider uppercase select-none">
                    <th className="px-5 py-2.5">Name</th>
                    <th className="px-5 py-2.5">Type</th>
                    <th className="px-5 py-2.5">Data</th>
                    <th className="px-5 py-2.5 text-right">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)] font-sans">
                  {filteredValues.map((val) => (
                    <tr 
                      key={`${val.name}-${val.type}`}
                      className="hover:bg-[var(--bg-hover)] transition-colors group"
                    >
                      {/* Name */}
                      <td className="px-5 py-3 font-mono font-bold text-[var(--text-primary)]">
                        {val.name}
                      </td>

                      {/* Type Badge */}
                      <td className="px-5 py-3">
                        <span className={`inline-flex items-center px-2 py-0.5 rounded text-[10px] font-mono font-bold tracking-wider uppercase border ${getTypeBadgeStyle(val.type)}`}>
                          {val.type}
                        </span>
                      </td>

                      {/* Data */}
                      <td className="px-5 py-3 font-mono text-[var(--text-muted)] max-w-md truncate" title={val.data}>
                        {val.data}
                      </td>

                      {/* Actions */}
                      <td className="px-5 py-3 text-right">
                        <div className="flex items-center justify-end gap-1.5">
                          <button
                            onClick={() => {
                              setEditingValue(val);
                              setValName(val.rawName);
                              setValType(val.type || 'REG_SZ');
                              setValData(val.data);
                              setShowValueModal(true);
                            }}
                            className="p-1 text-[var(--text-muted)] hover:text-indigo-400 rounded hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                            title="Edit Value"
                          >
                            <Edit2 size={13} />
                          </button>
                          <button
                            onClick={() => {
                              setTargetDeleteValue(val);
                              setShowDeleteValueModal(true);
                            }}
                            className="p-1 text-[var(--text-muted)] hover:text-rose-500 rounded hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                            title="Delete Value"
                          >
                            <Trash2 size={13} />
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        </div>
      </div>

      {/* Modal: New Key */}
      {showNewKeyModal && (
        <div className="fixed inset-0 bg-black/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-md w-full p-6 text-[var(--text-primary)] space-y-4 animate-in zoom-in-95 duration-150">
            <div className="flex items-start justify-between">
              <div className="flex items-center gap-3">
                <div className="w-10 h-10 rounded-full bg-indigo-500/10 text-indigo-400 flex items-center justify-center shrink-0 border border-indigo-500/20">
                  <FolderPlus size={20} />
                </div>
                <div>
                  <h4 className="text-base font-bold text-[var(--text-primary)]">New Registry Key</h4>
                  <p className="text-xs text-[var(--text-muted)] mt-0.5">Create subkey under current registry path</p>
                </div>
              </div>
              <button 
                onClick={() => setShowNewKeyModal(false)}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
              >
                <X size={16} />
              </button>
            </div>

            <div className="space-y-3 text-xs">
              <div>
                <label className="block text-[11px] font-bold text-[var(--text-muted)] uppercase tracking-wider mb-1">Parent Path</label>
                <div className="p-2 bg-[var(--input-bg)] border border-[var(--border)] rounded font-mono text-[var(--text-primary)] truncate text-[11px]">
                  {currentPath}
                </div>
              </div>

              <div>
                <label className="block text-[11px] font-bold text-[var(--text-primary)] uppercase tracking-wider mb-1">Key Name</label>
                <input
                  type="text"
                  placeholder="e.g. MyConfig"
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-2 font-mono text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none focus:border-indigo-500"
                  value={newKeyName}
                  onChange={(e) => setNewKeyName(e.target.value)}
                  autoFocus
                />
              </div>
            </div>

            <div className="flex items-center justify-end gap-2 pt-2 border-t border-[var(--border)]">
              <button
                type="button"
                onClick={() => setShowNewKeyModal(false)}
                className="px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] rounded text-xs font-semibold cursor-pointer transition-colors"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleCreateKey}
                disabled={actionPending || !newKeyName.trim()}
                className="px-4 py-1.5 bg-indigo-600 text-white rounded text-xs font-bold hover:bg-indigo-500 transition-colors cursor-pointer flex items-center gap-1.5 shadow-xs disabled:opacity-50"
              >
                {actionPending ? <Loader2 size={12} className="animate-spin" /> : null}
                <span>Create Key</span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Modal: New / Edit Value */}
      {showValueModal && (
        <div className="fixed inset-0 bg-black/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-md w-full p-6 text-[var(--text-primary)] space-y-4 animate-in zoom-in-95 duration-150">
            <div className="flex items-start justify-between">
              <div className="flex items-center gap-3">
                <div className="w-10 h-10 rounded-full bg-indigo-500/10 text-indigo-400 flex items-center justify-center shrink-0 border border-indigo-500/20">
                  <FilePlus size={20} />
                </div>
                <div>
                  <h4 className="text-base font-bold text-[var(--text-primary)]">{editingValue ? 'Edit Registry Value' : 'New Registry Value'}</h4>
                  <p className="text-xs text-[var(--text-muted)] mt-0.5">Write value to selected registry key</p>
                </div>
              </div>
              <button 
                onClick={() => { setShowValueModal(false); setEditingValue(null); }}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
              >
                <X size={16} />
              </button>
            </div>

            <div className="space-y-3 text-xs">
              <div>
                <label className="block text-[11px] font-bold text-[var(--text-primary)] uppercase tracking-wider mb-1">Value Name (Leave blank for Default)</label>
                <input
                  type="text"
                  placeholder="(Default)"
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-2 font-mono text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none focus:border-indigo-500"
                  value={valName}
                  onChange={(e) => setValName(e.target.value)}
                />
              </div>

              <div>
                <label className="block text-[11px] font-bold text-[var(--text-primary)] uppercase tracking-wider mb-1">Value Type</label>
                <CustomSelect
                  value={valType}
                  options={VALUE_TYPES}
                  onChange={(val) => setValType(val)}
                />
              </div>

              <div>
                <label className="block text-[11px] font-bold text-[var(--text-primary)] uppercase tracking-wider mb-1">Value Data</label>
                <textarea
                  rows={3}
                  placeholder={valType === 'REG_DWORD' ? 'e.g. 1 or 0x00000001' : valType === 'REG_BINARY' ? 'e.g. 48 65 6c 6c 6f' : 'Enter value data...'}
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-2 font-mono text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] outline-none focus:border-indigo-500 resize-none"
                  value={valData}
                  onChange={(e) => setValData(e.target.value)}
                />
              </div>
            </div>

            <div className="flex items-center justify-end gap-2 pt-2 border-t border-[var(--border)]">
              <button
                type="button"
                onClick={() => { setShowValueModal(false); setEditingValue(null); }}
                className="px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] rounded text-xs font-semibold cursor-pointer transition-colors"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleSaveValue}
                disabled={actionPending}
                className="px-4 py-1.5 bg-indigo-600 text-white rounded text-xs font-bold hover:bg-indigo-500 transition-colors cursor-pointer flex items-center gap-1.5 shadow-xs disabled:opacity-50"
              >
                {actionPending ? <Loader2 size={12} className="animate-spin" /> : null}
                <span>Save Value</span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Modal: Delete Key Confirmation */}
      {showDeleteKeyModal && (
        <div className="fixed inset-0 bg-black/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-md w-full p-6 text-[var(--text-primary)] space-y-4 animate-in zoom-in-95 duration-150">
            <div className="flex items-start justify-between">
              <div className="flex items-center gap-3">
                <div className="w-10 h-10 rounded-full bg-rose-500/10 text-rose-500 flex items-center justify-center shrink-0 border border-rose-500/20">
                  <AlertTriangle size={20} />
                </div>
                <div>
                  <h4 className="text-base font-bold text-[var(--text-primary)]">Delete Registry Key?</h4>
                  <p className="text-xs text-[var(--text-muted)] mt-0.5">Permanent removal of key and all its subkeys</p>
                </div>
              </div>
              <button 
                onClick={() => setShowDeleteKeyModal(false)}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
              >
                <X size={16} />
              </button>
            </div>

            <div className="p-3 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg text-xs font-mono break-all text-[var(--text-primary)]">
              {currentPath}
            </div>

            <p className="text-xs text-amber-500 bg-amber-500/10 p-2.5 rounded-lg border border-amber-500/20 leading-relaxed">
              <strong>Warning:</strong> Deleting registry keys can cause system instability. Ensure you have backups or know the consequences of removing this key.
            </p>

            <div className="flex items-center justify-end gap-2 pt-2 border-t border-[var(--border)]">
              <button
                type="button"
                onClick={() => setShowDeleteKeyModal(false)}
                className="px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] rounded text-xs font-semibold cursor-pointer transition-colors"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleDeleteKey}
                disabled={actionPending}
                className="px-4 py-1.5 bg-rose-600 text-white rounded text-xs font-bold hover:bg-rose-500 transition-colors cursor-pointer flex items-center gap-1.5 shadow-xs disabled:opacity-50"
              >
                {actionPending ? <Loader2 size={12} className="animate-spin" /> : null}
                <span>Delete Key</span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Modal: Delete Value Confirmation */}
      {showDeleteValueModal && targetDeleteValue && (
        <div className="fixed inset-0 bg-black/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-md w-full p-6 text-[var(--text-primary)] space-y-4 animate-in zoom-in-95 duration-150">
            <div className="flex items-start justify-between">
              <div className="flex items-center gap-3">
                <div className="w-10 h-10 rounded-full bg-rose-500/10 text-rose-500 flex items-center justify-center shrink-0 border border-rose-500/20">
                  <AlertTriangle size={20} />
                </div>
                <div>
                  <h4 className="text-base font-bold text-[var(--text-primary)]">Delete Value?</h4>
                  <p className="text-xs text-[var(--text-muted)] mt-0.5">Remove value from registry key</p>
                </div>
              </div>
              <button 
                onClick={() => { setShowDeleteValueModal(false); setTargetDeleteValue(null); }}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
              >
                <X size={16} />
              </button>
            </div>

            <div className="p-3 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg text-xs space-y-1.5">
              <div className="flex justify-between">
                <span className="text-[var(--text-muted)]">Value Name:</span>
                <span className="font-bold font-mono text-[var(--text-primary)]">{targetDeleteValue.name}</span>
              </div>
              <div className="flex justify-between">
                <span className="text-[var(--text-muted)]">Type:</span>
                <span className="font-mono text-[var(--text-primary)]">{targetDeleteValue.type}</span>
              </div>
            </div>

            <div className="flex items-center justify-end gap-2 pt-2 border-t border-[var(--border)]">
              <button
                type="button"
                onClick={() => { setShowDeleteValueModal(false); setTargetDeleteValue(null); }}
                className="px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] rounded text-xs font-semibold cursor-pointer transition-colors"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleDeleteValue}
                disabled={actionPending}
                className="px-4 py-1.5 bg-rose-600 text-white rounded text-xs font-bold hover:bg-rose-500 transition-colors cursor-pointer flex items-center gap-1.5 shadow-xs disabled:opacity-50"
              >
                {actionPending ? <Loader2 size={12} className="animate-spin" /> : null}
                <span>Delete Value</span>
              </button>
            </div>
          </div>
        </div>
      )}

    </div>
  );
}
