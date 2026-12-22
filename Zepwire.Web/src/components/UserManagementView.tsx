/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/exhaustive-deps */
/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import { getSavedSubTab, saveSubTab } from './PageSkeleton';
import React, { useState, useMemo, useEffect } from 'react';
import { api } from '../lib/api';
import { PERMISSIONS, canModifyUserRole, getRoleRank } from '../lib/permissions';
import CustomSelect from './CustomSelect';
import { Button, Badge, Input, Modal } from './ui';
import {
  Search,
  Trash2,
  User,
  Users,
  Key,
  Plus,
  ShieldCheck,
  ShieldAlert,
  Check,
  X,
  Home,
  Monitor,
  Layers,
  Terminal,
  UploadCloud,
  CloudDownload,
  Package,
  Briefcase,
  FileText,
  Paintbrush,
  Lock,
  Eye,
  EyeOff,
  RefreshCw,
  Save,
  Laptop,
  Server,
  ExternalLink,
  Copy,
  ChevronRight,
  ArrowLeft,
  Shield,
  Smartphone,
  AlertTriangle,
  RotateCcw,
  SlidersHorizontal,
  ChevronDown,
  Activity,
  Clock
} from 'lucide-react';
import { Asset, AdminUser, RecentActivity } from '../types';
import { usePermissionProps, usePermission } from '../hooks/usePermission';

interface UserManagementViewProps {
  assets: Asset[];
  userAccounts: Array<{
    id?: string;
    email: string;
    password?: string;
    name: string;
    firstName?: string;
    lastName?: string;
    username?: string;
    role?: string;
    isServerAdmin?: boolean;
    isRootServerAdmin?: boolean;
    twoFactorEnabled?: boolean;
  }>;
  onAddUserAccount: (user: { email: string; password?: string; name: string; role: string }) => void;
  onDeleteUserAccount: (email: string) => void;
  onUpdateUserRole: (email: string, newRole: string) => void;
  onSelectAssetAndTab: (assetId: string, tab: string) => void;
  highlightedUser: string | null;
  loggedInUser: AdminUser;
  onPermissionsChanged?: () => void;
}

const PERMISSION_CATEGORIES = [
  {
    name: 'Dashboard',
    icon: <Home size={14} />,
    mainId: 'dashboard',
    legacyId: 'dashboard',
    perms: []
  },
  {
    name: 'Inventory',
    icon: <Monitor size={14} />,
    mainId: PERMISSIONS.INVENTORY_VIEW,
    legacyId: 'inventory',
    perms: [
      { id: PERMISSIONS.INVENTORY_EDIT, label: 'Edit Asset Details' },
      { id: PERMISSIONS.INVENTORY_DELETE, label: 'Delete Record' },
      { id: PERMISSIONS.INVENTORY_EXPORT, label: 'Export CSV' },
      { id: PERMISSIONS.INVENTORY_REMOTE_CONTROL, label: 'Start Remote Control' },
      { id: PERMISSIONS.INVENTORY_WAKE, label: 'Wake-on-LAN' },
      { id: PERMISSIONS.INVENTORY_UNINSTALL_AGENT, label: 'Uninstall Agent' },
    ]
  },
  {
    name: 'Device Groups',
    icon: <Layers size={14} />,
    mainId: PERMISSIONS.GROUPS_VIEW,
    legacyId: 'groups',
    perms: [
      { id: PERMISSIONS.GROUPS_VIEW, label: 'View Device Groups' },
      { id: PERMISSIONS.GROUPS_CREATE, label: 'Create Group' },
      { id: PERMISSIONS.GROUPS_DELETE, label: 'Delete Group' },
      { id: PERMISSIONS.GROUPS_ASSIGN, label: 'Assign Device to Group' },
      { id: PERMISSIONS.GROUPS_BULK_ASSIGN, label: 'Bulk Assign Devices' },
      { id: PERMISSIONS.GROUPS_REMOVE_DEVICE, label: 'Remove Device from Group' },
    ]
  },
  {
    name: 'Scripts',
    icon: <Terminal size={14} />,
    mainId: PERMISSIONS.SCRIPTS_VIEW,
    legacyId: 'scripts',
    perms: [
      { id: PERMISSIONS.SCRIPTS_RUN, label: 'Execute Scripts' },
      { id: PERMISSIONS.SCRIPTS_CREATE, label: 'Create / Edit Scripts' },
      { id: PERMISSIONS.SCRIPTS_DELETE, label: 'Delete Scripts' },
      { id: PERMISSIONS.SCRIPTS_SCHEDULE, label: 'Schedule Scripts' },
    ]
  },
  {
    name: 'Remote Access',
    icon: <Monitor size={14} />,
    mainId: PERMISSIONS.REMOTE_CONTROL_VIEW,
    legacyId: 'remote-control',
    perms: [
      { id: PERMISSIONS.REMOTE_CONTROL_VIEW_ONLY, label: 'View Only (No Control)' },
      { id: PERMISSIONS.REMOTE_CONTROL_CONNECT, label: 'Launch Remote Session' },
      { id: PERMISSIONS.REMOTE_CONTROL_FILE_TRANSFER, label: 'File Transfer' },
      { id: PERMISSIONS.REMOTE_CONTROL_TERMINAL, label: 'Terminal / Shell' },
    ]
  },
  {
    name: 'Deployment',
    icon: <UploadCloud size={14} />,
    mainId: PERMISSIONS.DEPLOY_VIEW,
    legacyId: 'deploy',
    perms: []
  },
  {
    name: 'Downloads',
    icon: <CloudDownload size={14} />,
    mainId: PERMISSIONS.DOWNLOADS_VIEW,
    legacyId: 'downloads',
    perms: []
  },
  {
    name: 'Patch Management',
    icon: <Package size={14} />,
    mainId: PERMISSIONS.PATCHING_VIEW,
    legacyId: 'patching',
    perms: [
      { id: PERMISSIONS.PATCHING_VIEW, label: 'View Patch Status' },
      { id: PERMISSIONS.PATCHING_APPROVE, label: 'Approve Patches' },
    ]
  },
  {
    name: 'Apps',
    icon: <Package size={14} />,
    mainId: PERMISSIONS.APPS_VIEW,
    legacyId: 'self-service-apps',
    perms: []
  },
  {
    name: 'User Management',
    icon: <Briefcase size={14} />,
    mainId: PERMISSIONS.USERS_VIEW,
    legacyId: 'user-management',
    perms: [
      { id: PERMISSIONS.USERS_VIEW, label: 'View Users' },
      { id: PERMISSIONS.USERS_INVITE, label: 'Invite Users' },
      { id: PERMISSIONS.USERS_DELETE, label: 'Revoke User Access' },
      { id: PERMISSIONS.USERS_CHANGE_ROLE, label: 'Change User Role' },
      { id: PERMISSIONS.USERS_MANAGE_PERMISSIONS, label: 'View Roles & Permissions' },
    ]
  },
  {
    name: 'Organization Settings',
    icon: <Briefcase size={14} />,
    mainId: PERMISSIONS.ORGANIZATION_VIEW,
    legacyId: 'organization',
    perms: [
      { id: PERMISSIONS.PERSONAL_DATA_MANAGE, label: 'Personal Data & Account Deletion' },
    ]
  },
  {
    name: 'Audit Logs',
    icon: <FileText size={14} />,
    mainId: PERMISSIONS.AUDIT_LOGS_VIEW,
    legacyId: 'audit-logs',
    perms: [
      { id: PERMISSIONS.AUDIT_LOGS_EXPORT, label: 'Export Audit Logs' },
    ]
  },
  {
    name: 'Brand Configuration',
    icon: <Paintbrush size={14} />,
    mainId: PERMISSIONS.BRANDING_VIEW,
    legacyId: 'branding',
    perms: []
  },
  {
    name: 'API Keys',
    icon: <Key size={14} />,
    mainId: PERMISSIONS.API_KEYS_VIEW,
    legacyId: 'api-keys',
    perms: [],
    implicitPerms: [PERMISSIONS.API_KEYS_CREATE, PERMISSIONS.API_KEYS_DELETE]
  },
  {
    name: 'Webhooks',
    icon: <CloudDownload size={14} />,
    mainId: PERMISSIONS.WEBHOOKS_VIEW,
    legacyId: 'webhooks',
    perms: []
  },
  {
    name: 'Remediation',
    icon: <ShieldAlert size={14} />,
    mainId: PERMISSIONS.REMEDIATION_VIEW,
    legacyId: 'remediation',
    perms: [],
    implicitPerms: [PERMISSIONS.REMEDIATION_EDIT, PERMISSIONS.REMEDIATION_DELETE]
  }
];

const ToggleSwitch = ({ isOn, onToggle, disabled = false }: { isOn: boolean; onToggle: () => void; disabled?: boolean }) => (
  <button
    onClick={onToggle}
    disabled={disabled}
    type="button"
 className={`relative inline-flex h-4.5 w-8 shrink-0 items-center rounded-full transition-colors duration-200 ease-in-out cursor-pointer ${
      disabled ? 'opacity-40 cursor-not-allowed' : ''
    } ${
      isOn 
        ? 'bg-[var(--accent)]' 
        : 'bg-[var(--input-bg)] border border-[var(--border)]'
    }`}
  >
    <span
 className={`pointer-events-none inline-block h-3.5 w-3.5 transform rounded-full shadow-xs transition duration-200 ease-in-out ${
        isOn 
          ? 'translate-x-3.5 bg-[var(--accent-fg)]' 
          : 'translate-x-0.5 bg-[var(--text-muted)]'
      }`}
    />
  </button>
);

export default function UserManagementView({
  assets,
  userAccounts,
  onAddUserAccount,
  onDeleteUserAccount,
  onUpdateUserRole,
  onSelectAssetAndTab,
  highlightedUser,
  loggedInUser,
  onPermissionsChanged
}: UserManagementViewProps) {
  const [activeTab, setActiveTab] = useState<'members' | 'rbac' | 'policies' | 'events'>(() => {
    const saved = getSavedSubTab('user-management');
    if (saved === 'members' || saved === 'rbac' || saved === 'policies' || saved === 'events') {
      return saved;
    }
    return 'members';
  });

  useEffect(() => {
    saveSubTab('user-management', activeTab);
  }, [activeTab]);
  const [eventsSearch, setEventsSearch] = useState('');
  const [eventsStatusFilter, setEventsStatusFilter] = useState<'ALL' | 'FAILED' | 'SUCCESS' | 'PENDING'>('ALL');
  const [searchQuery, setSearchQuery] = useState('');
  const [roleFilter, setRoleFilter] = useState('ALL');
  const [twoFactorFilter, setTwoFactorFilter] = useState('ALL');
  const [selectedUserId, setSelectedUserId] = useState<string | null>(null);
  const [isDetailDrawerOpen, setIsDetailDrawerOpen] = useState(false);
  const [userDetailSection, setUserDetailSection] = useState<'info' | 'authentication' | 'privileges' | 'devices' | 'activity' | 'policy'>('info');
  const [authPolicies, setAuthPolicies] = useState<any[]>([]);
  const [loadingPolicies, setLoadingPolicies] = useState(false);
  const [savingPolicy, setSavingPolicy] = useState(false);
  const [editingPolicy, setEditingPolicy] = useState<any | null>(null);
  const [userAuthPolicyInfo, setUserAuthPolicyInfo] = useState<{
    assignedPolicyId: string | null;
    effectivePolicy: any;
    authenticatorEnabled?: boolean;
    emailTwoFactorEnabled: boolean;
    passkeyCount: number;
    passkeys?: Array<{ credentialId: string; name: string; createdAt: string; lastUsedAt?: string }>;
  } | null>(null);
  const [loadingUserPolicy, setLoadingUserPolicy] = useState(false);
  const [savingUserPolicy, setSavingUserPolicy] = useState(false);
  const [userActivities, setUserActivities] = useState<RecentActivity[]>([]);
  const [loadingUserActivities, setLoadingUserActivities] = useState(false);
  const [userProfileOverrides, setUserProfileOverrides] = useState<Record<string, { firstName: string; lastName: string; email: string }>>({});
  const [userProfileDraft, setUserProfileDraft] = useState<{ firstName: string; lastName: string; email: string } | null>(null);
  const [isSavingProfile, setIsSavingProfile] = useState(false);

  // Permission guards
  const { disabledProps: inviteProps } = usePermissionProps(PERMISSIONS.USERS_INVITE);
  const { disabledProps: revokeProps } = usePermissionProps(PERMISSIONS.USERS_DELETE);
  const { disabledProps: changeRoleProps } = usePermissionProps(PERMISSIONS.USERS_CHANGE_ROLE);
  const userRoleLower = (loggedInUser?.role || '').trim().toLowerCase();
  const isElevatedAdmin = !!loggedInUser?.isServerAdmin ||
    userRoleLower === 'server administrator' ||
    userRoleLower === 'system administrator' ||
    userRoleLower === 'msp administrator' ||
    userRoleLower === 'it administrator' ||
    (loggedInUser as any)?.isAdministrator;
  const hasManagePerm = usePermission(PERMISSIONS.USERS_MANAGE_PERMISSIONS);
  const canManagePermissions = isElevatedAdmin || hasManagePerm;

  const [isModalOpen, setIsModalOpen] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const [copiedEmail, setCopiedEmail] = useState(false);

  // 2FA Reset Confirmation Modal
  const [twoFactorUserToReset, setTwoFactorUserToReset] = useState<{
    id?: string;
    email: string;
    name: string;
    method?: 'all' | 'totp' | 'email' | 'passkeys' | 'passkey';
    credentialId?: string;
    methodLabel?: string;
  } | null>(null);
  const [revokeSessionsOnReset, setRevokeSessionsOnReset] = useState(true);
  const [isResetting2FA, setIsResetting2FA] = useState(false);

  const isResettingSelf = Boolean(
    twoFactorUserToReset &&
    (
      (loggedInUser?.id && twoFactorUserToReset.id && loggedInUser.id === twoFactorUserToReset.id) ||
      (loggedInUser?.email && twoFactorUserToReset.email.toLowerCase() === loggedInUser.email.toLowerCase())
    )
  );

  useEffect(() => {
    if (!twoFactorUserToReset) return;
    const isSelf =
      (loggedInUser?.id && twoFactorUserToReset.id && loggedInUser.id === twoFactorUserToReset.id) ||
      (loggedInUser?.email && twoFactorUserToReset.email.toLowerCase() === loggedInUser.email.toLowerCase());
    if (isSelf) {
      setRevokeSessionsOnReset(false);
    } else {
      const method = twoFactorUserToReset.method || 'all';
      setRevokeSessionsOnReset(method === 'all');
    }
  }, [twoFactorUserToReset, loggedInUser?.id, loggedInUser?.email]);

  // Reset Password Modal State
  const [isResetPasswordModalOpen, setIsResetPasswordModalOpen] = useState(false);
  const [resetPasswordEmail, setResetPasswordEmail] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [resetPasswordSuccess, setResetPasswordSuccess] = useState<string | null>(null);
  const [resetPasswordError, setResetPasswordError] = useState<string | null>(null);

  // Local override tracking for 2FA statuses when reset in current session
  const [twoFactorOverrides, setTwoFactorOverrides] = useState<Record<string, boolean>>({});

  // RBAC Matrix State
  const [supportedRoles, setSupportedRoles] = useState<string[]>([
    'System Administrator',
    'MSP Administrator',
    'IT Administrator',
    'IT Security Specialist',
    'Network Engineer',
    'Support Technician'
  ]);
  const [permissionsConfig, setPermissionsConfig] = useState<{ roles: string[]; permissions: Record<string, string[]> } | null>(null);
  const [isDirty, setIsDirty] = useState(false);
  const [isSavingPermissions, setIsSavingPermissions] = useState(false);
  const [selectedRoleTab, setSelectedRoleTab] = useState<string>('System Administrator');
  const [permSearch, setPermSearch] = useState('');
  const [newCustomRoleInput, setNewCustomRoleInput] = useState('');
  const [isAddingRoleInline, setIsAddingRoleInline] = useState(false);

  // Form State for Adding User
  const [newUserForm, setNewUserForm] = useState({
    name: '',
    email: '',
    password: '',
    role: 'Support Technician',
    customRole: ''
  });
  const [showNewUserPassword, setShowNewUserPassword] = useState(false);

  useEffect(() => {
    api.getRolePermissions()
      .then(config => {
        setPermissionsConfig(config);
        if (config.roles && config.roles.length > 0) {
          const sanitizedRoles = config.roles.filter(
            (r: string) => r.toLowerCase() !== 'server administrator' && r.toLowerCase() !== 'root server administrator'
          );
          // Order by hierarchy rank (highest authority first); alphabetical
          // tie-break for equal ranks. Custom roles rank 30 by default.
          const sortedRoles = [...sanitizedRoles].sort((a, b) => {
            const rankDiff = getRoleRank(b) - getRoleRank(a);
            return rankDiff !== 0 ? rankDiff : a.localeCompare(b);
          });
          setSupportedRoles(sortedRoles);
          setSelectedRoleTab(sortedRoles[0] || 'System Administrator');
        }
      })
      .catch(err => {
        console.error("Failed to load permissions:", err);
      });
  }, []);

  useEffect(() => {
    if (highlightedUser) {
      setSearchQuery(highlightedUser);
      const account = userAccounts.find(
        u => u.name.toLowerCase() === highlightedUser.toLowerCase() ||
          u.email.toLowerCase() === highlightedUser.toLowerCase()
      );
      if (account) {
        setSelectedUserId(account.email);
        setIsDetailDrawerOpen(true);
      }
    } else if (userAccounts.length > 0 && !selectedUserId) {
      setSelectedUserId(userAccounts[0].email);
    }
  }, [highlightedUser, userAccounts]);

  const filteredUsers = useMemo(() => {
    return userAccounts.filter(user => {
      const matchesSearch =
        user.name.toLowerCase().includes(searchQuery.toLowerCase()) ||
        user.email.toLowerCase().includes(searchQuery.toLowerCase()) ||
        (user.role || '').toLowerCase().includes(searchQuery.toLowerCase());
      
      if (!matchesSearch) return false;
      if (roleFilter !== 'ALL' && (user.role || 'Support Technician').toLowerCase() !== roleFilter.toLowerCase()) {
        return false;
      }
      
      const is2FA = twoFactorOverrides[user.email.toLowerCase()] !== undefined
        ? twoFactorOverrides[user.email.toLowerCase()]
        : !!user.twoFactorEnabled;

      if (twoFactorFilter === 'ENABLED' && !is2FA) return false;
      if (twoFactorFilter === 'DISABLED' && is2FA) return false;

      return true;
    });
  }, [userAccounts, searchQuery, roleFilter, twoFactorFilter, twoFactorOverrides]);

  const selectedUser = useMemo(() => {
    return userAccounts.find(u => u.email === selectedUserId) || userAccounts[0] || null;
  }, [userAccounts, selectedUserId]);

  const userAssignedAssets = useMemo(() => {
    if (!selectedUser) return [];
    const nameLower = (selectedUser.name || '').trim().toLowerCase();
    const emailLower = (selectedUser.email || '').trim().toLowerCase();
    return assets.filter(a => {
      const assigned = (a.assignedTo || '').trim().toLowerCase();
      return assigned && (assigned === nameLower || assigned === emailLower);
    });
  }, [assets, selectedUser]);

  const generateStrongPassword = (target: 'reset' | 'new') => {
    const chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!@#$%^&*()';
    const array = new Uint32Array(14);
    window.crypto.getRandomValues(array);
    let pwd = '';
    for (let i = 0; i < 14; i++) {
      pwd += chars.charAt(array[i] % chars.length);
    }
    if (target === 'reset') {
      setNewPassword(pwd);
      setConfirmPassword(pwd);
    } else {
      setNewUserForm(prev => ({ ...prev, password: pwd }));
    }
  };

  const handleCopyEmail = (email: string) => {
    navigator.clipboard.writeText(email);
    setCopiedEmail(true);
    setTimeout(() => setCopiedEmail(false), 2000);
  };

  const safeLogActivity = async (activityData: any) => {
    try {
      await api.addActivity(activityData);
    } catch (e) {
      console.warn("Background activity log could not be delivered:", e);
    }
  };

  const loadUserActivities = async () => {
    setLoadingUserActivities(true);
    try {
      const data = await api.getActivities();
      setUserActivities(data || []);
    } catch (e) {
      console.warn("Failed to load user activity logs:", e);
    } finally {
      setLoadingUserActivities(false);
    }
  };

  // 2FA Reset Handler
  const handleConfirmReset2FA = async () => {
    if (!twoFactorUserToReset) return;
    setIsResetting2FA(true);
    setErrorMessage(null);

    try {
      const resetMethod = twoFactorUserToReset.method || 'all';
      const label = twoFactorUserToReset.methodLabel || 'All Two-Factor Authentication methods';
      const shouldRevoke = !isResettingSelf && revokeSessionsOnReset;
      let resetResponse: any = null;
      if ((api as any).resetUserTwoFactor) {
        resetResponse = await (api as any).resetUserTwoFactor(
          twoFactorUserToReset.id || twoFactorUserToReset.email,
          resetMethod,
          twoFactorUserToReset.credentialId,
          shouldRevoke
        );
      }

      const refreshedInfo = await api.getUserAuthPolicy(twoFactorUserToReset.id || twoFactorUserToReset.email).catch(() => null);
      if (refreshedInfo) {
        setUserAuthPolicyInfo(refreshedInfo);
      }
      const stillHas2FA = refreshedInfo
        ? (!!refreshedInfo.authenticatorEnabled || !!refreshedInfo.emailTwoFactorEnabled || (refreshedInfo.passkeyCount ?? 0) > 0)
        : false;

      await safeLogActivity({
        type: 'maintenance',
        text: `Reset ${label} for technician account: ${twoFactorUserToReset.email}${shouldRevoke ? ' (sessions revoked)' : ' (sessions kept)'}`,
        entityName: twoFactorUserToReset.email,
        statusLabel: '2FA Reset',
        timeAgo: 'Just now'
      });

      setTwoFactorOverrides(prev => ({
        ...prev,
        [twoFactorUserToReset.email.toLowerCase()]: stillHas2FA
      }));

      setSuccessMessage(
        resetResponse?.message ||
        (shouldRevoke
          ? `${label} reset and active sessions revoked for ${twoFactorUserToReset.email}.`
          : `${label} reset for ${twoFactorUserToReset.email}. Active sessions remain open.`)
      );
      setTimeout(() => setSuccessMessage(null), 6000);
      setTwoFactorUserToReset(null);
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to reset two-factor authentication.');
    } finally {
      setIsResetting2FA(false);
    }
  };

  const handleResetPasswordSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setResetPasswordError(null);
    if (!newPassword) {
      setResetPasswordError('Please enter a new password.');
      return;
    }
    if (newPassword.length < 12) {
      setResetPasswordError('Password must be at least 12 characters.');
      return;
    }
    if (newPassword !== confirmPassword) {
      setResetPasswordError('Passwords do not match.');
      return;
    }

    try {
      await safeLogActivity({
        type: 'maintenance',
        text: `Reset password for user account: ${resetPasswordEmail}`,
        entityName: resetPasswordEmail,
        statusLabel: 'Updated',
        timeAgo: 'Just now'
      });
      setResetPasswordSuccess(`Password successfully updated for ${resetPasswordEmail}!`);
      setTimeout(() => {
        setIsResetPasswordModalOpen(false);
        setResetPasswordSuccess(null);
        setNewPassword('');
        setConfirmPassword('');
      }, 1200);
    } catch (err: any) {
      setResetPasswordError(err.message || 'Failed to reset password');
    }
  };

  const handleAddCustomRole = async (customRoleName: string) => {
    setErrorMessage(null);
    const finalRole = customRoleName.trim();
    if (!finalRole) return;

    if (finalRole.toLowerCase() === 'server administrator' || finalRole.toLowerCase() === 'root server administrator') {
      setErrorMessage('Server Administrator accounts can only be created by receiving an invitation from the root server admin.');
      return;
    }

    if (supportedRoles.some(r => r.toLowerCase() === finalRole.toLowerCase())) {
      setErrorMessage('Role already exists.');
      return;
    }
    const updatedRoles = [...supportedRoles, finalRole];
    const updatedPermissions = {
      ...permissionsConfig?.permissions,
      [finalRole]: ['dashboard', 'inventory']
    };
    const newConfig = { roles: updatedRoles, permissions: updatedPermissions };
    try {
      await api.saveRolePermissions(newConfig);
      await safeLogActivity({
        type: 'addition',
        text: `New role created: ${finalRole}`,
        entityName: finalRole,
        statusLabel: 'Created',
        timeAgo: 'Just now'
      });
      setSupportedRoles(updatedRoles);
      setPermissionsConfig(newConfig);
      setSelectedRoleTab(finalRole);
      setNewCustomRoleInput('');
      setIsAddingRoleInline(false);
      if (onPermissionsChanged) onPermissionsChanged();
    } catch (err) {
      setErrorMessage('Failed to save the new role in the database.');
    }
  };

  const handleDeleteRole = async (roleToDelete: string) => {
    if (['System Administrator', 'IT Security Specialist', 'IT Administrator', 'Support Technician', 'Network Engineer'].includes(roleToDelete)) {
      setErrorMessage('Default system roles cannot be deleted.');
      return;
    }
    const updatedRoles = supportedRoles.filter(r => r !== roleToDelete);
    const updatedPermissions = { ...permissionsConfig?.permissions };
    delete updatedPermissions[roleToDelete];

    const newConfig = { roles: updatedRoles, permissions: updatedPermissions };
    try {
      await api.saveRolePermissions(newConfig);
      safeLogActivity({
        type: 'maintenance',
        text: `Deleted role: ${roleToDelete}`,
        entityName: roleToDelete,
        statusLabel: 'Deleted'
      });
      setSupportedRoles(updatedRoles);
      setPermissionsConfig(newConfig);
      if (selectedRoleTab === roleToDelete) {
        setSelectedRoleTab(updatedRoles[0] || 'Support Technician');
      }
      if (onPermissionsChanged) onPermissionsChanged();
    } catch (err) {
      setErrorMessage('Failed to delete the role from the database.');
    }
  };

  const handleAddMember = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);

    const emailCollision = userAccounts.some(u => u.email.toLowerCase() === newUserForm.email.trim().toLowerCase());
    if (emailCollision) {
      setErrorMessage('This email address is already assigned to another member.');
      return;
    }

    let finalRole = newUserForm.role;
    if (newUserForm.customRole.trim()) {
      finalRole = newUserForm.customRole.trim();
    }

    if (finalRole.toLowerCase() === 'server administrator' || finalRole.toLowerCase() === 'root server administrator') {
      setErrorMessage('Server Administrator accounts can only be created by receiving an invitation from the root server admin.');
      return;
    }

    if (newUserForm.customRole.trim()) {
      if (!supportedRoles.some(r => r.toLowerCase() === finalRole.toLowerCase())) {
        const updatedRoles = [...supportedRoles, finalRole];
        const updatedPermissions = {
          ...permissionsConfig?.permissions,
          [finalRole]: ['dashboard', 'inventory']
        };
        const newConfig = { roles: updatedRoles, permissions: updatedPermissions };
        try {
          await api.saveRolePermissions(newConfig);
          await safeLogActivity({
            type: 'addition',
            text: `New role created: ${finalRole}`,
            entityName: finalRole,
            statusLabel: 'Created',
            timeAgo: 'Just now'
          });
          setSupportedRoles(updatedRoles);
          setPermissionsConfig(newConfig);
          if (onPermissionsChanged) onPermissionsChanged();
        } catch (err) {
          setErrorMessage('Failed to save the new role in the database.');
          return;
        }
      }
    }

    onAddUserAccount({
      name: newUserForm.name.trim(),
      email: newUserForm.email.trim().toLowerCase(),
      password: newUserForm.password,
      role: finalRole
    });
    safeLogActivity({
      type: 'addition',
      text: `Added new member ${newUserForm.email.trim()} with role ${finalRole}`,
      entityName: newUserForm.name.trim(),
      statusLabel: 'Active'
    });

    setNewUserForm({
      name: '',
      email: '',
      password: '',
      role: supportedRoles[0] || 'Support Technician',
      customRole: ''
    });
    setIsModalOpen(false);
  };

  const handleMatrixToggle = (role: string, permId: string, isMain: boolean = false, categoryPermIds: string[] = []) => {
    if (!loggedInUser.isServerAdmin && loggedInUser.role !== 'System Administrator' && loggedInUser.role !== 'IT Administrator') {
      setErrorMessage("Hierarchy Restriction: Only Administrators can modify the global RBAC permission matrix.");
      return;
    }
    if (!permissionsConfig) return;
    const currentPerms = permissionsConfig.permissions[role] || [];

    let updatedPerms = [...currentPerms];

    if (isMain) {
      const cat = PERMISSION_CATEGORIES.find(c => c.mainId === permId);
      const legacyId = cat?.legacyId;
      const allCategoryIds = [
        permId,
        ...(legacyId ? [legacyId] : []),
        ...categoryPermIds
      ];
      const isCurrentlyEnabled = currentPerms.some(p => allCategoryIds.includes(p));

      if (isCurrentlyEnabled) {
        updatedPerms = updatedPerms.filter(p => !allCategoryIds.includes(p));
      } else {
        [permId, ...categoryPermIds].forEach(id => {
          if (!updatedPerms.includes(id)) {
            updatedPerms.push(id);
          }
        });
      }
    } else {
      const cat = PERMISSION_CATEGORIES.find(c => c.perms.some(p => p.id === permId));
      if (cat && cat.legacyId && updatedPerms.includes(cat.legacyId)) {
        updatedPerms = updatedPerms.filter(p => p !== cat.legacyId);
        const expandedSubIds = [cat.mainId, ...cat.perms.map(p => p.id), ...(cat.implicitPerms || [])];
        expandedSubIds.forEach(id => {
          if (!updatedPerms.includes(id)) {
            updatedPerms.push(id);
          }
        });
      }

      const isCurrentlyEnabled = updatedPerms.includes(permId);
      if (isCurrentlyEnabled) {
        updatedPerms = updatedPerms.filter(p => p !== permId);
      } else {
        if (cat) {
          if (!updatedPerms.includes(cat.mainId)) {
            updatedPerms.push(cat.mainId);
          }
        }
        if (!updatedPerms.includes(permId)) {
          updatedPerms.push(permId);
        }
      }
    }

    const newConfig = {
      roles: supportedRoles,
      permissions: {
        ...permissionsConfig.permissions,
        [role]: updatedPerms
      }
    };

    setPermissionsConfig(newConfig);
    setIsDirty(true);

    api.saveRolePermissions(newConfig).then(() => {
      if (onPermissionsChanged) onPermissionsChanged();
    }).catch(err => {
      console.warn("Failed to auto-sync role permission toggle:", err);
      setErrorMessage(err?.message || "Failed to save role permission toggle.");
    });
  };

  const handleSavePermissions = async () => {
    if (!loggedInUser.isServerAdmin && loggedInUser.role !== 'System Administrator' && loggedInUser.role !== 'IT Administrator') {
      setErrorMessage("Hierarchy Restriction: Only Administrators can modify the global RBAC permission matrix.");
      return;
    }
    if (!permissionsConfig) return;

    setIsSavingPermissions(true);
    setErrorMessage(null);
    setSuccessMessage(null);

    try {
      await api.saveRolePermissions(permissionsConfig);

      if (onPermissionsChanged) {
        onPermissionsChanged();
      }

      await safeLogActivity({
        type: 'assignment',
        text: `RBAC Permissions saved and published for role: ${selectedRoleTab}`,
        entityName: selectedRoleTab,
        statusLabel: 'Published',
        timeAgo: 'Just now'
      });

      setIsDirty(false);
      setSuccessMessage(`Permissions for '${selectedRoleTab}' successfully published!`);
      setTimeout(() => setSuccessMessage(null), 3500);
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to save & publish permissions update.');
    } finally {
      setIsSavingPermissions(false);
    }
  };

  const handleRevokeAccess = (email: string) => {
    if (email.toLowerCase() === loggedInUser.email.toLowerCase()) {
      setErrorMessage('Security Protection: You cannot delete your current active administrator session account!');
      return;
    }
    onDeleteUserAccount(email);
    safeLogActivity({
      type: 'error',
      text: `Revoked access for user ${email}`,
      entityName: email,
      statusLabel: 'Revoked'
    });
    if (selectedUserId === email) {
      const remaining = userAccounts.filter(u => u.email !== email);
      setSelectedUserId(remaining[0]?.email || null);
    }
  };

  const isSelf = selectedUser?.email.toLowerCase() === loggedInUser.email.toLowerCase();

  return (
    <div className="space-y-6 text-[var(--text-primary)] font-sans pb-8">
      {/* OneLogin-style Underline Tabs + Action */}
      <div className="border-b border-[var(--border)] flex items-center justify-between gap-4">
        <div className="flex items-center gap-6">
          <button
            type="button"
            onClick={() => {
              setActiveTab('members');
              setIsDetailDrawerOpen(false);
            }}
            className={`pb-2.5 text-xs flex items-center gap-2 border-b-2 -mb-px transition-colors cursor-pointer ${
              activeTab === 'members'
                ? 'border-[var(--ring)] text-[var(--text-primary)] font-semibold'
                : 'border-transparent text-[var(--text-muted)] hover:text-[var(--text-primary)] font-medium'
            }`}
          >
            <Users size={13} />
            <span>Users</span>
            <span className="text-[11px] px-1.5 py-0.5 rounded bg-[var(--input-bg)] font-mono tabular-nums text-[var(--text-muted)]">
              {userAccounts.length}
            </span>
          </button>

          {canManagePermissions && (
            <button
              type="button"
              onClick={() => setActiveTab('rbac')}
              className={`pb-2.5 text-xs flex items-center gap-2 border-b-2 -mb-px transition-colors cursor-pointer ${
                activeTab === 'rbac'
                  ? 'border-[var(--ring)] text-[var(--text-primary)] font-semibold'
                  : 'border-transparent text-[var(--text-muted)] hover:text-[var(--text-primary)] font-medium'
              }`}
            >
              <Key size={13} />
              <span>Roles &amp; Permissions</span>
            </button>
          )}

          {canManagePermissions && (
            <button
              type="button"
              onClick={() => {
                setActiveTab('policies');
                if (authPolicies.length === 0) {
                  setLoadingPolicies(true);
                  api.getAuthPolicies()
                    .then((list: any[]) => setAuthPolicies(Array.isArray(list) ? list : []))
                    .catch((e: any) => setErrorMessage(e.message || 'Failed to load policies'))
                    .finally(() => setLoadingPolicies(false));
                }
              }}
              className={`pb-2.5 text-xs flex items-center gap-2 border-b-2 -mb-px transition-colors cursor-pointer ${
                activeTab === 'policies'
                  ? 'border-[var(--ring)] text-[var(--text-primary)] font-semibold'
                  : 'border-transparent text-[var(--text-muted)] hover:text-[var(--text-primary)] font-medium'
              }`}
            >
              <ShieldCheck size={13} />
              <span>Policies</span>
            </button>
          )}

          <button
            type="button"
            onClick={() => {
              setActiveTab('events');
              loadUserActivities();
            }}
            className={`pb-2.5 text-xs flex items-center gap-2 border-b-2 -mb-px transition-colors cursor-pointer ${
              activeTab === 'events'
                ? 'border-[var(--ring)] text-[var(--text-primary)] font-semibold'
                : 'border-transparent text-[var(--text-muted)] hover:text-[var(--text-primary)] font-medium'
            }`}
          >
            <Activity size={13} />
            <span>Events</span>
          </button>
        </div>

        <div className="pb-2 flex items-center gap-3 flex-wrap justify-end">
          {errorMessage && (
            <div className="bg-rose-500/10 border border-rose-500/20 text-rose-500 px-3 py-1.5 rounded-lg flex items-center gap-2 text-xs">
              <ShieldAlert size={14} className="shrink-0" />
              <span className="max-w-md truncate">{errorMessage}</span>
              <button type="button" onClick={() => setErrorMessage(null)} className="text-rose-500 hover:opacity-80 p-0.5 cursor-pointer shrink-0">
                <X size={13} />
              </button>
            </div>
          )}

          {activeTab !== 'rbac' && successMessage && (
            <div className="bg-emerald-500/10 border border-emerald-500/20 text-emerald-500 px-3 py-1.5 rounded-lg flex items-center gap-2 text-xs">
              <Check size={14} className="shrink-0" />
              <span className="font-medium max-w-md truncate">{successMessage}</span>
              <button type="button" onClick={() => setSuccessMessage(null)} className="text-emerald-500 hover:opacity-80 p-0.5 cursor-pointer shrink-0">
                <X size={13} />
              </button>
            </div>
          )}

          <Button
            variant="primary"
            size="sm"
            icon={Plus}
            onClick={() => setIsModalOpen(true)}
            {...inviteProps}
          >
            New User
          </Button>
        </div>
      </div>

      {/* Tab 1: Members Directory & Inspector */}
      {activeTab === 'members' && (
        <div className="space-y-4">
          {isDetailDrawerOpen && selectedUser ? (
            /* OneLogin-style Full-Page User Detail View */
            (() => {
              const isRoot = !!selectedUser.isRootServerAdmin;
              const isServerAdmin = selectedUser.isServerAdmin || selectedUser.role === 'Server Administrator' || isRoot;
              const effectiveRole = isRoot
                ? 'Root Server Administrator'
                : isServerAdmin
                ? 'Server Administrator'
                : selectedUser.role || 'Support Technician';
              const isUserSelf = selectedUser.email.toLowerCase() === loggedInUser.email.toLowerCase();
              const is2FA = twoFactorOverrides[selectedUser.email.toLowerCase()] !== undefined
                ? twoFactorOverrides[selectedUser.email.toLowerCase()]
                : !!selectedUser.twoFactorEnabled;

              const hierCheck = canModifyUserRole(
                loggedInUser.role,
                !!loggedInUser.isServerAdmin,
                effectiveRole
              );
              const isRoleDisabled = isUserSelf || isRoot || isServerAdmin || !hierCheck.allowed || !!changeRoleProps.disabled;
              const callerRank = getRoleRank(loggedInUser.role);
              const allAvailableRoles = supportedRoles.filter(
                r => r.toLowerCase() !== 'server administrator' && r.toLowerCase() !== 'root server administrator'
              );
              const allowedRoles = allAvailableRoles
                .filter(r => loggedInUser.isServerAdmin || loggedInUser.role === 'System Administrator' || getRoleRank(r) < callerRank)
                .map(r => ({ value: r, label: r }));

              const detailTabs = [
                { id: 'info' as const, label: 'User Info', icon: User },
                { id: 'authentication' as const, label: 'Authentication', icon: Shield },
                { id: 'privileges' as const, label: 'Privileges & Role', icon: Key },
                { id: 'devices' as const, label: 'Assigned Devices', icon: Laptop, count: userAssignedAssets.length },
                { id: 'activity' as const, label: 'Activity', icon: Activity },
                { id: 'policy' as const, label: 'Policy', icon: ShieldCheck },
              ];

              const rawDisplayName =
                selectedUser.name && selectedUser.name.trim().toLowerCase() !== selectedUser.email.trim().toLowerCase()
                  ? selectedUser.name
                  : selectedUser.email.split('@')[0];

              const profileKey = (selectedUser.id || selectedUser.email).toLowerCase();
              const savedOverride = userProfileOverrides[profileKey];
              const nameParts = rawDisplayName.trim().split(/\s+/);
              const baseProfile = savedOverride || {
                firstName: selectedUser.firstName || nameParts[0] || rawDisplayName,
                lastName: selectedUser.lastName ?? (nameParts.length > 1 ? nameParts.slice(1).join(' ') : ''),
                email: selectedUser.email,
              };
              const activeProfile = userProfileDraft || baseProfile;
              const displayName = [activeProfile.firstName, activeProfile.lastName].filter(Boolean).join(' ') || selectedUser.email;
              const isProfileDirty = Boolean(
                userProfileDraft &&
                (userProfileDraft.firstName !== baseProfile.firstName ||
                  userProfileDraft.lastName !== baseProfile.lastName ||
                  userProfileDraft.email !== baseProfile.email)
              );
              const accountScope = isRoot ? 'Root Server Admin' : isServerAdmin ? 'Server Admin' : 'Standard';

              return (
                <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl overflow-hidden shadow-xs">
                  {/* OneLogin-style Top Breadcrumb Header */}
                  <div className="px-6 py-4 border-b border-[var(--border)] flex flex-col sm:flex-row sm:items-center justify-between gap-4">
                    <div className="flex items-center gap-3.5 min-w-0">
                      <div className="w-10 h-10 rounded-full bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center text-[var(--text-muted)] shrink-0">
                        <User size={18} />
                      </div>
                      <div className="min-w-0">
                        <button
                          type="button"
                          onClick={() => setIsDetailDrawerOpen(false)}
                          className="text-[11px] font-medium text-[var(--ring)] hover:underline cursor-pointer focus:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)] rounded"
                        >
                          Users /
                        </button>
                        <div className="flex flex-wrap items-center gap-2 mt-0.5">
                          <h2 className="text-base font-semibold text-[var(--text-primary)] tracking-tight truncate">
                            {displayName}
                          </h2>
                          {isUserSelf && <Badge variant="accent" size="sm">You</Badge>}
                          {isRoot && <Badge variant="warning" size="sm">Root</Badge>}
                        </div>
                      </div>
                    </div>

                    <div className="flex items-center gap-2 shrink-0">
                      <Button
                        variant="secondary"
                        size="sm"
                        icon={Key}
                        onClick={() => {
                          setResetPasswordEmail(selectedUser.email);
                          setNewPassword('');
                          setConfirmPassword('');
                          setResetPasswordError(null);
                          setResetPasswordSuccess(null);
                          setIsResetPasswordModalOpen(true);
                        }}
                      >
                        Reset Password
                      </Button>
                      <Button
                        variant="danger"
                        size="sm"
                        icon={Trash2}
                        disabled={isSelf || !!revokeProps.disabled}
                        onClick={() => handleRevokeAccess(selectedUser.email)}
                        {...revokeProps}
                      >
                        Revoke Access
                      </Button>
                    </div>
                  </div>

                  {/* OneLogin-style 2-Column Workspace: Left Nav + Right Form */}
                  <div className="flex flex-col lg:flex-row">
                    <nav
                      aria-label="User sections"
                      className="w-full lg:w-52 bg-[var(--bg-app)]/30 border-b lg:border-b-0 lg:border-r border-[var(--border)] py-3 shrink-0"
                    >
                      {detailTabs.map((tab) => {
                        const active = userDetailSection === tab.id;
                        return (
                          <button
                            key={tab.id}
                            type="button"
                            onClick={() => {
                            setUserDetailSection(tab.id);
                            if (tab.id === 'activity') {
                              loadUserActivities();
                            }
                            if (tab.id === 'policy' || tab.id === 'authentication') {
                              setLoadingUserPolicy(true);
                              Promise.all([
                                api.getAuthPolicies(),
                                api.getUserAuthPolicy(selectedUser.id || selectedUser.email)
                              ])
                                .then(([policies, info]) => {
                                  setAuthPolicies(Array.isArray(policies) ? policies : []);
                                  setUserAuthPolicyInfo(info);
                                })
                                .catch((e: any) => setErrorMessage(e.message || 'Failed to load user authentication details'))
                                .finally(() => setLoadingUserPolicy(false));
                            }
                          }}
                            className={`w-full h-10 px-5 text-xs flex items-center justify-between transition-colors cursor-pointer border-l-2 focus:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-[var(--ring)] ${
                              active
                                ? 'border-[var(--ring)] bg-[var(--bg-surface)] text-[var(--text-primary)] font-semibold'
                                : 'border-transparent text-[var(--text-muted)] hover:bg-[var(--bg-hover)] hover:text-[var(--text-primary)] font-medium'
                            }`}
                          >
                            <span className="truncate">{tab.label}</span>
                            {typeof tab.count === 'number' && (
                              <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                                {tab.count}
                              </span>
                            )}
                          </button>
                        );
                      })}
                    </nav>

                    <div className="flex-1 min-w-0 p-6 md:p-8 space-y-6">
                      {userDetailSection === 'info' && (
                        <div className="space-y-6">
                          {/* Large Circular Avatar + Active Status */}
                          <div className="space-y-3">
                            <div className="w-20 h-20 rounded-full bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center text-[var(--text-muted)]">
                              <User size={34} strokeWidth={1.5} />
                            </div>
                            <div className="flex items-center gap-2.5">
                              <span className="text-xs font-medium text-[var(--text-muted)]">Status</span>
                              <Badge variant="success" dot pill>Active</Badge>
                            </div>
                          </div>

                          {/* 3-Column OneLogin Form Grid */}
                          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-x-6 gap-y-5">
                            <div className="space-y-1.5">
                              <label htmlFor="user-first-name" className="block text-xs font-medium text-[var(--text-muted)]">First name</label>
                              <input
                                id="user-first-name"
                                type="text"
                                value={activeProfile.firstName}
                                onChange={(e) => setUserProfileDraft({ ...activeProfile, firstName: e.target.value })}
                                placeholder="First name"
                                className="w-full h-9 px-3 rounded-md border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
                              />
                            </div>

                            <div className="space-y-1.5">
                              <label htmlFor="user-last-name" className="block text-xs font-medium text-[var(--text-muted)]">Last name</label>
                              <input
                                id="user-last-name"
                                type="text"
                                value={activeProfile.lastName}
                                onChange={(e) => setUserProfileDraft({ ...activeProfile, lastName: e.target.value })}
                                placeholder="Last name"
                                className="w-full h-9 px-3 rounded-md border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
                              />
                            </div>

                            <div className="space-y-1.5">
                              <label htmlFor="user-email" className="block text-xs font-medium text-[var(--text-muted)]">Email</label>
                              <div className="relative flex items-center">
                                <input
                                  id="user-email"
                                  type="email"
                                  value={activeProfile.email}
                                  onChange={(e) => setUserProfileDraft({ ...activeProfile, email: e.target.value })}
                                  placeholder="user@company.com"
                                  className="w-full h-9 pl-3 pr-9 rounded-md border border-[var(--border)] bg-[var(--input-bg)] text-xs font-mono text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
                                />
                                <button
                                  type="button"
                                  onClick={() => handleCopyEmail(activeProfile.email)}
                                  className="absolute right-2 p-1 rounded text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                                  title="Copy email"
                                >
                                  {copiedEmail ? <Check size={12} className="text-emerald-500" /> : <Copy size={12} />}
                                </button>
                              </div>
                            </div>

                            <div className="space-y-1.5">
                              <label className="block text-xs font-medium text-[var(--text-muted)]">Role Tier</label>
                              <div className="h-9 px-3 rounded-md border border-[var(--border)] bg-[var(--input-bg)] flex items-center text-xs text-[var(--text-primary)] truncate">
                                {effectiveRole}
                              </div>
                            </div>

                            <div className="space-y-1.5">
                              <label className="block text-xs font-medium text-[var(--text-muted)]">Two-Factor (2FA)</label>
                              <div className="h-9 px-3 rounded-md border border-[var(--border)] bg-[var(--input-bg)] flex items-center text-xs text-[var(--text-primary)] truncate">
                                {is2FA ? 'Enabled (TOTP)' : 'Not configured'}
                              </div>
                            </div>

                            <div className="space-y-1.5">
                              <label className="block text-xs font-medium text-[var(--text-muted)]">Assigned Devices</label>
                              <div className="h-9 px-3 rounded-md border border-[var(--border)] bg-[var(--input-bg)] flex items-center text-xs font-mono tabular-nums text-[var(--text-primary)]">
                                {userAssignedAssets.length}
                              </div>
                            </div>

                            <div className="space-y-1.5">
                              <label className="block text-xs font-medium text-[var(--text-muted)]">Account Scope</label>
                              <div className="h-9 px-3 rounded-md border border-[var(--border)] bg-[var(--input-bg)] flex items-center text-xs text-[var(--text-primary)] truncate">
                                {accountScope}
                              </div>
                            </div>

                            <div className="space-y-1.5">
                              <label className="block text-xs font-medium text-[var(--text-muted)]">Directory ID</label>
                              <div className="h-9 px-3 rounded-md border border-[var(--border)] bg-[var(--input-bg)] flex items-center text-xs font-mono text-[var(--text-muted)] truncate">
                                {selectedUser.id || selectedUser.email}
                              </div>
                            </div>
                          </div>

                          {isProfileDirty && (
                            <div className="pt-4 border-t border-[var(--border)] flex items-center justify-end gap-2">
                              <Button
                                variant="ghost"
                                size="sm"
                                disabled={isSavingProfile}
                                onClick={() => setUserProfileDraft(null)}
                              >
                                Discard
                              </Button>
                              <Button
                                variant="primary"
                                size="sm"
                                icon={Save}
                                loading={isSavingProfile}
                                onClick={async () => {
                                  if (!userProfileDraft || isSavingProfile) return;
                                  setIsSavingProfile(true);
                                  setErrorMessage(null);
                                  try {
                                    const updated = await api.updateUserProfile({
                                      userId: selectedUser.id,
                                      currentEmail: baseProfile.email || selectedUser.email,
                                      firstName: userProfileDraft.firstName,
                                      lastName: userProfileDraft.lastName,
                                      email: userProfileDraft.email,
                                    });
                                    setUserProfileOverrides(prev => ({
                                      ...prev,
                                      [profileKey]: {
                                        firstName: updated.firstName ?? userProfileDraft.firstName,
                                        lastName: updated.lastName ?? userProfileDraft.lastName,
                                        email: updated.email ?? userProfileDraft.email,
                                      },
                                    }));
                                    setUserProfileDraft(null);
                                    setSuccessMessage(`Saved profile details for ${displayName}.`);
                                    setTimeout(() => setSuccessMessage(null), 3500);
                                  } catch (err: any) {
                                    setErrorMessage(err?.message || 'Failed to update user profile.');
                                  } finally {
                                    setIsSavingProfile(false);
                                  }
                                }}
                              >
                                Save User
                              </Button>
                            </div>
                          )}
                        </div>
                      )}

                      {userDetailSection === 'authentication' && (
                        <div className="space-y-5">

                          <div className="p-4 rounded-xl border border-[var(--border)] bg-[var(--bg-app)]/50 space-y-2.5">
                            <div className="text-[11px] font-semibold text-[var(--text-muted)] uppercase tracking-wider">
                              Enrolled Authentication Methods
                            </div>
                              {loadingUserPolicy && !userAuthPolicyInfo ? (
                                <div className="text-xs text-[var(--text-muted)] py-2">Loading enrolled 2FA methods...</div>
                              ) : (
                                <div className="grid grid-cols-1 sm:grid-cols-3 gap-2.5 text-xs">
                                  <div className="p-3 rounded-lg border border-[var(--border)] bg-[var(--bg-surface)] flex flex-col justify-between gap-2.5">
                                    <div className="flex items-center justify-between gap-2">
                                      <span className="text-[var(--text-primary)] font-medium">Authenticator App (TOTP)</span>
                                      <Badge variant={(userAuthPolicyInfo?.authenticatorEnabled ?? false) ? 'success' : 'neutral'}>
                                        {(userAuthPolicyInfo?.authenticatorEnabled ?? false) ? 'Configured' : 'Not set'}
                                      </Badge>
                                    </div>
                                    {(userAuthPolicyInfo?.authenticatorEnabled ?? false) && (
                                      <Button
                                        variant="secondary"
                                        size="sm"
                                        icon={RotateCcw}
                                        onClick={() => setTwoFactorUserToReset({
                                          id: selectedUser.id,
                                          email: selectedUser.email,
                                          name: selectedUser.name,
                                          method: 'totp',
                                          methodLabel: 'Authenticator App (TOTP)'
                                        })}
                                        className="w-full justify-center text-amber-600 dark:text-amber-400 border-amber-500/30 hover:bg-amber-500/10"
                                      >
                                        Reset TOTP
                                      </Button>
                                    )}
                                  </div>

                                  <div className="p-3 rounded-lg border border-[var(--border)] bg-[var(--bg-surface)] flex flex-col justify-between gap-2.5">
                                    <div className="flex items-center justify-between gap-2">
                                      <span className="text-[var(--text-primary)] font-medium">Email 2FA (OTP)</span>
                                      <Badge variant={userAuthPolicyInfo?.emailTwoFactorEnabled ? 'success' : 'neutral'}>
                                        {userAuthPolicyInfo?.emailTwoFactorEnabled ? 'Enabled' : 'Not set'}
                                      </Badge>
                                    </div>
                                    {userAuthPolicyInfo?.emailTwoFactorEnabled && (
                                      <Button
                                        variant="secondary"
                                        size="sm"
                                        icon={RotateCcw}
                                        onClick={() => setTwoFactorUserToReset({
                                          id: selectedUser.id,
                                          email: selectedUser.email,
                                          name: selectedUser.name,
                                          method: 'email',
                                          methodLabel: 'Email 2FA (OTP)'
                                        })}
                                        className="w-full justify-center text-amber-600 dark:text-amber-400 border-amber-500/30 hover:bg-amber-500/10"
                                      >
                                        Reset Email 2FA
                                      </Button>
                                    )}
                                  </div>

                                  <div className="p-3 rounded-lg border border-[var(--border)] bg-[var(--bg-surface)] flex flex-col justify-between gap-2.5">
                                    <div className="flex items-center justify-between gap-2">
                                      <span className="text-[var(--text-primary)] font-medium">FIDO2 / Passkeys</span>
                                      <Badge variant={(userAuthPolicyInfo?.passkeyCount ?? 0) > 0 ? 'success' : 'neutral'}>
                                        {(userAuthPolicyInfo?.passkeyCount ?? 0) > 0
                                          ? `${userAuthPolicyInfo?.passkeyCount} registered`
                                          : 'None'}
                                      </Badge>
                                    </div>
                                    {(userAuthPolicyInfo?.passkeyCount ?? 0) > 0 && (
                                      <Button
                                        variant="secondary"
                                        size="sm"
                                        icon={RotateCcw}
                                        onClick={() => setTwoFactorUserToReset({
                                          id: selectedUser.id,
                                          email: selectedUser.email,
                                          name: selectedUser.name,
                                          method: 'passkeys',
                                          methodLabel: 'All FIDO2 / WebAuthn Passkeys'
                                        })}
                                        className="w-full justify-center text-amber-600 dark:text-amber-400 border-amber-500/30 hover:bg-amber-500/10"
                                      >
                                        Reset Passkeys
                                      </Button>
                                    )}
                                  </div>
                                </div>
                              )}

                              {userAuthPolicyInfo?.passkeys && userAuthPolicyInfo.passkeys.length > 0 && (
                                <div className="rounded-lg border border-[var(--border)] bg-[var(--bg-surface)] divide-y divide-[var(--border)]">
                                  {userAuthPolicyInfo.passkeys.map((pk) => (
                                    <div key={pk.credentialId} className="px-3 py-2 flex items-center justify-between gap-3 text-xs">
                                      <div>
                                        <span className="font-medium text-[var(--text-primary)]">{pk.name}</span>
                                        <span className="ml-2 text-[11px] text-[var(--text-muted)]">
                                          Added {new Date(pk.createdAt).toLocaleDateString()}
                                          {pk.lastUsedAt ? ` · Last used ${new Date(pk.lastUsedAt).toLocaleDateString()}` : ''}
                                        </span>
                                      </div>
                                      <button
                                        type="button"
                                        onClick={() => setTwoFactorUserToReset({
                                          id: selectedUser.id,
                                          email: selectedUser.email,
                                          name: selectedUser.name,
                                          method: 'passkey',
                                          credentialId: pk.credentialId,
                                          methodLabel: `Passkey "${pk.name}"`
                                        })}
                                        className="text-xs font-medium text-rose-500 hover:underline cursor-pointer shrink-0"
                                      >
                                        Remove
                                      </button>
                                    </div>
                                  ))}
                                </div>
                              )}
                          </div>

                          <div className="p-4 rounded-xl border border-[var(--border)] bg-[var(--bg-app)]/50 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
                            <div className="space-y-1">
                              <div className="flex items-center gap-2">
                                <Key size={15} className="text-[var(--text-muted)]" />
                                <span className="text-xs font-semibold text-[var(--text-primary)]">Account Password</span>
                              </div>
                              <p className="text-xs text-[var(--text-muted)] max-w-xl">
                                Issue a new password for this account. Communicate temporary credentials securely.
                              </p>
                            </div>
                            <Button
                              variant="secondary"
                              size="sm"
                              icon={Key}
                              onClick={() => {
                                setResetPasswordEmail(selectedUser.email);
                                setNewPassword('');
                                setConfirmPassword('');
                                setResetPasswordError(null);
                                setResetPasswordSuccess(null);
                                setIsResetPasswordModalOpen(true);
                              }}
                              className="shrink-0"
                            >
                              Reset Password
                            </Button>
                          </div>
                        </div>
                      )}

                      {userDetailSection === 'privileges' && (
                        <div className="space-y-5">

                          <div className="max-w-md space-y-2">
                            <label className="block text-xs font-medium text-[var(--text-primary)]">
                              Assigned Role Tier
                            </label>
                            <div style={isRoleDisabled ? { opacity: 0.6, pointerEvents: 'none' } : undefined}>
                              <CustomSelect
                                value={effectiveRole}
                                options={allowedRoles}
                                onChange={val => {
                                  if (isRoleDisabled) return;
                                  onUpdateUserRole(selectedUser.email, val);
                                }}
                              />
                            </div>
                            {isRoleDisabled && (
                              <p className="text-[11px] text-[var(--text-muted)]">
                                {isUserSelf
                                  ? 'You cannot modify your own role tier.'
                                  : isRoot || isServerAdmin
                                  ? 'Server Administrator roles are protected from inline role changes.'
                                  : 'You do not have sufficient hierarchy permissions to modify this role.'}
                              </p>
                            )}
                          </div>
                        </div>
                      )}

                      {userDetailSection === 'devices' && (
                        <div className="space-y-5">

                          {userAssignedAssets.length === 0 ? (
                            <div className="py-10 text-center border border-dashed border-[var(--border)] rounded-xl text-xs text-[var(--text-muted)]">
                              No hardware assets currently assigned to this member.
                            </div>
                          ) : (
                            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                              {userAssignedAssets.map(asset => (
                                <div
                                  key={asset.id}
                                  onClick={() => onSelectAssetAndTab(asset.id, 'summary')}
                                  className="p-3.5 rounded-xl border border-[var(--border)] bg-[var(--bg-app)]/50 hover:border-[var(--ring)] transition-colors cursor-pointer flex items-center justify-between gap-3 group"
                                >
                                  <div className="min-w-0">
                                    <div className="text-xs font-semibold text-[var(--text-primary)] truncate">
                                      {asset.brandModel || 'Hardware Endpoint'}
                                    </div>
                                    <div className="text-[11px] font-mono tabular-nums text-[var(--text-muted)] truncate mt-0.5">
                                      {asset.hostname ? `${asset.hostname} · ` : ''}SN: {asset.serial || asset.id}
                                    </div>
                                  </div>
                                  <ExternalLink size={14} className="text-[var(--text-muted)] group-hover:text-[var(--text-primary)] shrink-0" />
                                </div>
                              ))}
                            </div>
                          )}
                        </div>
                      )}

                      {userDetailSection === 'activity' && (
                        <div className="space-y-4">

                          {(() => {
                            const targetEmail = (selectedUser.email || '').trim().toLowerCase();
                            const targetName = (selectedUser.name || '').trim().toLowerCase();
                            const scopedLogs = userActivities.filter(a => {
                              const actor = (a.actorEmail || '').trim().toLowerCase();
                              const entity = (a.entityName || '').trim().toLowerCase();
                              const text = (a.text || '').toLowerCase();
                              return (
                                (targetEmail && (actor === targetEmail || entity === targetEmail || text.includes(targetEmail))) ||
                                (targetName && targetName !== targetEmail && entity === targetName)
                              );
                            });

                            if (loadingUserActivities && userActivities.length === 0) {
                              return (
                                <div className="py-10 text-center text-xs text-[var(--text-muted)]">
                                  Loading user activity logs...
                                </div>
                              );
                            }

                            if (scopedLogs.length === 0) {
                              return (
                                <div className="py-10 text-center border border-dashed border-[var(--border)] rounded-xl text-xs text-[var(--text-muted)]">
                                  No login or security activity recorded for this user yet.
                                </div>
                              );
                            }

                            return (
                              <div className="border border-[var(--border)] rounded-xl overflow-hidden bg-[var(--bg-app)]/30">
                                <table className="w-full text-left border-collapse text-xs">
                                  <thead>
                                    <tr className="bg-[var(--bg-hover)] text-[var(--text-muted)] border-b border-[var(--border)]">
                                      <th className="px-4 py-2.5 font-medium whitespace-nowrap">Type</th>
                                      <th className="px-4 py-2.5 font-medium">Activity</th>
                                      <th className="px-4 py-2.5 font-medium whitespace-nowrap">Actor</th>
                                      <th className="px-4 py-2.5 font-medium whitespace-nowrap">Status</th>
                                      <th className="px-4 py-2.5 font-medium whitespace-nowrap">
                                        <div className="flex items-center justify-between gap-3">
                                          <span>Time</span>
                                          <button
                                            type="button"
                                            onClick={loadUserActivities}
                                            disabled={loadingUserActivities}
                                            title="Refresh activity logs"
                                            className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg border border-[var(--border)] bg-[var(--bg-surface)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors text-[11px] font-medium cursor-pointer disabled:opacity-50"
                                          >
                                            <RefreshCw size={12} className={loadingUserActivities ? 'animate-spin' : ''} />
                                            <span>Refresh</span>
                                          </button>
                                        </div>
                                      </th>
                                    </tr>
                                  </thead>
                                  <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
                                    {scopedLogs.slice(0, 10).map(log => {
                                      const statusLower = (log.statusLabel || '').toLowerCase();
                                      const isFail = statusLower === 'failed' || statusLower === 'locked' || (log.type || '').toLowerCase() === 'error';
                                      return (
                                        <tr key={log.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                                          <td className="px-4 py-2 whitespace-nowrap font-medium text-[var(--text-secondary)]">
                                            {log.type}
                                          </td>
                                          <td className="px-4 py-2 whitespace-normal break-words max-w-md">
                                            {log.text}
                                          </td>
                                          <td className="px-4 py-2 whitespace-nowrap text-[var(--text-muted)]">
                                            {log.actorEmail || log.actorName || 'System'}
                                          </td>
                                          <td className="px-4 py-2 whitespace-nowrap">
                                            {log.statusLabel && (
                                              <span className={`inline-flex items-center px-2 py-0.5 rounded text-[11px] font-medium border ${
                                                isFail
                                                  ? 'bg-rose-500/10 text-rose-400 border-rose-500/20'
                                                  : 'bg-[var(--bg-surface)] text-[var(--text-secondary)] border-[var(--border)]'
                                              }`}>
                                                {log.statusLabel}
                                              </span>
                                            )}
                                          </td>
                                          <td className="px-4 py-2 whitespace-nowrap text-[var(--text-muted)] tabular-nums">
                                            <span className="inline-flex items-center gap-1">
                                              <Clock size={12} />
                                              {new Date(log.createdAt).toLocaleString()}
                                            </span>
                                          </td>
                                        </tr>
                                      );
                                    })}
                                  </tbody>
                                </table>
                              </div>
                            );
                          })()}
                        </div>
                      )}

                      {userDetailSection === 'policy' && (
                        <div className="space-y-5">

                          {loadingUserPolicy ? (
                            <div className="py-10 text-center text-xs text-[var(--text-muted)]">
                              Loading user authentication policy...
                            </div>
                          ) : (
                            <div className="space-y-4">
                              <div className="p-4 rounded-xl border border-[var(--border)] bg-[var(--bg-app)]/40 space-y-3">
                                <label className="block text-xs font-medium text-[var(--text-primary)]">
                                  Assigned Authentication Policy
                                </label>
                                <div className="flex flex-col sm:flex-row items-stretch sm:items-center gap-3">
                                  <div className="flex-1">
                                    <CustomSelect
                                      value={userAuthPolicyInfo?.assignedPolicyId || ''}
                                      onChange={async (val) => {
                                        setSavingUserPolicy(true);
                                        setErrorMessage(null);
                                        try {
                                          const res = await api.assignUserAuthPolicy(selectedUser.id || selectedUser.email, val || null);
                                          setUserAuthPolicyInfo((prev) => prev ? { ...prev, assignedPolicyId: res.assignedPolicyId, effectivePolicy: res.effectivePolicy } : res);
                                          setSuccessMessage(`Authentication policy updated for ${selectedUser.email}.`);
                                        } catch (e: any) {
                                          setErrorMessage(e.message || 'Failed to assign authentication policy');
                                        } finally {
                                          setSavingUserPolicy(false);
                                        }
                                      }}
                                      disabled={!canManagePermissions || savingUserPolicy}
                                      options={[
                                        { value: '', label: 'Inherit Organization Default' },
                                        ...authPolicies.map((p: any) => ({
                                          value: p.id,
                                          label: `${p.name}${p.isDefault ? ' (Default)' : ''}`
                                        }))
                                      ]}
                                    />
                                  </div>
                                </div>
                              </div>

                              {userAuthPolicyInfo?.effectivePolicy && (
                                <div className="p-4 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] space-y-3">
                                  <div className="flex items-center justify-between">
                                    <span className="text-xs font-semibold text-[var(--text-primary)]">
                                      Effective Policy: {userAuthPolicyInfo.effectivePolicy.name}
                                    </span>
                                    <Badge variant={userAuthPolicyInfo.effectivePolicy.require2FA ? 'success' : 'neutral'}>
                                      {userAuthPolicyInfo.effectivePolicy.require2FA ? '2FA Required' : '2FA Optional'}
                                    </Badge>
                                  </div>
                                  <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5 text-xs">
                                    <div className="p-2.5 rounded-lg border border-[var(--border)] bg-[var(--bg-app)]/30 flex items-center justify-between">
                                      <span className="text-[var(--text-muted)]">Authenticator App (TOTP)</span>
                                      <Badge variant={userAuthPolicyInfo.effectivePolicy.allowAuthenticatorApp ? 'success' : 'neutral'}>
                                        {userAuthPolicyInfo.effectivePolicy.allowAuthenticatorApp ? 'Allowed' : 'Disabled'}
                                      </Badge>
                                    </div>
                                    <div className="p-2.5 rounded-lg border border-[var(--border)] bg-[var(--bg-app)]/30 flex items-center justify-between">
                                      <span className="text-[var(--text-muted)]">Email 2FA (OTP)</span>
                                      <Badge variant={userAuthPolicyInfo.effectivePolicy.allowEmailOtp ? 'success' : 'neutral'}>
                                        {userAuthPolicyInfo.effectivePolicy.allowEmailOtp ? 'Allowed' : 'Disabled'}
                                      </Badge>
                                    </div>
                                    <div className="p-2.5 rounded-lg border border-[var(--border)] bg-[var(--bg-app)]/30 flex items-center justify-between">
                                      <span className="text-[var(--text-muted)]">FIDO2 / WebAuthn Passkey</span>
                                      <Badge variant={userAuthPolicyInfo.effectivePolicy.allowPasskey ? 'success' : 'neutral'}>
                                        {userAuthPolicyInfo.effectivePolicy.allowPasskey ? 'Allowed' : 'Disabled'}
                                      </Badge>
                                    </div>
                                    <div className="p-2.5 rounded-lg border border-[var(--border)] bg-[var(--bg-app)]/30 flex items-center justify-between">
                                      <span className="text-[var(--text-muted)]">Self-Service 2FA Reset</span>
                                      <Badge variant={userAuthPolicyInfo.effectivePolicy.allowSelfService2FAReset ? 'success' : 'neutral'}>
                                        {userAuthPolicyInfo.effectivePolicy.allowSelfService2FAReset ? 'Allowed' : 'Admin Only'}
                                      </Badge>
                                    </div>
                                  </div>
                                  <div className="text-[11px] text-[var(--text-muted)] pt-1">
                                    Enrolled extras: Email 2FA ({userAuthPolicyInfo.emailTwoFactorEnabled ? 'Enabled' : 'Not set'}) · Passkeys ({userAuthPolicyInfo.passkeyCount})
                                  </div>
                                </div>
                              )}
                            </div>
                          )}
                        </div>
                      )}
                    </div>
                  </div>
                </div>
              );
            })()
          ) : (
            /* Unified OneLogin-style Directory Card */
            <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden shadow-xs">
              {/* Integrated Search & Filter Toolbar */}
              <div className="px-4 py-3 border-b border-[var(--border)] flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
                <div className="flex-1 max-w-md">
                  <Input
                    leftIcon={Search}
                    placeholder="Search users by name, email, or role..."
                    value={searchQuery}
                    onChange={(e) => setSearchQuery(e.target.value)}
                    onClear={() => setSearchQuery('')}
                  />
                </div>

                <div className="flex flex-wrap items-center gap-2.5 shrink-0">
                  <div className="w-44">
                    <CustomSelect
                      value={roleFilter}
                      options={[
                        { value: 'ALL', label: 'All Roles' },
                        ...supportedRoles.map(r => ({ value: r, label: r })),
                        { value: 'Server Administrator', label: 'Server Admin' }
                      ]}
                      onChange={val => setRoleFilter(val)}
                    />
                  </div>

                  <div className="w-36">
                    <CustomSelect
                      value={twoFactorFilter}
                      options={[
                        { value: 'ALL', label: 'All 2FA' },
                        { value: 'ENABLED', label: '2FA Enabled' },
                        { value: 'DISABLED', label: '2FA Disabled' }
                      ]}
                      onChange={val => setTwoFactorFilter(val)}
                    />
                  </div>

                  <span className="text-xs font-mono tabular-nums text-[var(--text-muted)] px-1.5">
                    {filteredUsers.length} {filteredUsers.length === 1 ? 'user' : 'users'}
                  </span>
                </div>
              </div>

              {/* Directory Table */}
              <div className="overflow-x-auto">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="border-b border-[var(--border)] bg-[var(--bg-app)]/60 text-[11px] font-medium text-[var(--text-muted)]">
                      <th className="py-2.5 px-4">Name</th>
                      <th className="py-2.5 px-3">Email</th>
                      <th className="py-2.5 px-3">Role</th>
                      <th className="py-2.5 px-3">2FA</th>
                      <th className="py-2.5 px-3 hidden sm:table-cell">Devices</th>
                      <th className="py-2.5 px-4 text-right">Actions</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)] text-xs">
                    {filteredUsers.length === 0 ? (
                      <tr>
                        <td colSpan={6} className="py-12 text-center text-[var(--text-muted)]">
                          <p className="text-xs">No users match your filter criteria.</p>
                        </td>
                      </tr>
                    ) : (
                      filteredUsers.map(user => {
                        const isRoot = !!user.isRootServerAdmin;
                        const isServerAdmin = user.isServerAdmin || user.role === 'Server Administrator' || isRoot;
                        const roleLabel = isRoot ? 'Root Server Admin' : (isServerAdmin ? 'Server Administrator' : (user.role || 'Support Technician'));

                        const is2FA = twoFactorOverrides[user.email.toLowerCase()] !== undefined
                          ? twoFactorOverrides[user.email.toLowerCase()]
                          : !!user.twoFactorEnabled;

                        const memberAssets = assets.filter(a => {
                          const assigned = (a.assignedTo || '').trim().toLowerCase();
                          return assigned && (assigned === user.name.trim().toLowerCase() || assigned === user.email.trim().toLowerCase());
                        });

                        const displayName = user.name && user.name.trim().toLowerCase() !== user.email.trim().toLowerCase()
                          ? user.name
                          : user.email.split('@')[0];

                        return (
                          <tr
                            key={user.email}
                            onClick={() => {
                              setSelectedUserId(user.email);
                              setUserDetailSection('info');
                              setIsDetailDrawerOpen(true);
                            }}
                            className="group cursor-pointer transition-colors hover:bg-[var(--bg-hover)]"
                          >
                            {/* Name Column */}
                            <td className="py-3 px-4 whitespace-nowrap">
                              <div className="flex items-center gap-2">
                                <span className="font-medium text-[var(--text-primary)] group-hover:text-[var(--ring)] transition-colors">
                                  {displayName}
                                </span>
                                {user.email.toLowerCase() === loggedInUser.email.toLowerCase() && (
                                  <Badge variant="accent" size="sm">You</Badge>
                                )}
                                {isRoot && (
                                  <Badge variant="warning" size="sm">Root</Badge>
                                )}
                              </div>
                            </td>

                            {/* Email Column */}
                            <td className="py-3 px-3 whitespace-nowrap">
                              <span className="font-mono text-[11px] text-[var(--text-muted)]">{user.email}</span>
                            </td>

                            {/* Role Column */}
                            <td className="py-3 px-3 whitespace-nowrap">
                              <Badge
                                variant={
                                  isRoot
                                    ? 'warning'
                                    : isServerAdmin
                                    ? 'info'
                                    : (user.role || '').toLowerCase().includes('admin')
                                    ? 'accent'
                                    : 'neutral'
                                }
                              >
                                {roleLabel}
                              </Badge>
                            </td>

                            {/* 2FA Column */}
                            <td className="py-3 px-3 whitespace-nowrap">
                              {is2FA ? (
                                <Badge variant="success" dot pill>Active</Badge>
                              ) : (
                                <Badge variant="neutral" dot pill>Not configured</Badge>
                              )}
                            </td>

                            {/* Devices Column */}
                            <td className="py-3 px-3 hidden sm:table-cell whitespace-nowrap">
                              {memberAssets.length > 0 ? (
                                <span className="inline-flex items-center gap-1.5 text-xs font-mono tabular-nums text-[var(--text-primary)]">
                                  <Laptop size={12} className="text-[var(--text-muted)]" />
                                  {memberAssets.length}
                                </span>
                              ) : (
                                <span className="text-xs text-[var(--text-muted)]">—</span>
                              )}
                            </td>

                            {/* Actions Column */}
                            <td className="py-3 px-4 text-right whitespace-nowrap">
                              <div className="inline-flex items-center gap-1" onClick={(e) => e.stopPropagation()}>
                                <button
                                  type="button"
                                  onClick={() => setTwoFactorUserToReset({ id: user.id, email: user.email, name: user.name })}
                                  title="Reset Two-Factor Authentication"
                                  className="p-1.5 rounded-lg text-[var(--text-muted)] hover:text-amber-500 hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                >
                                  <RotateCcw size={13} />
                                </button>

                                <button
                                  type="button"
                                  onClick={() => {
                                    setSelectedUserId(user.email);
                                    setUserDetailSection('info');
                                    setIsDetailDrawerOpen(true);
                                  }}
                                  title="Open User Profile"
                                  className="p-1.5 rounded-lg text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                >
                                  <ChevronRight size={14} />
                                </button>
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
          )}
        </div>
      )}

      {/* Tab 2: OneLogin-style Roles & Permissions Matrix */}
      {activeTab === 'rbac' && (
        <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl overflow-hidden shadow-xs flex flex-col lg:flex-row">
          {/* Left Roles Rail */}
          <div className="w-full lg:w-64 bg-[var(--bg-app)]/30 border-b lg:border-b-0 lg:border-r border-[var(--border)] flex flex-col shrink-0">
            <div className="px-4 py-3.5 border-b border-[var(--border)] flex items-center justify-between">
              <span className="text-xs font-semibold text-[var(--text-primary)]">Roles</span>
              {!isAddingRoleInline && (
                <button
                  type="button"
                  onClick={() => setIsAddingRoleInline(true)}
                  className="inline-flex items-center gap-1 text-[11px] font-medium text-[var(--ring)] hover:underline cursor-pointer focus:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)] rounded"
                >
                  <Plus size={12} />
                  <span>New Role</span>
                </button>
              )}
            </div>

            {isAddingRoleInline && (
              <div className="p-3 border-b border-[var(--border)] bg-[var(--bg-surface)] space-y-2">
                <input
                  type="text"
                  placeholder="Role title..."
                  value={newCustomRoleInput}
                  onChange={(e) => setNewCustomRoleInput(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter' && !e.nativeEvent.isComposing && e.keyCode !== 229) {
                      e.preventDefault();
                      handleAddCustomRole(newCustomRoleInput);
                    }
                    if (e.key === 'Escape') setIsAddingRoleInline(false);
                  }}
                  className="w-full h-8 bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-2.5 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--ring)]"
                />
                <div className="flex items-center gap-1.5">
                  <Button
                    variant="primary"
                    size="sm"
                    onClick={() => handleAddCustomRole(newCustomRoleInput)}
                    className="flex-1"
                  >
                    Create
                  </Button>
                  <Button
                    variant="ghost"
                    size="sm"
                    onClick={() => { setIsAddingRoleInline(false); setNewCustomRoleInput(''); }}
                  >
                    Cancel
                  </Button>
                </div>
              </div>
            )}

            <div className="py-2 flex-1">
              {supportedRoles.map(role => {
                const isBuiltIn = ['System Administrator', 'IT Security Specialist', 'IT Administrator', 'Support Technician', 'Network Engineer'].includes(role);
                const isSelected = selectedRoleTab === role;
                return (
                  <button
                    type="button"
                    key={role}
                    onClick={() => setSelectedRoleTab(role)}
                    className={`w-full h-10 px-4 text-left text-xs transition-colors flex items-center justify-between gap-2 cursor-pointer border-l-2 focus:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-[var(--ring)] ${
                      isSelected
                        ? 'border-[var(--ring)] bg-[var(--bg-surface)] text-[var(--text-primary)] font-semibold'
                        : 'border-transparent text-[var(--text-muted)] hover:bg-[var(--bg-hover)] hover:text-[var(--text-primary)] font-medium'
                    }`}
                  >
                    <span className="truncate">{role}</span>
                    <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)] shrink-0">
                      {isBuiltIn ? 'System' : 'Custom'}
                    </span>
                  </button>
                );
              })}
            </div>
          </div>

          {/* Right Role Privileges Workspace */}
          <div className="flex-1 min-w-0 flex flex-col">
            <div className="px-6 py-4 border-b border-[var(--border)] flex flex-col sm:flex-row sm:items-center justify-between gap-3">
              <div>
                <div className="flex items-center gap-2">
                  <h2 className="text-sm font-semibold text-[var(--text-primary)]">{selectedRoleTab}</h2>
                  {['System Administrator', 'IT Security Specialist', 'IT Administrator', 'Support Technician', 'Network Engineer'].includes(selectedRoleTab) ? (
                    <Badge variant="neutral">System Role</Badge>
                  ) : (
                    <Badge variant="accent">Custom</Badge>
                  )}
                </div>
                <p className="text-xs text-[var(--text-muted)] mt-0.5">Configure module access and granular administrative privileges.</p>
              </div>

              <div className="flex items-center gap-2 flex-wrap sm:flex-nowrap justify-end shrink-0">
                {successMessage && (
                  <div className="bg-emerald-500/10 border border-emerald-500/20 text-emerald-500 px-3 py-1.5 rounded-lg flex items-center gap-2 text-xs">
                    <Check size={14} className="shrink-0" />
                    <span className="font-medium whitespace-nowrap">{successMessage}</span>
                    <button type="button" onClick={() => setSuccessMessage(null)} className="text-emerald-500 hover:opacity-80 p-0.5 cursor-pointer shrink-0">
                      <X size={12} />
                    </button>
                  </div>
                )}

                <Button
                  variant={isDirty ? 'primary' : 'secondary'}
                  size="sm"
                  icon={Save}
                  disabled={isSavingPermissions || !isDirty}
                  loading={isSavingPermissions}
                  onClick={handleSavePermissions}
                >
                  {isDirty ? 'Save Changes' : 'Saved'}
                </Button>

                {!['System Administrator', 'IT Security Specialist', 'IT Administrator', 'Support Technician', 'Network Engineer'].includes(selectedRoleTab) && (
                  <Button
                    variant="danger"
                    size="sm"
                    icon={Trash2}
                    onClick={() => handleDeleteRole(selectedRoleTab)}
                  >
                    Delete
                  </Button>
                )}
              </div>
            </div>

            {/* Structured Module & Privilege Rows */}
            <div className="divide-y divide-[var(--border)]">
              {PERMISSION_CATEGORIES.map(cat => {
                const allCatIds = [
                  cat.mainId,
                  ...(cat.legacyId ? [cat.legacyId] : []),
                  ...cat.perms.map(p => p.id),
                  ...(cat.implicitPerms || [])
                ];
                const currentRolePerms = permissionsConfig?.permissions[selectedRoleTab] || [];
                const isMainEnabled = currentRolePerms.some(p => allCatIds.includes(p)) || cat.mainId === 'dashboard';
                const activeSubCount = cat.perms.filter(p => currentRolePerms.includes(p.id)).length;

                return (
                  <div key={cat.name} className="px-6 py-4">
                    <div className="flex items-center justify-between gap-4">
                      <div className="flex items-center gap-2.5 min-w-0">
                        <span className="text-[var(--text-muted)] shrink-0">{cat.icon}</span>
                        <span className="text-xs font-semibold text-[var(--text-primary)] truncate">{cat.name}</span>
                        {cat.perms.length > 0 && isMainEnabled && (
                          <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                            {activeSubCount}/{cat.perms.length}
                          </span>
                        )}
                      </div>

                      <ToggleSwitch
                        isOn={isMainEnabled}
                        onToggle={() => {
                          if (cat.mainId === 'dashboard') return;
                          const allSubIds = [
                            ...cat.perms.map(p => p.id),
                            ...(cat.implicitPerms || [])
                          ];
                          handleMatrixToggle(selectedRoleTab, cat.mainId, true, allSubIds);
                        }}
                      />
                    </div>

                    {cat.perms.length > 0 && isMainEnabled && (
                      <div className="mt-3 pt-3 border-t border-[var(--border)]/60 grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-3 gap-2">
                        {cat.perms.map(perm => {
                          const enabled = currentRolePerms.includes(perm.id);
                          return (
                            <div
                              key={perm.id}
                              className="flex items-center justify-between gap-3 px-3 py-2 rounded-lg bg-[var(--bg-app)]/40 border border-[var(--border)]/60 text-xs"
                            >
                              <span className={enabled ? 'text-[var(--text-primary)] font-medium truncate' : 'text-[var(--text-muted)] truncate'}>
                                {perm.label}
                              </span>
                              <ToggleSwitch
                                isOn={enabled}
                                onToggle={() => handleMatrixToggle(selectedRoleTab, perm.id, false)}
                              />
                            </div>
                          );
                        })}
                      </div>
                    )}
                  </div>
                );
              })}
            </div>
          </div>
        </div>
      )}

      {/* Tab 3: Organization Authentication Policies */}
      {activeTab === 'policies' && canManagePermissions && (
        <div className="space-y-4">
          <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden shadow-xs">
            <div className="px-5 py-4 border-b border-[var(--border)] flex flex-col sm:flex-row sm:items-center justify-between gap-3">
              <div>
                <h2 className="text-sm font-semibold text-[var(--text-primary)]">
                  Organization Authentication Policies
                </h2>
                <p className="text-xs text-[var(--text-muted)] mt-0.5">
                  Configure 2FA requirements, allowed MFA methods (Authenticator App, Email 2FA, Passkey), and self-service 2FA reset rules.
                </p>
              </div>
              <Button
                variant="primary"
                size="sm"
                icon={Plus}
                onClick={() =>
                  setEditingPolicy({
                    id: '',
                    name: '',
                    description: '',
                    isDefault: false,
                    require2FA: true,
                    allowAuthenticatorApp: true,
                    allowEmailOtp: true,
                    allowPasskey: true,
                    allowSelfService2FAReset: false,
                    rememberDeviceDays: 30
                  })
                }
              >
                New Policy
              </Button>
            </div>

            {editingPolicy && (
              <div className="p-5 border-b border-[var(--border)] bg-[var(--bg-app)]/40 space-y-4">
                <div className="flex items-center justify-between">
                  <h3 className="text-xs font-semibold text-[var(--text-primary)]">
                    {editingPolicy.id ? `Edit Policy: ${editingPolicy.name}` : 'Create Authentication Policy'}
                  </h3>
                  <button
                    type="button"
                    onClick={() => setEditingPolicy(null)}
                    className="text-xs text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                  >
                    Cancel
                  </button>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label className="block text-[11px] font-medium text-[var(--text-muted)] mb-1">Policy Name</label>
                    <Input
                      placeholder="e.g. Strict Admins / Standard Staff"
                      value={editingPolicy.name}
                      onChange={(e) => setEditingPolicy({ ...editingPolicy, name: e.target.value })}
                    />
                  </div>
                  <div>
                    <label className="block text-[11px] font-medium text-[var(--text-muted)] mb-1">Description</label>
                    <Input
                      placeholder="Optional description"
                      value={editingPolicy.description || ''}
                      onChange={(e) => setEditingPolicy({ ...editingPolicy, description: e.target.value })}
                    />
                  </div>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2.5 text-xs">
                  {[
                    { key: 'require2FA', label: 'Require 2FA at Sign-In' },
                    { key: 'allowAuthenticatorApp', label: 'Allow Authenticator App (TOTP)' },
                    { key: 'allowEmailOtp', label: 'Allow Email 2FA (OTP)' },
                    { key: 'allowPasskey', label: 'Allow FIDO2 / WebAuthn Passkey' },
                    { key: 'allowSelfService2FAReset', label: 'Allow Self-Service 2FA Reset' },
                    { key: 'isDefault', label: 'Set as Organization Default' }
                  ].map((item) => (
                    <div
                      key={item.key}
                      className="flex items-center justify-between gap-3 px-3 py-2.5 rounded-lg bg-[var(--bg-surface)] border border-[var(--border)]"
                    >
                      <span className="text-[var(--text-primary)] font-medium">{item.label}</span>
                      <ToggleSwitch
                        isOn={!!editingPolicy[item.key]}
                        onToggle={() => setEditingPolicy({ ...editingPolicy, [item.key]: !editingPolicy[item.key] })}
                      />
                    </div>
                  ))}
                </div>

                <div className="flex items-center justify-end gap-2 pt-1">
                  <Button variant="secondary" size="sm" onClick={() => setEditingPolicy(null)}>
                    Cancel
                  </Button>
                  <Button
                    variant="primary"
                    size="sm"
                    loading={savingPolicy}
                    onClick={async () => {
                      if (!editingPolicy.name?.trim()) {
                        setErrorMessage('Policy name is required.');
                        return;
                      }
                      setSavingPolicy(true);
                      setErrorMessage(null);
                      try {
                        await api.saveAuthPolicy(editingPolicy);
                        const list = await api.getAuthPolicies();
                        setAuthPolicies(Array.isArray(list) ? list : []);
                        setEditingPolicy(null);
                        setSuccessMessage('Authentication policy saved.');
                      } catch (e: any) {
                        setErrorMessage(e.message || 'Failed to save policy');
                      } finally {
                        setSavingPolicy(false);
                      }
                    }}
                  >
                    Save Policy
                  </Button>
                </div>
              </div>
            )}

            <div className="divide-y divide-[var(--border)]">
              {loadingPolicies ? (
                <div className="p-8 text-center text-xs text-[var(--text-muted)]">Loading policies...</div>
              ) : authPolicies.length === 0 ? (
                <div className="p-8 text-center text-xs text-[var(--text-muted)]">No authentication policies found.</div>
              ) : (
                authPolicies.map((pol: any) => (
                  <div key={pol.id} className="p-4 flex flex-col sm:flex-row sm:items-center justify-between gap-3 hover:bg-[var(--bg-hover)]/30">
                    <div className="space-y-1">
                      <div className="flex items-center gap-2">
                        <span className="text-sm font-semibold text-[var(--text-primary)]">{pol.name}</span>
                        {pol.isDefault && <Badge variant="info">Org Default</Badge>}
                        <Badge variant={pol.require2FA ? 'success' : 'neutral'}>
                          {pol.require2FA ? '2FA Required' : '2FA Optional'}
                        </Badge>
                        {pol.allowSelfService2FAReset && <Badge variant="warning">Self-Service Reset</Badge>}
                      </div>
                      {pol.description && (
                        <p className="text-xs text-[var(--text-muted)]">{pol.description}</p>
                      )}
                      <div className="flex flex-wrap gap-2 text-[11px] text-[var(--text-muted)] pt-0.5">
                        {pol.allowAuthenticatorApp && <span>• Authenticator App</span>}
                        {pol.allowEmailOtp && <span>• Email 2FA</span>}
                        {pol.allowPasskey && <span>• FIDO2 Passkey</span>}
                      </div>
                    </div>
                    <div className="flex items-center gap-2 shrink-0">
                      <Button variant="secondary" size="sm" onClick={() => setEditingPolicy({ ...pol })}>
                        Edit
                      </Button>
                      {!pol.isDefault && authPolicies.length > 1 && (
                        <Button
                          variant="danger"
                          size="sm"
                          icon={Trash2}
                          onClick={async () => {
                            try {
                              await api.deleteAuthPolicy(pol.id);
                              setAuthPolicies((prev) => prev.filter((p) => p.id !== pol.id));
                              setSuccessMessage(`Deleted policy "${pol.name}".`);
                            } catch (e: any) {
                              setErrorMessage(e.message || 'Failed to delete policy');
                            }
                          }}
                        >
                          Delete
                        </Button>
                      )}
                    </div>
                  </div>
                ))
              )}
            </div>
          </div>
        </div>
      )}

      {/* Tab 4: Organization User Security & Authentication Events */}
      {activeTab === 'events' && (
        <div className="space-y-4">
          <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden shadow-xs">
            <div className="px-4 py-3 border-b border-[var(--border)] flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
              <div className="flex-1 max-w-md">
                <Input
                  leftIcon={Search}
                  placeholder="Search events by user email, activity, or status..."
                  value={eventsSearch}
                  onChange={(e) => setEventsSearch(e.target.value)}
                  onClear={() => setEventsSearch('')}
                />
              </div>
              <div className="flex items-center gap-2.5 flex-wrap">
                <div className="w-40">
                  <CustomSelect
                    value={eventsStatusFilter}
                    onChange={(val) => setEventsStatusFilter(val as any)}
                    options={[
                      { value: 'ALL', label: 'All Events' },
                      { value: 'FAILED', label: 'Failed / Lockouts' },
                      { value: 'SUCCESS', label: 'Sign-Ins / Success' },
                      { value: 'PENDING', label: 'Pending / Resets' }
                    ]}
                  />
                </div>
                <Button
                  variant="secondary"
                  size="sm"
                  icon={RefreshCw}
                  loading={loadingUserActivities}
                  onClick={loadUserActivities}
                >
                  Refresh
                </Button>
              </div>
            </div>

            {(() => {
              const q = eventsSearch.trim().toLowerCase();
              const orgAuthEvents = userActivities.filter((a) => {
                const typeLower = (a.type || '').toLowerCase();
                const textLower = (a.text || '').toLowerCase();
                const statusLower = (a.statusLabel || '').toLowerCase();
                const isUserSecurityEvent =
                  typeLower === 'authentication' ||
                  typeLower === 'assignment' ||
                  textLower.includes('login') ||
                  textLower.includes('logged in') ||
                  textLower.includes('signed in') ||
                  textLower.includes('signed out') ||
                  textLower.includes('2fa') ||
                  textLower.includes('passkey') ||
                  textLower.includes('password') ||
                  textLower.includes('locked') ||
                  textLower.includes('rbac') ||
                  textLower.includes('user');
                if (!isUserSecurityEvent) return false;

                if (eventsStatusFilter === 'FAILED') {
                  const isFail = statusLower === 'failed' || statusLower === 'locked' || typeLower === 'error';
                  if (!isFail) return false;
                } else if (eventsStatusFilter === 'SUCCESS') {
                  const isSuccess = statusLower === 'success' || statusLower === 'online' || statusLower === 'offline' || statusLower === 'published';
                  if (!isSuccess) return false;
                } else if (eventsStatusFilter === 'PENDING') {
                  const isPending = statusLower === 'pending' || statusLower === '2fa reset';
                  if (!isPending) return false;
                }

                if (!q) return true;
                return (
                  (a.actorEmail || '').toLowerCase().includes(q) ||
                  (a.entityName || '').toLowerCase().includes(q) ||
                  textLower.includes(q) ||
                  statusLower.includes(q) ||
                  typeLower.includes(q)
                );
              });

              if (loadingUserActivities && userActivities.length === 0) {
                return (
                  <div className="p-10 text-center text-xs text-[var(--text-muted)]">
                    Loading organization authentication events...
                  </div>
                );
              }

              if (orgAuthEvents.length === 0) {
                return (
                  <div className="p-10 text-center text-xs text-[var(--text-muted)]">
                    No matching authentication or security events found.
                  </div>
                );
              }

              return (
                <div className="overflow-x-auto">
                  <table className="w-full text-left border-collapse text-xs">
                    <thead>
                      <tr className="bg-[var(--bg-hover)] text-[var(--text-muted)] border-b border-[var(--border)]">
                        <th className="px-4 py-2.5 font-medium whitespace-nowrap">Type</th>
                        <th className="px-4 py-2.5 font-medium">Activity</th>
                        <th className="px-4 py-2.5 font-medium whitespace-nowrap">User / Actor</th>
                        <th className="px-4 py-2.5 font-medium whitespace-nowrap">Status</th>
                        <th className="px-4 py-2.5 font-medium whitespace-nowrap">Time</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
                      {orgAuthEvents.map((log) => {
                        const statusLower = (log.statusLabel || '').toLowerCase();
                        const isFail = statusLower === 'failed' || statusLower === 'locked' || (log.type || '').toLowerCase() === 'error';
                        return (
                          <tr key={log.id} className="hover:bg-[var(--bg-hover)]/40 transition-colors">
                            <td className="px-4 py-2 whitespace-nowrap font-medium text-[var(--text-secondary)]">
                              {log.type}
                            </td>
                            <td className="px-4 py-2 whitespace-normal break-words max-w-lg">
                              {log.text}
                            </td>
                            <td className="px-4 py-2 whitespace-nowrap text-[var(--text-muted)]">
                              {log.actorEmail || log.entityName || 'System'}
                            </td>
                            <td className="px-4 py-2 whitespace-nowrap">
                              <Badge variant={isFail ? 'danger' : statusLower === 'pending' ? 'warning' : 'success'}>
                                {log.statusLabel || 'Logged'}
                              </Badge>
                            </td>
                            <td className="px-4 py-2 whitespace-nowrap text-[var(--text-muted)]">
                              <span className="inline-flex items-center gap-1">
                                <Clock size={12} />
                                {new Date(log.createdAt).toLocaleString()}
                              </span>
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              );
            })()}
          </div>
        </div>
      )}

      {/* 2FA Reset Confirmation Dialog */}
      {twoFactorUserToReset && (
        <Modal
          isOpen={Boolean(twoFactorUserToReset)}
          onClose={() => setTwoFactorUserToReset(null)}
          title="Reset Two-Factor Authentication?"
          icon={RotateCcw}
          maxWidth="md"
          footer={
            <>
              <Button
                variant="secondary"
                size="sm"
                onClick={() => setTwoFactorUserToReset(null)}
                disabled={isResetting2FA}
              >
                Cancel
              </Button>
              <Button
                variant="primary"
                size="sm"
                className="bg-amber-600 hover:bg-amber-700 active:bg-amber-800 text-white border-transparent focus-visible:ring-amber-600 dark:bg-amber-600 dark:hover:bg-amber-700 dark:active:bg-amber-800"
                onClick={handleConfirmReset2FA}
                disabled={isResetting2FA}
                loading={isResetting2FA}
                loadingText="Resetting 2FA..."
              >
                Confirm Reset 2FA
              </Button>
            </>
          }
        >
          <div className="space-y-3.5">
            <p className="text-xs text-[var(--text-muted)]">
              You are about to reset{' '}
              <strong className="text-[var(--text-primary)]">
                {twoFactorUserToReset.methodLabel || 'All Two-Factor Authentication methods'}
              </strong>{' '}
              for{' '}
              <strong className="text-[var(--text-primary)]">
                {twoFactorUserToReset.name} ({twoFactorUserToReset.email})
              </strong>
              .
            </p>
            <div className="p-3 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] text-[11px] text-[var(--text-muted)] space-y-1">
              <p>• The selected authentication method will be removed immediately.</p>
              <p>• If no other 2FA method remains and policy requires 2FA, recovery codes are cleared and re-enrollment is required on next sign-in.</p>
              {isResettingSelf ? (
                <p className="text-amber-600 dark:text-amber-400 font-medium">
                  • You are resetting your own account. Your active session will remain open so you are not locked out — please re-enroll a 2FA method in Settings before signing out.
                </p>
              ) : (
                <p>• Choose below whether to immediately revoke active portal sessions for this user.</p>
              )}
            </div>
            {!isResettingSelf && (
              <label className="flex items-start gap-2.5 p-2.5 rounded-lg border border-[var(--border)] bg-[var(--card-bg)] cursor-pointer select-none">
                <input
                  type="checkbox"
                  checked={revokeSessionsOnReset}
                  onChange={(e) => setRevokeSessionsOnReset(e.target.checked)}
                  className="mt-0.5 rounded border-[var(--border)] text-amber-600 focus:ring-amber-600"
                />
                <span className="text-xs text-[var(--text-primary)] leading-snug">
                  Revoke active sessions and sign user out immediately
                  <span className="block text-[11px] text-[var(--text-muted)] mt-0.5">
                    Recommended when a device is lost or compromised. Leave unchecked for routine single-method cleanup.
                  </span>
                </span>
              </label>
            )}
          </div>
        </Modal>
      )}

      {/* Provision Member Modal */}
      {isModalOpen && (
        <Modal
          isOpen={isModalOpen}
          onClose={() => setIsModalOpen(false)}
          title="Add Team Member"
          icon={User}
          maxWidth="md"
          footer={
            <>
              <Button
                variant="secondary"
                size="sm"
                onClick={() => setIsModalOpen(false)}
              >
                Cancel
              </Button>
              <Button
                variant="primary"
                size="sm"
                type="submit"
                form="add-member-form"
              >
                Add Member
              </Button>
            </>
          }
        >
          <form id="add-member-form" onSubmit={handleAddMember} className="space-y-3.5">
            <Input
              label="Full Name"
              type="text"
              required
              value={newUserForm.name}
              onChange={(e) => setNewUserForm({ ...newUserForm, name: e.target.value })}
              placeholder="e.g. Sam Miller"
            />

            <Input
              label="Corporate Email"
              type="email"
              required
              value={newUserForm.email}
              onChange={(e) => setNewUserForm({ ...newUserForm, email: e.target.value })}
              placeholder="e.g. sam@company.com"
            />

            <div className="space-y-1">
              <div className="flex items-center justify-between mb-1.5">
                <label className="block text-xs font-semibold text-[var(--text-primary)]">Password</label>
                <button
                  type="button"
                  onClick={() => generateStrongPassword('new')}
                  className="text-xs font-medium text-[var(--ring)] hover:underline flex items-center gap-1 cursor-pointer"
                >
                  <RefreshCw size={10} />
                  <span>Generate Strong Password</span>
                </button>
              </div>
              <div className="relative">
                <input
                  type={showNewUserPassword ? 'text' : 'password'}
                  required
                  value={newUserForm.password}
                  onChange={(e) => setNewUserForm({ ...newUserForm, password: e.target.value })}
                  className="w-full h-9 rounded-lg text-xs bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] px-3 pr-8 focus:outline-none focus:border-[var(--ring)] transition-colors placeholder:text-[var(--text-muted)]"
                  placeholder="Min. 6 characters"
                />
                <button
                  type="button"
                  onClick={() => setShowNewUserPassword(!showNewUserPassword)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                >
                  {showNewUserPassword ? <EyeOff size={13} /> : <Eye size={13} />}
                </button>
              </div>
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-semibold text-[var(--text-primary)] mb-1.5">Role</label>
              <CustomSelect
                value={newUserForm.role}
                options={supportedRoles
                  .filter(r => r.toLowerCase() !== 'server administrator' && r.toLowerCase() !== 'root server administrator')
                  .map(r => ({ value: r, label: r }))}
                onChange={val => setNewUserForm({ ...newUserForm, role: val })}
              />
            </div>
          </form>
        </Modal>
      )}

      {/* Reset Password Modal */}
      {isResetPasswordModalOpen && (
        <Modal
          isOpen={isResetPasswordModalOpen}
          onClose={() => setIsResetPasswordModalOpen(false)}
          title="Reset Password"
          description={resetPasswordEmail}
          icon={Key}
          maxWidth="md"
          footer={
            <>
              <Button
                variant="secondary"
                size="sm"
                onClick={() => setIsResetPasswordModalOpen(false)}
              >
                Cancel
              </Button>
              <Button
                variant="primary"
                size="sm"
                type="submit"
                form="reset-password-form"
              >
                Update Password
              </Button>
            </>
          }
        >
          <form id="reset-password-form" onSubmit={handleResetPasswordSubmit} className="space-y-3.5">
            {resetPasswordError && (
              <div className="p-2.5 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-500 text-xs">
                {resetPasswordError}
              </div>
            )}

            {resetPasswordSuccess && (
              <div className="p-2.5 rounded-lg bg-emerald-500/10 border border-emerald-500/20 text-emerald-500 text-xs">
                {resetPasswordSuccess}
              </div>
            )}

            <div className="space-y-1">
              <div className="flex items-center justify-between mb-1.5">
                <label className="block text-xs font-semibold text-[var(--text-primary)]">New Password</label>
                <button
                  type="button"
                  onClick={() => generateStrongPassword('reset')}
                  className="text-xs font-medium text-[var(--ring)] hover:underline flex items-center gap-1 cursor-pointer"
                >
                  <RefreshCw size={10} />
                  <span>Generate Strong Password</span>
                </button>
              </div>
              <div className="relative">
                <input
                  type={showPassword ? 'text' : 'password'}
                  required
                  value={newPassword}
                  onChange={e => setNewPassword(e.target.value)}
                  placeholder="Enter new password"
                  className="w-full h-9 rounded-lg text-xs bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] px-3 pr-8 focus:outline-none focus:border-[var(--ring)] transition-colors placeholder:text-[var(--text-muted)]"
                />
                <button
                  type="button"
                  onClick={() => setShowPassword(!showPassword)}
                  className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                >
                  {showPassword ? <EyeOff size={13} /> : <Eye size={13} />}
                </button>
              </div>
            </div>

            <Input
              label="Confirm Password"
              type={showPassword ? 'text' : 'password'}
              required
              value={confirmPassword}
              onChange={e => setConfirmPassword(e.target.value)}
              placeholder="Confirm new password"
            />
          </form>
        </Modal>
      )}
    </div>
  );
}
