/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/exhaustive-deps */

/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import { useState, useEffect, useCallback, useRef, lazy, Suspense } from 'react';

// ─── Always-eager (chrome, auth, tiny utils) ─────────────────────────────────
import Sidebar from './components/Sidebar';
import Topbar from './components/Topbar';
import LoginView from './components/LoginView';
import { ToastProvider } from './components/Toast';
import { PermissionProvider } from './context/PermissionContext';
import { PERMISSIONS, resolvePermissions, deriveAllowedTabs } from './lib/permissions';
import ForbiddenView from './components/ForbiddenView';
import { ErrorBoundary } from './components/ErrorBoundary';
import RemoteControlView from './components/RemoteControlView';
import AnnouncementBanner from './components/AnnouncementBanner';
import AboutView from './components/AboutView';
import DashboardView from './components/DashboardView';

// Public/Client Views (small, no lazy needed)
import SupportRequestView from './components/SupportRequestView';
import AcceptInviteView from './components/AcceptInviteView';
import SelfServicePortalView from './components/SelfServicePortalView';

// CO-1: GDPR / CCPA Compliance
import { PrivacyBanner } from './components/PrivacyBanner';
import { PrivacyPolicyView } from './components/PrivacyPolicyView';
import { DataDeletionRequestView } from './components/DataDeletionRequestView';

// ─── ME-9: Lazy-loaded code-split chunks ─────────────────────────────────────
// These are the largest components (50 KB–96 KB each) and should only be
// loaded when the user actually navigates to them.
const InventoryView          = lazy(() => import('./components/InventoryView'));
const HardwareDetailsView    = lazy(() => import('./components/HardwareDetailsView'));
const ScriptsView            = lazy(() => import('./components/ScriptsView'));
const ServerConfigView       = lazy(() => import('./components/ServerConfigView'));
const OrganizationView       = lazy(() => import('./components/OrganizationView'));
const DeviceGroupsView       = lazy(() => import('./components/DeviceGroupsView'));
const UserManagementView     = lazy(() => import('./components/UserManagementView'));
const SettingsView           = lazy(() => import('./components/SettingsView'));
const ServerTenantsView      = lazy(() => import('./components/ServerTenantsView'));
const SelfServiceManagerView = lazy(() => import('./components/SelfServiceManagerView'));
const PatchManagementView    = lazy(() => import('./components/PatchManagementView'));
const AuditLogsView          = lazy(() => import('./components/AuditLogsView'));
const ServerLogsView         = lazy(() => import('./components/ServerLogsView'));
const WebhooksView           = lazy(() => import('./components/WebhooksView'));
const RemediationView        = lazy(() => import('./components/RemediationView'));
const DownloadsView          = lazy(() => import('./components/DownloadsView'));
const DeployView             = lazy(() => import('./components/DeployView'));
const SystemChangeLogsView   = lazy(() => import('./components/SystemChangeLogsView'));

// Device detail panels (each ~20–42 KB, lazy-loaded together)
const ServicesPanel          = lazy(() => import('./components/ServicesPanel'));
const FileManagerView        = lazy(() => import('./components/FileManagerView'));
const SoftwarePanel          = lazy(() => import('./components/SoftwarePanel'));
const TaskManagerPanel       = lazy(() => import('./components/TaskManagerPanel'));
const RegistryPanel          = lazy(() => import('./components/RegistryPanel'));
const EventViewerPanel       = lazy(() => import('./components/EventViewerPanel'));
const ScheduledTasksPanel    = lazy(() => import('./components/ScheduledTasksPanel'));
const HardwareHealthPanel    = lazy(() => import('./components/HardwareHealthPanel'));
const SecurityPosturePanel   = lazy(() => import('./components/SecurityPosturePanel'));
const NetworkDiagnosticsPanel = lazy(() => import('./components/NetworkDiagnosticsPanel'));

// ME-9: Shared Suspense fallback shown while lazy chunks are loading
function TabLoadingFallback() {
  return (
    <div
      className="flex items-center justify-center min-h-[40vh] gap-3 text-xs"
      style={{ color: 'var(--text-muted)' }}
      role="status"
      aria-live="polite"
      aria-label="Loading page content"
    >
      <div
        className="w-5 h-5 border-2 border-t-transparent rounded-full animate-spin"
        style={{ borderColor: 'var(--accent)', borderTopColor: 'transparent' }}
        aria-hidden="true"
      />
      Loading…
    </div>
  );
}

import { ShieldAlert, Monitor } from 'lucide-react';
import { applyTheme, getSavedThemeId } from './lib/theme';
import { Modal, Button } from './components/ui';

import { Asset, MaintenanceLog, RecentActivity, TeamMember, AdminUser } from './types';
import { api } from './lib/api';


export default function App() {
  // ----------------------------------------------------
  // Authentication & API persistent states
  // ----------------------------------------------------
  const [loggedInUser, setLoggedInUser] = useState<AdminUser | null>(null);
  const [userAccounts, setUserAccounts] = useState<Array<{ email: string; name: string; avatar?: string; role?: string }>>([]);
  const [assets, setAssets] = useState<Asset[]>([]);
  const [logs, setLogs] = useState<MaintenanceLog[]>([]);
  const [activities, setActivities] = useState<RecentActivity[]>([]);
  const [teamMembers, setTeamMembers] = useState<TeamMember[]>([]);
  const [serverStats, setServerStats] = useState<{
    devicesOnline: number;
    devicesOutdated: number;
    devicesTotal: number;
    activeUsers: number;
  } | null>(null);

  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [globalError, setGlobalError] = useState<string | null>(null);
  
  // Dynamic Role Permissions states
  const [allowedTabs, setAllowedTabs] = useState<string[]>([]);
  const [isPermissionsLoaded, setIsPermissionsLoaded] = useState<boolean>(false);
  const [permissionsConfig, setPermissionsConfig] = useState<{ roles: string[]; permissions: Record<string, string[]> } | null>(null);

  // Tab control
  const [orgInitialSubTab, setOrgInitialSubTab] = useState<'general' | 'members' | 'branding' | 'api-keys' | undefined>(() => {
    const saved = localStorage.getItem('zepwire_current_tab');
    const hash = window.location.hash.replace(/^#\/?/, '').toLowerCase();
    if (saved === 'branding' || hash === 'branding') return 'branding';
    if (saved === 'api-keys' || hash === 'api-keys') return 'api-keys';
    return undefined;
  });

  const [currentTab, setCurrentTab] = useState<string>(() => {
    const saved = localStorage.getItem('zepwire_current_tab') || 'dashboard';
    const hash = window.location.hash.replace(/^#\/?/, '').toLowerCase();
    if (saved === 'branding' || saved === 'api-keys' || hash === 'branding' || hash === 'api-keys') {
      return 'organization';
    }
    return saved;
  });
  const [mobileMenuOpen, setMobileMenuOpen] = useState<boolean>(false);

  // Sync currentTab to localStorage
  useEffect(() => {
    localStorage.setItem('zepwire_current_tab', currentTab);
  }, [currentTab]);

  // Global search text
  const [searchQuery, setSearchQuery] = useState<string>('');

  // Selected details focus ID
  const [selectedAssetId, setSelectedAssetId] = useState<string | null>(() => {
    const saved = localStorage.getItem('zepwire_selected_asset');
    if (saved && saved !== 'null') return saved;
    return 'LAP-2023-089';
  });

  useEffect(() => {
    if (selectedAssetId) {
      localStorage.setItem('zepwire_selected_asset', selectedAssetId);
    } else {
      localStorage.removeItem('zepwire_selected_asset');
    }
  }, [selectedAssetId]);
  
  // Highlighted custodian filter for user management focus
  const [highlightedUser, setHighlightedUser] = useState<string | null>(null);

  // Active theme
  const [activeThemeId, setActiveThemeId] = useState<string>(() => getSavedThemeId());

  // Apply saved theme on mount
  useEffect(() => {
    applyTheme(activeThemeId);
  }, [activeThemeId]);

  const [urlHash, setUrlHash] = useState<string>(() => window.location.hash);

  // Redirect any legacy programmatic or hash navigation to 'branding' or 'api-keys' into 'organization'
  useEffect(() => {
    const hash = urlHash.replace(/^#\/?/, '').toLowerCase();
    if (currentTab === 'branding' || hash === 'branding') {
      setOrgInitialSubTab('branding');
      if (currentTab !== 'organization') setCurrentTab('organization');
    } else if (currentTab === 'api-keys' || hash === 'api-keys') {
      setOrgInitialSubTab('api-keys');
      if (currentTab !== 'organization') setCurrentTab('organization');
    }
  }, [currentTab, urlHash]);

  const [activeOrgId, setActiveOrgId] = useState<string>(localStorage.getItem('activeOrgId') || '');

  useEffect(() => {
    const handleHashChange = () => {
      setUrlHash(window.location.hash);
    };
    window.addEventListener('hashchange', handleHashChange);
    return () => window.removeEventListener('hashchange', handleHashChange);
  }, []);

  // Sync session check on mount
  useEffect(() => {
    async function checkAuth() {
      const token = localStorage.getItem('at_auth_token');
      if (token) {
        try {
          const user = await api.getMe();
          setLoggedInUser(user);
          if (!user.isMspAccount) {
            localStorage.removeItem('activeOrgId');
            setActiveOrgId(user.organizationId);
          }
          const cfg = await api.getRolePermissions().catch(() => null);
          setPermissionsConfig(cfg);
          const resolvedSet = resolvePermissions(user.role, !!user.isServerAdmin, cfg);
          setAllowedTabs(deriveAllowedTabs(resolvedSet));
          setIsPermissionsLoaded(true);
        } catch (err) {
          await api.logout();
          setLoggedInUser(null);
          setAllowedTabs(['dashboard', 'account', 'about']);
          setIsPermissionsLoaded(true);
        }
      } else {
        setLoggedInUser(null);
        setIsPermissionsLoaded(true);
      }
      setIsLoading(false);
    }
    checkAuth();
  }, []);

  const loggedInUserRef = useRef<AdminUser | null>(loggedInUser);
  useEffect(() => {
    loggedInUserRef.current = loggedInUser;
  }, [loggedInUser]);

  const permissionsConfigRef = useRef<{ roles: string[]; permissions: Record<string, string[]> } | null>(permissionsConfig);
  useEffect(() => {
    permissionsConfigRef.current = permissionsConfig;
  }, [permissionsConfig]);

  const isRefreshingRef = useRef<boolean>(false);

  // Sync user profile & permissions (called on auth check, role switch, or explicit permission sync events)
  const syncUserProfile = useCallback(async () => {
    if (!localStorage.getItem('at_auth_token')) return;
    try {
      const currentUserInfo = await api.getMe();
      if (!localStorage.getItem('at_auth_token')) return;
      setLoggedInUser(currentUserInfo);

      const cfg = await api.getRolePermissions().catch(() => null);
      setPermissionsConfig(cfg);

      const resolvedSet = resolvePermissions(currentUserInfo.role, !!currentUserInfo.isServerAdmin, cfg);
      setAllowedTabs(deriveAllowedTabs(resolvedSet));
      setIsPermissionsLoaded(true);
    } catch {
      // ignore
    }
  }, []);

  // Sync device assets, logs, activities, and telemetry (runs cleanly on a 5-second timer without re-triggering component re-render loops)
  const refreshData = useCallback(async () => {
    if (!localStorage.getItem('at_auth_token')) return;
    if (isRefreshingRef.current) return;
    isRefreshingRef.current = true;

    try {
      const user = loggedInUserRef.current;
      if (!user) return;

      const cfg = permissionsConfigRef.current;
      const resolvedSet = resolvePermissions(user.role, !!user.isServerAdmin, cfg);

      const fetchSafe = async (promise: Promise<any>, fallback: any) => {
        try {
          return await promise;
        } catch {
          return fallback;
        }
      };

      const canViewAudit = resolvedSet.has(PERMISSIONS.AUDIT_LOGS_VIEW) || resolvedSet.has('audit-logs');
      const canViewOrg = resolvedSet.has(PERMISSIONS.ORGANIZATION_VIEW) || resolvedSet.has('organization');
      const canViewUsers = resolvedSet.has(PERMISSIONS.USERS_VIEW) || resolvedSet.has('user-management');

      const [fetchedAssets, fetchedLogs, fetchedActivities, fetchedTeam, fetchedUsers, fetchedStats] = await Promise.all([
        fetchSafe(api.getAssets(), []),
        user.isServerAdmin ? fetchSafe(api.getMaintenanceLogs(), []) : Promise.resolve([]),
        canViewAudit ? fetchSafe(api.getActivities(true), []) : Promise.resolve([]),
        canViewOrg ? fetchSafe(api.getTeamMembers(), []) : Promise.resolve([]),
        canViewUsers ? fetchSafe(api.getUsers(), []) : Promise.resolve([]),
        user.isServerAdmin ? fetchSafe(api.getServerStats(), null) : Promise.resolve(null),
      ]);

      setAssets(fetchedAssets);
      setLogs(fetchedLogs);
      setActivities(fetchedActivities);
      setTeamMembers(fetchedTeam);
      setUserAccounts(fetchedUsers);
      setServerStats(fetchedStats);

      // Default to first asset if selected asset is empty or deleted
      if (fetchedAssets.length > 0) {
        setSelectedAssetId(prev => {
          if (!prev || !fetchedAssets.some(a => a.id === prev)) {
            return fetchedAssets[0].id;
          }
          return prev;
        });
      }
    } catch (err) {
      console.error('Failed to load application data:', err);
    } finally {
      isRefreshingRef.current = false;
    }
  }, [activeOrgId]);

  // Listen to organization switch events across components
  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const newOrg = e.detail?.orgId || localStorage.getItem('activeOrgId');
      setActiveOrgId(newOrg || '');
      refreshData();
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [refreshData]);

  // Live telemetry sync every 5 seconds (runs cleanly once on mount / org switch, ticks every 5s)
  useEffect(() => {
    if (!loggedInUser) return;
    refreshData();
    const interval = setInterval(refreshData, 5000);
    return () => clearInterval(interval);
  }, [!!loggedInUser, refreshData]);

  // Instant sync when user switches back to this tab, window regains focus, or permission/role events fire
  useEffect(() => {
    if (!loggedInUser) return;

    const handleVisibilityChange = () => {
      if (document.visibilityState === 'visible') {
        refreshData();
      }
    };

    const handleWindowFocus = () => {
      refreshData();
    };

    const handlePermissionSync = () => {
      syncUserProfile();
      refreshData();
    };

    document.addEventListener('visibilitychange', handleVisibilityChange);
    window.addEventListener('focus', handleWindowFocus);
    window.addEventListener('zepwire_permissions_updated', handlePermissionSync);
    window.addEventListener('zepwire_user_roles_updated', handlePermissionSync);
    window.addEventListener('zepwire_assets_updated', handlePermissionSync);
    window.addEventListener('storage', handlePermissionSync);

    return () => {
      document.removeEventListener('visibilitychange', handleVisibilityChange);
      window.removeEventListener('focus', handleWindowFocus);
      window.removeEventListener('zepwire_permissions_updated', handlePermissionSync);
      window.removeEventListener('zepwire_user_roles_updated', handlePermissionSync);
      window.removeEventListener('zepwire_assets_updated', handlePermissionSync);
      window.removeEventListener('storage', handlePermissionSync);
    };
  }, [!!loggedInUser, refreshData, syncUserProfile]);

  // ----------------------------------------------------
  // State Mutator Handlers
  // ----------------------------------------------------

  const handleLoginSuccess = async (user: AdminUser) => {
    if (user.organizationId) {
      localStorage.setItem('activeOrgId', user.organizationId);
      setActiveOrgId(user.organizationId);
    }
    setLoggedInUser(user);
    setCurrentTab('dashboard');

    try {
      const cfg = await api.getRolePermissions().catch(() => null);
      setPermissionsConfig(cfg);
      const resolvedSet = resolvePermissions(user.role, !!user.isServerAdmin, cfg);
      setAllowedTabs(deriveAllowedTabs(resolvedSet));
      setIsPermissionsLoaded(true);
    } catch {
      // ignore
    }

    api.addActivity({
      type: 'addition',
      text: `User signed in to portal`,
      entityName: user.name,
      statusLabel: 'Online',
      actorEmail: user.email,
      actorName: user.name,
      organizationID: user.organizationId
    }).catch(err => console.error(err));
  };

  const handleLogout = async () => {
    try {
      await api.addActivity({
        type: 'maintenance',
        text: `User signed out of portal`,
        entityName: loggedInUser?.name || 'User',
        statusLabel: 'Offline',
        actorEmail: loggedInUser?.email,
        actorName: loggedInUser?.name,
        organizationID: activeOrgId || loggedInUser?.organizationId
      });
    } catch { /* ignore */ }

    localStorage.removeItem('activeOrgId');
    localStorage.removeItem('at_auth_token');
    await api.logout();
    setLoggedInUser(null);
  };

  const handleRegisterUser = async (newUser: { email: string; password?: string; name: string; role: string }) => {
    try {
      await api.registerUser(newUser);
      // Automatically add to team directory
      await api.addTeamMember({
        name: newUser.name,
        email: newUser.email,
        avatar: `https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80`,
        department: newUser.role === 'IT Administrator' ? 'IT Security Dept.' : 'Operations Dept.'
      });
      await api.addActivity({
        type: 'addition',
        text: `User account provisioned: ${newUser.email}`,
        entityName: newUser.name,
        statusLabel: newUser.role,
        timeAgo: 'Just now'
      });
      await refreshData();
    } catch (err: any) {
      setGlobalError(err.message || 'Registration failed');
    }
  };


  const handleDeleteUserAccount = async (email: string) => {
    try {
      await api.deleteUser(email);
      await api.addActivity({
        type: 'error',
        text: `User account deleted: ${email}`,
        entityName: email,
        statusLabel: 'Removed',
        timeAgo: 'Just now'
      });
      await refreshData();
    } catch (err: any) {
      setGlobalError(err.message || 'Delete user failed');
    }
  };

  const handleUpdateUserRole = async (email: string, newRole: string) => {
    try {
      await api.updateUserRole(email, newRole);
      await api.addActivity({
        type: 'assignment',
        text: `User role modified: ${email}`,
        entityName: email,
        statusLabel: newRole,
        timeAgo: 'Just now'
      });
      await refreshData();
    } catch (err: any) {
      setGlobalError(err.message || 'Role update failed');
    }
  };

  // Removing hardware records
  const handleDeleteAsset = async (assetId: string) => {
    await api.deleteAsset(assetId);
    if (selectedAssetId === assetId) {
      setSelectedAssetId(null);
    }
    await refreshData();
  };

  // Retirement update
  const handleDecommissionAsset = async (assetId: string) => {
    try {
      const updatedAsset = {
        status: 'Retired',
        assignedTo: 'Storage Room B',
        assignedToAvatar: null,
        duration: 'Expired'
      };
      await api.updateAsset(assetId, updatedAsset);

      const targetAsset = assets.find(a => a.id === assetId);
      if (targetAsset) {
        await api.addActivity({
          type: 'maintenance',
          text: `Asset decommissioned: ${targetAsset.brandModel} (#${targetAsset.id}) moved to`,
          entityName: 'Retired',
          statusLabel: 'Retired',
          timeAgo: 'Just now'
        });
      }

      await refreshData();
    } catch (err: any) {
      setGlobalError(err.message || 'Decommission asset failed');
    }
  };

  // Custody assignment updates
  const handleReassignAsset = async (assetId: string, teamUserId: string | 'unassigned') => {
    try {
      const targetUser = teamMembers.find(t => t.id === teamUserId);
      let updatedAsset: Partial<Asset> = {};

      if (teamUserId === 'unassigned') {
        updatedAsset = {
          status: 'Available',
          assignedTo: 'Unassigned',
          assignedToAvatar: undefined,
          assignedDate: '',
          duration: '',
          department: undefined
        };
      } else if (targetUser) {
        updatedAsset = {
          status: 'Assigned',
          assignedTo: targetUser.name,
          assignedToAvatar: targetUser.avatar,
          assignedDate: new Date().toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' }),
          duration: '0 Months',
          department: targetUser.department
        };
      }

      await api.updateAsset(assetId, updatedAsset);

      const targetAsset = assets.find(a => a.id === assetId);
      if (targetAsset) {
        const activeText = teamUserId === 'unassigned' 
          ? `Asset unassigned: ${targetAsset.brandModel} (#${targetAsset.id}) returned to` 
          : `${targetAsset.brandModel} (#${targetAsset.id}) reassigned to`;
        
        const activeEntity = teamUserId === 'unassigned' ? 'Available pool' : (targetUser?.name || 'User');
        
        await api.addActivity({
          type: teamUserId === 'unassigned' ? 'return' : 'assignment',
          text: activeText,
          entityName: activeEntity,
          timeAgo: 'Just now'
        });
      }

      await refreshData();
    } catch (err: any) {
      setGlobalError(err.message || 'Reassign asset failed');
    }
  };

  // Inline Spec editor
  const handleUpdateSpecs = async (assetId: string, updatedSpecs: Partial<Asset>) => {
    try {
      await api.updateAsset(assetId, updatedSpecs);
      await refreshData();
    } catch (err: any) {
      setGlobalError(err.message || 'Update specifications failed');
    }
  };

  // Diagnostic log registration
  const handleAddMaintenanceLog = async (newLog: Omit<MaintenanceLog, 'id'>) => {
    try {
      await api.addMaintenanceLog(newLog);

      const targetAsset = assets.find(a => a.id === newLog.assetId);
      if (targetAsset) {
        await api.addActivity({
          type: 'maintenance',
          text: `Diagnostic repair logged: ${newLog.serviceType} for`,
          entityName: `${targetAsset.brandModel} (${targetAsset.id})`,
          timeAgo: 'Just now'
        });
      }

      await refreshData();
    } catch (err: any) {
      setGlobalError(err.message || 'Add maintenance log failed');
    }
  };



  // Direct targeted detail selection callback
  const handleSelectAssetAndTab = (assetId: string, tab: string) => {
    setSelectedAssetId(assetId);
    setCurrentTab(tab);
    setSearchQuery('');
  };


  // ----------------------------------------------------
  // Dynamic Tab Router
  // ----------------------------------------------------
  const renderTabContent = () => {
    const effectiveTab = (currentTab === 'branding' || currentTab === 'api-keys') ? 'organization' : currentTab;
    const alwaysAllowed = ['dashboard', 'account', 'about'];
    if (loggedInUser && isPermissionsLoaded && !alwaysAllowed.includes(effectiveTab)) {
      if (!allowedTabs.includes(effectiveTab)) {
        return <ForbiddenView onReturnToDashboard={() => setCurrentTab('dashboard')} />;
      }
    }

    switch (effectiveTab) {
      case 'dashboard':
        return (
          <DashboardView 
            assets={assets}
            activities={activities}
            serverStats={serverStats}
            onTabChange={setCurrentTab}
            onSelectAssetAndTab={handleSelectAssetAndTab}
            currentUser={loggedInUser}
            activeOrgId={activeOrgId}
          />
        );
      case 'inventory':
        return (
          <InventoryView 
            assets={assets}
            searchQuery={searchQuery}
            onSearchChange={setSearchQuery}
            onTabChange={setCurrentTab}
            onSelectAssetAndTab={handleSelectAssetAndTab}
            onDeleteAsset={handleDeleteAsset}
            onRefreshData={refreshData}
            adminUser={loggedInUser}
          />
        );
      case 'groups':
        return (
          <DeviceGroupsView
            assets={assets}
            onTabChange={setCurrentTab}
            onSelectAssetAndTab={handleSelectAssetAndTab}
            onRefreshData={refreshData}
            adminUser={loggedInUser}
          />
        );
      case 'hardware-details':
        return (
          <HardwareDetailsView 
            selectedAssetId={selectedAssetId}
            assets={assets}
            logs={logs}
            teamMembers={teamMembers}
            onDecommissionAsset={handleDecommissionAsset}
            onReassignAsset={handleReassignAsset}
            onUpdateSpecs={handleUpdateSpecs}
            onAddMaintenanceLog={handleAddMaintenanceLog}
            onTabChange={setCurrentTab}
            onSearchChange={setSearchQuery}
          />
        );
      case 'device-services':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <ServicesPanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }
      case 'device-files':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <FileManagerView
              deviceId={selectedAssetId || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceSerial={currentAsset?.serial || currentAsset?.id}
              deviceOS={currentAsset?.os || ''}
              deviceGroup={currentAsset?.group}
              onBack={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-software':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <SoftwarePanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-processes':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <TaskManagerPanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-registry':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <RegistryPanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-events':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <EventViewerPanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-tasks':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <ScheduledTasksPanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-health':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <HardwareHealthPanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-security':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <SecurityPosturePanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-network':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <NetworkDiagnosticsPanel
              deviceId={selectedAssetId || ''}
              deviceOS={currentAsset?.os || ''}
              deviceName={currentAsset?.hostname || currentAsset?.brandModel || currentAsset?.id || ''}
              deviceGroup={currentAsset?.group}
              onClose={() => setCurrentTab('hardware-details')}
              onTabChange={setCurrentTab}
              onSearchChange={setSearchQuery}
            />
          );
        }

      case 'device-logs':
        {
          const currentAsset = assets.find(a => a.id === selectedAssetId) || assets[0];
          return (
            <SystemChangeLogsView
              asset={currentAsset}
              logs={logs}
              onAddMaintenanceLog={handleAddMaintenanceLog}
              onBack={() => setCurrentTab('hardware-details')}
            />
          );
        }

      case 'user-management':
        return (
          <UserManagementView 
            assets={assets}
            userAccounts={userAccounts}
            onAddUserAccount={handleRegisterUser}
            onDeleteUserAccount={handleDeleteUserAccount}
            onUpdateUserRole={handleUpdateUserRole}
            onSelectAssetAndTab={handleSelectAssetAndTab}
            highlightedUser={highlightedUser}
            loggedInUser={loggedInUser}
            onPermissionsChanged={refreshData}
          />
        );
      case 'scripts':
        return <ScriptsView />;

      case 'server-config':
        return loggedInUser?.isServerAdmin ? (
          <ServerConfigView />
        ) : (
          <DashboardView assets={assets} activities={activities} serverStats={serverStats} onTabChange={setCurrentTab} onSelectAssetAndTab={handleSelectAssetAndTab} currentUser={loggedInUser} activeOrgId={activeOrgId} />
        );
      case 'organization':
        return <OrganizationView adminUser={loggedInUser} initialSubTab={orgInitialSubTab} />;
      case 'account':
        return (
          <SettingsView 
            loggedInUser={loggedInUser}
            activeThemeId={activeThemeId}
            onThemeChange={(id) => { applyTheme(id); setActiveThemeId(id); }}
          />
        );
      case 'downloads':
        return <DownloadsView adminUser={loggedInUser} />;
      case 'deploy':
        return <DeployView adminUser={loggedInUser} />;
      case 'about':
        return <AboutView />;
      case 'audit-logs':
        return <AuditLogsView />;
      case 'server-logs':
        return loggedInUser?.isServerAdmin ? (
          <ServerLogsView />
        ) : (
          <DashboardView assets={assets} activities={activities} serverStats={serverStats} onTabChange={setCurrentTab} onSelectAssetAndTab={handleSelectAssetAndTab} currentUser={loggedInUser} activeOrgId={activeOrgId} />
        );
      case 'server-tenants':
        return loggedInUser?.isServerAdmin ? (
          <ServerTenantsView adminUser={loggedInUser} />
        ) : (
          <DashboardView assets={assets} activities={activities} serverStats={serverStats} onTabChange={setCurrentTab} onSelectAssetAndTab={handleSelectAssetAndTab} currentUser={loggedInUser} activeOrgId={activeOrgId} />
        );
      case 'self-service-apps':
        return <SelfServiceManagerView adminUser={loggedInUser} />;
      case 'webhooks':
        return <WebhooksView />;
      case 'remediation':
        return <RemediationView />;
      case 'patching':
        return <PatchManagementView assets={assets} />;
      case 'remote-control':
        return <RemoteControlTab initialTechnicianName={loggedInUser?.name || 'IT Operator'} />;
      default:
        return (
          <div
            className="rounded-xl border p-12 text-center text-sm"
            style={{
              backgroundColor: 'var(--bg-surface)',
              borderColor: 'var(--border)',
              color: 'var(--text-muted)',
            }}
          >
            Page template context not found for: {currentTab}
          </div>
        );
    }
  };

  // Remote Control Session View
  if (urlHash.startsWith('#/remote')) {
    return <RemoteControlView />;
  }

  // Public Client Views
  if (urlHash.startsWith('#/get-support/')) {
    const deviceId = urlHash.split('#/get-support/')[1];
    return <SupportRequestView deviceId={deviceId} />;
  }

  if (urlHash === '#/self-service') {
    return <SelfServicePortalView />;
  }

  // CO-1: GDPR / CCPA public routes (accessible without login)
  if (urlHash === '#/privacy-policy') {
    return (
      <div className="font-sans min-h-screen" style={{ backgroundColor: 'var(--bg-app)', color: 'var(--text-primary)' }}>
        <PrivacyPolicyView />
      </div>
    );
  }

  if (urlHash === '#/data-deletion-request') {
    return (
      <div className="font-sans min-h-screen" style={{ backgroundColor: 'var(--bg-app)', color: 'var(--text-primary)' }}>
        <DataDeletionRequestView />
      </div>
    );
  }

  // Invite view needs to know if the user is logged in
  if (urlHash.startsWith('#/invite/')) {
    const inviteId = urlHash.split('#/invite/')[1];
    return <AcceptInviteView inviteId={inviteId} isLoggedIn={!!loggedInUser} />;
  }

  if (isLoading) {
    return (
      <div
        className="min-h-screen flex items-center justify-center font-sans text-xs"
        style={{ backgroundColor: 'var(--bg-app)', color: 'var(--text-muted)' }}
      >
        <div className="flex flex-col items-center gap-3">
          <div
            className="w-6 h-6 border-2 border-t-transparent rounded-full animate-spin"
            style={{ borderColor: 'var(--accent)', borderTopColor: 'transparent' }}
          />
          <span>Verifying session...</span>
        </div>
      </div>
    );
  }

  if (!loggedInUser) {
    return (
      <LoginView 
        onLoginSuccess={handleLoginSuccess}
        existingUsers={userAccounts}
        onRegisterUser={handleRegisterUser}
        isMspPortal={urlHash.startsWith('#/msp')}
        onTogglePortalType={(isMsp) => {
          if (isMsp && !window.location.hash.startsWith('#/msp')) {
            window.location.hash = '#/msp';
          } else if (!isMsp && window.location.hash.startsWith('#/msp')) {
            window.location.hash = '#/login';
          }
        }}
      />
    );
  }

  return (
    <PermissionProvider user={loggedInUser} permissionsConfig={permissionsConfig}>
    <ToastProvider>
    <div className="font-sans min-h-screen antialiased flex flex-col md:flex-row portal-layout-container" style={{ backgroundColor: 'var(--bg-app)', color: 'var(--text-primary)' }}>
      
      {/* Sidebar navigation viewport */}
      <Sidebar 
        currentTab={currentTab} 
        onTabChange={(tab) => {
          setCurrentTab(tab);
          if (tab !== 'user-management') {
            setHighlightedUser(null);
          }
        }} 
        adminUser={loggedInUser}
        mobileMenuOpen={mobileMenuOpen}
        setMobileMenuOpen={setMobileMenuOpen}
        onLogout={handleLogout}
        allowedTabs={allowedTabs}
        assets={assets}
        selectedAssetId={selectedAssetId}
        onSelectAsset={(assetId, tab) => handleSelectAssetAndTab(assetId, tab)}
      />

      {/* Primary Layout Block */}
      <div
        className="flex-1 flex flex-col md:ml-[200px] w-full md:w-[calc(100%-200px)] min-h-screen"
        style={{ backgroundColor: 'var(--bg-app)' }}
      >
        
        {/* Topbar Context Search Header */}
        <Topbar 
          searchQuery={searchQuery} 
          onSearchChange={setSearchQuery} 
          onTabChange={setCurrentTab}
          assets={assets}
          currentTab={currentTab}
          selectedAssetId={selectedAssetId}
          onSelectAsset={(assetId, tab) => handleSelectAssetAndTab(assetId, tab)}
          loggedInUser={loggedInUser}
          onRefreshAllData={refreshData}
          activeThemeId={activeThemeId}
          onThemeChange={(id) => { applyTheme(id); setActiveThemeId(id); }}
          onLogout={handleLogout}
        />

        {/* Global Broadcast Announcement Banner (Message of the Day) */}
        {loggedInUser?.messageOfTheDay && (
          <AnnouncementBanner message={loggedInUser.messageOfTheDay} />
        )}

        {/* Dynamic Context Canvas — ME-9: Suspense enables lazy chunk loading */}
        <main
          className="flex-1 overflow-y-auto px-5 py-5 md:px-6 md:py-6 custom-scrollbar"
          style={{ backgroundColor: 'var(--bg-app)' }}
        >
          <div className="max-w-[1600px] mx-auto w-full">
            <ErrorBoundary section="Main View">
              <Suspense fallback={<TabLoadingFallback />}>
                {renderTabContent()}
              </Suspense>
            </ErrorBoundary>
          </div>
        </main>
        
      </div>

      {/* Global Error Notice Modal */}
      <Modal
        isOpen={!!globalError}
        onClose={() => setGlobalError(null)}
        title="Notice"
        maxWidth="sm"
        footer={
          <Button
            variant="primary"
            fullWidth
            onClick={() => setGlobalError(null)}
          >
            Dismiss
          </Button>
        }
      >
        <div className="text-center space-y-3 py-2">
          <div className="w-12 h-12 rounded-full bg-rose-500/10 text-rose-500 flex items-center justify-center mx-auto border border-rose-500/20">
            <ShieldAlert size={24} />
          </div>
          <p className="text-xs" style={{ color: 'var(--text-muted)' }}>
            {globalError}
          </p>
        </div>
      </Modal>

      {/* CO-1: GDPR / CCPA Privacy Consent Banner — shown once per browser until accepted */}
      <PrivacyBanner />
    </div>
    </ToastProvider>
    </PermissionProvider>
  );
}

interface RemoteControlTabProps {
  initialTechnicianName: string;
}

function RemoteControlTab({ initialTechnicianName }: RemoteControlTabProps) {
  const [targetSessionId, setTargetSessionId] = useState('');
  const [technicianName, setTechnicianName] = useState(initialTechnicianName);

  const handleConnect = (e: React.FormEvent) => {
    e.preventDefault();
    if (!targetSessionId.trim()) return;
    window.open(`/#/remote?sessionId=${targetSessionId.trim()}&requesterName=${encodeURIComponent(technicianName)}`, '_blank');
  };

  return (
    <div className="space-y-6">
      {/* Connect form card */}
      <div
        className="max-w-md mx-auto rounded-xl border p-6"
        style={{
          backgroundColor: 'var(--bg-surface)',
          borderColor: 'var(--border)',
        }}
      >
        <div className="flex items-center gap-3 mb-6">
          <div className="w-10 h-10 rounded-lg flex items-center justify-center" style={{ backgroundColor: 'var(--accent-bg)', color: 'var(--accent)' }}>
            <Monitor size={22} />
          </div>
          <div>
            <h3 className="text-base font-bold" style={{ color: 'var(--text-primary)' }}>Connect to Client</h3>
            <p className="text-xs" style={{ color: 'var(--text-muted)' }}>Initiate an attended screen casting session.</p>
          </div>
        </div>

        <form onSubmit={handleConnect} className="space-y-4">
          <div className="space-y-1.5">
            <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>Your Name (shown to client)</label>
            <input
              type="text"
              required
              className="w-full rounded px-3 py-2 text-xs outline-none transition-colors"
              style={{
                backgroundColor: 'var(--input-bg)',
                border: '1px solid var(--border)',
                color: 'var(--text-primary)',
              }}
              value={technicianName}
              onChange={(e) => setTechnicianName(e.target.value)}
            />
          </div>

          <div className="space-y-1.5">
            <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>Session ID</label>
            <input
              type="text"
              required
              pattern="[0-9 ]+"
              placeholder="Enter digits"
              className="w-full rounded px-3 py-2 text-xs outline-none transition-colors font-mono"
              style={{
                backgroundColor: 'var(--input-bg)',
                border: '1px solid var(--border)',
                color: 'var(--text-primary)',
              }}
              value={targetSessionId}
              onChange={(e) => setTargetSessionId(e.target.value.replace(/[^0-9]/g, ''))}
            />
          </div>

          <Button
            type="submit"
            variant="primary"
            fullWidth
            icon={Monitor}
            className="mt-6"
          >
            Connect Screen Viewer
          </Button>
        </form>
      </div>
    </div>
  );
}



