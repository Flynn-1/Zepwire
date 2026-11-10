/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/immutability */
/* eslint-disable react-hooks/exhaustive-deps */

import { useState, useEffect } from 'react';
import { api } from '../lib/api';
import { AdminUser } from '../types';
import { Briefcase, Users, Link as LinkIcon, Save, Plus, Shield, Globe, X, Check, Search, Trash2, KeyRound, Building, LayoutDashboard, ExternalLink, AlertTriangle, Loader2, CheckCircle2, RefreshCw, Paintbrush, Key } from 'lucide-react';
import { usePermission } from '../hooks/usePermission';
import { PERMISSIONS, isOrganizationAdmin } from '../lib/permissions';
import BrandingView from './BrandingView';
import ApiKeysView from './ApiKeysView';
import { Button, Badge, Input, Modal, Card, cn } from './ui';

export type OrgSubTab = 'general' | 'members' | 'branding' | 'api-keys';

export default function OrganizationView({
  adminUser,
  initialSubTab,
}: {
  adminUser: AdminUser;
  initialSubTab?: OrgSubTab;
}) {
  const [activeOrgId, setActiveOrgId] = useState<string>(() => localStorage.getItem('activeOrgId') || adminUser.organizationId);
  const isOrgAdmin = isOrganizationAdmin(adminUser);
  const hasBrandingPerm = usePermission(PERMISSIONS.BRANDING_VIEW);
  const hasApiKeysPerm = usePermission(PERMISSIONS.API_KEYS_VIEW);
  const canAccessBranding = isOrgAdmin && hasBrandingPerm;
  const canAccessApiKeys = isOrgAdmin && hasApiKeysPerm;

  const [activeSubTab, setActiveSubTab] = useState<OrgSubTab>(() => {
    if (initialSubTab === 'branding' && !canAccessBranding) return 'general';
    if (initialSubTab === 'api-keys' && !canAccessApiKeys) return 'general';
    return initialSubTab || 'general';
  });

  useEffect(() => {
    if (initialSubTab === 'branding' && canAccessBranding) {
      setActiveSubTab('branding');
    } else if (initialSubTab === 'api-keys' && canAccessApiKeys) {
      setActiveSubTab('api-keys');
    } else if (initialSubTab === 'general' || initialSubTab === 'members') {
      setActiveSubTab(initialSubTab);
    }
  }, [initialSubTab, canAccessBranding, canAccessApiKeys]);

  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ text: string, type: 'success' | 'error' } | null>(null);

  // Org Details
  const [orgName, setOrgName] = useState('');
  const [isDefaultOrg, setIsDefaultOrg] = useState(false);

  // Multi-Org Client Workspaces
  const [multiOrgData, setMultiOrgData] = useState<{
    organizations: { id: string; name: string; isDefault: boolean; deviceCount: number; userCount: number; isMspAccount?: boolean }[];
    maxOrgCount: number;
    currentOrgCount: number;
    isMultiOrgEnabled: boolean;
  } | null>(null);
  const [showAddOrgModal, setShowAddOrgModal] = useState(false);
  const [newClientOrgName, setNewClientOrgName] = useState('');
  const [creatingOrg, setCreatingOrg] = useState(false);
  const [orgToDelete, setOrgToDelete] = useState<{ id: string; name: string } | null>(null);
  const [deletingOrg, setDeletingOrg] = useState(false);

  // Org Security & Agent Config
  const [orgConfig, setOrgConfig] = useState<{
    allowApiLogin: boolean;
    require2FA: boolean;
    enforceAttendedAccess: boolean;
    remoteControlRequiresAuthentication: boolean;
    remoteControlNotifyUser: boolean;
    enableRemoteControlRecording: boolean;
    recordingRetentionDays: number;
    bannedDevices: string[];
  }>({
    allowApiLogin: false,
    require2FA: false,
    enforceAttendedAccess: false,
    remoteControlRequiresAuthentication: true,
    remoteControlNotifyUser: true,
    enableRemoteControlRecording: false,
    recordingRetentionDays: 60,
    bannedDevices: [],
  });
  const [newBannedDevice, setNewBannedDevice] = useState('');

  // Device Groups
  const [deviceGroups, setDeviceGroups] = useState<{ id: string; name: string }[]>([]);
  const [assignedGroupIds, setAssignedGroupIds] = useState<string[]>([]);
  const [assignModalUser, setAssignModalUser] = useState<any | null>(null);
  const [assignSaving, setAssignSaving] = useState(false);

  // Org Users
  const [orgUsers, setOrgUsers] = useState<any[]>([]);
  const [usersLoading, setUsersLoading] = useState(false);
  const [userSearchQuery, setUserSearchQuery] = useState('');

  // Agent Fleet Status & Updates
  const [agentStats, setAgentStats] = useState<{ totalDevices: number; onlineDevices: number; outdatedDevices: number; currentVersion: string } | null>(null);
  const [agentStatsLoading, setAgentStatsLoading] = useState(false);
  const [updatingAgents, setUpdatingAgents] = useState(false);
  const [updateProgress, setUpdateProgress] = useState<{
    percent: number;
    stepText: string;
    total: number;
    remaining: number;
    completed: boolean;
  } | null>(null);

  // Invitations
  const [invites, setInvites] = useState<any[]>([]);
  const [invitesLoading, setInvitesLoading] = useState(false);
  const [inviteEmail, setInviteEmail] = useState('');
  const [inviteAsAdmin, setInviteAsAdmin] = useState(false);

  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const newOrg = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser.organizationId;
      setActiveOrgId(newOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser.organizationId]);

  useEffect(() => {
    loadOrg();
    loadOrgConfig();
    loadAgentStats();
    loadDeviceGroups();
    loadOrgUsers();
    loadInvites();
    loadAllOrganizations();
  }, [activeOrgId, adminUser.organizationId]);

  const loadAllOrganizations = async () => {
    if (!adminUser.isMspAccount) {
      setMultiOrgData(null);
      return;
    }
    try {
      const data = await api.getAllOrganizations();
      setMultiOrgData(data);
    } catch {
      // Non-fatal
    }
  };

  const handleCreateClientOrg = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newClientOrgName.trim()) return;
    setCreatingOrg(true);
    try {
      const created = await api.createOrganization(newClientOrgName.trim());
      setNewClientOrgName('');
      setShowAddOrgModal(false);
      showMsg(`Client workspace "${created.name}" provisioned successfully.`, 'success');
      await loadAllOrganizations();
    } catch (err: any) {
      showMsg(err.message || 'Failed to create workspace.', 'error');
    } finally {
      setCreatingOrg(false);
    }
  };

  const handleConfirmDeleteOrg = async () => {
    if (!orgToDelete) return;
    setDeletingOrg(true);
    try {
      await api.deleteOrganization(orgToDelete.id);
      showMsg(`Workspace "${orgToDelete.name}" deleted successfully.`, 'success');
      const deletedId = orgToDelete.id;
      setOrgToDelete(null);
      await loadAllOrganizations();
      if (activeOrgId === deletedId) {
        const fallback = multiOrgData?.organizations.find(o => o.id !== deletedId);
        if (fallback) {
          handleSwitchWorkspace(fallback.id);
        }
      }
    } catch (err: any) {
      showMsg(err.message || 'Failed to delete workspace.', 'error');
    } finally {
      setDeletingOrg(false);
    }
  };

  const handleSwitchWorkspace = (orgId: string) => {
    localStorage.setItem('activeOrgId', orgId);
    setActiveOrgId(orgId);
    window.dispatchEvent(new CustomEvent('zepwire_org_switched', { detail: { orgId } }));
  };

  const loadAgentStats = async () => {
    setAgentStatsLoading(true);
    try {
      const stats = await api.getOrgAgentStats(activeOrgId);
      setAgentStats(stats);
    } catch {
      // Non-fatal
    } finally {
      setAgentStatsLoading(false);
    }
  };

  const handleUpdateOrgAgents = async () => {
    if (!agentStats || (agentStats.outdatedDevices ?? 0) <= 0) return;
    const initialOutdated = agentStats.outdatedDevices;
    setUpdatingAgents(true);
    setUpdateProgress({
      percent: 15,
      stepText: `Dispatching OTA update signal to ${initialOutdated} agent(s)...`,
      total: initialOutdated,
      remaining: initialOutdated,
      completed: false,
    });

    try {
      const res = await api.updateOrgOutdatedAgents(activeOrgId);
      const targetCount = res.updatedCount || initialOutdated;
      
      setUpdateProgress(prev => prev ? {
        ...prev,
        percent: 40,
        stepText: `OTA signal sent to ${targetCount} agent(s). Downloading package...`,
      } : null);

      await new Promise(r => setTimeout(r, 1500));

      setUpdateProgress(prev => prev ? {
        ...prev,
        percent: 65,
        stepText: 'Extracting binaries & restarting agent service...',
      } : null);

      // Real-time verification polling
      let attempts = 0;
      const maxAttempts = 15;
      const pollInterval = setInterval(async () => {
        attempts++;
        try {
          const freshStats = await api.getOrgAgentStats(activeOrgId);
          setAgentStats(freshStats);

          const remaining = freshStats.outdatedDevices;
          const completedCount = Math.max(0, initialOutdated - remaining);
          const dynamicPercent = Math.min(95, Math.round(65 + (completedCount / initialOutdated) * 30));

          if (remaining === 0) {
            clearInterval(pollInterval);
            setUpdateProgress({
              percent: 100,
              stepText: 'All agents updated and verified up-to-date!',
              total: initialOutdated,
              remaining: 0,
              completed: true,
            });
            showMsg('All agents updated and verified up-to-date!', 'success');
            setUpdatingAgents(false);
            setTimeout(() => {
              setUpdateProgress(null);
            }, 3500);
          } else {
            setUpdateProgress(prev => prev ? {
              ...prev,
              percent: dynamicPercent,
              stepText: `Updating fleet: ${completedCount} of ${initialOutdated} verified (${dynamicPercent}%)...`,
              remaining,
            } : null);

            if (attempts >= maxAttempts) {
              clearInterval(pollInterval);
              setUpdatingAgents(false);
              if (remaining < initialOutdated) {
                showMsg(`${initialOutdated - remaining} of ${initialOutdated} agent(s) updated successfully.`, 'success');
              } else {
                showMsg('Update signal sent. Agents will reconnect once updated.', 'success');
              }
              setTimeout(() => setUpdateProgress(null), 3000);
            }
          }
        } catch {
          // Keep polling
        }
      }, 2000);
    } catch (err: any) {
      showMsg(err.message || 'Failed to trigger agent updates.', 'error');
      setUpdatingAgents(false);
      setUpdateProgress(null);
    }
  };

  const showMsg = (text: string, type: 'success' | 'error') => {
    setMessage({ text, type });
    setTimeout(() => setMessage(null), 4000);
  };

  const loadOrg = async () => {
    setLoading(true);
    try {
      const data = await api.getOrganization(activeOrgId);
      setOrgName(data.name?.trim() ? data.name : 'My Organization');
      setIsDefaultOrg(data.isDefault || false);
    } catch (err) {
      console.error(err);
    }
    setLoading(false);
  };

  const loadOrgConfig = async () => {
    try {
      const cfg = await api.getOrgConfig(activeOrgId);
      if (cfg) {
        setOrgConfig({
          allowApiLogin: cfg.allowApiLogin ?? false,
          require2FA: cfg.require2FA ?? false,
          enforceAttendedAccess: cfg.enforceAttendedAccess ?? false,
          remoteControlRequiresAuthentication: cfg.remoteControlRequiresAuthentication ?? true,
          remoteControlNotifyUser: cfg.remoteControlNotifyUser ?? true,
          enableRemoteControlRecording: cfg.enableRemoteControlRecording ?? false,
          recordingRetentionDays: cfg.recordingRetentionDays ?? 60,
          bannedDevices: cfg.bannedDevices ?? [],
        });
      }
    } catch (err) {
      console.error('Failed to load org config:', err);
    }
  };

  const handleConfigCheckboxChange = async (key: keyof typeof orgConfig) => {
    const updated = { ...orgConfig, [key]: !orgConfig[key] };
    setOrgConfig(updated);
    try {
      await api.saveOrgConfig(updated, activeOrgId);
      showMsg('Security policy updated.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to save security policy.', 'error');
    }
  };

  const handleRetentionDaysChange = async (days: number) => {
    const updated = { ...orgConfig, recordingRetentionDays: days };
    setOrgConfig(updated);
    try {
      await api.saveOrgConfig(updated, activeOrgId);
      showMsg('Recording retention updated.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to save recording retention.', 'error');
    }
  };

  const handleAddBannedDevice = async () => {
    if (!newBannedDevice.trim()) return;
    const item = newBannedDevice.trim();
    if (orgConfig.bannedDevices.includes(item)) {
      showMsg('Item is already in the banned list.', 'error');
      return;
    }
    const updatedList = [...orgConfig.bannedDevices, item];
    const updated = { ...orgConfig, bannedDevices: updatedList };
    setOrgConfig(updated);
    setNewBannedDevice('');
    try {
      await api.saveOrgConfig(updated, activeOrgId);
      showMsg('Banned device added.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to update banned list.', 'error');
    }
  };

  const handleRemoveBannedDevice = async (index: number) => {
    const updatedList = [...orgConfig.bannedDevices];
    updatedList.splice(index, 1);
    const updated = { ...orgConfig, bannedDevices: updatedList };
    setOrgConfig(updated);
    try {
      await api.saveOrgConfig(updated, activeOrgId);
      showMsg('Banned device removed.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to update banned list.', 'error');
    }
  };

  const saveOrgDetails = async () => {
    setSaving(true);
    setMessage(null);
    try {
      await api.updateOrganizationName(activeOrgId, orgName);
      await api.setOrganizationDefault(isDefaultOrg);
      showMsg('Organization updated successfully.', 'success');
    } catch {
      showMsg('Failed to update organization.', 'error');
    }
    setSaving(false);
  };

  // ── Device Groups ─────────────────────────────────────────────────────────
  const loadDeviceGroups = async () => {
    try {
      const groups = await api.getDeviceGroupsForOrg();
      setDeviceGroups(groups);
    } catch (err) {
      console.error('Failed to load device groups:', err);
    }
  };

  // ── Org Users ─────────────────────────────────────────────────────────────
  const loadOrgUsers = async () => {
    setUsersLoading(true);
    try {
      const users = await api.getOrgUsers();
      setOrgUsers(users);
    } catch (err) {
      console.error('Failed to load org users:', err);
    } finally {
      setUsersLoading(false);
    }
  };

  const handleToggleAdmin = async (userId: string, currentIsAdmin: boolean, isSelf: boolean) => {
    if (isSelf) return;
    try {
      await api.setOrgUserIsAdmin(userId, !currentIsAdmin);
      showMsg('Admin status updated.', 'success');
      loadOrgUsers();
    } catch (err: any) {
      showMsg(err.message || 'Failed to update admin status.', 'error');
    }
  };

  const handleResetPassword = async (userId: string) => {
    try {
      await api.resetOrgUserPassword(userId);
      showMsg('Password reset email sent.', 'success');
    } catch (err: any) {
      showMsg(err.message || 'Failed to reset password.', 'error');
    }
  };

  const handleDeleteUser = async (userId: string) => {
    if (!window.confirm('Are you sure you want to remove this user from the organization?')) return;
    try {
      await api.deleteOrgUser(userId);
      showMsg('User removed.', 'success');
      loadOrgUsers();
    } catch (err: any) {
      showMsg(err.message || 'Failed to remove user.', 'error');
    }
  };

  // ── User-Group Assignment Modal ────────────────────────────────────────────
  const openAssignModal = async (user: any) => {
    setAssignModalUser(user);
    try {
      const assigned = await api.getUserDeviceGroups(user.id || user.userName);
      setAssignedGroupIds(assigned.map((g: any) => g.id || g.ID));
    } catch {
      setAssignedGroupIds([]);
    }
  };

  const handleGroupAssignToggle = (groupId: string) => {
    setAssignedGroupIds(prev =>
      prev.includes(groupId) ? prev.filter(id => id !== groupId) : [...prev, groupId]
    );
  };

  const handleSaveGroupAssignment = async () => {
    if (!assignModalUser) return;
    setAssignSaving(true);
    try {
      await api.setUserDeviceGroups(assignModalUser.id || assignModalUser.userName, assignedGroupIds);
      showMsg('Device group assignment saved.', 'success');
      setAssignModalUser(null);
    } catch (err: any) {
      showMsg(err.message || 'Failed to save assignments.', 'error');
    } finally {
      setAssignSaving(false);
    }
  };

  // ── Invitations ───────────────────────────────────────────────────────────
  const loadInvites = async () => {
    setInvitesLoading(true);
    try {
      const data = await api.getOrgInvites();
      setInvites(data);
    } catch (err) {
      console.error('Failed to load invites:', err);
    } finally {
      setInvitesLoading(false);
    }
  };

  const handleSendInvite = async () => {
    if (!inviteEmail.trim()) {
      showMsg('Please enter an email address.', 'error');
      return;
    }
    try {
      await api.sendOrgInvite(inviteEmail.trim(), inviteAsAdmin);
      setInviteEmail('');
      setInviteAsAdmin(false);
      showMsg('Invitation sent successfully.', 'success');
      loadInvites();
    } catch (err: any) {
      showMsg(err.message || 'Failed to send invitation.', 'error');
    }
  };

  const handleDeleteInvite = async (inviteId: string) => {
    try {
      await api.deleteOrgInvite(inviteId);
      showMsg('Invitation deleted.', 'success');
      loadInvites();
    } catch (err: any) {
      showMsg(err.message || 'Failed to delete invitation.', 'error');
    }
  };

  const filteredUsers = orgUsers.filter(u => {
    if (!userSearchQuery.trim()) return true;
    const q = userSearchQuery.toLowerCase();
    return (u.userName || '').toLowerCase().includes(q) || (u.email || '').toLowerCase().includes(q) || (u.id || '').toLowerCase().includes(q);
  });

  if (loading) return <div className="p-8 text-center font-sans text-[var(--text-muted)]">Loading organization details...</div>;

  return (
    <div className="w-full space-y-6 pb-12 font-sans">
      {/* Top Header */}
      <div>
        <h2 className="text-2xl font-bold tracking-tight text-[var(--text-primary)]">
          Manage Organization
        </h2>
        <p className="text-xs mt-1 text-[var(--text-muted)]">
          Manage organization settings, device groups, user invitations, branding, and API keys.
        </p>
      </div>

      {/* Organization Sub-Navigation Bar */}
      <div
        className="flex flex-wrap items-center gap-2 border-b border-[var(--border)] pb-3"
        role="tablist"
        aria-label="Organization sections"
      >
        <button
          type="button"
          role="tab"
          aria-selected={activeSubTab === 'general'}
          data-testid="org-subtab-general"
          onClick={() => setActiveSubTab('general')}
          className={cn(
            'px-3.5 py-2 rounded-xl text-xs font-bold flex items-center gap-2 transition-colors cursor-pointer',
            activeSubTab === 'general'
              ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
              : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          )}
        >
          <Briefcase size={14} />
          <span>General &amp; Security</span>
        </button>

        <button
          type="button"
          role="tab"
          aria-selected={activeSubTab === 'members'}
          data-testid="org-subtab-members"
          onClick={() => setActiveSubTab('members')}
          className={cn(
            'px-3.5 py-2 rounded-xl text-xs font-bold flex items-center gap-2 transition-colors cursor-pointer',
            activeSubTab === 'members'
              ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
              : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
          )}
        >
          <Users size={14} />
          <span>Members &amp; Invitations</span>
        </button>

        {canAccessBranding && (
          <button
            type="button"
            role="tab"
            aria-selected={activeSubTab === 'branding'}
            data-testid="org-subtab-branding"
            onClick={() => setActiveSubTab('branding')}
            className={cn(
              'px-3.5 py-2 rounded-xl text-xs font-bold flex items-center gap-2 transition-colors cursor-pointer',
              activeSubTab === 'branding'
                ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
                : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
            )}
          >
            <Paintbrush size={14} />
            <span>Branding</span>
          </button>
        )}

        {canAccessApiKeys && (
          <button
            type="button"
            role="tab"
            aria-selected={activeSubTab === 'api-keys'}
            data-testid="org-subtab-api-keys"
            onClick={() => setActiveSubTab('api-keys')}
            className={cn(
              'px-3.5 py-2 rounded-xl text-xs font-bold flex items-center gap-2 transition-colors cursor-pointer',
              activeSubTab === 'api-keys'
                ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
                : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
            )}
          >
            <Key size={14} />
            <span>API Keys</span>
          </button>
        )}
      </div>

      {message && (
        <div className={`p-4 rounded-xl text-sm transition-all border ${
          message.type === 'success'
            ? 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 border-emerald-500/20'
            : 'bg-rose-500/10 text-rose-600 dark:text-rose-400 border-rose-500/20'
        }`}>
          {message.text}
        </div>
      )}

      {/* Centralized MSP Client Workspaces Command Center */}
      {adminUser.isMspAccount && multiOrgData?.isMultiOrgEnabled && multiOrgData?.organizations && (
        <Card className="p-6 space-y-4">
          <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 pb-4 border-b border-[var(--border)]">
            <div>
              <div className="flex items-center gap-2.5">
                <Building size={20} className="text-[var(--accent)]" />
                <h3 className="font-bold text-base sm:text-lg tracking-tight text-[var(--text-primary)]">
                  Client Workspaces Management
                </h3>
                <Badge variant="info" className="text-[10px] font-mono font-bold uppercase">
                  MSP Hub ({multiOrgData.currentOrgCount}/{multiOrgData.maxOrgCount})
                </Badge>
              </div>
              <p className="text-xs mt-1 text-[var(--text-muted)]">
                Centralized multi-tenant command center to switch between, manage, and provision client organizations.
              </p>
            </div>

            <Button
              variant="primary"
              size="sm"
              onClick={() => setShowAddOrgModal(true)}
              className="shrink-0"
            >
              <Plus size={14} className="mr-1.5" />
              <span>Provision Client Workspace</span>
            </Button>
          </div>

          {/* Grid of Client Workspaces */}
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4 pt-2">
            {multiOrgData.organizations.map(org => {
              const isCurrent = org.id === activeOrgId || (!activeOrgId && org.isDefault);
              return (
                <div
                  key={org.id}
                  className={cn(
                    'p-4 rounded-xl border transition-all flex flex-col justify-between gap-3',
                    isCurrent
                      ? 'bg-[var(--accent)]/5 border-[var(--accent)]/40 shadow-xs'
                      : 'bg-[var(--input-bg)] border-[var(--border)] hover:border-[var(--border)]/80'
                  )}
                >
                  <div className="space-y-1.5">
                    <div className="flex items-start justify-between gap-2">
                      <div className="flex items-center gap-2 min-w-0">
                        <Building size={15} className={isCurrent ? 'text-[var(--accent)]' : 'text-[var(--text-muted)]'} />
                        <span className="font-bold text-sm truncate text-[var(--text-primary)]">
                          {org.name}
                        </span>
                      </div>
                      {org.isDefault ? (
                        <Badge variant="neutral" className="text-[9px] uppercase font-mono font-bold shrink-0">
                          Primary
                        </Badge>
                      ) : (
                        <Badge variant="info" className="text-[9px] uppercase font-mono font-bold shrink-0">
                          Client
                        </Badge>
                      )}
                    </div>
                    <div className="text-xs font-mono text-[var(--text-muted)]">
                      Managed Devices: <strong className="text-sky-600 dark:text-sky-400 font-semibold">{org.deviceCount} PCs</strong>
                    </div>
                  </div>

                  <div className="flex items-center justify-between gap-2 pt-2 border-t border-[var(--border)]">
                    <Button
                      variant={isCurrent ? "secondary" : "outline"}
                      size="sm"
                      disabled={isCurrent}
                      onClick={() => handleSwitchWorkspace(org.id)}
                      className="text-xs"
                    >
                      <ExternalLink size={12} className="mr-1.5" />
                      <span>{isCurrent ? 'Active Context' : 'Switch Context'}</span>
                    </Button>

                    {!org.isDefault && (
                      <Button
                        variant="ghost"
                        size="sm"
                        onClick={() => setOrgToDelete({ id: org.id, name: org.name })}
                        title="Delete Client Workspace"
                        className="p-1.5 text-rose-400 hover:text-rose-500 hover:bg-rose-500/10"
                      >
                        <Trash2 size={14} />
                      </Button>
                    )}
                  </div>
                </div>
              );
            })}
          </div>
        </Card>
      )}

      {/* Delete Client Workspace Confirmation Modal */}
      <Modal
        isOpen={!!orgToDelete}
        onClose={() => setOrgToDelete(null)}
        title="Delete Client Workspace"
      >
        <div className="space-y-4">
          <div className="flex items-start gap-4">
            <div className="w-10 h-10 rounded-xl bg-rose-500/10 border border-rose-500/20 text-rose-500 flex items-center justify-center shrink-0">
              <AlertTriangle size={22} />
            </div>
            <p className="text-xs leading-relaxed text-[var(--text-muted)]">
              Are you sure you want to permanently delete <strong className="text-rose-400 font-semibold">&quot;{orgToDelete?.name}&quot;</strong> and all associated devices? This action cannot be undone.
            </p>
          </div>

          <div className="flex justify-end gap-2.5 pt-3 border-t border-[var(--border)]">
            <Button
              variant="outline"
              size="sm"
              disabled={deletingOrg}
              onClick={() => setOrgToDelete(null)}
            >
              Cancel
            </Button>
            <Button
              variant="danger"
              size="sm"
              disabled={deletingOrg}
              onClick={handleConfirmDeleteOrg}
            >
              <Trash2 size={13} className="mr-1.5" />
              <span>{deletingOrg ? 'Deleting...' : 'Delete Workspace'}</span>
            </Button>
          </div>
        </div>
      </Modal>

      {/* Provision New Client Workspace Modal */}
      <Modal
        isOpen={showAddOrgModal}
        onClose={() => setShowAddOrgModal(false)}
        title="Provision New Client Workspace"
      >
        <form onSubmit={handleCreateClientOrg} className="space-y-4">
          <div>
            <label className="block text-xs font-bold uppercase tracking-wider mb-1.5 text-[var(--text-muted)]">
              Client Organization Name
            </label>
            <Input
              type="text"
              required
              autoFocus
              maxLength={40}
              value={newClientOrgName}
              onChange={e => setNewClientOrgName(e.target.value)}
              placeholder="e.g. Acme Corp / London Branch"
              className="text-xs"
            />
          </div>

          <div className="flex justify-end gap-2.5 pt-3 border-t border-[var(--border)]">
            <Button
              variant="outline"
              size="sm"
              type="button"
              onClick={() => setShowAddOrgModal(false)}
            >
              Cancel
            </Button>
            <Button
              variant="primary"
              size="sm"
              type="submit"
              disabled={creatingOrg || !newClientOrgName.trim()}
            >
              <Plus size={13} className="mr-1.5" />
              <span>{creatingOrg ? 'Provisioning...' : 'Provision Workspace'}</span>
            </Button>
          </div>
        </form>
      </Modal>

      {activeSubTab === 'general' && (
        <>
          {/* Row 1: Organization Details & Org Security/Agent Config */}
          <div className="grid grid-cols-1 md:grid-cols-2 gap-6 items-stretch">
            {/* Organization Details Card */}
            <Card className="p-6 flex flex-col justify-between">
              <div>
                <div className="flex items-center justify-between gap-2 pb-3 mb-4 border-b border-[var(--border)]">
                  <div className="flex items-center gap-2.5">
                    <Briefcase size={18} className="text-[var(--accent)]" />
                    <h3 className="font-bold text-sm sm:text-base tracking-tight text-[var(--text-primary)]">
                      Organization Details
                    </h3>
                  </div>
                  <span className="text-[11px] text-sky-600 dark:text-sky-400 font-sans italic whitespace-nowrap">
                    * Requires browser refresh.
                  </span>
                </div>

                <div className="space-y-4">
                  <div>
                    <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5 text-[var(--text-muted)]">
                      ORGANIZATION ID
                    </label>
                    <Input
                      type="text"
                      readOnly
                      value={activeOrgId}
                      className="text-xs font-mono select-all"
                    />
                  </div>

                  <div>
                    <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5 text-[var(--text-muted)]">
                      ORGANIZATION NAME
                    </label>
                    <div className="flex items-center gap-2.5">
                      <Input
                        type="text"
                        maxLength={25}
                        value={orgName}
                        onChange={e => setOrgName(e.target.value)}
                        placeholder="Enter organization name"
                        className="flex-1 text-xs sm:text-sm min-w-0"
                      />
                      <Button
                        variant="primary"
                        size="sm"
                        onClick={saveOrgDetails}
                        disabled={saving}
                        className="shrink-0 whitespace-nowrap"
                      >
                        <Save size={14} className="mr-1.5" />
                        <span>{saving ? 'Saving...' : 'Save Changes'}</span>
                      </Button>
                    </div>
                  </div>

                  {/* Agent Fleet Status & Updates */}
                  <div className="pt-2 border-t border-[var(--border)]">
                    <div className="flex items-center justify-between mb-2">
                      <span className="text-[10px] font-bold uppercase tracking-wider text-[var(--text-muted)]">
                        AGENT FLEET &amp; UPDATES
                      </span>
                      <button
                        type="button"
                        onClick={loadAgentStats}
                        disabled={agentStatsLoading || updatingAgents}
                        className="text-[10px] text-sky-600 dark:text-sky-400 hover:underline flex items-center gap-1 cursor-pointer disabled:opacity-50"
                      >
                        <RefreshCw size={11} className={agentStatsLoading ? 'animate-spin' : ''} />
                        Refresh
                      </button>
                    </div>
                    <div className="p-3 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] flex flex-col gap-2.5">
                      <div className="flex items-center justify-between gap-3">
                        <div className="flex items-center gap-4 text-xs">
                          <div>
                            <span className="text-[10px] block font-bold text-[var(--text-muted)]">ONLINE AGENTS</span>
                            <span className="font-mono font-bold text-emerald-400">
                              {agentStats?.onlineDevices ?? '—'} <span className="font-normal text-[var(--text-muted)]">/ {agentStats?.totalDevices ?? '—'}</span>
                            </span>
                          </div>
                          <div>
                            <span className="text-[10px] block font-bold text-[var(--text-muted)]">SERVER BUILD</span>
                            <span className="font-mono text-sky-600 dark:text-sky-400 font-medium">v{agentStats?.currentVersion ?? '—'}</span>
                          </div>
                        </div>

                        {(agentStats?.outdatedDevices ?? 0) > 0 ? (
                          <Button
                            variant="primary"
                            size="sm"
                            onClick={handleUpdateOrgAgents}
                            disabled={updatingAgents}
                            className="bg-amber-500/20 hover:bg-amber-500/30 text-amber-300 border border-amber-500/30 shrink-0"
                          >
                            {updatingAgents && <Loader2 size={12} className="animate-spin text-amber-300 mr-1.5" />}
                            <span>{updatingAgents ? 'Updating Fleet...' : `Update ${agentStats?.outdatedDevices} Agent${(agentStats?.outdatedDevices || 0) > 1 ? 's' : ''}`}</span>
                          </Button>
                        ) : (
                          <Badge variant="success" className="text-[11px] font-medium">
                            <Check size={13} className="mr-1" /> Up to date
                          </Badge>
                        )}
                      </div>

                      {/* Live Progress Bar & Status */}
                      {updateProgress && (
                        <div className="pt-2 border-t border-[var(--border)] flex flex-col gap-1.5">
                          <div className="flex items-center justify-between text-[11px]">
                            <div className={cn(
                              "flex items-center gap-1.5 font-medium",
                              updateProgress.completed ? "text-emerald-600 dark:text-emerald-400" : "text-sky-600 dark:text-sky-400"
                            )}>
                              {updateProgress.completed ? (
                                <CheckCircle2 size={13} className="text-emerald-600 dark:text-emerald-400" />
                              ) : (
                                <Loader2 size={13} className="animate-spin text-sky-600 dark:text-sky-400" />
                              )}
                              <span>{updateProgress.stepText}</span>
                            </div>
                            <span className={cn(
                              "font-mono font-bold text-xs",
                              updateProgress.completed ? "text-emerald-600 dark:text-emerald-400" : "text-sky-600 dark:text-sky-400"
                            )}>
                              {updateProgress.percent}%
                            </span>
                          </div>
                          <div className="w-full h-1.5 bg-[var(--border)] dark:bg-black/30 rounded-full overflow-hidden">
                            <div
                              className={cn(
                                'h-full rounded-full transition-all duration-500',
                                updateProgress.completed ? 'bg-emerald-500' : 'bg-[var(--accent)]'
                              )}
                              style={{ width: `${updateProgress.percent}%` }}
                            />
                          </div>
                        </div>
                      )}
                    </div>
                  </div>
                </div>
              </div>
            </Card>

            {/* Org Security & Agent Config Card */}
            <Card className="p-6 flex flex-col justify-between">
              <div>
                <div className="flex items-center gap-2.5 pb-3 mb-4 border-b border-[var(--border)]">
                  <Shield size={18} className="text-[var(--accent)]" />
                  <h3 className="font-bold text-sm sm:text-base tracking-tight text-[var(--text-primary)]">
                    Org Security &amp; Agent Config
                  </h3>
                </div>

                <div className="grid grid-cols-1 md:grid-cols-2 gap-x-6 gap-y-4 pt-1 text-xs">
                  {/* Column 1 */}
                  <div className="space-y-4">
                    <label className="flex items-start gap-2.5 cursor-pointer select-none">
                      <input
                        type="checkbox"
                        checked={orgConfig.allowApiLogin}
                        onChange={() => handleConfigCheckboxChange('allowApiLogin')}
                        className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4 cursor-pointer mt-0.5"
                      />
                      <div>
                        <span className="font-medium block leading-tight text-[var(--text-primary)]">Allow API Login</span>
                        <span className="text-[11px] block mt-0.5 leading-snug text-[var(--text-muted)]">
                          Allow API token authentication and remote session initiation.
                        </span>
                      </div>
                    </label>

                    <label className="flex items-start gap-2.5 cursor-pointer select-none">
                      <input
                        type="checkbox"
                        checked={orgConfig.enforceAttendedAccess}
                        onChange={() => handleConfigCheckboxChange('enforceAttendedAccess')}
                        className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4 cursor-pointer mt-0.5"
                      />
                      <div>
                        <span className="font-medium block leading-tight text-[var(--text-primary)]">Enforce Attended Access</span>
                        <span className="text-[11px] block mt-0.5 leading-snug text-[var(--text-muted)]">
                          Prompt endpoint user for consent before remote control begins.
                        </span>
                      </div>
                    </label>

                    <label className="flex items-start gap-2.5 cursor-pointer select-none">
                      <input
                        type="checkbox"
                        checked={orgConfig.remoteControlNotifyUser}
                        onChange={() => handleConfigCheckboxChange('remoteControlNotifyUser')}
                        className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4 cursor-pointer mt-0.5"
                      />
                      <div>
                        <span className="font-medium block leading-tight text-[var(--text-primary)]">Notify User on RC</span>
                        <span className="text-[11px] block mt-0.5 leading-snug text-[var(--text-muted)]">
                          Show &quot;Remote Control Active&quot; popup window on endpoint screen.
                        </span>
                      </div>
                    </label>
                  </div>

                  {/* Column 2 */}
                  <div className="space-y-4">
                    <label className="flex items-start gap-2.5 cursor-pointer select-none">
                      <input
                        type="checkbox"
                        checked={orgConfig.remoteControlRequiresAuthentication}
                        onChange={() => handleConfigCheckboxChange('remoteControlRequiresAuthentication')}
                        className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4 cursor-pointer mt-0.5"
                      />
                      <div>
                        <span className="font-medium block leading-tight text-[var(--text-primary)]">Require Auth on RC Page</span>
                        <span className="text-[11px] block mt-0.5 leading-snug text-[var(--text-muted)]">
                          Enforce authenticated login to open and view remote sessions.
                        </span>
                      </div>
                    </label>

                    <label className="flex items-start gap-2.5 cursor-pointer select-none">
                      <input
                        type="checkbox"
                        checked={orgConfig.enableRemoteControlRecording}
                        onChange={() => handleConfigCheckboxChange('enableRemoteControlRecording')}
                        className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4 cursor-pointer mt-0.5"
                      />
                      <div>
                        <span className="font-medium block leading-tight text-[var(--text-primary)]">Enable RC Recording</span>
                        <span className="text-[11px] block mt-0.5 leading-snug text-[var(--text-muted)]">
                          Automatically record all remote control sessions for this org.
                        </span>
                      </div>
                    </label>

                    {orgConfig.enableRemoteControlRecording && (
                      <div className="ml-7 p-3 rounded-lg border border-[var(--border)] bg-[var(--bg-surface-2,var(--bg-card))] space-y-1.5 animate-in fade-in duration-150">
                        <label className="text-xs font-semibold block text-[var(--text-primary)]">
                          Recording Retention Period
                        </label>
                        <div className="flex flex-wrap items-center gap-2">
                          <select
                            value={orgConfig.recordingRetentionDays || 60}
                            onChange={(e) => handleRetentionDaysChange(parseInt(e.target.value) || 60)}
                            className="text-xs rounded border border-[var(--border)] bg-[var(--bg-surface)] text-[var(--text-primary)] px-3 py-1.5 focus:outline-none focus:ring-1 focus:ring-[var(--ring)] cursor-pointer font-medium"
                          >
                            <option value={30}>30 Days</option>
                            <option value={60}>60 Days (Default)</option>
                            <option value={90}>90 Days</option>
                            <option value={180}>180 Days</option>
                          </select>
                          <span className="text-[11px] text-[var(--text-muted)]">
                            Expired encrypted recordings are automatically purged by daily cleanup.
                          </span>
                        </div>
                      </div>
                    )}

                    <label className="flex items-start gap-2.5 cursor-pointer select-none">
                      <input
                        type="checkbox"
                        checked={orgConfig.require2FA}
                        onChange={() => handleConfigCheckboxChange('require2FA')}
                        className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4 cursor-pointer mt-0.5"
                      />
                      <div>
                        <span className="font-medium block leading-tight text-[var(--text-primary)]">Require 2FA</span>
                        <span className="text-[11px] block mt-0.5 leading-snug text-[var(--text-muted)]">
                          Require Two-Factor Authentication for all members in this org.
                        </span>
                      </div>
                    </label>
                  </div>
                </div>
              </div>
            </Card>
          </div>

          {/* Org Network & Policy Lists Card */}
          <Card className="p-6 flex flex-col justify-between">
            <div>
              <div className="flex items-center gap-2.5 pb-3 mb-4 border-b border-[var(--border)]">
                <Globe size={18} className="text-[var(--accent)]" />
                <h3 className="font-bold text-sm sm:text-base tracking-tight text-[var(--text-primary)]">
                  Org Network &amp; Policy Lists
                </h3>
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider mb-1.5 text-[var(--text-muted)]">
                  BANNED DEVICES
                </label>
                <div className="flex gap-2 mb-3">
                  <Input
                    type="text"
                    value={newBannedDevice}
                    onChange={e => setNewBannedDevice(e.target.value)}
                    onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); handleAddBannedDevice(); } }}
                    placeholder="Add banned device ID, name, or IP"
                    className="flex-1 text-xs min-w-0"
                  />
                  <Button
                    variant="primary"
                    size="sm"
                    onClick={handleAddBannedDevice}
                    className="shrink-0 whitespace-nowrap"
                  >
                    Add
                  </Button>
                </div>

                {/* Banned devices listing */}
                <div
                  className="border border-[var(--border)] rounded-xl divide-y divide-[var(--border)] min-h-[140px] max-h-52 overflow-y-auto text-xs flex flex-col"
                >
                  {orgConfig.bannedDevices.length === 0 ? (
                    <div className="my-auto p-4 text-center text-[var(--text-muted)]">
                      No banned devices or IPs configured.
                    </div>
                  ) : (
                    orgConfig.bannedDevices.map((deviceStr, i) => (
                      <div
                        key={i}
                        className="flex justify-between items-center px-3.5 py-2.5 font-mono hover:bg-slate-500/5 transition-colors"
                      >
                        <span className="text-[var(--text-primary)]">{deviceStr}</span>
                        <button
                          type="button"
                          onClick={() => handleRemoveBannedDevice(i)}
                          className="text-rose-400 hover:text-rose-300 hover:underline font-semibold text-xs cursor-pointer"
                        >
                          Remove
                        </button>
                      </div>
                    ))
                  )}
                </div>
              </div>
            </div>
          </Card>
        </>
      )}

      {activeSubTab === 'members' && (
        <>
          {/* Users Card */}
          <Card className="p-6 flex flex-col justify-between">
            <div>
              <div className="flex items-center justify-between gap-2 pb-3 mb-4 border-b border-[var(--border)]">
                <div className="flex items-center gap-2.5">
                  <Users size={18} className="text-[var(--accent)]" />
                  <h3 className="font-bold text-sm sm:text-base tracking-tight text-[var(--text-primary)]">
                    Users
                  </h3>
                </div>
                {usersLoading && <span className="text-xs text-[var(--text-muted)] animate-pulse">(loading...)</span>}
              </div>

              <div className="overflow-x-auto rounded-xl border border-[var(--border)]">
                <table className="w-full text-left text-xs">
                  <thead className="bg-[var(--bg-app)] border-b border-[var(--border)]">
                    <tr>
                      <th className="px-2.5 py-2.5 font-semibold text-[var(--text-primary)]">
                        <div className="flex items-center gap-1.5">
                          <span className="whitespace-nowrap">User Name</span>
                          <Input
                            type="text"
                            placeholder="Search members..."
                            value={userSearchQuery}
                            onChange={e => setUserSearchQuery(e.target.value)}
                            className="w-20 sm:w-28 text-[10px] h-6 px-1.5"
                          />
                        </div>
                      </th>
                      <th className="px-1.5 py-2.5 font-semibold text-center whitespace-nowrap text-[11px] text-[var(--text-primary)]">Administrator</th>
                      <th className="px-1.5 py-2.5 font-semibold text-center whitespace-nowrap text-[11px] text-[var(--text-primary)]">Device Groups</th>
                      <th className="px-1.5 py-2.5 font-semibold text-center whitespace-nowrap text-[11px] text-[var(--text-primary)]">Actions</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)]">
                    {filteredUsers.length === 0 && !usersLoading ? (
                      <tr>
                        <td colSpan={4} className="px-4 py-8 text-center text-[var(--text-muted)]">
                          No members found.
                        </td>
                      </tr>
                    ) : (
                      filteredUsers.map(user => {
                        const isSelf = user.id === adminUser.email || user.userName === adminUser.email;
                        return (
                          <tr key={user.id} className="hover:bg-slate-500/5 transition-colors">
                            <td className="px-2.5 py-2.5 font-medium truncate max-w-[100px] sm:max-w-[130px] text-[var(--text-primary)]" title={user.userName || user.email}>
                              {user.userName || user.email || user.id}
                            </td>
                            <td className="px-1.5 py-2.5 text-center">
                              <input
                                type="checkbox"
                                checked={user.isAdmin}
                                disabled={isSelf}
                                onChange={() => handleToggleAdmin(user.id, user.isAdmin, isSelf)}
                                className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4 cursor-pointer disabled:opacity-40"
                              />
                            </td>
                            <td className="px-1.5 py-2.5 text-center">
                              <Button
                                variant="outline"
                                size="sm"
                                type="button"
                                onClick={() => openAssignModal(user)}
                                className="px-2 py-0.5 text-[10px] h-6 whitespace-nowrap text-sky-600 dark:text-sky-400 border-sky-500/30 hover:bg-sky-500/20"
                              >
                                Edit Groups
                              </Button>
                            </td>
                            <td className="px-1.5 py-2.5 text-center">
                              <div className="flex items-center justify-center gap-1 whitespace-nowrap">
                                <Button
                                  variant="outline"
                                  size="sm"
                                  type="button"
                                  disabled={isSelf}
                                  onClick={() => handleResetPassword(user.id)}
                                  className="px-1.5 py-0.5 text-[10px] h-6 text-amber-700 dark:text-amber-400 border-amber-500/30 hover:bg-amber-500/20 disabled:opacity-40"
                                >
                                  Reset Pwd
                                </Button>
                                <Button
                                  variant="outline"
                                  size="sm"
                                  type="button"
                                  disabled={isSelf}
                                  onClick={() => handleDeleteUser(user.id)}
                                  className="px-1.5 py-0.5 text-[10px] h-6 text-rose-600 dark:text-rose-400 border-rose-500/30 hover:bg-rose-500/20 disabled:opacity-40"
                                >
                                  Delete
                                </Button>
                              </div>
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          </Card>

          {/* Invitations Card */}
          <Card className="p-6 space-y-5">
            <div className="flex items-center justify-between gap-2 pb-3 border-b border-[var(--border)]">
              <div className="flex items-center gap-2.5">
                <LinkIcon size={18} className="text-[var(--accent)]" />
                <h3 className="font-bold text-sm sm:text-base tracking-tight text-[var(--text-primary)]">
                  Invitations
                </h3>
              </div>
              {invitesLoading && <span className="text-xs text-[var(--text-muted)] animate-pulse">(loading...)</span>}
            </div>

            <div className="overflow-x-auto rounded-xl border border-[var(--border)]">
              <table className="w-full text-left text-xs">
                <thead className="bg-[var(--bg-app)] border-b border-[var(--border)]">
                  <tr>
                    <th className="px-4 py-3 font-semibold text-[var(--text-primary)]">Invited User</th>
                    <th className="px-4 py-3 font-semibold text-center text-[var(--text-primary)]">Admin</th>
                    <th className="px-4 py-3 font-semibold text-[var(--text-primary)]">Link</th>
                    <th className="px-4 py-3 font-semibold text-center text-[var(--text-primary)]">Action</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)]">
                  {invites.length === 0 ? (
                    <tr>
                      <td colSpan={4} className="px-4 py-8 text-center text-[var(--text-muted)]">
                        No active invitations
                      </td>
                    </tr>
                  ) : (
                    invites.map(inv => (
                      <tr key={inv.id} className="hover:bg-slate-500/5 transition-colors">
                        <td className="px-4 py-3 font-medium text-[var(--text-primary)]">
                          {inv.invitedUser || inv.email}
                        </td>
                        <td className="px-4 py-3 text-center">
                          <input type="checkbox" checked={inv.isAdmin} readOnly className="rounded border-[var(--border)] w-4 h-4 opacity-70" />
                        </td>
                        <td className="px-4 py-3">
                          {inv.link ? (
                            <a href={inv.link} className="text-sky-600 dark:text-sky-400 hover:underline font-medium">
                              Join Link
                            </a>
                          ) : (
                            <span className="text-xs text-[var(--text-muted)]">—</span>
                          )}
                        </td>
                        <td className="px-4 py-3 text-center">
                          <Button
                            variant="outline"
                            size="sm"
                            type="button"
                            onClick={() => handleDeleteInvite(inv.id)}
                            className="px-2.5 py-1 text-[11px] text-rose-600 dark:text-rose-400 border-rose-500/30 hover:bg-rose-500/20"
                          >
                            Delete
                          </Button>
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>

            {/* Send New Invite Form */}
            <div className="pt-2">
              <label className="block text-[10px] font-bold uppercase tracking-wider mb-2 text-[var(--text-muted)]">
                SEND NEW INVITE
              </label>
              <div className="flex flex-col sm:flex-row items-stretch sm:items-center gap-3">
                <Input
                  type="email"
                  value={inviteEmail}
                  onChange={e => setInviteEmail(e.target.value)}
                  placeholder="Email of user to add"
                  className="flex-1 text-xs min-w-0"
                />
                <label
                  className="flex items-center gap-2.5 px-3.5 py-2.5 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] cursor-pointer select-none shrink-0"
                >
                  <span className="text-xs font-semibold text-[var(--text-primary)]">Admin?</span>
                  <input
                    type="checkbox"
                    checked={inviteAsAdmin}
                    onChange={e => setInviteAsAdmin(e.target.checked)}
                    className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4 cursor-pointer"
                  />
                </label>
                <Button
                  variant="primary"
                  size="sm"
                  type="button"
                  onClick={handleSendInvite}
                  className="px-6 shrink-0 whitespace-nowrap"
                >
                  Add
                </Button>
              </div>
            </div>
          </Card>
        </>
      )}

      {activeSubTab === 'branding' && canAccessBranding && (
        <BrandingView adminUser={adminUser} activeOrgId={activeOrgId} />
      )}

      {activeSubTab === 'api-keys' && canAccessApiKeys && (
        <ApiKeysView adminUser={adminUser} activeOrgId={activeOrgId} />
      )}

      {/* User → Device Group Assignment Modal */}
      <Modal
        isOpen={!!assignModalUser}
        onClose={() => setAssignModalUser(null)}
        title="Assign Device Groups"
      >
        <div className="space-y-4">
          {assignModalUser && (
            <p className="text-xs -mt-2 text-[var(--text-muted)]">
              {assignModalUser.userName || assignModalUser.email}
            </p>
          )}

          <div className="space-y-2 max-h-64 overflow-y-auto pr-1">
            {deviceGroups.length === 0 ? (
              <p className="text-xs text-center py-6 text-[var(--text-muted)]">
                No device groups available. Create some under Device Groups tab first.
              </p>
            ) : (
              deviceGroups.map(group => (
                <label
                  key={group.id}
                  className="flex items-center gap-3 p-3 rounded-xl border border-[var(--border)] hover:bg-slate-500/5 cursor-pointer transition-colors"
                >
                  <input
                    type="checkbox"
                    checked={assignedGroupIds.includes(group.id)}
                    onChange={() => handleGroupAssignToggle(group.id)}
                    className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)] w-4 h-4"
                  />
                  <span className="text-xs font-semibold text-[var(--text-primary)]">
                    {group.name}
                  </span>
                  {assignedGroupIds.includes(group.id) && <Check size={14} className="ml-auto text-[var(--accent)] shrink-0" />}
                </label>
              ))
            )}
          </div>

          <div className="flex justify-end gap-2.5 pt-3 border-t border-[var(--border)]">
            <Button
              variant="outline"
              size="sm"
              type="button"
              onClick={() => setAssignModalUser(null)}
            >
              Cancel
            </Button>
            <Button
              variant="primary"
              size="sm"
              type="button"
              disabled={assignSaving}
              onClick={handleSaveGroupAssignment}
            >
              <Check size={13} className="mr-1.5" />
              <span>{assignSaving ? 'Saving...' : 'Save Assignment'}</span>
            </Button>
          </div>
        </div>
      </Modal>
    </div>
  );
}
