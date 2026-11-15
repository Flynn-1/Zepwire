
/* eslint-disable @typescript-eslint/no-unused-vars */

/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import { useState, useEffect } from 'react';
import {
  Home,
  CloudDownload,
  Monitor,
  UploadCloud,
  TerminalSquare,
  Info,
  Briefcase,
  FileText,
  Wrench,
  Menu,
  X,
  Package,
  Users,
  ShieldAlert,
  Layers,
  ChevronDown,
  ChevronRight,
  Building2,
  Settings,
  LogOut,
} from 'lucide-react';
import { AdminUser, Asset } from '../types';

interface SidebarProps {
  currentTab: string;
  onTabChange: (tab: string) => void;
  adminUser: AdminUser;
  mobileMenuOpen: boolean;
  setMobileMenuOpen: (open: boolean) => void;
  onLogout?: () => void;
  allowedTabs?: string[];
  assets?: Asset[];
  selectedAssetId?: string;
  onSelectAsset?: (assetId: string, tab: string) => void;
}

export default function Sidebar({
  currentTab,
  onTabChange,
  adminUser,
  mobileMenuOpen,
  setMobileMenuOpen,
  onLogout,
  allowedTabs,
  assets,
  selectedAssetId,
  onSelectAsset,
}: SidebarProps) {
  const [inventoryExpanded, setInventoryExpanded] = useState(true);
  const [recentAssetIds, setRecentAssetIds] = useState<string[]>(() => {
    try {
      const saved = localStorage.getItem('zepwire_recent_assets');
      return saved ? JSON.parse(saved) : [];
    } catch (err) {
      console.warn('Failed to parse recent assets:', err);
      return [];
    }
  });

  const trackDeviceClick = (assetId: string) => {
    setRecentAssetIds(prev => {
      const next = [assetId, ...prev.filter(id => id !== assetId)].slice(0, 10);
      try {
        localStorage.setItem('zepwire_recent_assets', JSON.stringify(next));
      } catch (err) {
        console.warn('Failed to save recent assets:', err);
      }
      return next;
    });
  };

  const effectiveRecentIds = (() => {
    if (!selectedAssetId) return recentAssetIds;
    return [selectedAssetId, ...recentAssetIds.filter(id => id !== selectedAssetId)];
  })();

  const displayAssets = (() => {
    const allAssets = assets || [];
    if (allAssets.length === 0) return [];

    const recentMap = new Map<string, number>();
    effectiveRecentIds.forEach((id, idx) => recentMap.set(id, idx));

    const sorted = [...allAssets].sort((a, b) => {
      const rankA = recentMap.has(a.id) ? recentMap.get(a.id)! : 999;
      const rankB = recentMap.has(b.id) ? recentMap.get(b.id)! : 999;
      return rankA - rankB;
    });

    return sorted.slice(0, 5);
  })();

  const filterItem = (item: { id: string; label: string; icon: any }) => {
    if (!adminUser.isServerAdmin && (item.id === 'server-logs' || item.id === 'server-config' || item.id === 'server-tenants')) {
      return false;
    }
    if (item.id === 'dashboard') return true; // Always allow dashboard/home
    if (allowedTabs) {
      return allowedTabs.includes(item.id);
    }
    return false;
  };

  const navSections = [
    {
      title: 'Fleet',
      items: [
        { id: 'dashboard', label: 'Home', icon: Home },
        { id: 'inventory', label: 'Devices', icon: Monitor },
        { id: 'groups', label: 'Groups', icon: Layers },
        { id: 'deploy', label: 'Deploy', icon: UploadCloud },
        { id: 'downloads', label: 'Downloads', icon: CloudDownload },
      ].filter(filterItem),
    },
    {
      title: 'Operations',
      items: [
        { id: 'scripts', label: 'Scripts', icon: TerminalSquare },
        { id: 'remote-control', label: 'Remote Control', icon: Monitor },
        { id: 'remediation', label: 'Auto-Remediation', icon: ShieldAlert },
        { id: 'patching', label: 'Patch Management', icon: Package },
        { id: 'self-service-apps', label: 'Self Service Apps', icon: Package },
      ].filter(filterItem),
    },
    {
      title: 'Administration',
      items: [
        { id: 'user-management', label: 'Users', icon: Users },
        { id: 'organization', label: 'Organization', icon: Briefcase },
        { id: 'webhooks', label: 'Webhooks', icon: CloudDownload },
        { id: 'audit-logs', label: 'Audit Logs', icon: FileText },
        { id: 'server-tenants', label: 'Tenants Directory', icon: Building2 },
        { id: 'server-logs', label: 'Server Logs', icon: FileText },
        { id: 'server-config', label: 'Server Config', icon: Wrench },
      ].filter(filterItem),
    },
  ].filter(section => section.items.length > 0);

  return (
    <>
      {/* Mobile top header */}
      <header
        className="md:hidden flex items-center justify-between h-14 px-4 z-30 w-full sticky top-0 border-b shadow-sm"
        style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
      >
        <div className="flex items-center gap-2.5">
          <button
            type="button"
            onClick={() => setMobileMenuOpen(!mobileMenuOpen)}
            className="p-1.5 rounded-lg transition-colors cursor-pointer"
            style={{ color: 'var(--text-muted)' }}
            aria-label={mobileMenuOpen ? 'Close navigation menu' : 'Open navigation menu'}
            aria-expanded={mobileMenuOpen}
            aria-controls="sidebar-nav"
          >
            {mobileMenuOpen ? <X size={20} aria-hidden="true" /> : <Menu size={20} aria-hidden="true" />}
          </button>
          <span className="font-bold text-[15px] tracking-tight" style={{ color: 'var(--text-primary)' }}>Zepwire</span>
        </div>
      </header>

      {/* Mobile backdrop */}
      {mobileMenuOpen && (
        <div
          onClick={() => setMobileMenuOpen(false)}
          className="fixed inset-0 z-20 md:hidden bg-slate-900/50 backdrop-blur-sm"
        />
      )}

      {/* Sidebar */}
      <aside
        id="sidebar-nav"
        className={`
          fixed left-0 top-0 h-full w-[200px] z-30
          transition-transform duration-300 md:translate-x-0 flex flex-col
          ${mobileMenuOpen ? 'translate-x-0' : '-translate-x-full'}
        `}
        style={{ backgroundColor: 'var(--bg-sidebar, var(--bg-surface))', borderRight: '1px solid var(--border)' }}
        aria-label="Main navigation"
      >
        {/* Brand */}
        <div
          className="flex items-center gap-2.5 px-4 h-14 flex-shrink-0"
          style={{ borderBottom: '1px solid var(--border)' }}
        >
          <img src="/ZepwireIcon.png" alt="" className="w-6 h-6 rounded-md shrink-0" />
          <div className="flex items-baseline gap-2 min-w-0">
            <h1 className="font-semibold text-[15px] leading-none tracking-tight" style={{ color: 'var(--text-primary)' }}>Zepwire</h1>
            <span className="text-[11px] font-mono leading-none" style={{ color: 'var(--text-muted)' }}>Console</span>
          </div>
        </div>

        {/* Nav items */}
        <nav className="flex-1 px-2 py-2.5 space-y-1 overflow-y-auto" aria-label="Primary navigation" style={{ overflowX: 'hidden' }}>
          {navSections.map((section, sectionIdx) => (
            <div key={section.title} className={sectionIdx > 0 ? 'pt-2.5' : ''}>
              <div className="px-2.5 pb-1 text-[11px] font-medium text-[var(--text-muted)]">
                {section.title}
              </div>
              <div className="space-y-0.5">
                {section.items.map((item) => {
                  const Icon = item.icon;
                  const isDeviceScopedTab = currentTab === 'hardware-details' || currentTab.startsWith('device-') || currentTab === 'device-files';
                  const isInventory = item.id === 'inventory';
                  const isActive = isInventory ? (currentTab === 'inventory' || isDeviceScopedTab) : (currentTab === item.id);

                  if (isInventory) {
                    return (
                      <div key={item.id} className="space-y-0.5">
                        <button
                          type="button"
                          onClick={() => {
                            setInventoryExpanded(!inventoryExpanded);
                            if (!isActive) {
                              onTabChange('inventory');
                            }
                          }}
                          className={`w-full h-8 flex items-center gap-2.5 px-2.5 rounded-lg text-[13px] transition-colors duration-150 relative text-left group cursor-pointer ${
                            isActive
                              ? 'font-medium'
                              : 'font-normal text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
                          }`}
                          style={{
                            backgroundColor: isActive ? 'var(--sidebar-active-bg)' : 'transparent',
                            color: isActive ? 'var(--sidebar-active-txt)' : undefined,
                            boxShadow: isActive ? 'inset 0 1px 0 rgba(255, 255, 255, 0.06)' : undefined,
                          }}
                          aria-label={`Inventory, ${inventoryExpanded ? 'collapse' : 'expand'} submenu`}
                          aria-current={isActive ? 'page' : undefined}
                          aria-expanded={inventoryExpanded}
                        >
                          {isActive && (
                            <span
                              className="absolute left-0 top-1.5 bottom-1.5 w-1 rounded-r-full"
                              style={{ backgroundColor: 'var(--sidebar-active-ind)' }}
                            />
                          )}
                          <Icon
                            size={15}
                            strokeWidth={1.6}
                            style={{ color: isActive ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)', flexShrink: 0 }}
                          />
                          <span className="flex-1 truncate">{item.label}</span>
                          {inventoryExpanded ? (
                            <ChevronDown size={14} style={{ color: isActive ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)' }} />
                          ) : (
                            <ChevronRight size={14} style={{ color: isActive ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)' }} />
                          )}
                        </button>

                        {/* Sub-items tree */}
                        {inventoryExpanded && (
                          <div className="pl-6 space-y-0.5 py-1 text-[11px]">
                            {/* All */}
                            <button
                              type="button"
                              onClick={() => {
                                if (onSelectAsset) {
                                  onSelectAsset('', 'inventory');
                                } else {
                                  onTabChange('inventory');
                                }
                                setMobileMenuOpen(false);
                              }}
                              aria-current={currentTab === 'inventory' ? 'page' : undefined}
                              aria-label="All devices"
                              className={`w-full text-left py-1.5 px-3 text-xs transition-colors flex items-center relative cursor-pointer rounded-r ${
                                currentTab === 'inventory'
                                  ? 'font-semibold border-l-2 pl-2.5 shadow-2xs'
                                  : 'text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
                              }`}
                              style={{
                                backgroundColor: currentTab === 'inventory' ? 'var(--sidebar-active-bg)' : 'transparent',
                                color: currentTab === 'inventory' ? 'var(--sidebar-active-txt)' : undefined,
                                borderColor: currentTab === 'inventory' ? 'var(--sidebar-active-ind)' : 'transparent',
                              }}
                            >
                              <span className="truncate">All</span>
                            </button>

                            {/* Recent 5 Devices */}
                            {displayAssets.map((device) => {
                              const deviceName = device.hostname || device.brandModel || device.id;
                              const isSelectedDevice = isDeviceScopedTab && selectedAssetId === device.id;
                              return (
                                <button
                                  key={device.id}
                                  type="button"
                                  onClick={() => {
                                    if (device.id) trackDeviceClick(device.id);
                                    if (onSelectAsset && device.id) {
                                      onSelectAsset(device.id, 'hardware-details');
                                    } else {
                                      onTabChange('inventory');
                                    }
                                    setMobileMenuOpen(false);
                                  }}
                                  aria-label={`View device: ${deviceName}`}
                                  aria-current={isSelectedDevice ? 'page' : undefined}
                                  className={`w-full text-left py-1.5 px-3 text-xs transition-colors flex items-center relative cursor-pointer rounded-r ${
                                    isSelectedDevice
                                      ? 'font-semibold border-l-2 pl-2.5 shadow-2xs'
                                      : 'text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
                                  }`}
                                  style={{
                                    backgroundColor: isSelectedDevice ? 'var(--sidebar-active-bg)' : 'transparent',
                                    color: isSelectedDevice ? 'var(--sidebar-active-txt)' : undefined,
                                    borderColor: isSelectedDevice ? 'var(--sidebar-active-ind)' : 'transparent',
                                  }}
                                >
                                  <span className="truncate">{deviceName}</span>
                                </button>
                              );
                            })}
                          </div>
                        )}
                      </div>
                    );
                  }

                  return (
                    <button
                      key={item.id}
                      type="button"
                      onClick={() => { onTabChange(item.id); setMobileMenuOpen(false); }}
                      className={`w-full h-8 flex items-center gap-2.5 px-2.5 rounded-lg text-[13px] transition-colors duration-150 relative text-left group cursor-pointer ${
                        isActive
                          ? 'font-medium'
                          : 'font-normal text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
                      }`}
                      style={{
                        backgroundColor: isActive ? 'var(--sidebar-active-bg)' : 'transparent',
                        color: isActive ? 'var(--sidebar-active-txt)' : undefined,
                        boxShadow: isActive ? 'inset 0 1px 0 rgba(255, 255, 255, 0.06)' : undefined,
                      }}
                      aria-label={item.label}
                      aria-current={isActive ? 'page' : undefined}
                    >
                      {isActive && (
                        <span
                          className="absolute left-0 top-1.5 bottom-1.5 w-1 rounded-r-full"
                          style={{ backgroundColor: 'var(--sidebar-active-ind)' }}
                          aria-hidden="true"
                        />
                      )}
                      <Icon
                        size={15}
                        strokeWidth={1.6}
                        aria-hidden="true"
                        style={{ color: isActive ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)', flexShrink: 0 }}
                      />
                      <span className="flex-1 truncate">{item.label}</span>
                    </button>
                  );
                })}
              </div>
            </div>
          ))}
        </nav>

        {/* Bottom footer — enterprise utility links */}
        <div
          className="flex-shrink-0 px-2.5 py-3 space-y-1"
          style={{ borderTop: '1px solid var(--border)' }}
        >
          <button
            type="button"
            onClick={() => { onTabChange('account'); setMobileMenuOpen(false); }}
            className={`w-full flex items-center gap-2.5 px-3 py-2 rounded-lg text-xs font-medium transition-colors cursor-pointer text-left ${
              currentTab === 'account'
                ? 'font-semibold'
                : 'text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
            }`}
            style={{
              backgroundColor: currentTab === 'account' ? 'var(--sidebar-active-bg)' : 'transparent',
              color: currentTab === 'account' ? 'var(--sidebar-active-txt)' : undefined,
            }}
            aria-label="Account settings"
          >
            <Settings size={15} style={{ color: currentTab === 'account' ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)' }} />
            <span className="truncate">Settings</span>
          </button>

          <button
            type="button"
            onClick={() => { onTabChange('about'); setMobileMenuOpen(false); }}
            className={`w-full flex items-center gap-2.5 px-3 py-2 rounded-lg text-xs font-medium transition-colors cursor-pointer text-left ${
              currentTab === 'about'
                ? 'font-semibold'
                : 'text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
            }`}
            style={{
              backgroundColor: currentTab === 'about' ? 'var(--sidebar-active-bg)' : 'transparent',
              color: currentTab === 'about' ? 'var(--sidebar-active-txt)' : undefined,
            }}
            aria-label="About Zepwire"
          >
            <Info size={15} style={{ color: currentTab === 'about' ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)' }} />
            <span className="truncate">About</span>
          </button>

          <button
            type="button"
            onClick={() => onLogout && onLogout()}
            className="w-full flex items-center gap-2.5 px-3 py-2 rounded-lg text-xs font-medium text-rose-500 hover:bg-rose-500/10 transition-colors cursor-pointer text-left"
            aria-label="Log out of Zepwire"
          >
            <LogOut size={15} className="text-rose-500" />
            <span className="truncate">Sign Out</span>
          </button>
        </div>
      </aside>
    </>
  );
}

