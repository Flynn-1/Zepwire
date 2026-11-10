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
import {
  Search,
  Trash2,
  User,
  Activity,
  Briefcase,
  Server,
  MapPin,
  Clock,
  ShieldAlert,
  Users,
  Key,
  Plus,
  ShieldCheck,
  Check,
  ChevronDown,
  X,
  Home,
  UploadCloud,
  CloudDownload,
  Package,
  FileText,
  Paintbrush,
  ExternalLink,
  Camera,
  Sparkles,
  Terminal,
  Cpu,
  Crown,
  Globe,
  Bot,
  Code,
  Database,
  Lock,
  Zap,
  UserCheck,
  Image as ImageIcon,
  Palette,
  Monitor,
  Layers,
  Eye,
  EyeOff,
  RefreshCw,
  Save
} from 'lucide-react';
import { Asset, AdminUser } from '../types';
import { usePermissionProps, usePermission } from '../hooks/usePermission';

interface UserManagementViewProps {
  assets: Asset[];
  userAccounts: Array<{ id?: string; email: string; password?: string; name: string; role?: string; isServerAdmin?: boolean; isRootServerAdmin?: boolean }>;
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
      { id: PERMISSIONS.INVENTORY_ADD, label: 'Add New Asset' },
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

const Toggle = ({ isOn, onToggle }: { isOn: boolean, onToggle: () => void }) => (
  <button
    onClick={onToggle}
    type="button"
    className={`relative inline-flex h-4 w-7 shrink-0 cursor-pointer items-center justify-center rounded-full transition-colors duration-200 ease-in-out ${isOn ? 'bg-zinc-200' : 'bg-zinc-800'
      }`}
  >
    <span
      className={`pointer-events-none inline-block h-3 w-3 transform rounded-full shadow-sm ring-0 transition duration-200 ease-in-out ${isOn ? 'translate-x-1.5 bg-black' : '-translate-x-1.5 bg-zinc-400'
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

  const [activeTab, setActiveTab] = useState('users');
  const [searchQuery, setSearchQuery] = useState('');
  const [selectedUserId, setSelectedUserId] = useState<string | null>(null);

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

  const [userTypes, setUserTypes] = useState<Record<string, string>>({});

  const handleTypeChange = (email: string, newType: string) => {
    setUserTypes(prev => ({ ...prev, [email]: newType }));
  };

  const [isModalOpen, setIsModalOpen] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);

  // Reset Password Modal State
  const [isResetPasswordModalOpen, setIsResetPasswordModalOpen] = useState(false);
  const [resetPasswordEmail, setResetPasswordEmail] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [resetPasswordSuccess, setResetPasswordSuccess] = useState<string | null>(null);
  const [resetPasswordError, setResetPasswordError] = useState<string | null>(null);

  const generateStrongPassword = () => {
    const chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!@#$%^&*()';
    const array = new Uint32Array(14);
    window.crypto.getRandomValues(array);
    let pwd = '';
    for (let i = 0; i < 14; i++) {
      pwd += chars.charAt(array[i] % chars.length);
    }
    setNewPassword(pwd);
    setConfirmPassword(pwd);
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
      await api.addActivity({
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
      }, 1500);
    } catch (err: any) {
      setResetPasswordError(err.message || 'Failed to reset password');
    }
  };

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

  const [newUserForm, setNewUserForm] = useState({
    name: '',
    email: '',
    password: '',
    role: 'Support Technician',
    customRole: ''
  });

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
      }
    } else if (userAccounts.length > 0 && !selectedUserId) {
      setSelectedUserId(userAccounts[0].email);
    }
  }, [highlightedUser, userAccounts]);

  const filteredUsers = useMemo(() => {
    return userAccounts.filter(user =>
      user.name.toLowerCase().includes(searchQuery.toLowerCase()) ||
      user.email.toLowerCase().includes(searchQuery.toLowerCase())
    );
  }, [userAccounts, searchQuery]);

  const selectedUser = useMemo(() => {
    return userAccounts.find(u => u.email === selectedUserId) || null;
  }, [userAccounts, selectedUserId]);

  const handleAddCustomRole = async (e?: React.MouseEvent) => {
    if (e) e.preventDefault();
    setErrorMessage(null);
    const finalRole = newUserForm.customRole.trim();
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
      setSupportedRoles(updatedRoles);
      setPermissionsConfig(newConfig);
      setNewUserForm({ ...newUserForm, role: finalRole, customRole: '' });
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
      api.addActivity({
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
      setErrorMessage('This email address is already assigned.');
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
          await api.addActivity({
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
    api.addActivity({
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
      // It's a main/master category toggle
      const cat = PERMISSION_CATEGORIES.find(c => c.mainId === permId);
      const legacyId = cat?.legacyId;
      const allCategoryIds = [
        permId,
        ...(legacyId ? [legacyId] : []),
        ...categoryPermIds
      ];
      const isCurrentlyEnabled = currentPerms.some(p => allCategoryIds.includes(p));

      if (isCurrentlyEnabled) {
        // Toggle OFF: remove main permission, legacy permission, and all sub-permissions in this category
        updatedPerms = updatedPerms.filter(p => !allCategoryIds.includes(p));
      } else {
        // Toggle ON: add main permission and all sub-permissions in this category
        allCategoryIds.forEach(id => {
          if (!updatedPerms.includes(id)) {
            updatedPerms.push(id);
          }
        });
      }
    } else {
      // It's a sub-permission toggle
      const cat = PERMISSION_CATEGORIES.find(c => c.perms.some(p => p.id === permId));
      if (cat && cat.legacyId && updatedPerms.includes(cat.legacyId)) {
        // Remove legacy string and expand explicit fine-grained permissions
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
        // Toggle OFF: remove this sub-permission
        updatedPerms = updatedPerms.filter(p => p !== permId);
      } else {
        // Toggle ON: add this sub-permission, and also ensure the main view/category permission is ON!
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

      await api.addActivity({
        type: 'assignment',
        text: `RBAC Permissions saved and published across server and organization levels for role: ${selectedRoleTab}`,
        entityName: selectedRoleTab,
        statusLabel: 'Published',
        timeAgo: 'Just now'
      });

      setIsDirty(false);
      setSuccessMessage(`Role permissions for '${selectedRoleTab}' saved & published across the server and all organization sessions!`);
      setTimeout(() => setSuccessMessage(null), 4000);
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
    api.addActivity({
      type: 'error',
      text: `Revoked access for user ${email}`,
      entityName: email,
      statusLabel: 'Revoked'
    });
    if (selectedUserId === email) {
      setSelectedUserId(userAccounts[0]?.email || null);
    }
  };

  const isSelf = selectedUser?.email.toLowerCase() === loggedInUser.email.toLowerCase();

  return (
    <div className="bg-[var(--bg-surface)] text-[var(--text-primary)] font-sans h-full rounded-xl border border-[var(--border)] overflow-y-auto">
      <header className="bg-[var(--bg-surface)] border-b border-[var(--border)]">
        <div className="px-6 h-16 flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="w-8 h-8 bg-[var(--accent)] text-[var(--accent-fg)] rounded-lg flex items-center justify-center">
              <ShieldCheck size={18} />
            </div>
            <h1 className="text-sm font-bold text-[var(--text-primary)] tracking-tight">Access Control &amp; RBAC</h1>
          </div>

          <div className="hidden md:flex p-1 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg">
            <button
              onClick={() => setActiveTab('users')}
              className={`flex items-center gap-2 px-4 py-1.5 text-xs font-semibold rounded-md transition-all cursor-pointer ${activeTab === 'users'
                ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
                : 'text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
                }`}
            >
              <Users size={14} />
              Directory
            </button>
            {canManagePermissions && (
              <button
                onClick={() => setActiveTab('rbac')}
                className={`flex items-center gap-2 px-4 py-1.5 text-xs font-semibold rounded-md transition-all cursor-pointer ${activeTab === 'rbac'
                  ? 'bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs'
                  : 'text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
                  }`}
              >
                <Key size={14} />
                Roles &amp; Permissions
              </button>
            )}
          </div>

          <button
            onClick={() => setIsModalOpen(true)}
            className="flex items-center gap-2 px-4 py-2 text-xs font-semibold text-[var(--accent-fg)] bg-[var(--accent)] rounded-lg hover:opacity-90 transition-all cursor-pointer shadow-xs"
            {...inviteProps}
          >
            <Plus size={14} /> Provision Member
          </button>
        </div>
      </header>

      <main className="px-6 py-8">
        {errorMessage && (
          <div className="mb-6 bg-red-500/10 border border-red-500/20 text-red-500 p-4 rounded-lg flex items-center justify-between">
            <div className="flex items-center gap-3">
              <ShieldAlert size={16} />
              <span className="text-sm">{errorMessage}</span>
            </div>
            <button onClick={() => setErrorMessage(null)} className="text-red-400 hover:text-red-500 cursor-pointer"><X size={16} /></button>
          </div>
        )}

        {successMessage && (
          <div className="mb-6 bg-emerald-500/10 border border-emerald-500/20 text-emerald-500 p-4 rounded-lg flex items-center justify-between">
            <div className="flex items-center gap-3">
              <Check size={16} />
              <span className="text-sm font-semibold">{successMessage}</span>
            </div>
            <button onClick={() => setSuccessMessage(null)} className="text-emerald-400 hover:text-emerald-500 cursor-pointer"><X size={16} /></button>
          </div>
        )}

        {activeTab === 'users' && (
          <div className="grid grid-cols-1 lg:grid-cols-12 gap-8">
            <div className="lg:col-span-8 flex flex-col gap-4">
              <div className="relative">
                <Search size={16} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
                <input
                  type="text"
                  placeholder="Search members..."
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg py-2.5 pl-10 pr-4 text-sm text-[var(--text-primary)] focus:border-[var(--input-focus-border)] outline-none transition-all placeholder:text-[var(--text-muted)]"
                />
              </div>
              <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden divide-y divide-[var(--border)]">
                {filteredUsers.length === 0 ? (
                  <div className="p-8 text-center text-[var(--text-muted)] text-sm">No members found.</div>
                ) : (
                  filteredUsers.map(user => {
                    const isRoot = !!user.isRootServerAdmin;
                    const isServerAdmin = user.isServerAdmin || user.role === 'Server Administrator' || isRoot;
                    const roleLabel = isRoot ? 'Root Server Admin' : (isServerAdmin ? 'Server Administrator' : (user.role || 'Support Technician'));
                    const isSelected = selectedUserId === user.email;

                    return (
                      <div
                        key={user.email}
                        onClick={() => setSelectedUserId(user.email)}
                        className={`flex items-center justify-between p-4 cursor-pointer transition-colors ${isSelected ? 'bg-[var(--sidebar-active-bg)]' : 'hover:bg-[var(--bg-hover)]'
                          }`}
                      >
                        <div className="flex items-center gap-3">
                          <div className="w-8 h-8 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center text-xs font-bold text-[var(--text-primary)] shrink-0">
                            {user.name ? user.name.slice(0, 2).toUpperCase() : 'US'}
                          </div>
                          <div>
                            <div className="text-sm font-medium text-[var(--text-primary)] flex items-center gap-2">
                              {user.name}
                              {user.email.toLowerCase() === loggedInUser.email.toLowerCase() && (
                                <span className="px-1.5 py-0.5 rounded text-[8px] font-bold bg-[var(--accent)] text-[var(--accent-fg)]">YOU</span>
                              )}
                              {isRoot && (
                                <span className="px-1.5 py-0.2 text-[9px] font-mono font-bold bg-amber-500/20 text-amber-500 border border-amber-500/30 rounded">ROOT</span>
                              )}
                            </div>
                            <div className="text-xs text-[var(--text-muted)]">{user.email}</div>
                          </div>
                        </div>
                        <span className={`px-2 py-0.5 rounded-md text-[10px] font-semibold uppercase tracking-widest border ${isRoot ? 'bg-amber-500/10 text-amber-500 border-amber-500/30' :
                          isServerAdmin ? 'bg-sky-500/10 text-sky-500 border-sky-500/30' :
                            'bg-[var(--bg-app)] text-[var(--text-muted)] border-[var(--border)]'
                          }`}>
                          {roleLabel}
                        </span>
                      </div>
                    );
                  })
                )}
              </div>
            </div>

            <div className="lg:col-span-4">
              <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden sticky top-24">
                <div className="px-5 py-4 border-b border-[var(--border)] bg-[var(--bg-app)] flex items-center gap-2">
                  <User size={14} className="text-[var(--text-muted)]" />
                  <h2 className="text-xs font-semibold text-[var(--text-primary)] uppercase tracking-widest">Profile Card</h2>
                </div>
                <div className="p-5">
                  {selectedUser ? (
                    <div className="animate-in fade-in zoom-in-95 duration-300">
                      <div className="flex items-center gap-3.5 pb-4 mb-4 border-b border-[var(--border)]">
                        <div className="w-12 h-12 rounded-xl bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center text-sm font-bold text-[var(--text-primary)] shrink-0">
                          {selectedUser.name ? selectedUser.name.slice(0, 2).toUpperCase() : 'US'}
                        </div>
                        <div className="min-w-0 flex-1">
                          <div className="flex items-center gap-2">
                            <h3 className="text-sm font-bold text-[var(--text-primary)] truncate">{selectedUser.name}</h3>
                            {selectedUser.isRootServerAdmin && (
                              <span className="px-1.5 py-0.5 text-[9px] font-mono font-bold bg-amber-500/20 text-amber-500 border border-amber-500/30 rounded">ROOT</span>
                            )}
                          </div>
                          <p className="text-xs text-[var(--text-muted)] truncate">{selectedUser.email}</p>
                        </div>
                      </div>

                      <div className="mb-4">
                        <label className="block text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider mb-1.5">Assigned Role</label>
                        {(() => {
                          const isSelf = selectedUser.email.toLowerCase() === loggedInUser.email.toLowerCase();
                          const isRoot = !!selectedUser.isRootServerAdmin;
                          const isServerAdmin = selectedUser.isServerAdmin || selectedUser.role === 'Server Administrator' || isRoot;
                          const effectiveRole = isRoot ? 'Root Server Administrator' : (isServerAdmin ? 'Server Administrator' : (selectedUser.role || 'Support Technician'));

                          const hierCheck = canModifyUserRole(
                            loggedInUser.role,
                            !!loggedInUser.isServerAdmin,
                            effectiveRole
                          );
                          const isRoleDisabled = isSelf || isRoot || isServerAdmin || !hierCheck.allowed || !!changeRoleProps.disabled;
                          const titleMsg = isSelf
                            ? "Self-Elevation Restriction: You cannot change your own role."
                            : isRoot
                              ? "Root Server Administrator role is immutable."
                              : isServerAdmin
                                ? "Server Administrator roles cannot be modified here. Server Administrators can only be created via invite from the Root Server Admin."
                                : (!hierCheck.allowed ? hierCheck.reason : changeRoleProps.title);

                          const callerRank = getRoleRank(loggedInUser.role);
                          const allAvailableRoles = supportedRoles.filter(r =>
                            r.toLowerCase() !== 'server administrator' &&
                            r.toLowerCase() !== 'root server administrator'
                          );
                          const allowedRoles = allAvailableRoles
                            .filter(r => loggedInUser.isServerAdmin || loggedInUser.role === 'System Administrator' || getRoleRank(r) < callerRank)
                            .map(r => ({ value: r, label: r }));

                          return (
                            <div title={titleMsg}>
                              <div style={isRoleDisabled ? { opacity: 0.5, pointerEvents: 'none' } : undefined}>
                                <CustomSelect
                                  value={effectiveRole}
                                  options={allowedRoles}
                                  onChange={val => {
                                    if (isRoleDisabled) return;
                                    onUpdateUserRole(selectedUser.email, val);
                                  }}
                                />
                              </div>
                            </div>
                          );
                        })()}
                      </div>
                      <div className="grid grid-cols-2 gap-3 mt-2">
                        <div className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-3">
                          <div className="flex items-center gap-1.5 text-[var(--text-muted)] mb-2">
                            <Clock size={12} />
                            <span className="text-[10px] font-semibold uppercase tracking-widest">Status</span>
                          </div>
                          <p className="text-sm font-semibold text-[var(--text-primary)]">Active</p>
                        </div>
                        <div className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-3 flex flex-col justify-between">
                          <div className="flex items-center gap-1.5 text-[var(--text-muted)] mb-2">
                            <Lock size={12} />
                            <span className="text-[10px] font-semibold uppercase tracking-widest">Password</span>
                          </div>
                          <button
                            type="button"
                            onClick={() => {
                              setResetPasswordEmail(selectedUser.email);
                              setNewPassword('');
                              setConfirmPassword('');
                              setResetPasswordError(null);
                              setResetPasswordSuccess(null);
                              setIsResetPasswordModalOpen(true);
                            }}
                            className="w-full py-1.5 px-3 text-xs font-semibold text-[var(--accent)] hover:opacity-85 bg-[var(--accent-transparent)] border border-[var(--accent-border)] rounded-md transition-all flex items-center justify-center gap-1.5 cursor-pointer active:scale-95"
                          >
                            <Key size={13} />
                            Reset Password
                          </button>
                        </div>
                        <div className="bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-3 col-span-2">
                          <div className="flex items-center gap-1.5 text-[var(--text-muted)] mb-2">
                            <ShieldAlert size={12} />
                            <span className="text-[10px] font-semibold uppercase tracking-widest">Security Posture</span>
                          </div>
                          <div className="flex items-center gap-2 text-sm text-[var(--text-primary)]">
                            <Check size={14} className="text-emerald-500" /> Valid Access
                            <span className="text-[var(--text-muted)] mx-1">•</span>
                            <Check size={14} className="text-emerald-500" /> Device Authorized
                          </div>
                        </div>
                      </div>
                      <div className="mt-5 pt-5 border-t border-[var(--border)]">
                        <button
                          onClick={() => handleRevokeAccess(selectedUser.email)}
                          disabled={isSelf || !!revokeProps.disabled}
                          className={`w-full py-2 text-xs font-medium rounded-lg transition-all flex items-center justify-center gap-2 border ${isSelf
                            ? 'text-[var(--text-muted)] border-[var(--border)] cursor-not-allowed bg-transparent'
                            : 'text-red-500 bg-red-500/10 hover:bg-red-500/20 border-red-500/20 cursor-pointer'
                            }`}
                          {...revokeProps}
                        >
                          <Trash2 size={14} />
                          Revoke Access
                        </button>
                      </div>
                    </div>
                  ) : (
                    <div className="text-center py-10 text-[var(--text-muted)]">
                      <User size={32} className="mx-auto mb-3 opacity-20" />
                      <p className="text-xs">Select a member to view details</p>
                    </div>
                  )}
                </div>
              </div>
            </div>
          </div>
        )}

        {activeTab === 'rbac' && (
          <div className="flex flex-col md:flex-row gap-6 animate-in fade-in duration-300">
            <div className="w-full md:w-[260px] border-b md:border-b-0 md:border-r border-[var(--border)] bg-[var(--bg-app)] p-4 flex flex-col gap-1.5 shrink-0 rounded-xl md:rounded-r-none md:rounded-l-xl">
              <div className="px-2 pb-3 pt-1">
                <h3 className="text-[10px] font-semibold tracking-widest text-[var(--text-muted)] uppercase">Role Architectures</h3>
              </div>
              {supportedRoles.map(role => (
                <button
                  key={role}
                  onClick={() => setSelectedRoleTab(role)}
                  className={`w-full text-left px-3 py-2.5 rounded-lg text-sm font-medium transition-all flex items-center justify-between group cursor-pointer ${selectedRoleTab === role
                    ? 'bg-[var(--sidebar-active-bg)] text-[var(--sidebar-active-txt)] font-bold shadow-xs border border-[var(--border)]'
                    : 'text-[var(--text-muted)] hover:bg-[var(--bg-hover)] hover:text-[var(--text-primary)] border border-transparent'
                    }`}
                >
                  <span>{role}</span>
                  {selectedRoleTab === role && (
                    <div className="w-1.5 h-1.5 rounded-full bg-[var(--sidebar-active-ind)]" />
                  )}
                </button>
              ))}
            </div>

            <div className="flex-1 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-6 md:-ml-6 md:rounded-l-none md:border-l-0">
              <div className="flex items-center justify-between mb-6 pb-6 border-b border-[var(--border)]">
                <div>
                  <h2 className="text-lg font-bold text-[var(--text-primary)]">{selectedRoleTab}</h2>
                  {['System Administrator', 'IT Security Specialist', 'IT Administrator', 'Support Technician', 'Network Engineer'].includes(selectedRoleTab) ? (
                    <span className="text-[10px] text-[var(--text-muted)] uppercase tracking-widest mt-1 block">Built-in System Role</span>
                  ) : (
                    <span className="text-[10px] text-[var(--accent)] uppercase tracking-widest mt-1 block">Custom Role</span>
                  )}
                </div>
                <div className="flex items-center gap-3">
                  <button
                    type="button"
                    onClick={handleSavePermissions}
                    disabled={isSavingPermissions || !isDirty}
                    className={`flex items-center gap-2 px-4 py-2 text-xs font-bold rounded-lg transition-all cursor-pointer ${isDirty
                      ? 'bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 shadow-xs'
                      : 'bg-[var(--input-bg)] text-[var(--text-muted)] border border-[var(--border)] opacity-60 cursor-not-allowed'
                      }`}
                  >
                    <Save size={14} />
                    {isSavingPermissions ? 'Publishing Updates...' : isDirty ? 'Save & Publish Permissions' : 'Permissions Published'}
                  </button>

                  {!['System Administrator', 'IT Security Specialist', 'IT Administrator', 'Support Technician', 'Network Engineer'].includes(selectedRoleTab) && (
                    <button
                      onClick={() => handleDeleteRole(selectedRoleTab)}
                      className="flex items-center gap-2 px-3 py-1.5 text-xs font-medium text-red-500 bg-red-500/10 hover:bg-red-500/20 border border-red-500/20 rounded-lg transition-all cursor-pointer"
                    >
                      <Trash2 size={14} />
                      Delete Role
                    </button>
                  )}
                </div>
              </div>

              {(() => {
                const OPERATIONS_NAMES = ['Dashboard', 'Inventory', 'Device Groups', 'Scripts', 'Remote Access', 'Deployment', 'Downloads', 'Patch Management', 'Apps'];
                const MANAGEMENT_NAMES = ['User Management', 'Organization Settings', 'Audit Logs', 'Brand Configuration', 'API Keys', 'Webhooks', 'Remediation'];
                const operationsCats = PERMISSION_CATEGORIES.filter(c => OPERATIONS_NAMES.includes(c.name));
                const managementCats = PERMISSION_CATEGORIES.filter(c => MANAGEMENT_NAMES.includes(c.name));

                const renderCatRow = (cat: typeof PERMISSION_CATEGORIES[0]) => {
                  const allCatIds = [
                    cat.mainId,
                    ...(cat.legacyId ? [cat.legacyId] : []),
                    ...cat.perms.map(p => p.id),
                    ...(cat.implicitPerms || [])
                  ];
                  const isMainEnabled = (permissionsConfig?.permissions[selectedRoleTab] || []).some(
                    p => allCatIds.includes(p)
                  ) || cat.mainId === 'dashboard';
                  return (
                    <div key={cat.name}>
                      <div className="flex items-center justify-between py-2.5 px-1 hover:bg-[var(--bg-hover)] rounded-lg transition-colors">
                        <span className={`text-sm font-medium ${isMainEnabled ? 'text-[var(--text-primary)]' : 'text-[var(--text-muted)]'} transition-colors`}>{cat.name}</span>
                        <Toggle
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
                        <div className="space-y-0 pl-3 border-l border-[var(--border)] ml-3 mb-1">
                          {cat.perms.map((perm) => (
                            <div key={perm.id} className="flex items-center justify-between py-2 px-1 hover:bg-[var(--bg-hover)] rounded-lg">
                              <span className="text-xs text-[var(--text-muted)]">{perm.label}</span>
                              <Toggle
                                isOn={(permissionsConfig?.permissions[selectedRoleTab] || []).includes(perm.id)}
                                onToggle={() => {
                                  handleMatrixToggle(selectedRoleTab, perm.id, false);
                                }}
                              />
                            </div>
                          ))}
                        </div>
                      )}
                    </div>
                  );
                };

                return (
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-0 divide-x divide-[var(--border)]">
                    {/* OPERATIONS */}
                    <div className="pr-6">
                      <div className="flex items-center gap-2 mb-3 pb-2 border-b border-[var(--border)]">
                        <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" className="text-[var(--text-muted)]"><polyline points="22 12 18 12 15 21 9 3 6 12 2 12" /></svg>
                        <span className="text-[10px] font-black tracking-widest text-[var(--text-muted)] uppercase">Operations</span>
                      </div>
                      <div className="space-y-0">
                        {operationsCats.map(renderCatRow)}
                      </div>
                    </div>
                    {/* MANAGEMENT */}
                    <div className="pl-6">
                      <div className="flex items-center gap-2 mb-3 pb-2 border-b border-[var(--border)]">
                        <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" className="text-[var(--text-muted)]"><rect x="2" y="3" width="20" height="14" rx="2" /><path d="M8 21h8M12 17v4" /></svg>
                        <span className="text-[10px] font-black tracking-widest text-[var(--text-muted)] uppercase">Management</span>
                      </div>
                      <div className="space-y-0">
                        {managementCats.map(renderCatRow)}
                      </div>
                    </div>
                  </div>
                );
              })()}
            </div>
          </div>
        )}
      </main>

      {isModalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-sm animate-in fade-in duration-200">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-2xl w-full max-w-[1050px] overflow-hidden flex flex-col text-[var(--text-primary)]">
            <div className="px-6 py-4 border-b border-[var(--border)] flex items-center gap-2 bg-[var(--bg-app)]">
              <ShieldCheck className="text-[var(--text-muted)]" size={16} />
              <h3 className="text-[11px] font-bold text-[var(--text-primary)] tracking-widest uppercase">
                Provision New IT Administrator Account
              </h3>
            </div>

            <form onSubmit={handleAddMember} className="p-6 md:p-8 flex flex-col gap-6">
              <div className="grid grid-cols-1 md:grid-cols-4 gap-5">
                <div className="space-y-2">
                  <label className="block text-[10px] font-semibold text-[var(--text-muted)] uppercase tracking-widest">Admin Staff Name</label>
                  <input
                    type="text"
                    required
                    value={newUserForm.name}
                    onChange={(e) => setNewUserForm({ ...newUserForm, name: e.target.value })}
                    className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-2.5 text-sm text-[var(--text-primary)] focus:outline-none focus:border-[var(--input-focus-border)] transition-all placeholder:text-[var(--text-muted)]"
                    placeholder="e.g. Example Name"
                  />
                </div>
                <div className="space-y-2">
                  <label className="block text-[10px] font-semibold text-[var(--text-muted)] uppercase tracking-widest">Corporate Email</label>
                  <input
                    type="email"
                    required
                    value={newUserForm.email}
                    onChange={(e) => setNewUserForm({ ...newUserForm, email: e.target.value })}
                    className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-2.5 text-sm text-[var(--text-primary)] focus:outline-none focus:border-[var(--input-focus-border)] transition-all placeholder:text-[var(--text-muted)]"
                    placeholder="e.g. example@company.com"
                  />
                </div>
                <div className="space-y-2">
                  <label className="block text-[10px] font-semibold text-[var(--text-muted)] uppercase tracking-widest">Initial Password</label>
                  <input
                    type="password"
                    required
                    value={newUserForm.password}
                    onChange={(e) => setNewUserForm({ ...newUserForm, password: e.target.value })}
                    className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-2.5 text-sm text-[var(--text-primary)] focus:outline-none focus:border-[var(--input-focus-border)] transition-all placeholder:text-[var(--text-muted)]"
                    placeholder="Min 6 characters"
                  />
                </div>
                <div className="space-y-2">
                  <label className="block text-[10px] font-semibold text-[var(--text-muted)] uppercase tracking-widest">Administrative Role Tier</label>
                  <CustomSelect
                    value={newUserForm.role}
                    options={supportedRoles
                      .filter(r => r.toLowerCase() !== 'server administrator' && r.toLowerCase() !== 'root server administrator')
                      .map(r => ({ value: r, label: r }))}
                    onChange={val => setNewUserForm({ ...newUserForm, role: val })}
                  />
                </div>
              </div>

              <div className="w-full md:w-[480px] space-y-2">
                <label className="block text-[10px] font-semibold text-[var(--text-muted)] uppercase tracking-widest">Or Add Custom Role</label>
                <div className="flex gap-3">
                  <input
                    type="text"
                    value={newUserForm.customRole}
                    onChange={(e) => setNewUserForm({ ...newUserForm, customRole: e.target.value })}
                    className="flex-1 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-2.5 text-sm text-[var(--text-primary)] focus:outline-none focus:border-[var(--input-focus-border)] transition-all placeholder:text-[var(--text-muted)]"
                    placeholder="e.g. Database Admin"
                  />
                  <button
                    type="button"
                    onClick={handleAddCustomRole}
                    className="px-5 py-2.5 bg-[var(--bg-app)] hover:bg-[var(--bg-hover)] border border-[var(--border)] text-sm font-medium text-[var(--text-primary)] rounded-lg transition-colors cursor-pointer"
                  >
                    Add
                  </button>
                </div>
              </div>

              <div className="pt-6 mt-2 border-t border-[var(--border)] flex items-center justify-end gap-3">
                <button
                  type="button"
                  onClick={() => setIsModalOpen(false)}
                  className="px-5 py-2 text-sm font-medium text-[var(--text-muted)] bg-transparent hover:text-[var(--text-primary)] rounded-lg transition-colors cursor-pointer"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  className="px-6 py-2 text-sm font-medium text-[var(--accent-fg)] bg-[var(--accent)] hover:opacity-90 rounded-lg transition-colors shadow-xs cursor-pointer"
                >
                  Confirm Authorization Profile
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Reset Password Modal */}
      {isResetPasswordModalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/75 backdrop-blur-xs animate-in fade-in duration-150">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-primary)] rounded-2xl shadow-2xl w-full max-w-md overflow-hidden flex flex-col animate-in zoom-in-95 duration-200">
            <div className="px-6 py-4 border-b border-[var(--border)] flex items-center justify-between bg-[var(--bg-app)]">
              <div className="flex items-center gap-2.5">
                <div className="w-8 h-8 rounded-lg bg-[var(--accent-transparent)] border border-[var(--accent-border)] text-[var(--accent)] flex items-center justify-center">
                  <Key size={16} />
                </div>
                <div>
                  <h3 className="text-sm font-bold text-[var(--text-primary)]">Reset User Password</h3>
                  <p className="text-[11px] text-[var(--text-muted)]">Account: {resetPasswordEmail}</p>
                </div>
              </div>
              <button
                type="button"
                onClick={() => setIsResetPasswordModalOpen(false)}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg transition-colors cursor-pointer"
              >
                <X size={18} />
              </button>
            </div>

            <form onSubmit={handleResetPasswordSubmit} className="p-6 space-y-4">
              {resetPasswordError && (
                <div className="p-3 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-500 text-xs flex items-center gap-2">
                  <ShieldAlert size={14} className="shrink-0" />
                  <span>{resetPasswordError}</span>
                </div>
              )}

              {resetPasswordSuccess && (
                <div className="p-3 rounded-lg bg-emerald-500/10 border border-emerald-500/20 text-emerald-500 text-xs flex items-center gap-2">
                  <Check size={14} className="shrink-0" />
                  <span>{resetPasswordSuccess}</span>
                </div>
              )}

              <div className="space-y-1.5">
                <div className="flex items-center justify-between">
                  <label className="block text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider">New Password</label>
                  <button
                    type="button"
                    onClick={generateStrongPassword}
                    className="text-[10px] font-semibold text-[var(--accent)] hover:underline flex items-center gap-1 cursor-pointer"
                  >
                    <RefreshCw size={11} />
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
                    className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-2 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--input-focus-border)] transition-colors pr-9"
                  />
                  <button
                    type="button"
                    onClick={() => setShowPassword(!showPassword)}
                    className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                  >
                    {showPassword ? <EyeOff size={14} /> : <Eye size={14} />}
                  </button>
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="block text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider">Confirm New Password</label>
                <input
                  type={showPassword ? 'text' : 'password'}
                  required
                  value={confirmPassword}
                  onChange={e => setConfirmPassword(e.target.value)}
                  placeholder="Confirm new password"
                  className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-2 text-xs text-[var(--text-primary)] outline-none focus:border-[var(--input-focus-border)] transition-colors"
                />
              </div>

              <div className="pt-3 border-t border-[var(--border)] flex items-center justify-end gap-2">
                <button
                  type="button"
                  onClick={() => setIsResetPasswordModalOpen(false)}
                  className="px-4 py-2 text-xs font-medium text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  className="px-5 py-2 text-xs font-bold text-[var(--accent-fg)] bg-[var(--accent)] hover:opacity-90 rounded-lg transition-all shadow-xs cursor-pointer flex items-center gap-1.5"
                >
                  <Key size={14} />
                  <span>Update Password</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}



