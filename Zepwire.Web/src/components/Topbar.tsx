import React, { useRef, useEffect, useState, useMemo, useCallback } from 'react';
import {
  Search,
  X,
  Monitor,
  ChevronDown,
  User,
  Hash,
  Layers,
  Plus,
  Building,
  Check,
  AlertCircle,
  Trash2,
  AlertTriangle,
  Sun,
  Moon,
  LogOut,
  Settings as SettingsIcon,
  Info,
} from 'lucide-react';
import { Asset, AdminUser } from '../types';
import { getOnlineStatus } from '../lib/telemetry';
import { api } from '../lib/api';
import { Modal, Button, Input, Badge } from './ui';

// ─────────────────────────────────────────────
// Types
// ─────────────────────────────────────────────
interface TopbarProps {
  searchQuery?: string;
  onSearchChange?: (query: string) => void;
  onTabChange: (tab: string) => void;
  assets?: Asset[];
  currentTab?: string;
  selectedAssetId?: string | null;
  onSelectAsset?: (assetId: string, tab: string) => void;
  loggedInUser?: AdminUser | null;
  onRefreshAllData?: () => void;
  activeThemeId?: string;
  onThemeChange?: (themeId: string) => void;
  onLogout?: () => void;
}

type FilterField = 'general' | 'hostname' | 'serial' | 'group' | 'lastUser';

const FILTER_FIELDS: { key: FilterField; label: string; icon: React.ReactNode }[] = [
  { key: 'general', label: 'General', icon: <Search size={13} /> },
  { key: 'hostname', label: 'Hostname', icon: <Monitor size={13} /> },
  { key: 'serial', label: 'Serial No.', icon: <Hash size={13} /> },
  { key: 'group', label: 'Group', icon: <Layers size={13} /> },
  { key: 'lastUser', label: 'User', icon: <User size={13} /> },
];

// ─────────────────────────────────────────────
// Component
// ─────────────────────────────────────────────
export default function Topbar({
  onTabChange,
  assets = [],
  onSelectAsset,
  loggedInUser,
  onRefreshAllData,
  activeThemeId,
  onThemeChange,
  onLogout,
}: TopbarProps) {
  const searchInputRef = useRef<HTMLInputElement>(null);
  const containerRef = useRef<HTMLDivElement>(null);
  const orgDropdownRef = useRef<HTMLDivElement>(null);
  const userMenuRef = useRef<HTMLDivElement>(null);

  const [localQuery, setLocalQuery] = useState('');
  const [filterField, setFilterField] = useState<FilterField>('general');
  const [showFieldPicker, setShowFieldPicker] = useState(false);
  const [showResults, setShowResults] = useState(false);
  const [isFocused, setIsFocused] = useState(false);
  const [showUserMenu, setShowUserMenu] = useState(false);

  // Multi-Org MSP Switcher State
  const [multiOrgData, setMultiOrgData] = useState<{
    organizations: { id: string; name: string; isDefault: boolean; deviceCount: number; userCount: number }[];
    maxOrgCount: number;
    currentOrgCount: number;
    isMultiOrgEnabled: boolean;
  } | null>(null);
  const [showOrgPicker, setShowOrgPicker] = useState(false);
  const [showNewOrgModal, setShowNewOrgModal] = useState(false);
  const [newOrgName, setNewOrgName] = useState('');
  const [creatingOrg, setCreatingOrg] = useState(false);
  const [createOrgError, setCreateOrgError] = useState<string | null>(null);
  const [orgToDelete, setOrgToDelete] = useState<{ id: string; name: string } | null>(null);
  const [deletingOrg, setDeletingOrg] = useState(false);
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || loggedInUser?.organizationId || ''
  );

  const loadMultiOrgData = useCallback(async () => {
    if (!loggedInUser?.isMspAccount) {
      setMultiOrgData(null);
      localStorage.removeItem('activeOrgId');
      setActiveOrgId(loggedInUser?.organizationId || '');
      return;
    }
    try {
      const data = await api.getAllOrganizations();
      setMultiOrgData(data);
      if (data && data.organizations && data.organizations.length > 0) {
        const stored = localStorage.getItem('activeOrgId');
        const exists = data.organizations.some(o => o.id === stored);
        if (!exists) {
          const defaultOrg = data.organizations.find(o => o.id === loggedInUser?.organizationId) || data.organizations.find(o => o.isDefault) || data.organizations[0];
          localStorage.setItem('activeOrgId', defaultOrg.id);
          setActiveOrgId(defaultOrg.id);
        }
      }
    } catch {
      // Non-fatal
    }
  }, [loggedInUser?.organizationId, loggedInUser?.isMspAccount]);

  useEffect(() => {
    loadMultiOrgData();
  }, [loadMultiOrgData]);

  // Click outside org dropdown
  useEffect(() => {
    const onClickOutside = (e: MouseEvent) => {
      if (orgDropdownRef.current && !orgDropdownRef.current.contains(e.target as Node)) {
        setShowOrgPicker(false);
      }
      if (userMenuRef.current && !userMenuRef.current.contains(e.target as Node)) {
        setShowUserMenu(false);
      }
    };
    document.addEventListener('mousedown', onClickOutside);
    return () => document.removeEventListener('mousedown', onClickOutside);
  }, []);

  const handleSwitchOrg = (orgId: string) => {
    localStorage.setItem('activeOrgId', orgId);
    setActiveOrgId(orgId);
    setShowOrgPicker(false);
    window.dispatchEvent(new CustomEvent('zepwire_org_switched', { detail: { orgId } }));
    onRefreshAllData?.();
  };

  const handleCreateOrg = async (e?: React.SyntheticEvent) => {
    e?.preventDefault();
    if (!newOrgName.trim()) return;
    setCreatingOrg(true);
    setCreateOrgError(null);
    try {
      const created = await api.createOrganization(newOrgName.trim());
      setNewOrgName('');
      setShowNewOrgModal(false);
      await loadMultiOrgData();
      handleSwitchOrg(created.id);
    } catch (err: unknown) {
      const errorMessage = err instanceof Error ? err.message : 'Failed to create organization';
      setCreateOrgError(errorMessage);
    } finally {
      setCreatingOrg(false);
    }
  };

  const handleDeleteOrg = (orgId: string, orgName: string, e: React.MouseEvent) => {
    e.stopPropagation();
    setOrgToDelete({ id: orgId, name: orgName });
  };

  const handleConfirmDeleteOrg = async () => {
    if (!orgToDelete) return;
    setDeletingOrg(true);
    try {
      const deletedId = orgToDelete.id;
      await api.deleteOrganization(deletedId);
      setOrgToDelete(null);
      await loadMultiOrgData();
      if (activeOrgId === deletedId) {
        const remaining = multiOrgData?.organizations.filter(o => o.id !== deletedId);
        const fallback = remaining?.find(o => o.isDefault) || remaining?.[0];
        if (fallback) {
          handleSwitchOrg(fallback.id);
        }
      }
    } catch (err: unknown) {
      const errorMessage = err instanceof Error ? err.message : 'Failed to delete organization';
      alert(errorMessage);
    } finally {
      setDeletingOrg(false);
    }
  };

  const currentOrg = multiOrgData?.organizations.find(o => o.id === activeOrgId) ||
    multiOrgData?.organizations.find(o => o.isDefault) ||
    multiOrgData?.organizations[0];
  const currentOrgName = currentOrg?.name || 'Workspace';

  const activeField = FILTER_FIELDS.find(f => f.key === filterField)!;

  // ⌘K / Ctrl+K global shortcut
  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if ((e.metaKey || e.ctrlKey) && e.key === 'k') {
        e.preventDefault();
        searchInputRef.current?.focus();
        setShowResults(true);
      }
      if (e.key === 'Escape') {
        setLocalQuery('');
        setShowResults(false);
        setShowFieldPicker(false);
        searchInputRef.current?.blur();
      }
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, []);

  // Click-outside closes both panels
  useEffect(() => {
    const onClickOutside = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setShowResults(false);
        setShowFieldPicker(false);
      }
    };
    document.addEventListener('mousedown', onClickOutside);
    return () => document.removeEventListener('mousedown', onClickOutside);
  }, []);

  const [orgGroups, setOrgGroups] = useState<{ id: string; name: string }[]>([]);

  useEffect(() => {
    async function loadGroups() {
      try {
        const groups = await api.getDeviceGroupsForOrg();
        setOrgGroups(groups || []);
      } catch (err) {
        console.error('Failed to fetch org groups for Topbar search:', err);
      }
    }
    loadGroups();
  }, []);

  // Filtered asset results for General, Hostname, Serial, and Last User
  const assetResults = useMemo(() => {
    if (!localQuery.trim() || filterField === 'group') return [];
    const q = localQuery.toLowerCase().trim();
    return assets.filter(a => {
      switch (filterField) {
        case 'general':
          return Boolean(
            (a.hostname && a.hostname.toLowerCase().includes(q)) ||
            (a.serial && a.serial.toLowerCase().includes(q)) ||
            (a.group && a.group.toLowerCase().includes(q)) ||
            (a.department && a.department.toLowerCase().includes(q)) ||
            (a.lastUser && a.lastUser.toLowerCase().includes(q)) ||
            (a.assignedTo && a.assignedTo.toLowerCase().includes(q))
          );
        case 'hostname': return (a.hostname && a.hostname.toLowerCase().includes(q));
        case 'serial': return (a.serial && a.serial.toLowerCase().includes(q));
        case 'lastUser': return (a.lastUser && a.lastUser.toLowerCase().includes(q)) ||
          (a.assignedTo && a.assignedTo.toLowerCase().includes(q));
        default: return false;
      }
    }).slice(0, 8);
  }, [localQuery, filterField, assets]);

  // Unique Group results for Group or General search mode (combines orgGroups API and asset groups)
  const groupResults = useMemo(() => {
    if (!localQuery.trim() || (filterField !== 'group' && filterField !== 'general')) return [];
    const q = localQuery.toLowerCase().trim();
    const groupMap = new Map<string, number>();

    // 1. Pre-fill map with defined org groups
    orgGroups.forEach(g => {
      if (g.name && g.name.toLowerCase().includes(q)) {
        groupMap.set(g.name, 0);
      }
    });

    // 2. Count devices per group
    assets.forEach(a => {
      const groupName = a.group;
      if (groupName) {
        if (groupMap.has(groupName)) {
          groupMap.set(groupName, (groupMap.get(groupName) || 0) + 1);
        } else if (groupName.toLowerCase().includes(q)) {
          groupMap.set(groupName, 1);
        }
      }
    });

    return Array.from(groupMap.entries()).map(([name, count]) => ({ name, count })).slice(0, 8);
  }, [localQuery, filterField, assets, orgGroups]);

  // Navigate to device detail
  const handleSelectAsset = (asset: Asset) => {
    if (onSelectAsset) onSelectAsset(asset.id, 'hardware-details');
    else onTabChange('inventory');
    setLocalQuery('');
    setShowResults(false);
  };

  // Navigate directly to a specific Group in DeviceGroupsView
  const handleSelectGroup = (groupName: string) => {
    localStorage.setItem('zepwire_target_group', groupName);
    onTabChange('groups');
    setLocalQuery('');
    setShowResults(false);
  };

  const handleViewAll = () => {
    if (filterField === 'group') {
      onTabChange('groups');
    } else {
      onTabChange('inventory');
    }
    setLocalQuery('');
    setShowResults(false);
  };

  // Highlight matched substring
  const hl = (text: string | undefined) => {
    if (!text) return <span style={{ color: 'var(--text-muted)' }}>—</span>;
    const q = localQuery.toLowerCase().trim();
    if (!q) return <span>{text}</span>;
    const idx = text.toLowerCase().indexOf(q);
    if (idx === -1) return <span>{text}</span>;
    return (
      <span>
        {text.slice(0, idx)}
        <span style={{ color: 'var(--accent)', fontWeight: 700 }}>{text.slice(idx, idx + q.length)}</span>
        {text.slice(idx + q.length)}
      </span>
    );
  };

  return (
    <header
      className="hidden md:flex items-center justify-between h-14 px-2.5 w-[calc(100%-2rem)] mx-4 mt-2.5 rounded-[20px] border shrink-0 apple-glass-chrome"
      style={{
        borderColor: 'var(--border)',
      }}
    >

      {/* ── Split Search Bar ────────────────────── */}
      <div className="relative flex-1 max-w-lg" ref={containerRef}>

        {/* ── The bar itself (field pill + input) ── */}
        <div
          className="flex items-center h-9 rounded-[10px] overflow-visible transition-colors"
          style={{
            border: `1.5px solid ${isFocused ? 'var(--input-focus-border)' : 'var(--border)'}`,
            boxShadow: isFocused ? '0 0 0 3px var(--input-focus-ring)' : 'none',
            backgroundColor: 'var(--input-bg)',
          }}
        >
          {/* Field-type selector pill + dropdown */}
          <div className="relative h-full flex-shrink-0" style={{ width: 122 }}>
            <button
              type="button"
              className="flex items-center gap-1.5 h-full w-full px-2.5 transition-colors rounded-l-[9px]"
              style={{
                borderRight: '1px solid var(--border)',
                color: 'var(--text-primary)',
                backgroundColor: 'transparent',
                fontSize: '12px',
                fontWeight: 500,
                cursor: 'pointer',
              }}
              onMouseEnter={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--bg-app)'; }}
              onMouseLeave={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'transparent'; }}
              onClick={() => { setShowFieldPicker(p => !p); setShowResults(false); }}
            >
              <span style={{ color: 'var(--text-muted)', display: 'flex', flexShrink: 0 }}>{activeField.icon}</span>
              <span className="truncate">{activeField.label}</span>
              <ChevronDown
                size={11}
                style={{
                  color: 'var(--text-muted)',
                  marginLeft: 'auto',
                  flexShrink: 0,
                  transform: showFieldPicker ? 'rotate(180deg)' : 'none',
                  transition: 'transform 0.15s',
                }}
              />
            </button>

            {/* ——— Field-picker dropdown ———————————————— */}
            {showFieldPicker && (
              <div
                className="absolute top-full left-0 w-full mt-1.5 rounded-lg overflow-hidden"
                style={{
                  backgroundColor: 'var(--bg-surface)',
                  border: '1px solid var(--border)',
                  boxShadow: '0 8px 24px rgba(0,0,0,0.2)',
                  zIndex: 9999,
                }}
              >
                {FILTER_FIELDS.map((f, i) => (
                  <div
                    key={f.key}
                    className="flex items-center gap-2 px-2.5 py-2 cursor-pointer transition-colors"
                    style={{
                      backgroundColor: f.key === filterField ? 'var(--bg-app)' : 'transparent',
                      borderBottom: i < FILTER_FIELDS.length - 1 ? '1px solid var(--border)' : 'none',
                      fontSize: '12px',
                      fontWeight: f.key === filterField ? 600 : 400,
                      color: f.key === filterField ? 'var(--accent)' : 'var(--text-primary)',
                    }}
                    onMouseEnter={e => { if (f.key !== filterField) (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--bg-app)'; }}
                    onMouseLeave={e => { if (f.key !== filterField) (e.currentTarget as HTMLElement).style.backgroundColor = 'transparent'; }}
                    onMouseDown={e => {
                      e.preventDefault();
                      setFilterField(f.key);
                      setShowFieldPicker(false);
                      setLocalQuery('');
                      searchInputRef.current?.focus();
                    }}
                  >
                    <span style={{ color: f.key === filterField ? 'var(--accent)' : 'var(--text-muted)', display: 'flex', flexShrink: 0 }}>{f.icon}</span>
                    <span className="truncate">{f.label}</span>
                  </div>
                ))}
              </div>
            )}
          </div>

          {/* Text input */}
          <div className="flex-1 flex items-center px-3 gap-2">
            <input
              ref={searchInputRef}
              id="topbar-global-search"
              name="topbar-global-search"
              type="search"
              autoComplete="off"
              spellCheck={false}
              data-lpignore="true"
              data-1p-ignore="true"
              className="[&::-webkit-search-cancel-button]:hidden"
              value={localQuery}
              placeholder={filterField === 'general' ? 'Search hostname, serial, group, or user…' : `Search by ${activeField.label}…`}
              onChange={e => { setLocalQuery(e.target.value); setShowResults(true); setShowFieldPicker(false); }}
              onFocus={() => { setIsFocused(true); if (localQuery.trim()) setShowResults(true); }}
              onBlur={() => setIsFocused(false)}
              onKeyDown={e => {
                if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
                  e.preventDefault();
                  if (filterField === 'group') {
                    if (groupResults.length === 1) handleSelectGroup(groupResults[0].name);
                    else handleViewAll();
                  } else if (filterField === 'general') {
                    if (assetResults.length === 1 && groupResults.length === 0) handleSelectAsset(assetResults[0]);
                    else if (groupResults.length === 1 && assetResults.length === 0) handleSelectGroup(groupResults[0].name);
                    else handleViewAll();
                  } else {
                    if (assetResults.length === 1) handleSelectAsset(assetResults[0]);
                    else handleViewAll();
                  }
                }
              }}
              style={{
                flex: 1,
                background: 'transparent',
                border: 'none',
                outline: 'none',
                fontSize: '13px',
                color: 'var(--text-primary)',
                fontFamily: 'inherit',
              }}
            />
            {localQuery
              ? (
                <button
                  type="button"
                  aria-label="Clear search"
                  onClick={() => { setLocalQuery(''); setShowResults(false); }}
                  style={{ color: 'var(--text-muted)', flexShrink: 0, display: 'flex' }}
                >
                  <X size={13} />
                </button>
              ) : (
                <Search size={14} style={{ color: 'var(--text-muted)', flexShrink: 0 }} />
              )
            }
          </div>
        </div>

        {/* ——— Results dropdown ————————————————————— */}
        {showResults && localQuery.trim() && (
          <div
            className="absolute top-full left-0 right-0 mt-1 rounded-lg overflow-hidden"
            style={{
              backgroundColor: 'var(--bg-surface)',
              border: '1px solid var(--border)',
              boxShadow: '0 8px 32px rgba(0,0,0,0.24)',
              zIndex: 9998,
              minWidth: filterField === 'group' ? 360 : 520,
            }}
          >
            {filterField === 'group' ? (
              /* Group Search Results List */
              groupResults.length > 0 ? (
                <>
                  <div
                    className="flex items-center justify-between px-4 py-2 cursor-pointer"
                    style={{ borderBottom: '1px solid var(--border)' }}
                    onMouseDown={e => { e.preventDefault(); handleViewAll(); }}
                  >
                    <span style={{ fontSize: 12, fontWeight: 600, color: 'var(--accent)' }}>
                      View All Groups
                    </span>
                    <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>
                      {groupResults.length} group{groupResults.length !== 1 ? 's' : ''}
                    </span>
                  </div>

                  {groupResults.map((item, i) => (
                    <div
                      key={item.name}
                      className="flex items-center justify-between px-4 py-2.5 cursor-pointer transition-colors"
                      style={{
                        borderBottom: i < groupResults.length - 1 ? '1px solid var(--border)' : 'none',
                      }}
                      onMouseEnter={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--bg-app)'; }}
                      onMouseLeave={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'transparent'; }}
                      onMouseDown={e => { e.preventDefault(); handleSelectGroup(item.name); }}
                    >
                      <div className="flex items-center gap-2.5 min-w-0">
                        <Layers size={14} style={{ color: 'var(--accent)', flexShrink: 0 }} />
                        <span style={{ fontSize: 12, fontWeight: 600, color: 'var(--text-primary)' }}>
                          {hl(item.name)}
                        </span>
                      </div>
                      <span className="text-[11px] font-mono px-2 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-500">
                        {item.count} device{item.count !== 1 ? 's' : ''}
                      </span>
                    </div>
                  ))}
                </>
              ) : (
                <div className="px-4 py-4 text-center">
                  <span style={{ fontSize: 12, color: 'var(--text-muted)' }}>
                    No groups found matching <strong style={{ color: 'var(--text-primary)' }}>{localQuery}</strong>
                  </span>
                </div>
              )
            ) : (
              /* Asset (+ Group when General) Search Results List */
              (assetResults.length > 0 || (filterField === 'general' && groupResults.length > 0)) ? (
                <>
                  {assetResults.length > 0 && (
                    <>
                      {/* Header */}
                      <div
                        className="flex items-center justify-between px-4 py-2 cursor-pointer"
                        style={{ borderBottom: '1px solid var(--border)' }}
                        onMouseDown={e => { e.preventDefault(); handleViewAll(); }}
                      >
                        <span style={{ fontSize: 12, fontWeight: 600, color: 'var(--accent)' }}>
                          View Results
                        </span>
                        <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>
                          {assetResults.length} device{assetResults.length !== 1 ? 's' : ''}
                        </span>
                      </div>

                      {/* Column headers */}
                      <div
                        className="grid px-4 py-1.5"
                        style={{
                          gridTemplateColumns: '16px 1fr 1fr 1fr 1fr',
                          gap: '0 12px',
                          borderBottom: '1px solid var(--border)',
                          backgroundColor: 'var(--bg-app)',
                        }}
                      >
                        {['', 'HOSTNAME', 'SERIAL', 'GROUP', 'LAST USER'].map((col, i) => (
                          <span
                            key={i}
                            style={{
                              fontSize: 9,
                              fontWeight: 700,
                              color: 'var(--text-muted)',
                              letterSpacing: '0.06em',
                              textTransform: 'uppercase',
                              fontFamily: 'monospace',
                            }}
                          >
                            {col}
                          </span>
                        ))}
                      </div>

                      {/* Result rows */}
                      {assetResults.map((asset, i) => {
                        const isOnline = getOnlineStatus(asset.lastSeen) === 'Online';
                        const hostname = asset.hostname || asset.id;
                        const serial = asset.serial || '—';
                        const group = asset.group || asset.department || '—';
                        const lastUser = asset.lastUser || asset.assignedTo || '—';

                        return (
                          <div
                            key={asset.id}
                            className="grid items-center px-4 py-2.5 cursor-pointer transition-colors"
                            style={{
                              gridTemplateColumns: '16px 1fr 1fr 1fr 1fr',
                              gap: '0 12px',
                              borderBottom: (i < assetResults.length - 1 || (filterField === 'general' && groupResults.length > 0)) ? '1px solid var(--border)' : 'none',
                            }}
                            onMouseEnter={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--bg-app)'; }}
                            onMouseLeave={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'transparent'; }}
                            onMouseDown={e => { e.preventDefault(); handleSelectAsset(asset); }}
                          >
                            {/* Online dot */}
                            <span
                              style={{
                                display: 'inline-block',
                                width: 7,
                                height: 7,
                                borderRadius: '50%',
                                backgroundColor: isOnline ? '#22c55e' : 'transparent',
                                border: `1.5px solid ${isOnline ? '#22c55e' : 'var(--text-muted)'}`,
                                flexShrink: 0,
                              }}
                            />
                            {/* Hostname */}
                            <span style={{ fontSize: 12, fontWeight: 500, color: 'var(--text-primary)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                              {(filterField === 'hostname' || filterField === 'general') ? hl(hostname) : hostname}
                            </span>
                            {/* Serial */}
                            <span style={{ fontSize: 11, color: 'var(--text-muted)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                              {(filterField === 'serial' || filterField === 'general') ? hl(serial) : serial}
                            </span>
                            {/* Group */}
                            <span style={{ fontSize: 11, color: 'var(--text-muted)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                              {filterField === 'general' ? hl(group) : group}
                            </span>
                            {/* Last User */}
                            <span style={{ fontSize: 11, color: 'var(--text-muted)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                              {(filterField === 'lastUser' || filterField === 'general') ? hl(lastUser) : lastUser}
                            </span>
                          </div>
                        );
                      })}
                    </>
                  )}

                  {filterField === 'general' && groupResults.length > 0 && (
                    <>
                      <div
                        className="flex items-center justify-between px-4 py-1.5"
                        style={{
                          borderBottom: '1px solid var(--border)',
                          backgroundColor: 'var(--bg-app)',
                        }}
                      >
                        <span
                          style={{
                            fontSize: 9,
                            fontWeight: 700,
                            color: 'var(--text-muted)',
                            letterSpacing: '0.06em',
                            textTransform: 'uppercase',
                            fontFamily: 'monospace',
                          }}
                        >
                          MATCHING GROUPS
                        </span>
                        <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>
                          {groupResults.length} group{groupResults.length !== 1 ? 's' : ''}
                        </span>
                      </div>

                      {groupResults.map((item, i) => (
                        <div
                          key={item.name}
                          className="flex items-center justify-between px-4 py-2.5 cursor-pointer transition-colors"
                          style={{
                            borderBottom: i < groupResults.length - 1 ? '1px solid var(--border)' : 'none',
                          }}
                          onMouseEnter={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--bg-app)'; }}
                          onMouseLeave={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'transparent'; }}
                          onMouseDown={e => { e.preventDefault(); handleSelectGroup(item.name); }}
                        >
                          <div className="flex items-center gap-2.5 min-w-0">
                            <Layers size={14} style={{ color: 'var(--accent)', flexShrink: 0 }} />
                            <span style={{ fontSize: 12, fontWeight: 600, color: 'var(--text-primary)' }}>
                              {hl(item.name)}
                            </span>
                          </div>
                          <span className="text-[11px] font-mono px-2 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-500">
                            {item.count} device{item.count !== 1 ? 's' : ''}
                          </span>
                        </div>
                      ))}
                    </>
                  )}
                </>
              ) : (
                <div className="px-4 py-4 text-center">
                  <span style={{ fontSize: 12, color: 'var(--text-muted)' }}>
                    No results found matching <strong style={{ color: 'var(--text-primary)' }}>{localQuery}</strong>
                    {filterField !== 'general' ? ` in ${activeField.label}` : ''}
                  </span>
                </div>
              )
            )}
          </div>
        )}
      </div>

      {/* Action Buttons & MSP Organization Switcher (Right) */}
      <div className="flex items-center gap-2.5 ml-4">
        {/* MSP Organization Switcher */}
        {loggedInUser?.isMspAccount && multiOrgData?.isMultiOrgEnabled && multiOrgData?.organizations && multiOrgData.organizations.length > 0 && (
          <div className="relative" ref={orgDropdownRef}>
            <button
              type="button"
              onClick={() => setShowOrgPicker(p => !p)}
              className="flex items-center gap-2 h-9 px-3 rounded-[10px] border text-xs font-medium transition-colors cursor-pointer shadow-xs"
              style={{
                backgroundColor: 'var(--input-bg, rgba(0,0,0,0.03))',
                borderColor: 'var(--border)',
                color: 'var(--text-primary)'
              }}
            >
              <Building size={14} className="text-sky-400 shrink-0" />
              <span className="truncate max-w-[140px] sm:max-w-[180px]">
                {currentOrgName}
              </span>
              <span className="text-[10px] px-1.5 py-0.2 bg-sky-500/10 text-sky-400 rounded font-mono font-bold">
                MSP
              </span>
              <ChevronDown
                size={12}
                className={`transition-transform duration-150 ${showOrgPicker ? 'rotate-180' : ''}`}
                style={{ color: 'var(--text-muted)' }}
              />
            </button>

            {/* Dropdown Menu */}
            {showOrgPicker && (
              <div
                className="popover-origin-top-right absolute right-0 top-full mt-2 w-72 rounded-xl border shadow-xl p-2 z-50 font-sans"
                style={{
                  backgroundColor: 'var(--bg-surface)',
                  borderColor: 'var(--border)'
                }}
              >
                <div className="px-2.5 py-1.5 mb-1 flex items-center justify-between border-b" style={{ borderColor: 'var(--border)' }}>
                  <span className="text-xs font-medium" style={{ color: 'var(--text-muted)' }}>
                    Client Workspaces ({multiOrgData.currentOrgCount}/{multiOrgData.maxOrgCount})
                  </span>
                </div>

                <div className="max-h-56 overflow-y-auto space-y-1 py-1">
                  {multiOrgData.organizations.map(org => {
                    const isActive = org.id === activeOrgId || (!activeOrgId && org.isDefault);
                    return (
                      <div
                        key={org.id}
                        onClick={() => handleSwitchOrg(org.id)}
                        className={`w-full flex items-center justify-between px-2.5 py-2 rounded-lg text-xs transition-colors cursor-pointer text-left group ${
                          isActive
                            ? 'bg-[var(--sidebar-active-bg)] text-[var(--sidebar-active-txt)] font-semibold'
                            : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
                        }`}
                      >
                        <div className="flex items-center gap-2 truncate">
                          <Building size={13} style={{ color: isActive ? 'var(--sidebar-active-txt)' : 'var(--text-muted)' }} />
                          <span className="truncate">{org.name}</span>
                          {org.isDefault && (
                            <Badge variant="neutral" className="text-[11px] px-1 py-0">Primary</Badge>
                          )}
                        </div>
                        <div className="flex items-center gap-1.5 shrink-0 ml-2">
                          <span className="text-[10px] font-mono text-[var(--text-muted)]">{org.deviceCount} PCs</span>
                          {isActive && <Check size={13} style={{ color: 'var(--sidebar-active-txt)' }} />}
                          {!org.isDefault && (
                            <button
                              type="button"
                              onClick={(e) => handleDeleteOrg(org.id, org.name, e)}
                              title={`Delete ${org.name}`}
                              className="opacity-0 group-hover:opacity-100 hover:text-rose-500 hover:bg-rose-500/10 p-1 rounded transition-[opacity,color,background-color] cursor-pointer"
                            >
                              <Trash2 size={12} />
                            </button>
                          )}
                        </div>
                      </div>
                    );
                  })}
                </div>

                {/* Add New Organization Action */}
                {multiOrgData.currentOrgCount < multiOrgData.maxOrgCount && (
                  <div className="pt-2 mt-1 border-t" style={{ borderColor: 'var(--border)' }}>
                    <button
                      type="button"
                      onClick={() => { setShowOrgPicker(false); setShowNewOrgModal(true); }}
                      className="w-full flex items-center justify-center gap-1.5 px-3 py-1.5 bg-sky-600 hover:bg-sky-500 text-white rounded-lg text-xs font-bold transition-colors cursor-pointer shadow-xs"
                    >
                      <Plus size={13} />
                      <span>Add Client Workspace</span>
                    </button>
                  </div>
                )}
              </div>
            )}
          </div>
        )}

        {/* Quick Theme Toggle Button */}
        <button
          type="button"
          onClick={() => {
            const isDark = document.documentElement.classList.contains('dark') || activeThemeId === 'dark';
            const nextTheme = isDark ? 'light' : 'dark';
            onThemeChange?.(nextTheme);
          }}
          className="w-9 h-9 flex items-center justify-center rounded-[10px] border text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer shrink-0"
          style={{ borderColor: 'var(--border)' }}
          title="Toggle dark/light theme"
          aria-label="Toggle dark/light theme"
        >
          {document.documentElement.classList.contains('dark') ? <Sun size={15} /> : <Moon size={15} />}
        </button>

        {/* User Profile Pill */}
        {loggedInUser && (
          <div className="relative" ref={userMenuRef}>
            <button
              type="button"
              onClick={() => setShowUserMenu(p => !p)}
              className="flex items-center gap-2 h-9 px-2.5 rounded-[10px] border text-xs transition-colors cursor-pointer"
              style={{
                borderColor: 'var(--border)',
                backgroundColor: 'var(--input-bg, rgba(0,0,0,0.03))',
                color: 'var(--text-primary)',
              }}
              aria-label="User profile menu"
            >
              <div className="w-5 h-5 rounded-full bg-[var(--accent)] text-[var(--accent-fg)] flex items-center justify-center font-bold text-[10px] shrink-0">
                {loggedInUser.name ? loggedInUser.name.charAt(0).toUpperCase() : 'U'}
              </div>
              <span className="font-semibold truncate max-w-[100px]">{loggedInUser.name}</span>
              <ChevronDown size={11} style={{ color: 'var(--text-muted)' }} />
            </button>

            {/* User Menu Dropdown */}
            {showUserMenu && (
              <div
                className="popover-origin-top-right absolute right-0 top-full mt-2 w-56 rounded-xl border shadow-xl p-1.5 z-50 font-sans"
                style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
              >
                <div className="px-3 py-2 border-b" style={{ borderColor: 'var(--border)' }}>
                  <p className="text-xs font-semibold truncate" style={{ color: 'var(--text-primary)' }}>{loggedInUser.name}</p>
                  <p className="text-[11px] truncate" style={{ color: 'var(--text-muted)' }}>{loggedInUser.email}</p>
                  {loggedInUser.role && (
                    <Badge variant="accent" className="mt-1 text-[11px] px-1.5 py-0">{loggedInUser.role}</Badge>
                  )}
                </div>
                <div className="py-1 space-y-0.5">
                  <button
                    type="button"
                    onClick={() => { onTabChange('account'); setShowUserMenu(false); }}
                    className="w-full flex items-center gap-2 px-3 py-1.5 rounded-lg text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] text-left cursor-pointer"
                  >
                    <SettingsIcon size={14} style={{ color: 'var(--text-muted)' }} />
                    <span>Settings</span>
                  </button>
                  <button
                    type="button"
                    onClick={() => { onTabChange('about'); setShowUserMenu(false); }}
                    className="w-full flex items-center gap-2 px-3 py-1.5 rounded-lg text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] text-left cursor-pointer"
                  >
                    <Info size={14} style={{ color: 'var(--text-muted)' }} />
                    <span>About Zepwire</span>
                  </button>
                </div>
                <div className="pt-1 border-t" style={{ borderColor: 'var(--border)' }}>
                  <button
                    type="button"
                    onClick={() => { setShowUserMenu(false); onLogout?.(); }}
                    className="w-full flex items-center gap-2 px-3 py-1.5 rounded-lg text-xs text-rose-500 hover:bg-rose-500/10 text-left cursor-pointer"
                  >
                    <LogOut size={14} />
                    <span>Sign Out</span>
                  </button>
                </div>
              </div>
            )}
          </div>
        )}
      </div>

      {/* Add Client Organization Modal */}
      <Modal
        isOpen={showNewOrgModal}
        onClose={() => setShowNewOrgModal(false)}
        title="Add Client Organization"
        icon={Building}
        maxWidth="md"
        footer={
          <>
            <Button variant="secondary" onClick={() => setShowNewOrgModal(false)}>
              Cancel
            </Button>
            <Button
              variant="primary"
              onClick={handleCreateOrg}
              disabled={creatingOrg || !newOrgName.trim()}
              loading={creatingOrg}
            >
              Create Organization
            </Button>
          </>
        }
      >
        {createOrgError && (
          <div className="p-3 mb-3 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-500 text-xs flex items-center gap-2">
            <AlertCircle size={14} className="shrink-0" />
            <span>{createOrgError}</span>
          </div>
        )}
        <form onSubmit={handleCreateOrg} className="space-y-4">
          <Input
            label="ORGANIZATION NAME"
            placeholder="e.g. Acme Corporation"
            maxLength={25}
            required
            value={newOrgName}
            onChange={(e) => setNewOrgName(e.target.value)}
            autoFocus
          />
          <div className="flex justify-between items-center text-xs text-[var(--text-muted)] pt-1">
            <span>Tier Capacity:</span>
            <span className="font-mono font-bold text-[var(--accent)]">
              {multiOrgData?.currentOrgCount} / {multiOrgData?.maxOrgCount} Workspaces Used
            </span>
          </div>
        </form>
      </Modal>

      {/* Delete Client Workspace Confirmation Modal */}
      <Modal
        isOpen={Boolean(orgToDelete)}
        onClose={() => setOrgToDelete(null)}
        title="Delete Client Workspace"
        icon={AlertTriangle}
        maxWidth="md"
        footer={
          <>
            <Button
              variant="secondary"
              disabled={deletingOrg}
              onClick={() => setOrgToDelete(null)}
            >
              Cancel
            </Button>
            <Button
              variant="danger"
              loading={deletingOrg}
              onClick={handleConfirmDeleteOrg}
              icon={Trash2}
            >
              Delete Workspace
            </Button>
          </>
        }
      >
        <div className="space-y-2">
          <p className="text-xs leading-relaxed text-[var(--text-muted)]">
            Are you sure you want to permanently delete{' '}
            <strong className="text-rose-500 font-semibold">"{orgToDelete?.name}"</strong> and all
            associated devices? This action cannot be undone.
          </p>
        </div>
      </Modal>
    </header>
  );
}
