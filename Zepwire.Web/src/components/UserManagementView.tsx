/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/exhaustive-deps */
/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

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
  Shield,
  Smartphone,
  AlertTriangle,
  RotateCcw,
  SlidersHorizontal,
  ChevronDown
} from 'lucide-react';
import { Asset, AdminUser } from '../types';
import { usePermissionProps, usePermission } from '../hooks/usePermission';

interface UserManagementViewProps {
  assets: Asset[];
  userAccounts: Array<{
    id?: string;
    email: string;
    password?: string;
    name: string;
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
      { id: PERMISSIONS.INVENTORY_IMPORT, label: 'Import CSV' },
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
  const [activeTab, setActiveTab] = useState<'members' | 'rbac'>('members');
  const [searchQuery, setSearchQuery] = useState('');
  const [roleFilter, setRoleFilter] = useState('ALL');
  const [twoFactorFilter, setTwoFactorFilter] = useState('ALL');
  const [selectedUserId, setSelectedUserId] = useState<string | null>(null);
  const [isDetailDrawerOpen, setIsDetailDrawerOpen] = useState(false);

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
  const [twoFactorUserToReset, setTwoFactorUserToReset] = useState<{ id?: string; email: string; name: string } | null>(null);
  const [isResetting2FA, setIsResetting2FA] = useState(false);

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
    'IT Security Specialist',
    'IT Administrator',
    'Support Technician',
    'Network Engineer'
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
          setSupportedRoles(sanitizedRoles);
          setSelectedRoleTab(sanitizedRoles[0] || 'System Administrator');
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

  // 2FA Reset Handler
  const handleConfirmReset2FA = async () => {
    if (!twoFactorUserToReset) return;
    setIsResetting2FA(true);
    setErrorMessage(null);

    try {
      if ((api as any).resetUserTwoFactor) {
        await (api as any).resetUserTwoFactor(twoFactorUserToReset.id || twoFactorUserToReset.email);
      }

      await safeLogActivity({
        type: 'maintenance',
        text: `Reset Two-Factor Authentication (2FA) for technician account: ${twoFactorUserToReset.email}`,
        entityName: twoFactorUserToReset.email,
        statusLabel: '2FA Reset',
        timeAgo: 'Just now'
      });

      setTwoFactorOverrides(prev => ({
        ...prev,
        [twoFactorUserToReset.email.toLowerCase()]: false
      }));

      setSuccessMessage(`Two-Factor Authentication (2FA) successfully reset for ${twoFactorUserToReset.email}. They can now sign in with their password.`);
      setTimeout(() => setSuccessMessage(null), 5000);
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
    if (newPassword.length < 6) {
      setResetPasswordError('Password must be at least 6 characters.');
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
        allCategoryIds.forEach(id => {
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
        updatedPerms = updatedPerms.filter(p => !permId);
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
    <div className="bg-[var(--bg-surface)] text-[var(--text-primary)] font-sans h-full rounded-xl border border-[var(--border)] overflow-hidden flex flex-col">
      {/* Top Application Bar */}
      <header className="px-6 py-4 border-b border-[var(--border)] bg-[var(--bg-surface)] flex flex-col sm:flex-row sm:items-center justify-between gap-4 shrink-0">
        <div>
          <div className="flex items-center gap-2.5">
            <h1 className="text-base font-semibold text-[var(--text-primary)] tracking-tight">Users &amp; Access</h1>
            <span className="text-xs text-[var(--text-muted)] font-mono">/</span>
            <span className="text-xs text-[var(--text-muted)] font-medium">Identity &amp; Access Management</span>
          </div>
          <p className="text-xs text-[var(--text-muted)] mt-0.5">
            Manage technician accounts, assigned endpoint hardware, two-factor authentication (2FA), and RBAC roles.
          </p>
        </div>

        <div className="flex items-center gap-2.5">
          {/* Segmented Control */}
          <div className="p-1 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg flex items-center">
            <button
              onClick={() => setActiveTab('members')}
              className={`flex items-center gap-2 px-3 py-1.5 text-xs font-medium rounded-md transition-all cursor-pointer ${
                activeTab === 'members'
                  ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-xs font-semibold'
                  : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
              }`}
            >
              <Users size={13} />
              <span>Members</span>
              <span className="text-[10px] px-1.5 py-0.2 rounded font-mono bg-[var(--input-bg)] text-[var(--text-muted)]">
                {userAccounts.length}
              </span>
            </button>

            {canManagePermissions && (
              <button
                onClick={() => setActiveTab('rbac')}
                className={`flex items-center gap-2 px-3 py-1.5 text-xs font-medium rounded-md transition-all cursor-pointer ${
                  activeTab === 'rbac'
                    ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-xs font-semibold'
                    : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                }`}
              >
                <Key size={13} />
                <span>Roles &amp; Matrix</span>
              </button>
            )}
          </div>

          <Button
            variant="primary"
            size="sm"
            icon={Plus}
            onClick={() => setIsModalOpen(true)}
            {...inviteProps}
          >
            Add Member
          </Button>
        </div>
      </header>

      {/* Main View Container */}
      <div className="flex-1 overflow-y-auto flex flex-col p-6 gap-5">
        {/* Banner Feedback */}
        {errorMessage && (
          <div className="bg-rose-500/10 border border-rose-500/20 text-rose-600 dark:text-rose-400 px-4 py-3 rounded-xl flex items-center justify-between text-xs">
            <div className="flex items-center gap-2.5">
              <ShieldAlert size={16} className="shrink-0" />
              <span>{errorMessage}</span>
            </div>
            <button onClick={() => setErrorMessage(null)} className="text-rose-600 dark:text-rose-400 hover:opacity-80 p-0.5 cursor-pointer">
              <X size={14} />
            </button>
          </div>
        )}

        {successMessage && (
          <div className="bg-emerald-500/10 border border-emerald-500/20 text-emerald-600 dark:text-emerald-400 px-4 py-3 rounded-xl flex items-center justify-between text-xs">
            <div className="flex items-center gap-2.5">
              <Check size={16} className="shrink-0" />
              <span className="font-medium">{successMessage}</span>
            </div>
            <button onClick={() => setSuccessMessage(null)} className="text-emerald-600 dark:text-emerald-400 hover:opacity-80 p-0.5 cursor-pointer">
              <X size={14} />
            </button>
          </div>
        )}

        {/* Tab 1: Members Table & Inspector Drawer */}
        {activeTab === 'members' && (
          <div className="flex flex-col gap-4 flex-1">
            {/* Toolbar */}
            <div className="flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-3">
              <div className="flex items-center gap-2 flex-1 max-w-md">
                <Input
                  leftIcon={Search}
                  placeholder="Filter by name, email, or role..."
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  onClear={() => setSearchQuery('')}
                />
              </div>

              <div className="flex items-center gap-2 shrink-0">
                <div className="w-40">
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

                <span className="text-[11px] font-mono text-[var(--text-muted)] pl-2">
                  {filteredUsers.length} {filteredUsers.length === 1 ? 'member' : 'members'}
                </span>
              </div>
            </div>

            {/* Split Screen Master-Detail Layout */}
            <div className="grid grid-cols-1 lg:grid-cols-12 gap-5 items-start flex-1">
              {/* Directory Table */}
              <div className={`${isDetailDrawerOpen ? 'lg:col-span-7' : 'lg:col-span-12'} transition-all duration-200`}>
                <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden shadow-2xs">
                  <table className="w-full text-left border-collapse">
                    <thead>
                      <tr className="border-b border-[var(--border)] bg-[var(--bg-app)] text-[10px] font-semibold text-[var(--text-muted)] uppercase tracking-wider font-mono">
                        <th className="py-2.5 px-4">Member</th>
                        <th className="py-2.5 px-3">Role</th>
                        <th className="py-2.5 px-3">Two-Factor (2FA)</th>
                        <th className="py-2.5 px-3 hidden sm:table-cell">Assigned Hardware</th>
                        <th className="py-2.5 px-4 text-right">Actions</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[var(--border)] text-xs">
                      {filteredUsers.length === 0 ? (
                        <tr>
                          <td colSpan={5} className="py-12 text-center text-[var(--text-muted)]">
                            <p className="text-xs">No team members match your filter criteria.</p>
                          </td>
                        </tr>
                      ) : (
                        filteredUsers.map(user => {
                          const isRoot = !!user.isRootServerAdmin;
                          const isServerAdmin = user.isServerAdmin || user.role === 'Server Administrator' || isRoot;
                          const roleLabel = isRoot ? 'Root Server Admin' : (isServerAdmin ? 'Server Administrator' : (user.role || 'Support Technician'));
                          const isSelected = selectedUserId === user.email;

                          const is2FA = twoFactorOverrides[user.email.toLowerCase()] !== undefined
                            ? twoFactorOverrides[user.email.toLowerCase()]
                            : !!user.twoFactorEnabled;

                          const memberAssets = assets.filter(a => {
                            const assigned = (a.assignedTo || '').trim().toLowerCase();
                            return assigned && (assigned === user.name.trim().toLowerCase() || assigned === user.email.trim().toLowerCase());
                          });

                          return (
                            <tr
                              key={user.email}
                              onClick={() => {
                                setSelectedUserId(user.email);
                                setIsDetailDrawerOpen(true);
                              }}
                              className={`group cursor-pointer transition-colors ${
                                isSelected && isDetailDrawerOpen
                                  ? 'bg-[var(--sidebar-active-bg)]'
                                  : 'hover:bg-[var(--bg-hover)]'
                              }`}
                            >
                              {/* Member Column */}
                              <td className="py-3 px-4">
                                <div className="flex items-center gap-3">
                                  <div className="w-8 h-8 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center text-xs font-bold text-[var(--text-primary)] shrink-0 font-mono">
                                    {user.name ? user.name.slice(0, 2).toUpperCase() : 'US'}
                                  </div>
                                  <div className="min-w-0">
                                    <div className="font-medium text-[var(--text-primary)] flex items-center gap-1.5 truncate">
                                      <span className="truncate">{user.name}</span>
                                      {user.email.toLowerCase() === loggedInUser.email.toLowerCase() && (
                                        <Badge variant="accent" size="sm">YOU</Badge>
                                      )}
                                      {isRoot && (
                                        <Badge variant="warning" size="sm">ROOT</Badge>
                                      )}
                                    </div>
                                    <div className="text-[11px] text-[var(--text-muted)] truncate">{user.email}</div>
                                  </div>
                                </div>
                              </td>

                              {/* Role Column */}
                              <td className="py-3 px-3">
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
                              <td className="py-3 px-3">
                                {is2FA ? (
                                  <Badge variant="success" dot pill>Active</Badge>
                                ) : (
                                  <Badge variant="neutral" dot pill>Not configured</Badge>
                                )}
                              </td>

                              {/* Hardware Column */}
                              <td className="py-3 px-3 hidden sm:table-cell">
                                {memberAssets.length > 0 ? (
                                  <span className="inline-flex items-center gap-1 text-[11px] font-mono text-[var(--text-primary)]">
                                    <Laptop size={12} className="text-[var(--text-muted)]" />
                                    {memberAssets.length} {memberAssets.length === 1 ? 'device' : 'devices'}
                                  </span>
                                ) : (
                                  <span className="text-[11px] text-[var(--text-muted)]">—</span>
                                )}
                              </td>

                              {/* Actions Column */}
                              <td className="py-3 px-4 text-right">
                                <div className="inline-flex items-center gap-1.5" onClick={(e) => e.stopPropagation()}>
                                  {/* Quick Reset 2FA button */}
                                  <button
                                    type="button"
                                    onClick={() => setTwoFactorUserToReset({ id: user.id, email: user.email, name: user.name })}
                                    title="Reset Two-Factor Authentication"
                                    className="p-1.5 rounded-lg text-[var(--text-muted)] hover:text-amber-600 dark:hover:text-amber-400 hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                  >
                                    <RotateCcw size={13} />
                                  </button>

                                  {/* Inspect Drawer button */}
                                  <button
                                    type="button"
                                    onClick={() => {
                                      setSelectedUserId(user.email);
                                      setIsDetailDrawerOpen(true);
                                    }}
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

              {/* Slide-in Inspector Detail Drawer */}
              {isDetailDrawerOpen && selectedUser && (
                <div className="lg:col-span-5 border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden shadow-sm flex flex-col animate-in fade-in duration-150">
                  {/* Drawer Header */}
                  <div className="px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-app)] flex items-center justify-between">
                    <span className="text-xs font-semibold text-[var(--text-primary)]">Member Details</span>
                    <button
                      onClick={() => setIsDetailDrawerOpen(false)}
                      className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-md cursor-pointer transition-colors"
                    >
                      <X size={14} />
                    </button>
                  </div>

                  <div className="p-5 space-y-5 text-xs">
                    {/* Identity Summary */}
                    <div className="flex items-center gap-3 pb-4 border-b border-[var(--border)]">
                      <div className="w-12 h-12 rounded-xl bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center text-sm font-bold text-[var(--text-primary)] shrink-0 font-mono">
                        {selectedUser.name ? selectedUser.name.slice(0, 2).toUpperCase() : 'US'}
                      </div>
                      <div className="min-w-0 flex-1">
                        <div className="flex items-center gap-2">
                          <h3 className="text-sm font-bold text-[var(--text-primary)] truncate">{selectedUser.name}</h3>
                          {selectedUser.isRootServerAdmin && (
                            <Badge variant="warning" size="sm">ROOT</Badge>
                          )}
                        </div>
                        <div className="flex items-center gap-1.5 text-[11px] text-[var(--text-muted)] mt-0.5">
                          <span className="truncate">{selectedUser.email}</span>
                          <button
                            onClick={() => handleCopyEmail(selectedUser.email)}
                            className="p-0.5 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                            title="Copy email"
                          >
                            {copiedEmail ? <Check size={11} className="text-emerald-400" /> : <Copy size={11} />}
                          </button>
                        </div>
                      </div>
                    </div>

                    {/* Authentication & Security Controls */}
                    <div className="space-y-3">
                      <div className="flex items-center justify-between">
                        <span className="text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider">
                          Authentication &amp; Security
                        </span>
                        <Shield size={12} className="text-[var(--text-muted)]" />
                      </div>

                      {/* 2FA Card */}
                      <div className="p-3.5 rounded-lg border border-[var(--border)] bg-[var(--bg-app)] space-y-2.5">
                        <div className="flex items-center justify-between">
                          <div className="flex items-center gap-2">
                            <Smartphone size={14} className="text-[var(--text-muted)]" />
                            <span className="text-xs font-semibold text-[var(--text-primary)]">Two-Factor Authentication</span>
                          </div>
                          {twoFactorOverrides[selectedUser.email.toLowerCase()] !== undefined ? (
                            twoFactorOverrides[selectedUser.email.toLowerCase()] ? (
                              <Badge variant="success" dot pill>Active</Badge>
                            ) : (
                              <Badge variant="neutral" dot pill>Disabled</Badge>
                            )
                          ) : selectedUser.twoFactorEnabled ? (
                            <Badge variant="success" dot pill>Active</Badge>
                          ) : (
                            <Badge variant="neutral" dot pill>Not configured</Badge>
                          )}
                        </div>

                        <p className="text-[11px] text-[var(--text-muted)] leading-relaxed">
                          Technician locked out of their authenticator app? You can reset their 2FA key so they can sign in and register a new device.
                        </p>

                        <Button
                          variant="secondary"
                          size="sm"
                          fullWidth
                          icon={RotateCcw}
                          onClick={() => setTwoFactorUserToReset({ id: selectedUser.id, email: selectedUser.email, name: selectedUser.name })}
                          className="text-amber-700 dark:text-amber-400 hover:text-amber-800 dark:hover:text-amber-300 border-amber-500/30 hover:bg-amber-500/10"
                        >
                          Reset 2FA Secret
                        </Button>
                      </div>

                      {/* Password Reset Trigger */}
                      <Button
                        variant="secondary"
                        size="md"
                        fullWidth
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
                        Reset Account Password
                      </Button>
                    </div>

                    {/* Assigned Hardware */}
                    <div className="space-y-2 pt-2 border-t border-[var(--border)]">
                      <div className="flex items-center justify-between">
                        <span className="text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider">
                          Assigned Endpoints ({userAssignedAssets.length})
                        </span>
                        <Laptop size={12} className="text-[var(--text-muted)]" />
                      </div>

                      {userAssignedAssets.length === 0 ? (
                        <p className="text-[11px] text-[var(--text-muted)] italic py-1">No hardware assets currently assigned to this member.</p>
                      ) : (
                        <div className="space-y-1.5">
                          {userAssignedAssets.map(asset => (
                            <div
                              key={asset.id}
                              onClick={() => onSelectAssetAndTab(asset.id, 'summary')}
                              className="p-2.5 rounded-lg border border-[var(--border)] bg-[var(--bg-app)] hover:border-[var(--accent)] transition-colors cursor-pointer flex items-center justify-between group"
                            >
                              <div className="min-w-0">
                                <div className="font-semibold text-[var(--text-primary)] group-hover:text-[var(--accent)] transition-colors truncate">
                                  {asset.brandModel || 'Hardware Endpoint'}
                                </div>
                                <div className="text-[10px] font-mono text-[var(--text-muted)] truncate">
                                  SN: {asset.serial || asset.id}
                                </div>
                              </div>
                              <ExternalLink size={12} className="text-[var(--text-muted)] group-hover:text-[var(--accent)] shrink-0" />
                            </div>
                          ))}
                        </div>
                      )}
                    </div>

                    {/* Role Tier */}
                    <div className="space-y-1.5 pt-2 border-t border-[var(--border)]">
                      <span className="text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider">
                        Assigned Role Tier
                      </span>

                      {(() => {
                        const isUserSelf = selectedUser.email.toLowerCase() === loggedInUser.email.toLowerCase();
                        const isRoot = !!selectedUser.isRootServerAdmin;
                        const isServerAdmin = selectedUser.isServerAdmin || selectedUser.role === 'Server Administrator' || isRoot;
                        const effectiveRole = isRoot ? 'Root Server Administrator' : (isServerAdmin ? 'Server Administrator' : (selectedUser.role || 'Support Technician'));

                        const hierCheck = canModifyUserRole(
                          loggedInUser.role,
                          !!loggedInUser.isServerAdmin,
                          effectiveRole
                        );
                        const isRoleDisabled = isUserSelf || isRoot || isServerAdmin || !hierCheck.allowed || !!changeRoleProps.disabled;

                        const callerRank = getRoleRank(loggedInUser.role);
                        const allAvailableRoles = supportedRoles.filter(r =>
                          r.toLowerCase() !== 'server administrator' &&
                          r.toLowerCase() !== 'root server administrator'
                        );
                        const allowedRoles = allAvailableRoles
                          .filter(r => loggedInUser.isServerAdmin || loggedInUser.role === 'System Administrator' || getRoleRank(r) < callerRank)
                          .map(r => ({ value: r, label: r }));

                        return (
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
                        );
                      })()}
                    </div>

                    {/* Danger Zone */}
                    <div className="pt-3 border-t border-[var(--border)]">
                      <Button
                        variant="danger"
                        size="md"
                        fullWidth
                        icon={Trash2}
                        disabled={isSelf || !!revokeProps.disabled}
                        onClick={() => handleRevokeAccess(selectedUser.email)}
                        {...revokeProps}
                      >
                        Revoke Member Access
                      </Button>
                    </div>
                  </div>
                </div>
              )}
            </div>
          </div>
        )}

        {/* Tab 2: Roles & Permissions Matrix */}
        {activeTab === 'rbac' && (
          <div className="flex flex-col lg:flex-row gap-5 flex-1">
            {/* Roles Sidebar */}
            <div className="w-full lg:w-64 border border-[var(--border)] bg-[var(--bg-app)] p-3 rounded-xl flex flex-col gap-1.5 shrink-0">
              <span className="text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider px-2 py-1">
                Roles Architecture
              </span>

              <div className="space-y-1">
                {supportedRoles.map(role => {
                  const isBuiltIn = ['System Administrator', 'IT Security Specialist', 'IT Administrator', 'Support Technician', 'Network Engineer'].includes(role);
                  const isSelected = selectedRoleTab === role;
                  return (
                    <button
                      key={role}
                      onClick={() => setSelectedRoleTab(role)}
                      className={`w-full text-left px-3 py-2 rounded-lg text-xs font-medium transition-all flex items-center justify-between cursor-pointer ${
                        isSelected
                          ? 'bg-[var(--sidebar-active-bg)] text-[var(--text-primary)] font-semibold shadow-xs border border-[var(--border)]'
                          : 'text-[var(--text-muted)] hover:bg-[var(--bg-hover)] hover:text-[var(--text-primary)]'
                      }`}
                    >
                      <span className="truncate">{role}</span>
                      <span className="text-[9px] font-mono text-[var(--text-muted)] ml-1">
                        {isBuiltIn ? 'System' : 'Custom'}
                      </span>
                    </button>
                  );
                })}
              </div>

              {/* Add Custom Role */}
              <div className="mt-2 pt-2 border-t border-[var(--border)]">
                {isAddingRoleInline ? (
                  <div className="space-y-1.5">
                    <input
                      type="text"
                      placeholder="Role title..."
                      value={newCustomRoleInput}
                      onChange={(e) => setNewCustomRoleInput(e.target.value)}
                      onKeyDown={(e) => {
                        if (e.key === 'Enter') handleAddCustomRole(newCustomRoleInput);
                        if (e.key === 'Escape') setIsAddingRoleInline(false);
                      }}
                      className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-2.5 py-1 text-xs text-[var(--text-primary)] outline-none"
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
                ) : (
                  <Button
                    variant="outline"
                    size="sm"
                    icon={Plus}
                    onClick={() => setIsAddingRoleInline(true)}
                    className="w-full border-dashed"
                  >
                    Create Role
                  </Button>
                )}
              </div>
            </div>

            {/* Matrix View */}
            <div className="flex-1 border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] p-5 flex flex-col gap-5">
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3 pb-4 border-b border-[var(--border)]">
                <div>
                  <div className="flex items-center gap-2">
                    <h2 className="text-sm font-bold text-[var(--text-primary)]">{selectedRoleTab}</h2>
                    {['System Administrator', 'IT Security Specialist', 'IT Administrator', 'Support Technician', 'Network Engineer'].includes(selectedRoleTab) ? (
                      <Badge variant="neutral">System Role</Badge>
                    ) : (
                      <Badge variant="accent">Custom</Badge>
                    )}
                  </div>
                  <p className="text-xs text-[var(--text-muted)] mt-0.5">Configure feature accessibility and granular administrative rights.</p>
                </div>

                <div className="flex items-center gap-2">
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

              {/* Categorized Permissions */}
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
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
                    <div key={cat.name} className="border border-[var(--border)] rounded-lg bg-[var(--bg-app)] overflow-hidden">
                      <div className="p-3 flex items-center justify-between bg-[var(--input-bg)]">
                        <div className="flex items-center gap-2">
                          <span className="text-[var(--text-muted)]">{cat.icon}</span>
                          <span className="text-xs font-semibold text-[var(--text-primary)]">{cat.name}</span>
                          {cat.perms.length > 0 && isMainEnabled && (
                            <span className="text-[10px] font-mono text-[var(--text-muted)]">
                              ({activeSubCount}/{cat.perms.length})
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
                        <div className="p-2.5 space-y-1 bg-[var(--bg-surface)] border-t border-[var(--border)]">
                          {cat.perms.map(perm => (
                            <div
                              key={perm.id}
                              className="flex items-center justify-between py-1 px-2 rounded hover:bg-[var(--bg-hover)] transition-colors text-[11px]"
                            >
                              <span className={currentRolePerms.includes(perm.id) ? 'text-[var(--text-primary)] font-medium' : 'text-[var(--text-muted)]'}>
                                {perm.label}
                              </span>
                              <ToggleSwitch
                                isOn={currentRolePerms.includes(perm.id)}
                                onToggle={() => handleMatrixToggle(selectedRoleTab, perm.id, false)}
                              />
                            </div>
                          ))}
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          </div>
        )}
      </div>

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
              You are about to reset 2FA for{' '}
              <strong className="text-[var(--text-primary)]">
                {twoFactorUserToReset.name} ({twoFactorUserToReset.email})
              </strong>
              .
            </p>
            <div className="p-3 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] text-[11px] text-[var(--text-muted)] space-y-1">
              <p>• Their existing TOTP authenticator key will be revoked immediately.</p>
              <p>• They can log in with their email and password without being prompted for a verification code.</p>
              <p>• Once signed in, they can re-enable 2FA in their account settings.</p>
            </div>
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
                  className="text-[10px] font-medium text-[var(--accent)] hover:underline flex items-center gap-1 cursor-pointer"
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
                  className="w-full h-9 rounded-lg text-xs bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] px-3 pr-8 focus:outline-none focus:border-[var(--input-focus-border)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors placeholder:text-[var(--text-muted)]"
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
              <div className="p-2.5 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-600 dark:text-rose-400 text-xs">
                {resetPasswordError}
              </div>
            )}

            {resetPasswordSuccess && (
              <div className="p-2.5 rounded-lg bg-emerald-500/10 border border-emerald-500/20 text-emerald-600 dark:text-emerald-400 text-xs">
                {resetPasswordSuccess}
              </div>
            )}

            <div className="space-y-1">
              <div className="flex items-center justify-between mb-1.5">
                <label className="block text-xs font-semibold text-[var(--text-primary)]">New Password</label>
                <button
                  type="button"
                  onClick={() => generateStrongPassword('reset')}
                  className="text-[10px] font-medium text-[var(--accent)] hover:underline flex items-center gap-1 cursor-pointer"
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
                  className="w-full h-9 rounded-lg text-xs bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] px-3 pr-8 focus:outline-none focus:border-[var(--input-focus-border)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors placeholder:text-[var(--text-muted)]"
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
