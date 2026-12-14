/* eslint-disable @typescript-eslint/no-explicit-any */
import React, { useState, useEffect, useCallback, useMemo } from 'react';
import { buildCsvDocument } from '../lib/csv';
import {
  ShieldCheck,
  Download,
  Upload,
  RefreshCw,
  Lock,
  Trash2,
  KeyRound,
  History,
  Search,
  Laptop,
  CheckCircle2,
  AlertTriangle,
  FilePlus2,
  RotateCcw,
  UserMinus,
  Sliders,
  Wifi,
  Shield,
  ArrowUpCircle,
  Copy,
  Check,
  X,
  ChevronRight,
  Package,
  Send,
  FileCode2,
  CloudCog,
  Award,
  Plus,
  Users,
  UserPlus,
  Unlock,
  Power,
  Globe,
  Network,
} from 'lucide-react';
import { api } from '../lib/api';
import { AdminUser } from '../types';
import { Button, Modal, Input, Badge } from './ui';
import CustomSelect from './CustomSelect';
import TablePagination from './TablePagination';
import {
  MDM_APP_CATALOG,
  MDM_APP_CATALOG_CATEGORIES,
  MdmCatalogApp,
} from '../lib/mdmAppCatalog';

interface MdmConfigSummary {
  hasPushCert: boolean;
  pushTopic?: string | null;
  pushCertSubject?: string | null;
  pushCertExpiresAt?: string | null;
  hasIdentityCa: boolean;
  autoPushPppcOnEnroll?: boolean;
}

interface MdmDeviceRecord {
  udid: string;
  organizationID?: string | null;
  serialNumber?: string | null;
  deviceName?: string | null;
  modelName?: string | null;
  model?: string | null;
  osVersion?: string | null;
  buildVersion?: string | null;
  fileVaultEnabled?: boolean;
  fileVaultRecoveryKey?: string | null;
  installedProfilesJson?: string | null;
  availableUpdatesJson?: string | null;
  sipEnabled?: boolean | null;
  isSupervised?: boolean | null;
  activationLockManageable?: boolean | null;
  availableDeviceCapacityGb?: number | null;
  totalDeviceCapacityGb?: number | null;
  usersJson?: string | null;
  installedAppsJson?: string | null;
  managedAppsJson?: string | null;
  installedCertsJson?: string | null;
  activationLockBypassCode?: string | null;
  status: string;
  enrolledAt: string;
  lastCheckIn: string;
}

interface MdmCommandRecord {
  id: string;
  requestType: string;
  displayLabel: string;
  status: string;
  errorMessage?: string | null;
  createdAt: string;
  completedAt?: string | null;
  deviceName?: string;
}

interface MdmPolicyTemplateRecord {
  id: string;
  organizationID?: string | null;
  name: string;
  policyType: string;
  payloadJson: string;
  autoApplyOnEnroll: boolean;
  createdAt: string;
  updatedAt: string;
}

type MdmRailSection =
  | 'devices'
  | 'enrollment'
  | 'profiles'
  | 'apps'
  | 'updates'
  | 'security'
  | 'certs'
  | 'logs';

type DeviceDetailTab = 'policies' | 'profiles' | 'apps' | 'certs' | 'updates' | 'users' | 'deploy' | 'commands';

function MacSwitch({
  checked,
  onChange,
  label,
  description,
  disabled = false,
}: {
  checked: boolean;
  onChange: (next: boolean) => void;
  label: string;
  description?: string;
  disabled?: boolean;
}) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      disabled={disabled}
      onClick={() => onChange(!checked)}
      className="w-full flex items-center justify-between gap-3 p-3 rounded-[10px] border border-[var(--border)] bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] transition-[background-color,border-color] duration-150 ease-out text-left cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
    >
      <div className="min-w-0">
        <div className="text-xs font-medium text-[var(--text-primary)]">{label}</div>
        {description && (
          <div className="text-[11px] text-[var(--text-muted)] mt-0.5">{description}</div>
        )}
      </div>
      <span
        aria-hidden="true"
        className={`relative inline-flex h-5 w-9 shrink-0 items-center rounded-full border transition-colors duration-150 ease-out motion-reduce:transition-none ${checked
            ? 'bg-[var(--accent)] border-transparent'
            : 'bg-[var(--bg-surface)] border-[var(--border)]'
          }`}
      >
        <span
          className={`inline-block h-3.5 w-3.5 rounded-full shadow-xs transition-transform duration-150 ease-out motion-reduce:transition-none ${checked
              ? 'translate-x-4 bg-[var(--accent-fg)]'
              : 'translate-x-0.5 bg-[var(--text-muted)]'
            }`}
        />
      </span>
    </button>
  );
}

function formatDateTime(iso?: string | null) {
  if (!iso) return 'N/A';
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return 'N/A';
  return date.toLocaleString(undefined, {
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
  });
}

function formatShortDate(iso?: string | null) {
  if (!iso) return 'Unknown';
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return 'Unknown';
  return date.toLocaleDateString(undefined, {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
  });
}

const sectionMeta: Record<MdmRailSection, { title: string; subtitle: string }> = {
  devices: {
    title: 'Enrolled Devices',
    subtitle: 'Manage supervised and enrolled Apple endpoints in Zepwire MDM',
  },
  enrollment: {
    title: 'Enrollment & Profiles',
    subtitle: 'Download enrollment profiles and configure automatic zero-touch onboarding',
  },
  profiles: {
    title: 'Profiles & Policies',
    subtitle: 'Author and deploy .mobileconfig payloads, PPPC permissions, Security, Restrictions, and Wi-Fi',
  },
  apps: {
    title: 'Apps & PKG Deploy',
    subtitle: 'Distribute signed macOS .pkg installers via MDM InstallApplication',
  },
  updates: {
    title: 'OS Updates',
    subtitle: 'Scan and schedule macOS software updates across your enrolled fleet',
  },
  security: {
    title: 'Security & Compliance',
    subtitle: 'Monitor FileVault 2 key escrow, System Integrity Protection, and supervision posture',
  },
  certs: {
    title: 'Certificates & SCEP',
    subtitle: 'Manage Apple APNs Push Certificates and per-organization SCEP identity authorities',
  },
  logs: {
    title: 'MDM Audit & Logs',
    subtitle: 'Inspect APNs deliveries, MDM command acknowledgements, and enrollment events',
  },
};

export default function MdmView({ adminUser }: { adminUser?: AdminUser }) {
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );
  const [config, setConfig] = useState<MdmConfigSummary | null>(null);
  const [devices, setDevices] = useState<MdmDeviceRecord[]>([]);
  const [templates, setTemplates] = useState<MdmPolicyTemplateRecord[]>([]);
  const [commands, setCommands] = useState<MdmCommandRecord[]>([]);
  const [allLogs, setAllLogs] = useState<MdmCommandRecord[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [isLoadingCommands, setIsLoadingCommands] = useState(false);

  const [auditPage, setAuditPage] = useState(1);
  const [auditPageSize, setAuditPageSize] = useState(10);
  const [deviceCmdPage, setDeviceCmdPage] = useState(1);
  const [deviceCmdPageSize, setDeviceCmdPageSize] = useState(10);

  const [railSection, setRailSection] = useState<MdmRailSection>(() => {
    const saved = sessionStorage.getItem('zepwire_mdm_rail');
    return (saved as MdmRailSection) || 'devices';
  });
  const [selectedUdid, setSelectedUdid] = useState<string | null>(() => {
    return sessionStorage.getItem('zepwire_mdm_udid') || null;
  });
  const [deviceTab, setDeviceTab] = useState<DeviceDetailTab>(() => {
    const saved = sessionStorage.getItem('zepwire_mdm_device_tab');
    return (saved as DeviceDetailTab) || 'policies';
  });
  const [policySubTab, setPolicySubTab] = useState<'security' | 'restrictions' | 'wifi' | 'vpn' | 'proxy' | 'custom'>(() => {
    const saved = sessionStorage.getItem('zepwire_mdm_policy_sub_tab');
    return (saved as any) || 'security';
  });
  const [banner, setBanner] = useState<{ text: string; type: 'success' | 'error' } | null>(null);
  const [copiedId, setCopiedId] = useState<string | null>(null);

  // Filters & bulk selection
  const [searchText, setSearchText] = useState('');
  const [statusFilter, setStatusFilter] = useState<'All' | 'Enrolled' | 'Disenrolled'>('All');
  const [bulkSelectedUdids, setBulkSelectedUdids] = useState<string[]>([]);
  const [targetUdidForGlobalPush, setTargetUdidForGlobalPush] = useState<string>('');

  // Modals
  const [showCertModal, setShowCertModal] = useState(false);
  const [certFile, setCertFile] = useState<File | null>(null);
  const [certPassword, setCertPassword] = useState('');
  const [isUploadingCert, setIsUploadingCert] = useState(false);

  const [confirmAction, setConfirmAction] = useState<{
    type: 'restart' | 'shutdown' | 'disenroll';
    device: MdmDeviceRecord;
  } | null>(null);

  const [lockTarget, setLockTarget] = useState<MdmDeviceRecord | null>(null);
  const [lockPin, setLockPin] = useState('');
  const [lockMessage, setLockMessage] = useState('This Mac has been locked by IT.');

  const [eraseTarget, setEraseTarget] = useState<MdmDeviceRecord | null>(null);
  const [erasePin, setErasePin] = useState('');

  // Policy Builder States
  const [customProfileFile, setCustomProfileFile] = useState<File | null>(null);
  const [enableFirewall, setEnableFirewall] = useState(true);
  const [enableStealthMode, setEnableStealthMode] = useState(true);
  const [enforceGatekeeper, setEnforceGatekeeper] = useState(true);
  const [lockAgentLoginItem, setLockAgentLoginItem] = useState(true);
  const [minPasscodeLength, setMinPasscodeLength] = useState(8);
  const [maxInactivityMinutes, setMaxInactivityMinutes] = useState(15);

  const [allowAirDrop, setAllowAirDrop] = useState(true);
  const [allowCloudDocumentSync, setAllowCloudDocumentSync] = useState(true);
  const [allowCamera, setAllowCamera] = useState(true);
  const [allowSafariAutoFill, setAllowSafariAutoFill] = useState(true);
  const [osUpdateDeferralDays, setOsUpdateDeferralDays] = useState(0);

  const [wifiSsid, setWifiSsid] = useState('');
  const [wifiEncryption, setWifiEncryption] = useState('WPA2');
  const [wifiPassword, setWifiPassword] = useState('');
  const [wifiAutoJoin, setWifiAutoJoin] = useState(true);
  const [wifiHidden, setWifiHidden] = useState(false);

  const [vpnName, setVpnName] = useState('Zepwire Corporate VPN');
  const [vpnServer, setVpnServer] = useState('');
  const [vpnRemoteId, setVpnRemoteId] = useState('');
  const [vpnLocalId, setVpnLocalId] = useState('zepwire-client');
  const [vpnSharedSecret, setVpnSharedSecret] = useState('');

  const [proxyType, setProxyType] = useState<'Manual' | 'Auto'>('Manual');
  const [proxyServer, setProxyServer] = useState('');
  const [proxyPort, setProxyPort] = useState('8080');
  const [proxyPacUrl, setProxyPacUrl] = useState('');

  const [saveTemplateName, setSaveTemplateName] = useState('');
  const [pkgUrl, setPkgUrl] = useState('');
  const [pkgTitle, setPkgTitle] = useState('');
  const [pkgBundleId, setPkgBundleId] = useState('');
  const [pkgVersion] = useState('1.0');
  const [pkgSha256] = useState('');
  const [catalogSearch, setCatalogSearch] = useState('');
  const [installedAppsSearch, setInstalledAppsSearch] = useState('');
  const [catalogCategory, setCatalogCategory] = useState<string>('All');
  const [selectedCatalogApp, setSelectedCatalogApp] = useState<MdmCatalogApp | null>(null);

  // Local User Account Management
  const [newUserName, setNewUserName] = useState('');
  const [newUserFullName, setNewUserFullName] = useState('');
  const [newUserPassword, setNewUserPassword] = useState('');
  const [newUserIsAdmin, setNewUserIsAdmin] = useState(false);

  const [unlockUserName, setUnlockUserName] = useState('');
  const [resetPwdTarget, setResetPwdTarget] = useState<string | null>(null);
  const [resetNewPassword, setResetNewPassword] = useState('');
  const [resetAdminUser, setResetAdminUser] = useState('');
  const [resetAdminPassword, setResetAdminPassword] = useState('');

  const [roleTarget, setRoleTarget] = useState<string | null>(null);
  const [editUserTarget, setEditUserTarget] = useState<{ userName: string; fullName: string; isLoggedIn: boolean } | null>(null);
  const [editNewUserName, setEditNewUserName] = useState('');
  const [editNewFullName, setEditNewFullName] = useState('');
  const [deleteUserTarget, setDeleteUserTarget] = useState<string | null>(null);

  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const nextOrg = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setActiveOrgId(nextOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

  const activeDevice = useMemo(() => {
    if (!selectedUdid) return null;
    return devices.find(d => d.udid === selectedUdid) || null;
  }, [devices, selectedUdid]);

  const loadCommands = useCallback(async (udid: string) => {
    try {
      setIsLoadingCommands(true);
      const cmds = await api.getMdmDeviceCommands(udid);
      setCommands(cmds);
    } catch {
      setCommands([]);
    } finally {
      setIsLoadingCommands(false);
    }
  }, []);

  const loadData = useCallback(async () => {
    try {
      setIsLoading(true);
      const org = activeOrgId || adminUser?.organizationId;
      const [cfg, devs, tpls] = await Promise.all([
        api.getMdmConfig(org),
        api.getMdmDevices(org),
        api.getMdmTemplates(org).catch(() => []),
      ]);
      setConfig(cfg);
      setDevices(devs);
      setTemplates(tpls);

      if (devs.length > 0 && !targetUdidForGlobalPush) {
        const firstEnrolled = devs.find(d => d.status === 'Enrolled') || devs[0];
        setTargetUdidForGlobalPush(firstEnrolled.udid);
      }

      if (selectedUdid) {
        const stillExists = devs.find(d => d.udid === selectedUdid);
        if (stillExists) {
          loadCommands(stillExists.udid);
        } else {
          setSelectedUdid(null);
          setCommands([]);
        }
      }

      // Load combined logs for Audit section
      if (devs.length > 0) {
        const logsArrays = await Promise.all(
          devs.slice(0, 10).map(async d => {
            try {
              const list = await api.getMdmDeviceCommands(d.udid);
              return list.map((c: any) => ({ ...c, deviceName: d.deviceName || d.modelName || d.serialNumber || d.udid }));
            } catch {
              return [];
            }
          })
        );
        const merged = logsArrays
          .flat()
          .sort((a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime())
          .slice(0, 50);
        setAllLogs(merged);
      } else {
        setAllLogs([]);
      }
    } catch (err: any) {
      setBanner({ text: err.message || 'Failed to load MDM state', type: 'error' });
    } finally {
      setIsLoading(false);
    }
  }, [activeOrgId, adminUser, selectedUdid, targetUdidForGlobalPush, loadCommands]);

  useEffect(() => {
    sessionStorage.setItem('zepwire_mdm_rail', railSection);
  }, [railSection]);

  useEffect(() => {
    if (selectedUdid) {
      sessionStorage.setItem('zepwire_mdm_udid', selectedUdid);
    } else {
      sessionStorage.removeItem('zepwire_mdm_udid');
    }
  }, [selectedUdid]);

  useEffect(() => {
    sessionStorage.setItem('zepwire_mdm_device_tab', deviceTab);
  }, [deviceTab]);

  useEffect(() => {
    sessionStorage.setItem('zepwire_mdm_policy_sub_tab', policySubTab);
  }, [policySubTab]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  useEffect(() => {
    setInstalledAppsSearch('');
    if (activeDevice?.udid) {
      setDeviceCmdPage(1);
      loadCommands(activeDevice.udid);
    }
  }, [activeDevice?.udid, loadCommands]);

  const handleCopy = (key: string, value: string) => {
    navigator.clipboard?.writeText(value);
    setCopiedId(key);
    setTimeout(() => setCopiedId(prev => (prev === key ? null : prev)), 1500);
  };

  const handleUploadPushCert = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!certFile) return;
    try {
      setIsUploadingCert(true);
      const org = activeOrgId || adminUser?.organizationId;
      const res = await api.uploadMdmPushCert(certFile, certPassword, org);
      setConfig(res);
      setShowCertModal(false);
      setCertFile(null);
      setCertPassword('');
      setBanner({ text: `APNs Push Certificate installed (Topic: ${res.pushTopic})`, type: 'success' });
    } catch (err: any) {
      setBanner({ text: err.message || 'Failed to upload push certificate', type: 'error' });
    } finally {
      setIsUploadingCert(false);
    }
  };

  const handleDownloadEnrollProfile = () => {
    const org = activeOrgId || adminUser?.organizationId || '';
    const query = org ? `?organizationId=${encodeURIComponent(org)}` : '';
    window.open(`/api/Mdm/enroll-profile${query}`, '_blank', 'noreferrer');
  };

  const runDeviceAction = async (fn: () => Promise<any>) => {
    try {
      const res = await fn();
      setBanner({ text: res?.message || 'MDM command queued.', type: res?.pushed === false ? 'error' : 'success' });
      await loadData();
    } catch (err: any) {
      setBanner({ text: err.message || 'MDM action failed', type: 'error' });
    }
  };

  const filteredDevices = useMemo(() => {
    return devices.filter(d => {
      if (statusFilter !== 'All' && d.status !== statusFilter) return false;
      if (!searchText.trim()) return true;
      const q = searchText.toLowerCase().trim();
      return (
        (d.deviceName && d.deviceName.toLowerCase().includes(q)) ||
        (d.serialNumber && d.serialNumber.toLowerCase().includes(q)) ||
        d.udid.toLowerCase().includes(q)
      );
    });
  }, [devices, searchText, statusFilter]);

  const enrolledDevices = useMemo(() => devices.filter(d => d.status === 'Enrolled'), [devices]);

  const securityAlertCount = useMemo(() => {
    return enrolledDevices.filter(d => !d.fileVaultEnabled || d.sipEnabled === false).length;
  }, [enrolledDevices]);

  const installedProfiles = useMemo(() => {
    if (!activeDevice?.installedProfilesJson) return [];
    try {
      return JSON.parse(activeDevice.installedProfilesJson) as any[];
    } catch {
      return [];
    }
  }, [activeDevice]);

  const availableUpdates = useMemo(() => {
    if (!activeDevice?.availableUpdatesJson) return [];
    try {
      return JSON.parse(activeDevice.availableUpdatesJson) as any[];
    } catch {
      return [];
    }
  }, [activeDevice]);

  const localUsers = useMemo(() => {
    if (!activeDevice?.usersJson) return [];
    try {
      return JSON.parse(activeDevice.usersJson) as any[];
    } catch {
      return [];
    }
  }, [activeDevice]);

  const installedApps = useMemo(() => {
    if (!activeDevice?.installedAppsJson) return [];
    try {
      return JSON.parse(activeDevice.installedAppsJson) as any[];
    } catch {
      return [];
    }
  }, [activeDevice]);

  const filteredInstalledApps = useMemo(() => {
    const q = installedAppsSearch.trim().toLowerCase();
    if (!q) return installedApps;
    return installedApps.filter((app: any) =>
      String(app.name ?? app.Name ?? '').toLowerCase().includes(q) ||
      String(app.identifier ?? app.Identifier ?? '').toLowerCase().includes(q) ||
      String(app.shortVersion ?? app.ShortVersion ?? '').toLowerCase().includes(q) ||
      String(app.version ?? app.Version ?? '').toLowerCase().includes(q)
    );
  }, [installedApps, installedAppsSearch]);

  const managedAppsMap = useMemo(() => {
    const map = new Map<string, string>();
    if (!activeDevice?.managedAppsJson) return map;
    try {
      const list = JSON.parse(activeDevice.managedAppsJson) as Array<{ identifier?: string; status?: string }>;
      for (const item of list) {
        if (item.identifier) {
          map.set(item.identifier.toLowerCase(), item.status || 'Managed');
        }
      }
    } catch {
      // ignore malformed JSON
    }
    return map;
  }, [activeDevice]);

  const installedCerts = useMemo(() => {
    if (!activeDevice?.installedCertsJson) return [];
    try {
      return JSON.parse(activeDevice.installedCertsJson) as any[];
    } catch {
      return [];
    }
  }, [activeDevice]);

  const exportComplianceCsv = () => {
    const headers = [
      'Device Name',
      'Serial Number',
      'UDID',
      'OS Version',
      'Build Version',
      'Status',
      'FileVault Enabled',
      'SIP Enabled',
      'Supervised',
      'Activation Lock Bypass',
      'Last Check-In',
    ];
    const rows = devices.map(d => [
      d.deviceName || d.modelName || 'Mac',
      d.serialNumber || '',
      d.udid,
      d.osVersion || '',
      d.buildVersion || '',
      d.status,
      d.fileVaultEnabled ? 'Yes' : 'No',
      d.sipEnabled === true ? 'Enabled' : d.sipEnabled === false ? 'Disabled' : 'Unknown',
      d.isSupervised === true ? 'Yes' : d.isSupervised === false ? 'No' : 'Unknown',
      d.activationLockBypassCode ? 'Escrowed' : 'None',
      d.lastCheckIn || '',
    ]);
    const csv = buildCsvDocument(headers, rows);
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `zepwire-mdm-compliance-${new Date().toISOString().slice(0, 10)}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  };

  const paginatedDeviceCommands = useMemo(() => {
    const start = (deviceCmdPage - 1) * deviceCmdPageSize;
    return commands.slice(start, start + deviceCmdPageSize);
  }, [commands, deviceCmdPage, deviceCmdPageSize]);

  const paginatedAllLogs = useMemo(() => {
    const start = (auditPage - 1) * auditPageSize;
    return allLogs.slice(start, start + auditPageSize);
  }, [allLogs, auditPage, auditPageSize]);

  const isHttps = typeof window !== 'undefined' && window.location.protocol === 'https:';
  const isEnrolled = activeDevice?.status === 'Enrolled';

  const railItems: Array<{
    id: MdmRailSection;
    label: string;
    icon: React.ComponentType<any>;
    badge?: string | number;
    badgeTone?: 'neutral' | 'amber';
  }> = [
      { id: 'devices', label: 'Enrolled Devices', icon: Laptop, badge: devices.length, badgeTone: 'neutral' },
      { id: 'enrollment', label: 'Enrollment & ABM', icon: CloudCog },
      { id: 'profiles', label: 'Profiles & Policies', icon: Sliders, badge: templates.length || undefined, badgeTone: 'neutral' },
      { id: 'apps', label: 'Apps & PKG Deploy', icon: Package },
      { id: 'updates', label: 'OS Updates', icon: ArrowUpCircle },
      { id: 'security', label: 'Security & Compliance', icon: ShieldCheck, badge: securityAlertCount || undefined, badgeTone: 'amber' },
      { id: 'certs', label: 'Certificates & SCEP', icon: Award },
      { id: 'logs', label: 'MDM Audit & Logs', icon: History },
    ];

  const deviceDetailTabs: Array<{ id: DeviceDetailTab; label: string; icon: React.ComponentType<any>; count?: number }> = [
    { id: 'policies', label: 'Policies & Profiles', icon: Sliders },
    { id: 'profiles', label: 'Installed Profiles', icon: FileCode2, count: installedProfiles.length || undefined },
    { id: 'apps', label: 'Installed Apps', icon: Package, count: installedApps.length || undefined },
    { id: 'certs', label: 'Certificates', icon: Award, count: installedCerts.length || undefined },
    { id: 'updates', label: 'Software Updates', icon: ArrowUpCircle, count: availableUpdates.length || undefined },
    { id: 'users', label: 'Users & Accounts', icon: Users, count: localUsers.length || undefined },
    { id: 'deploy', label: 'Deploy PKG', icon: Package },
    { id: 'commands', label: 'Command Log', icon: History, count: commands.length || undefined },
  ];

  const pushTargetUdid = activeDevice?.udid || targetUdidForGlobalPush;

  return (
    <div className="w-full flex flex-col lg:flex-row lg:h-[calc(100dvh-3.5rem)] lg:overflow-hidden -my-5 md:-my-6 -mx-2 sm:-mx-4">
      {/* MDM Secondary Side Panel (Matches Sidebar & Topbar Liquid Glass UI) */}
      <div className="w-full lg:w-60 shrink-0 lg:h-full p-3 pt-6 lg:pt-6 pb-6 lg:pr-0">
        <nav
          aria-label="Apple MDM Global Configuration"
          className="w-full lg:h-full lg:overflow-y-auto [scrollbar-width:none] [-ms-overflow-style:none] [&::-webkit-scrollbar]:hidden rounded-[20px] border apple-glass-chrome p-3 flex flex-col gap-3"
          style={{ borderColor: 'var(--border)' }}
        >
          <div className="px-2 pt-1 pb-2.5 border-b border-[var(--border)] flex items-center justify-between gap-2">
            <div>
              <div className="text-xs font-semibold text-[var(--text-primary)]">Apple MDM</div>
              <div className="text-[11px] text-[var(--text-muted)]">Global Configuration</div>
            </div>
            <span
              className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full border text-[10px] font-medium ${config?.hasPushCert
                  ? 'bg-emerald-500/10 border-emerald-500/20 text-emerald-600 dark:text-emerald-400'
                  : 'bg-amber-500/10 border-amber-500/20 text-amber-600 dark:text-amber-400'
                }`}
            >
              <span
                className={`w-1.5 h-1.5 rounded-full ${config?.hasPushCert ? 'bg-emerald-500' : 'bg-amber-500'}`}
                aria-hidden="true"
              />
              <span>APNs</span>
            </span>
          </div>

          <div className="space-y-1">
            {railItems.map(item => {
              const Icon = item.icon;
              const active = railSection === item.id && !activeDevice;
              return (
                <button
                  key={item.id}
                  type="button"
                  aria-current={active ? 'page' : undefined}
                  onClick={() => {
                    setRailSection(item.id);
                    setSelectedUdid(null);
                  }}
                  className={`w-full h-9 px-2.5 rounded-[12px] flex items-center justify-between gap-2 text-left text-[13px] transition-[background-color,color,transform] duration-150 ease-out active:scale-[0.98] motion-reduce:transition-none motion-reduce:active:scale-100 relative cursor-pointer focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-[var(--ring)] ${active
                      ? 'font-medium'
                      : 'font-normal text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
                    }`}
                  style={{
                    backgroundColor: active ? 'var(--sidebar-active-bg)' : 'transparent',
                    color: active ? 'var(--sidebar-active-txt)' : undefined,
                    boxShadow: active ? 'inset 0 1px 0 rgba(255, 255, 255, 0.06)' : undefined,
                  }}
                >
                  {active && (
                    <span
                      className="absolute left-0 top-1.5 bottom-1.5 w-1 rounded-r-full"
                      style={{ backgroundColor: 'var(--sidebar-active-ind)' }}
                    />
                  )}
                  <span className="flex items-center gap-2.5 min-w-0">
                    <Icon
                      size={15}
                      strokeWidth={1.6}
                      style={{ color: active ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)', flexShrink: 0 }}
                    />
                    <span className="truncate">{item.label}</span>
                  </span>
                  {item.badge !== undefined ? (
                    <span
                      className={`font-mono text-[11px] px-1.5 py-0.5 rounded-full tabular-nums ${item.badgeTone === 'amber'
                          ? 'bg-amber-500/15 text-amber-600 dark:text-amber-400'
                          : 'bg-white/10 text-[var(--text-primary)]'
                        }`}
                    >
                      {item.badge}
                    </span>
                  ) : (
                    <ChevronRight size={14} style={{ color: active ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)', opacity: 0.7 }} className="shrink-0" />
                  )}
                </button>
              );
            })}
          </div>
        </nav>
      </div>

      {/* Right Workspace */}
      <main
        className="flex-1 min-w-0 lg:h-full lg:overflow-y-auto [scrollbar-width:none] [-ms-overflow-style:none] [&::-webkit-scrollbar]:hidden p-5 sm:p-6 pb-14 flex flex-col gap-5 lg:[mask-image:linear-gradient(to_bottom,transparent_0px,black_12px,black_calc(100%-32px),transparent_100%)]"
      >
        {/* HTTPS Requirement Notice */}
        {!isHttps && (
          <div className="p-3.5 rounded-xl border border-amber-500/25 bg-amber-500/8 text-amber-700 dark:text-amber-400 text-xs flex items-start gap-2.5">
            <AlertTriangle size={16} className="shrink-0 mt-0.5" />
            <div>
              <span className="font-semibold">HTTPS required for macOS enrollment:</span> Viewing over{' '}
              <code className="font-mono">{window.location.protocol}</code>. macOS requires a trusted HTTPS endpoint (such as{' '}
              <code className="font-mono">https://api.zepwire.com</code> or a Cloudflare Tunnel) to enroll MDM profiles.
            </div>
          </div>
        )}

        {/* Feedback Banner */}
        {banner && (
          <div
            role="alert"
            className={`px-3.5 py-2.5 rounded-xl border text-xs font-medium flex items-center justify-between gap-3 ${banner.type === 'success'
                ? 'bg-emerald-500/10 border-emerald-500/25 text-emerald-700 dark:text-emerald-400'
                : 'bg-rose-500/10 border-rose-500/25 text-rose-700 dark:text-rose-400'
              }`}
          >
            <span>{banner.text}</span>
            <button
              type="button"
              aria-label="Dismiss notification"
              onClick={() => setBanner(null)}
              className="p-1 rounded-md opacity-70 hover:opacity-100 transition-opacity cursor-pointer"
            >
              <X size={14} />
            </button>
          </div>
        )}

        {/* Top Header Bar with Horizontal Divider */}
        <header className="pb-4 border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-4">
          <div className="min-w-0">
            {activeDevice ? (
              <div className="space-y-1">
                <div className="flex items-center gap-2 text-xs font-semibold select-none text-[var(--text-muted)]">
                  <button
                    type="button"
                    onClick={() => setSelectedUdid(null)}
                    className="hover:underline cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
                  >
                    Enrolled Devices
                  </button>
                  <span className="font-mono text-[11px]">\</span>
                  <span className="text-[var(--text-primary)] font-bold">
                    {activeDevice.deviceName || activeDevice.modelName || activeDevice.udid}
                  </span>
                </div>
                <div className="flex items-center gap-2.5 flex-wrap">
                  <h1 className="text-lg font-semibold text-[var(--text-primary)] tracking-tight m-0">
                    {activeDevice.deviceName || activeDevice.modelName || 'Managed Mac'}
                  </h1>
                  <Badge variant={isEnrolled ? 'success' : 'danger'} size="sm" dot>
                    {activeDevice.status}
                  </Badge>
                  <span className="text-xs font-mono tabular-nums text-[var(--text-muted)]">
                    {activeDevice.serialNumber || 'Pending sync'} · macOS {activeDevice.osVersion || '—'}
                  </span>
                </div>
              </div>
            ) : (
              <div>
                <h1 className="text-[18px] font-semibold text-[var(--text-primary)] tracking-tight m-0">
                  {sectionMeta[railSection].title}
                </h1>
                <p className="text-xs text-[var(--text-muted)] mt-0.5 m-0">
                  {sectionMeta[railSection].subtitle}
                </p>
              </div>
            )}
          </div>

          <div className="flex flex-wrap items-center gap-2 shrink-0">
            {activeDevice ? (
              <>
                <Button variant="secondary" size="sm" onClick={() => setSelectedUdid(null)}>
                  Back to Devices
                </Button>
                {isEnrolled && (
                  <Button
                    variant="primary"
                    size="sm"
                    icon={RefreshCw}
                    onClick={() => runDeviceAction(() => api.syncMdmDevice(activeDevice.udid))}
                  >
                    Sync Mac
                  </Button>
                )}
              </>
            ) : (
              <>
                <Button variant="secondary" size="sm" icon={RefreshCw} onClick={loadData}>
                  Refresh
                </Button>
                <Button
                  variant="primary"
                  size="sm"
                  icon={Plus}
                  disabled={!config?.hasPushCert}
                  onClick={handleDownloadEnrollProfile}
                >
                  Enroll Device
                </Button>
              </>
            )}
          </div>
        </header>

        {/* LEVEL 2: Selected Device Hardware-Details-Style Workspace */}
        {activeDevice ? (
          <div className="space-y-5">
            {/* Two-Column Posture Card */}
            <section className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-2xl p-6 shadow-xs">
              <div className="grid grid-cols-1 md:grid-cols-2 gap-x-12 gap-y-6">
                <div className="space-y-3">
                  <h4 className="text-[11px] font-semibold text-[var(--text-muted)] border-b border-[var(--border)] pb-2">
                    Device &amp; Enrollment
                  </h4>
                  <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                    <span className="text-[var(--text-muted)]">Model</span>
                    <span className="font-semibold text-[var(--text-primary)]">{activeDevice.modelName || activeDevice.model || 'Apple Mac'}</span>
                  </div>
                  <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                    <span className="text-[var(--text-muted)]">macOS Version</span>
                    <span className="font-mono font-semibold tabular-nums">
                      {activeDevice.osVersion || '—'} {activeDevice.buildVersion ? `(${activeDevice.buildVersion})` : ''}
                    </span>
                  </div>
                  <div className="flex justify-between items-center gap-3 text-xs border-b border-[var(--border)]/45 pb-2">
                    <span className="text-[var(--text-muted)] shrink-0">Hardware UDID</span>
                    <span className="inline-flex items-center gap-1.5 min-w-0">
                      <code className="font-mono text-[11px] truncate max-w-[210px]" title={activeDevice.udid}>{activeDevice.udid}</code>
                      <button type="button" aria-label="Copy UDID" onClick={() => handleCopy(activeDevice.udid, activeDevice.udid)} className="text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer">
                        {copiedId === activeDevice.udid ? <Check size={12} className="text-emerald-500" /> : <Copy size={12} />}
                      </button>
                    </span>
                  </div>
                  <div className="flex justify-between items-center text-xs pb-1">
                    <span className="text-[var(--text-muted)]">Storage (Free / Total)</span>
                    <span className="font-mono tabular-nums">
                      {activeDevice.availableDeviceCapacityGb != null && activeDevice.totalDeviceCapacityGb != null
                        ? `${activeDevice.availableDeviceCapacityGb} GB / ${activeDevice.totalDeviceCapacityGb} GB`
                        : 'Pending sync'}
                    </span>
                  </div>
                </div>

                <div className="space-y-3">
                  <h4 className="text-[11px] font-semibold text-[var(--text-muted)] border-b border-[var(--border)] pb-2">
                    Security &amp; MDM Posture
                  </h4>
                  <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                    <span className="text-[var(--text-muted)]">FileVault 2</span>
                    <Badge variant={activeDevice.fileVaultEnabled ? 'success' : 'neutral'} size="sm" dot>
                      {activeDevice.fileVaultEnabled ? 'Enabled' : 'Unknown'}
                    </Badge>
                  </div>
                  <div className="flex justify-between items-center gap-3 text-xs border-b border-[var(--border)]/45 pb-2">
                    <span className="text-[var(--text-muted)] shrink-0">Recovery Key</span>
                    {activeDevice.fileVaultRecoveryKey ? (
                      <span className="inline-flex items-center gap-1.5 min-w-0">
                        <code className="font-mono text-[11px] select-all truncate max-w-[190px]">{activeDevice.fileVaultRecoveryKey}</code>
                        <button type="button" aria-label="Copy recovery key" onClick={() => handleCopy('fv-key', activeDevice.fileVaultRecoveryKey!)} className="text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer">
                          {copiedId === 'fv-key' ? <Check size={12} className="text-emerald-500" /> : <Copy size={12} />}
                        </button>
                      </span>
                    ) : (
                      <span className="text-[var(--text-muted)]">Not escrowed</span>
                    )}
                  </div>
                  <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                    <span className="text-[var(--text-muted)]">System Integrity Protection (SIP)</span>
                    {typeof activeDevice.sipEnabled === 'boolean' ? (
                      <Badge variant={activeDevice.sipEnabled ? 'success' : 'warning'} size="sm">
                        {activeDevice.sipEnabled ? 'Enabled' : 'Disabled'}
                      </Badge>
                    ) : (
                      <span className="text-[var(--text-muted)]">Pending sync</span>
                    )}
                  </div>
                  <div className="flex justify-between items-center text-xs pb-1">
                    <span className="text-[var(--text-muted)]">Last Check-In</span>
                    <span className="font-mono tabular-nums">{formatDateTime(activeDevice.lastCheckIn)}</span>
                  </div>
                </div>
              </div>

              {/* Remote Actions */}
              {isEnrolled ? (
                <div className="mt-5 pt-4 border-t border-[var(--border)] space-y-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="flex flex-wrap items-center gap-2">
                      <Button size="sm" variant="secondary" icon={ShieldCheck} onClick={() => runDeviceAction(() => api.pushMdmPppc(activeDevice.udid))}>
                        Push PPPC
                      </Button>
                      <Button size="sm" variant="secondary" icon={KeyRound} onClick={() => runDeviceAction(() => api.pushMdmFileVault(activeDevice.udid))}>
                        Enforce FileVault
                      </Button>
                      <Button
                        size="sm"
                        variant="secondary"
                        icon={KeyRound}
                        disabled={activeDevice.isSupervised === false || activeDevice.activationLockManageable === false}
                        title={
                          activeDevice.isSupervised === false
                            ? 'Requires a Supervised Mac (ABM/ADE or Apple Configurator)'
                            : activeDevice.activationLockManageable === false
                              ? 'Activation Lock is not manageable on this Mac'
                              : 'Retrieve Activation Lock Bypass Code'
                        }
                        onClick={() => runDeviceAction(() => api.getMdmActivationLockBypass(activeDevice.udid))}
                      >
                        Bypass Code
                      </Button>
                      <Button size="sm" variant="secondary" icon={RotateCcw} onClick={() => setConfirmAction({ type: 'restart', device: activeDevice })}>
                        Restart…
                      </Button>
                      <Button size="sm" variant="secondary" icon={Power} onClick={() => setConfirmAction({ type: 'shutdown', device: activeDevice })}>
                        Shut Down…
                      </Button>
                      <Button size="sm" variant="secondary" icon={Lock} onClick={() => { setLockTarget(activeDevice); setLockPin(''); }}>
                        Lock…
                      </Button>
                      <Button size="sm" variant="outline" icon={UserMinus} onClick={() => setConfirmAction({ type: 'disenroll', device: activeDevice })}>
                        Disenroll…
                      </Button>
                    </div>
                    <Button size="sm" variant="danger" icon={Trash2} onClick={() => { setEraseTarget(activeDevice); setErasePin(''); }}>
                      Erase Mac…
                    </Button>
                  </div>
                  {activeDevice.activationLockBypassCode && (
                    <div className="px-3 py-2 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] flex flex-wrap items-center justify-between gap-2 text-xs">
                      <span className="text-[var(--text-muted)]">Activation Lock Bypass Code:</span>
                      <div className="flex items-center gap-2">
                        <code className="font-mono text-[var(--text-primary)] select-all">{activeDevice.activationLockBypassCode}</code>
                        <button
                          type="button"
                          onClick={() => handleCopy('bypass-code', activeDevice.activationLockBypassCode!)}
                          className="text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                          title="Copy Bypass Code"
                        >
                          {copiedId === 'bypass-code' ? <Check size={13} /> : <Copy size={13} />}
                        </button>
                      </div>
                    </div>
                  )}
                </div>
              ) : (
                <div className="mt-5 pt-4 border-t border-[var(--border)] flex items-center justify-between">
                  <span className="text-xs text-[var(--text-muted)]">Device is disenrolled from MDM.</span>
                  <Button
                    size="sm"
                    variant="ghost"
                    icon={Trash2}
                    onClick={() => runDeviceAction(async () => { await api.deleteMdmDevice(activeDevice.udid); return { message: 'Removed disenrolled device record.' }; })}
                  >
                    Remove Record
                  </Button>
                </div>
              )}
            </section>

            {/* Device Detail Tabs */}
            <section className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-2xl shadow-xs overflow-hidden">
              <div
                role="tablist"
                aria-label="Device MDM tabs"
                className="flex items-center gap-1 overflow-x-auto px-4 border-b border-[var(--border)] bg-[var(--input-bg)]"
              >
                {deviceDetailTabs.map(tab => {
                  const Icon = tab.icon;
                  const active = deviceTab === tab.id;
                  return (
                    <button
                      key={tab.id}
                      role="tab"
                      type="button"
                      aria-selected={active}
                      onClick={() => setDeviceTab(tab.id)}
                      className={`relative shrink-0 h-11 px-3 text-xs font-medium inline-flex items-center gap-1.5 cursor-pointer transition-colors ${active
                          ? 'text-[var(--text-primary)] after:content-[""] after:absolute after:inset-x-0 after:bottom-0 after:h-[2px] after:bg-[var(--accent)]'
                          : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                        }`}
                    >
                      <Icon size={14} />
                      <span>{tab.label}</span>
                      {tab.count !== undefined && (
                        <span className="text-[10px] font-mono tabular-nums px-1.5 py-0.5 rounded bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-muted)]">
                          {tab.count}
                        </span>
                      )}
                    </button>
                  );
                })}
              </div>

              <div className="p-6">
                {deviceTab === 'policies' && (
                  <div className="space-y-4">
                    <div className="flex items-center gap-2 overflow-x-auto">
                      {[
                        { id: 'security', label: 'Security & Firewall', icon: Shield },
                        { id: 'restrictions', label: 'Restrictions', icon: Sliders },
                        { id: 'wifi', label: 'Wi-Fi', icon: Wifi },
                        { id: 'vpn', label: 'VPN (IKEv2)', icon: Network },
                        { id: 'proxy', label: 'HTTP Proxy', icon: Globe },
                        { id: 'custom', label: 'Custom .mobileconfig', icon: FilePlus2 },
                      ].map(sub => {
                        const SubIcon = sub.icon;
                        const active = policySubTab === sub.id;
                        return (
                          <button
                            key={sub.id}
                            type="button"
                            onClick={() => setPolicySubTab(sub.id as any)}
                            className={`squircle shrink-0 h-8 px-3 rounded-[9px] text-xs font-medium inline-flex items-center gap-1.5 border cursor-pointer transition-colors ${active
                                ? 'bg-[var(--accent)] text-[var(--accent-fg)] border-transparent'
                                : 'bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)] hover:text-[var(--text-primary)]'
                              }`}
                          >
                            <SubIcon size={13} />
                            <span>{sub.label}</span>
                          </button>
                        );
                      })}
                    </div>

                    {policySubTab === 'security' && (
                      <div className="space-y-4">
                        <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                          <MacSwitch label="macOS Firewall" description="Block incoming unauthorized connections" checked={enableFirewall} onChange={setEnableFirewall} />
                          <MacSwitch label="Firewall Stealth Mode" description="Ignore unauthenticated ICMP & port scans" checked={enableStealthMode} onChange={setEnableStealthMode} />
                          <MacSwitch label="Enforce Gatekeeper" description="Allow App Store & identified developers" checked={enforceGatekeeper} onChange={setEnforceGatekeeper} />
                          <MacSwitch label="Lock Zepwire Login Item" description="Prevent disabling background agent" checked={lockAgentLoginItem} onChange={setLockAgentLoginItem} />
                        </div>
                        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3 max-w-lg">
                          <Input label="Min Passcode Length" type="number" min={0} max={32} value={String(minPasscodeLength)} onChange={e => setMinPasscodeLength(Number(e.target.value) || 0)} />
                          <Input label="Auto-Lock Idle (minutes)" type="number" min={0} max={120} value={String(maxInactivityMinutes)} onChange={e => setMaxInactivityMinutes(Number(e.target.value) || 0)} />
                        </div>
                        <Button
                          variant="primary"
                          disabled={!isEnrolled}
                          onClick={() =>
                            runDeviceAction(() =>
                              api.pushMdmSecurityPolicy(activeDevice.udid, {
                                enableFirewall,
                                enableStealthMode,
                                enforceGatekeeper,
                                minPasscodeLength,
                                maxInactivityMinutes,
                                lockAgentLoginItem,
                              })
                            )
                          }
                        >
                          Push Security Policy
                        </Button>
                      </div>
                    )}

                    {policySubTab === 'restrictions' && (
                      <div className="space-y-4">
                        <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                          <MacSwitch label="Allow AirDrop" checked={allowAirDrop} onChange={setAllowAirDrop} />
                          <MacSwitch label="Allow iCloud Drive Sync" checked={allowCloudDocumentSync} onChange={setAllowCloudDocumentSync} />
                          <MacSwitch label="Allow Camera" checked={allowCamera} onChange={setAllowCamera} />
                          <MacSwitch label="Allow Safari AutoFill" checked={allowSafariAutoFill} onChange={setAllowSafariAutoFill} />
                        </div>
                        <div className="max-w-xs">
                          <Input label="Defer macOS Updates (Days)" type="number" min={0} max={90} value={String(osUpdateDeferralDays)} onChange={e => setOsUpdateDeferralDays(Number(e.target.value) || 0)} />
                        </div>
                        <Button
                          variant="primary"
                          disabled={!isEnrolled}
                          onClick={() =>
                            runDeviceAction(() =>
                              api.pushMdmRestrictions(activeDevice.udid, {
                                allowAirDrop,
                                allowCloudDocumentSync,
                                allowCamera,
                                allowSafariAutoFill,
                                osUpdateDeferralDays,
                              })
                            )
                          }
                        >
                          Push Restrictions
                        </Button>
                      </div>
                    )}

                    {policySubTab === 'wifi' && (
                      <div className="space-y-4 max-w-2xl">
                        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                          <Input label="Network Name (SSID)" placeholder="Corp-WiFi" value={wifiSsid} onChange={e => setWifiSsid(e.target.value)} />
                          <div className="space-y-1.5">
                            <label className="block text-xs font-semibold text-[var(--text-primary)]">Security</label>
                            <CustomSelect
                              value={wifiEncryption}
                              options={[
                                { value: 'WPA2', label: 'WPA2 Personal' },
                                { value: 'WPA3', label: 'WPA3 Personal' },
                                { value: 'Any', label: 'WPA / WPA2 / WPA3' },
                                { value: 'None', label: 'Open (None)' },
                              ]}
                              onChange={setWifiEncryption}
                            />
                          </div>
                        </div>
                        {wifiEncryption !== 'None' && (
                          <Input label="Wi-Fi Password" type="password" value={wifiPassword} onChange={e => setWifiPassword(e.target.value)} />
                        )}
                        <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                          <MacSwitch label="Auto-Join" checked={wifiAutoJoin} onChange={setWifiAutoJoin} />
                          <MacSwitch label="Hidden Network" checked={wifiHidden} onChange={setWifiHidden} />
                        </div>
                        <Button
                          variant="primary"
                          disabled={!isEnrolled || !wifiSsid.trim()}
                          onClick={() =>
                            runDeviceAction(() =>
                              api.pushMdmWifi(activeDevice.udid, {
                                ssid: wifiSsid.trim(),
                                encryptionType: wifiEncryption,
                                password: wifiPassword,
                                autoJoin: wifiAutoJoin,
                                isHidden: wifiHidden,
                              })
                            )
                          }
                        >
                          Push Wi-Fi Profile
                        </Button>
                      </div>
                    )}

                    {policySubTab === 'vpn' && (
                      <div className="space-y-4 max-w-2xl">
                        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                          <Input label="Connection Name" placeholder="Zepwire Corporate VPN" value={vpnName} onChange={e => setVpnName(e.target.value)} />
                          <Input label="VPN Server Address" placeholder="vpn.company.com" value={vpnServer} onChange={e => setVpnServer(e.target.value)} />
                          <Input label="Remote Identifier" placeholder="vpn.company.com" value={vpnRemoteId} onChange={e => setVpnRemoteId(e.target.value)} />
                          <Input label="Local Identifier" placeholder="zepwire-client" value={vpnLocalId} onChange={e => setVpnLocalId(e.target.value)} />
                        </div>
                        <Input label="IKEv2 Shared Secret" type="password" value={vpnSharedSecret} onChange={e => setVpnSharedSecret(e.target.value)} />
                        <Button
                          variant="primary"
                          disabled={!isEnrolled || !vpnServer.trim()}
                          onClick={() =>
                            runDeviceAction(() =>
                              api.pushMdmVpn(activeDevice.udid, {
                                name: vpnName.trim() || 'Zepwire VPN',
                                serverAddress: vpnServer.trim(),
                                remoteIdentifier: vpnRemoteId.trim() || vpnServer.trim(),
                                localIdentifier: vpnLocalId.trim() || 'zepwire-client',
                                sharedSecret: vpnSharedSecret,
                              })
                            )
                          }
                        >
                          Push VPN Profile
                        </Button>
                      </div>
                    )}

                    {policySubTab === 'proxy' && (
                      <div className="space-y-4 max-w-2xl">
                        <CustomSelect
                          label="Proxy Mode"
                          value={proxyType}
                          options={[
                            { value: 'Manual', label: 'Manual HTTP Proxy' },
                            { value: 'Auto', label: 'Auto PAC URL' },
                          ]}
                          onChange={(val) => setProxyType(val as 'Manual' | 'Auto')}
                        />
                        {proxyType === 'Manual' ? (
                          <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                            <div className="sm:col-span-2">
                              <Input label="Proxy Server" placeholder="proxy.company.internal" value={proxyServer} onChange={e => setProxyServer(e.target.value)} />
                            </div>
                            <Input label="Port" type="number" value={proxyPort} onChange={e => setProxyPort(e.target.value)} />
                          </div>
                        ) : (
                          <Input label="PAC Configuration URL" placeholder="https://proxy.company.internal/proxy.pac" value={proxyPacUrl} onChange={e => setProxyPacUrl(e.target.value)} />
                        )}
                        <Button
                          variant="primary"
                          disabled={!isEnrolled || (proxyType === 'Manual' ? !proxyServer.trim() : !proxyPacUrl.trim())}
                          onClick={() =>
                            runDeviceAction(() =>
                              api.pushMdmProxy(activeDevice.udid, {
                                proxyType,
                                proxyServer: proxyServer.trim() || undefined,
                                proxyPort: Number(proxyPort) || 8080,
                                pacUrl: proxyPacUrl.trim() || undefined,
                              })
                            )
                          }
                        >
                          Push Global HTTP Proxy
                        </Button>
                      </div>
                    )}

                    {policySubTab === 'custom' && (
                      <div className="space-y-4 max-w-lg">
                        <input
                          type="file"
                          accept=".mobileconfig"
                          onChange={(e) => setCustomProfileFile(e.target.files?.[0] || null)}
                          className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-3 py-2 text-xs text-[var(--text-primary)]"
                        />
                        <Button
                          variant="primary"
                          disabled={!isEnrolled || !customProfileFile}
                          onClick={() => {
                            if (!customProfileFile) return;
                            const file = customProfileFile;
                            setCustomProfileFile(null);
                            runDeviceAction(() => api.pushMdmCustomProfile(activeDevice.udid, file));
                          }}
                        >
                          Push Custom Profile
                        </Button>
                      </div>
                    )}
                  </div>
                )}

                {deviceTab === 'profiles' && (
                  <div className="space-y-4">
                    <div className="flex items-center justify-between">
                      <span className="text-xs font-semibold">Installed Configuration Profiles</span>
                      <Button size="sm" variant="secondary" icon={RefreshCw} disabled={!isEnrolled} onClick={() => runDeviceAction(() => api.refreshMdmProfiles(activeDevice.udid))}>
                        Refresh List
                      </Button>
                    </div>
                    {installedProfiles.length === 0 ? (
                      <div className="p-8 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] text-center text-xs text-[var(--text-muted)]">
                        No profile inventory synced yet. Click Refresh List.
                      </div>
                    ) : (
                      <div className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-xl overflow-hidden">
                        {installedProfiles.map((p: any, idx: number) => (
                          <div key={p.identifier || idx} className="p-3.5 flex items-center justify-between gap-3">
                            <div className="min-w-0">
                              <div className="text-xs font-medium truncate">{p.displayName || p.identifier}</div>
                              <div className="text-[11px] font-mono text-[var(--text-muted)] truncate">{p.identifier}</div>
                            </div>
                            {p.identifier && p.identifier !== 'com.zepwire.mdm.profile' ? (
                              <Button size="sm" variant="ghost" disabled={!isEnrolled} onClick={() => runDeviceAction(() => api.removeMdmProfile(activeDevice.udid, p.identifier))}>
                                Remove
                              </Button>
                            ) : (
                              <Badge variant="accent" size="sm">MDM Root</Badge>
                            )}
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                )}

                {deviceTab === 'updates' && (
                  <div className="space-y-4">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-xs font-semibold">macOS Software Updates</span>
                      <div className="flex items-center gap-2">
                        <Button size="sm" variant="secondary" icon={RefreshCw} disabled={!isEnrolled} onClick={() => runDeviceAction(() => api.checkMdmUpdates(activeDevice.udid))}>
                          Check Updates
                        </Button>
                        <Button size="sm" variant="primary" icon={ArrowUpCircle} disabled={!isEnrolled} onClick={() => runDeviceAction(() => api.installMdmUpdates(activeDevice.udid))}>
                          Update All
                        </Button>
                      </div>
                    </div>
                    {availableUpdates.length === 0 ? (
                      <div className="p-8 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] text-center text-xs text-[var(--text-muted)]">
                        No pending updates reported. Click Check Updates to scan.
                      </div>
                    ) : (
                      <div className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-xl overflow-hidden">
                        {availableUpdates.map((u: any, idx: number) => (
                          <div key={u.productKey || idx} className="p-3.5 flex items-center justify-between gap-3">
                            <div className="min-w-0">
                              <div className="text-xs font-medium truncate">{u.humanReadableName || `macOS ${u.version}`}</div>
                              <div className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                                {u.version} ({u.build}) · {u.productKey}
                              </div>
                            </div>
                            <Button size="sm" variant="secondary" disabled={!isEnrolled} onClick={() => runDeviceAction(() => api.installMdmUpdates(activeDevice.udid, u.productKey))}>
                              Install
                            </Button>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                )}

                {deviceTab === 'users' && (
                  <div className="space-y-6">
                    {/* Local Users Inventory & MDM Unlock */}
                    <div className="space-y-3">
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <div>
                          <h3 className="text-xs font-semibold text-[var(--text-primary)]">Local macOS User Accounts</h3>
                          <p className="text-[11px] text-[var(--text-muted)] mt-0.5">
                            Unlock locked accounts natively via MDM, or reset passwords via Zepwire Agent.
                          </p>
                        </div>
                        <div className="flex items-center gap-2">
                          <div className="flex items-center gap-1.5">
                            <input
                              type="text"
                              placeholder="Username to unlock"
                              value={unlockUserName}
                              onChange={e => setUnlockUserName(e.target.value)}
                              className="h-8 px-2.5 bg-[var(--input-bg)] border border-[var(--border)] rounded-[8px] text-xs w-40 focus:outline-none focus:border-[var(--input-focus-border)]"
                            />
                            <Button
                              size="sm"
                              variant="secondary"
                              icon={Unlock}
                              disabled={!isEnrolled || !unlockUserName.trim()}
                              onClick={() => {
                                const u = unlockUserName.trim();
                                setUnlockUserName('');
                                runDeviceAction(() => api.unlockMdmUser(activeDevice.udid, u));
                              }}
                            >
                              Unlock
                            </Button>
                          </div>
                          <Button
                            size="sm"
                            variant="secondary"
                            icon={RefreshCw}
                            disabled={!isEnrolled}
                            onClick={() => runDeviceAction(() => api.refreshMdmUsers(activeDevice.udid))}
                          >
                            Refresh Users
                          </Button>
                        </div>
                      </div>

                      {localUsers.length === 0 ? (
                        <div className="p-6 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] text-center text-xs text-[var(--text-muted)]">
                          No user inventory synced yet. Click <strong>Refresh Users</strong> to query local accounts via MDM.
                        </div>
                      ) : (
                        <div className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-xl overflow-hidden">
                          {localUsers.map((u: any, idx: number) => (
                            <div key={u.userName || idx} className="p-3.5 flex flex-wrap items-center justify-between gap-3">
                              <div className="min-w-0">
                                <div className="text-xs font-medium text-[var(--text-primary)] flex items-center gap-2">
                                  <span>{u.fullName || u.userName}</span>
                                  <code className="text-[11px] font-mono text-[var(--text-muted)]">@{u.userName}</code>
                                  {u.isLoggedIn && <Badge variant="success" size="sm">Logged In</Badge>}
                                  {u.hasSecureToken && <Badge variant="accent" size="sm">Secure Token</Badge>}
                                </div>
                                <div className="text-[11px] font-mono tabular-nums text-[var(--text-muted)] mt-0.5">
                                  UID {u.uid || '—'}{u.mobileAccount ? ' · Mobile Account' : ' · Local Account'}
                                </div>
                              </div>
                              <div className="flex flex-wrap items-center gap-1.5">
                                <Button
                                  size="sm"
                                  variant="secondary"
                                  icon={Unlock}
                                  disabled={!isEnrolled}
                                  onClick={() => runDeviceAction(() => api.unlockMdmUser(activeDevice.udid, u.userName))}
                                >
                                  Unlock
                                </Button>
                                <Button
                                  size="sm"
                                  variant="secondary"
                                  icon={Shield}
                                  onClick={() => setRoleTarget(u.userName)}
                                >
                                  Group…
                                </Button>
                                <Button
                                  size="sm"
                                  variant="secondary"
                                  onClick={() => {
                                    setEditUserTarget({
                                      userName: u.userName,
                                      fullName: u.fullName || '',
                                      isLoggedIn: Boolean(u.isLoggedIn),
                                    });
                                    setEditNewUserName(u.userName);
                                    setEditNewFullName(u.fullName || '');
                                  }}
                                >
                                  Edit…
                                </Button>
                                <Button
                                  size="sm"
                                  variant="secondary"
                                  icon={KeyRound}
                                  onClick={() => {
                                    setResetPwdTarget(u.userName);
                                    setResetNewPassword('');
                                    setResetAdminUser('');
                                    setResetAdminPassword('');
                                  }}
                                >
                                  Reset Password…
                                </Button>
                                <Button
                                  size="sm"
                                  variant="ghost"
                                  icon={Trash2}
                                  disabled={Boolean(u.isLoggedIn)}
                                  title={u.isLoggedIn ? 'Cannot delete a currently logged-in user' : `Delete @${u.userName}`}
                                  onClick={() => setDeleteUserTarget(u.userName)}
                                >
                                  Delete
                                </Button>
                              </div>
                            </div>
                          ))}
                        </div>
                      )}
                    </div>

                    {/* Create New Local User (Zepwire Agent) */}
                    <div className="p-4 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] space-y-3.5">
                      <div className="flex items-center gap-2">
                        <UserPlus size={15} className="text-[var(--text-muted)]" />
                        <div>
                          <div className="text-xs font-semibold text-[var(--text-primary)]">Create New Local Account</div>
                          <div className="text-[11px] text-[var(--text-muted)]">
                            Creates a local macOS user via the online Zepwire Agent (<code className="font-mono">sysadminctl</code>).
                          </div>
                        </div>
                      </div>
                      <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                        <Input label="Short Username" placeholder="jdoe" value={newUserName} onChange={e => setNewUserName(e.target.value)} />
                        <Input label="Full Name" placeholder="Jane Doe" value={newUserFullName} onChange={e => setNewUserFullName(e.target.value)} />
                        <Input label="Password" type="password" value={newUserPassword} onChange={e => setNewUserPassword(e.target.value)} />
                      </div>
                      <div className="flex flex-wrap items-center justify-between gap-3">
                        <div className="w-64">
                          <MacSwitch label="Administrator Privileges" checked={newUserIsAdmin} onChange={setNewUserIsAdmin} />
                        </div>
                        <Button
                          variant="primary"
                          icon={UserPlus}
                          disabled={!newUserName.trim() || !newUserPassword}
                          onClick={() => {
                            const payload = {
                              userName: newUserName.trim(),
                              fullName: newUserFullName.trim() || newUserName.trim(),
                              password: newUserPassword,
                              isAdmin: newUserIsAdmin,
                            };
                            setNewUserName('');
                            setNewUserFullName('');
                            setNewUserPassword('');
                            runDeviceAction(() => api.createMdmLocalUser(activeDevice.udid, payload));
                          }}
                        >
                          Create Account
                        </Button>
                      </div>
                    </div>
                  </div>
                )}

                {deviceTab === 'apps' && (
                  <div className="space-y-4">
                    <div className="flex flex-wrap items-center justify-between gap-3">
                      <div className="flex items-baseline gap-2">
                        <span className="text-xs font-semibold text-[var(--text-primary)]">Installed Applications</span>
                        {installedApps.length > 0 && (
                          <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                            {installedAppsSearch.trim()
                              ? `${filteredInstalledApps.length} / ${installedApps.length}`
                              : installedApps.length}
                          </span>
                        )}
                      </div>
                      <div className="flex items-center gap-2 flex-1 sm:flex-initial justify-end">
                        {installedApps.length > 0 && (
                          <div className="relative w-full sm:w-64 h-8 flex items-center bg-[var(--input-bg)] border border-[var(--border)] rounded-[8px] transition-colors duration-150 focus-within:bg-[var(--bg-surface)] focus-within:border-[var(--input-focus-border)] focus-within:shadow-[0_0_0_3px_var(--input-focus-ring)]">
                            <Search size={14} strokeWidth={1.5} className="ml-2.5 shrink-0 text-[var(--text-muted)] pointer-events-none" />
                            <input
                              type="text"
                              value={installedAppsSearch}
                              onChange={e => setInstalledAppsSearch(e.target.value)}
                              onKeyDown={e => {
                                if (e.key === 'Escape' && installedAppsSearch) {
                                  e.preventDefault();
                                  setInstalledAppsSearch('');
                                }
                              }}
                              autoComplete="off"
                              spellCheck={false}
                              placeholder="Search apps"
                              aria-label="Search installed applications"
                              className="min-w-0 flex-1 h-full bg-transparent px-2 text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none"
                            />
                            {installedAppsSearch && (
                              <button
                                type="button"
                                aria-label="Clear search"
                                onClick={() => setInstalledAppsSearch('')}
                                className="mr-1.5 w-4 h-4 rounded-full bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] inline-flex items-center justify-center shrink-0 cursor-pointer active:scale-90 transition-transform duration-100 ease-out"
                              >
                                <X size={10} strokeWidth={1.75} />
                              </button>
                            )}
                          </div>
                        )}
                        <Button
                          size="sm"
                          variant="secondary"
                          icon={RefreshCw}
                          disabled={!isEnrolled}
                          className="shrink-0 active:scale-[0.97] transition-transform duration-100 ease-out"
                          onClick={() => runDeviceAction(() => api.refreshMdmApps(activeDevice.udid))}
                        >
                          Refresh Apps
                        </Button>
                      </div>
                    </div>
                    {installedApps.length === 0 ? (
                      <div className="p-8 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] text-center text-xs text-[var(--text-muted)]">
                        No application inventory synced yet. Click Refresh Apps
                      </div>
                    ) : filteredInstalledApps.length === 0 ? (
                      <div className="p-8 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] text-center text-xs text-[var(--text-muted)]">
                        No applications match "{installedAppsSearch.trim()}"
                      </div>
                    ) : (
                      <div key={installedAppsSearch.trim().toLowerCase()} className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-xl overflow-hidden max-h-[460px] overflow-y-auto scroll-edge-y">
                        {filteredInstalledApps.map((app: any, idx: number) => {
                          const appId = String(app.identifier ?? app.Identifier ?? '');
                          const appName = String(app.name ?? app.Name ?? appId);
                          const appVer = String(app.shortVersion ?? app.ShortVersion ?? app.version ?? app.Version ?? '');
                          const appSize = Number(app.bundleSize ?? app.BundleSize ?? 0);
                          const managedStatus = appId ? managedAppsMap.get(appId.toLowerCase()) : undefined;
                          const isManaged = Boolean(managedStatus);
                          const hasManagedInventory = activeDevice.managedAppsJson != null;

                          return (
                            <div key={`${appId || 'app'}-${appName}-${idx}`} className="p-3.5 flex items-center justify-between gap-3 hover:bg-[var(--input-bg)]/50 transition-colors duration-100">
                              <div className="min-w-0">
                                <div className="text-xs font-medium truncate flex items-center gap-2">
                                  <span className="truncate">{appName}</span>
                                  {appVer && (
                                    <span className="text-[11px] font-mono text-[var(--text-muted)] shrink-0">v{appVer}</span>
                                  )}
                                  {isManaged && (
                                    <Badge variant="accent" size="sm">Managed</Badge>
                                  )}
                                </div>
                                <div className="text-[11px] font-mono text-[var(--text-muted)] truncate">
                                  {appId || '—'}
                                  {appSize > 0 && ` · ${(appSize / (1024 * 1024)).toFixed(1)} MB`}
                                </div>
                              </div>
                              {appId && (
                                isManaged || !hasManagedInventory ? (
                                  <Button
                                    size="sm"
                                    variant="ghost"
                                    disabled={!isEnrolled}
                                    className="shrink-0 active:scale-[0.97] transition-transform duration-100 ease-out"
                                    onClick={() => runDeviceAction(() => api.removeMdmApp(activeDevice.udid, appId))}
                                  >
                                    Remove
                                  </Button>
                                ) : (
                                  <span className="text-[11px] text-[var(--text-muted)] shrink-0">
                                    {appId.startsWith('com.apple.') ? 'System' : 'Local'}
                                  </span>
                                )
                              )}
                            </div>
                          );
                        })}
                      </div>
                    )}
                  </div>
                )}

                {deviceTab === 'certs' && (
                  <div className="space-y-4">
                    <div className="flex items-center justify-between">
                      <span className="text-xs font-semibold">Installed Certificates</span>
                      <Button size="sm" variant="secondary" icon={RefreshCw} disabled={!isEnrolled} onClick={() => runDeviceAction(() => api.refreshMdmCerts(activeDevice.udid))}>
                        Refresh Certificates
                      </Button>
                    </div>
                    {installedCerts.length === 0 ? (
                      <div className="p-8 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] text-center text-xs text-[var(--text-muted)]">
                        No certificate inventory synced yet. Click Refresh Certificates.
                      </div>
                    ) : (
                      <div className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-xl overflow-hidden max-h-[460px] overflow-y-auto">
                        {installedCerts.map((cert: any, idx: number) => (
                          <div key={`${cert.commonName}-${idx}`} className="p-3.5 flex items-center justify-between gap-3">
                            <div className="text-xs font-medium truncate">{cert.commonName}</div>
                            <Badge variant={cert.isIdentity ? 'accent' : 'neutral'} size="sm">
                              {cert.isIdentity ? 'Identity' : 'Certificate'}
                            </Badge>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                )}

                {deviceTab === 'deploy' && (
                  <div className="space-y-4 max-w-2xl">
                    <CustomSelect
                      label="Quick-fill from Enterprise App Catalog (Optional)"
                      value={selectedCatalogApp?.id || ''}
                      options={[
                        { value: '', label: 'Custom .pkg URL…' },
                        ...MDM_APP_CATALOG.map(app => ({
                          value: app.id,
                          label: `${app.name} (${app.pkgUrl ? 'Direct .pkg' : app.packageFormat})`,
                        })),
                      ]}
                      onChange={(id) => {
                        const found = MDM_APP_CATALOG.find(a => a.id === id) || null;
                        setSelectedCatalogApp(found);
                        if (found) {
                          setPkgTitle(found.name);
                          setPkgBundleId(found.bundleId.startsWith('/') ? '' : found.bundleId);
                          setPkgUrl(found.pkgUrl || '');
                        }
                      }}
                    />
                    <Input label="HTTPS Package URL (.pkg)" placeholder="https://zoom.us/client/latest/ZoomInstallerIT.pkg" value={pkgUrl} onChange={e => setPkgUrl(e.target.value)} />
                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                      <Input label="Package Title (Optional)" placeholder="Zoom" value={pkgTitle} onChange={e => setPkgTitle(e.target.value)} />
                      <Input label="Bundle Identifier (Optional)" placeholder="Auto-detected from .pkg if blank" value={pkgBundleId} onChange={e => setPkgBundleId(e.target.value)} />
                    </div>
                    <Button
                      variant="primary"
                      icon={Package}
                      disabled={!isEnrolled || !pkgUrl.trim().startsWith('https://')}
                      onClick={() =>
                        runDeviceAction(() =>
                          api.installMdmApp({
                            udids: [activeDevice.udid],
                            pkgUrl: pkgUrl.trim(),
                            title: pkgTitle.trim() || undefined,
                            bundleId: pkgBundleId.trim() || undefined,
                            bundleVersion: pkgVersion.trim() || undefined,
                            sha256: pkgSha256.trim() || undefined,
                          })
                        )
                      }
                    >
                      Deploy Package to {activeDevice.deviceName || 'Mac'}
                    </Button>
                  </div>
                )}

                {deviceTab === 'commands' && (
                  <div className="space-y-3">
                    <div className="flex items-center justify-between">
                      <span className="text-xs font-semibold">Command Queue &amp; History</span>
                      <Button size="sm" variant="secondary" icon={RefreshCw} onClick={() => loadCommands(activeDevice.udid)}>
                        Refresh Log
                      </Button>
                    </div>
                    {isLoadingCommands ? (
                      <p className="text-xs text-[var(--text-muted)]">Loading commands…</p>
                    ) : commands.length === 0 ? (
                      <div className="p-8 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] text-center text-xs text-[var(--text-muted)]">
                        No commands sent yet.
                      </div>
                    ) : (
                      <div className="border border-[var(--border)] rounded-xl overflow-hidden">
                        <div className="max-h-[420px] overflow-y-auto overscroll-contain [scrollbar-width:none] [-ms-overflow-style:none] [&::-webkit-scrollbar]:hidden divide-y divide-[var(--border)]">
                          {paginatedDeviceCommands.map(cmd => (
                            <div key={cmd.id} className="p-3.5 flex items-start justify-between gap-3">
                              <div className="min-w-0">
                                <div className="text-xs font-medium">{cmd.displayLabel}</div>
                                <div className="text-[11px] font-mono tabular-nums text-[var(--text-muted)] mt-0.5">
                                  {cmd.requestType} · {formatDateTime(cmd.createdAt)}
                                </div>
                                {cmd.errorMessage && <div className="text-[11px] text-rose-500 mt-1">{cmd.errorMessage}</div>}
                              </div>
                              <Badge size="sm" dot variant={cmd.status === 'Acknowledged' ? 'success' : cmd.status === 'Error' ? 'danger' : 'warning'}>
                                {cmd.status}
                              </Badge>
                            </div>
                          ))}
                        </div>
                        <TablePagination
                          currentPage={deviceCmdPage}
                          totalItems={commands.length}
                          pageSize={deviceCmdPageSize}
                          onPageChange={setDeviceCmdPage}
                          onPageSizeChange={setDeviceCmdPageSize}
                          itemLabel="commands"
                        />
                      </div>
                    )}
                  </div>
                )}
              </div>
            </section>
          </div>
        ) : (
          /* LEVEL 1: Rail Section Views */
          <>
            {railSection === 'devices' && (
              <section className="flex flex-col gap-4">
                {/* Filter, Inline Bulk Actions & Search Toolbar */}
                <div className="flex flex-wrap items-center justify-between gap-2.5">
                  <div
                    role="group"
                    aria-label="Filter devices by enrollment status"
                    className="h-9 p-[3px] inline-flex items-center gap-0.5 rounded-[10px] bg-[var(--bg-surface)] border border-[var(--border)] shrink-0"
                  >
                    {[
                      { id: 'All', label: `All (${devices.length})` },
                      { id: 'Enrolled', label: `Enrolled (${enrolledDevices.length})` },
                      { id: 'Disenrolled', label: `Disenrolled (${devices.length - enrolledDevices.length})` },
                    ].map(f => (
                      <button
                        key={f.id}
                        type="button"
                        aria-pressed={statusFilter === f.id}
                        onClick={() => setStatusFilter(f.id as any)}
                        className={`h-7 px-2.5 rounded-[7px] text-[11px] font-medium transition-colors cursor-pointer ${statusFilter === f.id
                            ? 'bg-[var(--bg-hover)] text-[var(--text-primary)] shadow-2xs'
                            : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                          }`}
                      >
                        {f.label}
                      </button>
                    ))}
                  </div>

                  {bulkSelectedUdids.length > 0 && (
                    <div
                      role="toolbar"
                      aria-label="Bulk device actions"
                      className="h-9 p-[3px] inline-flex items-center gap-0.5 rounded-[10px] border border-[var(--border)] bg-[var(--bg-surface)] animate-in fade-in duration-150 motion-reduce:animate-none"
                    >
                      <span className="h-7 px-2.5 rounded-[7px] bg-[var(--accent-bg)] text-[var(--accent)] text-[11px] font-semibold font-mono tabular-nums inline-flex items-center">
                        {bulkSelectedUdids.length} selected
                      </span>
                      <span className="h-4 w-px bg-[var(--border)] mx-0.5" aria-hidden="true" />
                      <button
                        type="button"
                        onClick={() => runDeviceAction(() => api.bulkMdmAction(bulkSelectedUdids, 'sync'))}
                        className="h-7 px-2.5 rounded-[7px] text-[11px] font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors inline-flex items-center gap-1.5 cursor-pointer active:scale-[0.98] motion-reduce:active:scale-100"
                      >
                        <RefreshCw size={12} className="text-[var(--text-muted)]" />
                        <span>Sync</span>
                      </button>
                      <button
                        type="button"
                        onClick={() => runDeviceAction(() => api.bulkMdmAction(bulkSelectedUdids, 'push-pppc'))}
                        className="h-7 px-2.5 rounded-[7px] text-[11px] font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors inline-flex items-center gap-1.5 cursor-pointer active:scale-[0.98] motion-reduce:active:scale-100"
                      >
                        <ShieldCheck size={12} className="text-[var(--text-muted)]" />
                        <span>Push PPPC</span>
                      </button>
                      <button
                        type="button"
                        onClick={() => runDeviceAction(() => api.bulkMdmAction(bulkSelectedUdids, 'push-filevault'))}
                        className="h-7 px-2.5 rounded-[7px] text-[11px] font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors inline-flex items-center gap-1.5 cursor-pointer active:scale-[0.98] motion-reduce:active:scale-100"
                      >
                        <KeyRound size={12} className="text-[var(--text-muted)]" />
                        <span>FileVault</span>
                      </button>
                      <button
                        type="button"
                        onClick={() => runDeviceAction(() => api.bulkMdmAction(bulkSelectedUdids, 'check-updates'))}
                        className="h-7 px-2.5 rounded-[7px] text-[11px] font-medium text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors inline-flex items-center gap-1.5 cursor-pointer active:scale-[0.98] motion-reduce:active:scale-100"
                      >
                        <ArrowUpCircle size={12} className="text-[var(--text-muted)]" />
                        <span>Check Updates</span>
                      </button>
                      <span className="h-4 w-px bg-[var(--border)] mx-0.5" aria-hidden="true" />
                      <button
                        type="button"
                        onClick={() => setBulkSelectedUdids([])}
                        className="h-7 px-2.5 rounded-[7px] text-[11px] font-medium text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                      >
                        Clear
                      </button>
                    </div>
                  )}

                  <div className="relative shrink-0">
                    <Search size={14} className="text-[var(--text-muted)] absolute left-2.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                    <input
                      type="search"
                      placeholder="Filter hostname, serial, UDID…"
                      aria-label="Filter enrolled devices"
                      value={searchText}
                      onChange={e => setSearchText(e.target.value)}
                      className="w-60 h-9 rounded-[10px] border border-[var(--border)] bg-[var(--bg-surface)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] pl-8 pr-3 focus:outline-none focus:border-[var(--input-focus-border)]"
                    />
                  </div>
                </div>

                <div className="rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden shadow-xs">
                  {isLoading ? (
                    <div className="p-12 text-center text-xs text-[var(--text-muted)]">Loading enrolled devices…</div>
                  ) : filteredDevices.length === 0 ? (
                    <div className="p-12 text-center space-y-2">
                      <p className="text-xs font-semibold text-[var(--text-primary)]">No MDM-enrolled Macs yet</p>
                      <p className="text-[11px] text-[var(--text-muted)] max-w-md mx-auto">
                        {config?.hasPushCert
                          ? 'Click Enroll Device above to download Zepwire-MDM-Enroll.mobileconfig and install it in macOS System Settings.'
                          : 'Go to Certificates & SCEP in the left rail to upload your Apple APNs Push Certificate (.p12) first.'}
                      </p>
                    </div>
                  ) : (
                    <div tabIndex={0} role="region" aria-label="Enrolled Apple MDM devices" className="overflow-x-auto">
                      <table className="w-full text-left border-collapse text-xs">
                        <thead className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[11px] font-medium text-[var(--text-muted)]">
                          <tr>
                            <th scope="col" className="py-2.5 pl-4 pr-2 w-8">
                              <input
                                type="checkbox"
                                aria-label="Select all enrolled Macs"
                                className="accent-[var(--accent)] cursor-pointer"
                                checked={
                                  filteredDevices.some(d => d.status === 'Enrolled') &&
                                  filteredDevices.filter(d => d.status === 'Enrolled').every(d => bulkSelectedUdids.includes(d.udid))
                                }
                                onChange={e => {
                                  const enrolled = filteredDevices.filter(d => d.status === 'Enrolled').map(d => d.udid);
                                  setBulkSelectedUdids(e.target.checked ? enrolled : []);
                                }}
                              />
                            </th>
                            <th scope="col" className="px-4 py-2.5 font-medium">Device</th>
                            <th scope="col" className="px-3 py-2.5 font-medium">OS Version</th>
                            <th scope="col" className="px-3 py-2.5 font-medium">Security Posture</th>
                            <th scope="col" className="px-3 py-2.5 font-medium">Status</th>
                            <th scope="col" className="px-3 py-2.5 font-medium">Last Check-In</th>
                            <th scope="col" className="px-4 py-2.5 text-right font-medium">Action</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-[var(--border)]">
                          {filteredDevices.map(dev => {
                            const devEnrolled = dev.status === 'Enrolled';
                            const compliant = dev.fileVaultEnabled && dev.sipEnabled !== false;
                            return (
                              <tr
                                key={dev.udid}
                                onClick={() => {
                                  setSelectedUdid(dev.udid);
                                  setDeviceTab('policies');
                                }}
                                className="hover:bg-[var(--bg-hover)] transition-colors duration-150 cursor-pointer"
                              >
                                <td className="py-3 pl-4 pr-2 align-middle" onClick={e => e.stopPropagation()}>
                                  {devEnrolled && (
                                    <input
                                      type="checkbox"
                                      aria-label={`Select ${dev.deviceName || 'Mac'}`}
                                      className="accent-[var(--accent)] cursor-pointer"
                                      checked={bulkSelectedUdids.includes(dev.udid)}
                                      onChange={e =>
                                        setBulkSelectedUdids(prev =>
                                          e.target.checked ? [...prev, dev.udid] : prev.filter(id => id !== dev.udid)
                                        )
                                      }
                                    />
                                  )}
                                </td>
                                <td className="px-4 py-3 align-middle">
                                  <div className="flex items-center gap-3">
                                    <div className="w-8 h-8 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center shrink-0">
                                      <Laptop size={15} className="text-[var(--text-muted)]" />
                                    </div>
                                    <div>
                                      <div className="font-medium text-[var(--text-primary)]">{dev.deviceName || dev.modelName || 'Mac'}</div>
                                      <div className="font-mono text-[11px] text-[var(--text-muted)] tabular-nums">
                                        {dev.serialNumber || 'Pending sync'} · {dev.modelName || dev.model || 'Apple Mac'}
                                      </div>
                                    </div>
                                  </div>
                                </td>
                                <td className="px-3 py-3 font-mono text-[11px] tabular-nums whitespace-nowrap align-middle">
                                  macOS {dev.osVersion || '—'}
                                </td>
                                <td className="px-3 py-3 whitespace-nowrap align-middle">
                                  <Badge variant={compliant ? 'success' : 'warning'} size="sm" dot>
                                    {compliant ? 'Compliant' : 'Needs Review'}
                                  </Badge>
                                </td>
                                <td className="px-3 py-3 whitespace-nowrap align-middle">
                                  <Badge variant={devEnrolled ? 'success' : 'danger'} size="sm" dot>
                                    {dev.status}
                                  </Badge>
                                </td>
                                <td className="px-3 py-3 font-mono text-[11px] text-[var(--text-muted)] tabular-nums whitespace-nowrap align-middle">
                                  {formatDateTime(dev.lastCheckIn)}
                                </td>
                                <td className="px-4 py-3 text-right whitespace-nowrap align-middle">
                                  <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] text-[11px] font-medium text-[var(--text-primary)]">
                                    <span>Manage</span>
                                    <ChevronRight size={13} />
                                  </span>
                                </td>
                              </tr>
                            );
                          })}
                        </tbody>
                      </table>
                    </div>
                  )}
                </div>
              </section>
            )}

            {railSection === 'enrollment' && (
              <section className="rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] p-6 space-y-5">
                <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
                  <div>
                    <h3 className="text-sm font-semibold text-[var(--text-primary)]">macOS Profile Enrollment</h3>
                    <p className="text-xs text-[var(--text-muted)] mt-0.5">
                      Download <code className="font-mono">Zepwire-MDM-Enroll.mobileconfig</code> and install it in System Settings → Device Management.
                    </p>
                  </div>
                  <Button variant="primary" size="sm" icon={Download} disabled={!config?.hasPushCert} onClick={handleDownloadEnrollProfile}>
                    Download Enrollment Profile
                  </Button>
                </div>

                {config?.hasPushCert && (
                  <MacSwitch
                    label="Auto-push Full Disk Access & Accessibility (PPPC) on Enroll"
                    description="Automatically pushes Zepwire-Permissions.mobileconfig and any Auto-enroll templates when a Mac enrolls"
                    checked={config.autoPushPppcOnEnroll ?? true}
                    onChange={async nextVal => {
                      try {
                        const org = activeOrgId || adminUser?.organizationId;
                        await api.updateMdmSettings(nextVal, org);
                        setConfig(prev => (prev ? { ...prev, autoPushPppcOnEnroll: nextVal } : prev));
                        setBanner({ text: `Auto-push PPPC on enroll ${nextVal ? 'enabled' : 'disabled'}.`, type: 'success' });
                      } catch (err: any) {
                        setBanner({ text: err.message || 'Failed to update setting', type: 'error' });
                      }
                    }}
                  />
                )}
              </section>
            )}

            {railSection === 'profiles' && (
              <section className="space-y-5">
                {templates.length > 0 && (
                  <div className="rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] p-5 space-y-3">
                    <div className="flex items-center justify-between">
                      <h3 className="text-xs font-semibold text-[var(--text-primary)]">Saved Policy Templates ({templates.length})</h3>
                      <span className="text-[11px] text-[var(--text-muted)]">Deploy applies to all enrolled Macs</span>
                    </div>
                    <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
                      {templates.map(tpl => (
                        <div key={tpl.id} className="p-3.5 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] flex flex-col justify-between gap-3">
                          <div className="flex items-start justify-between gap-2">
                            <div className="min-w-0">
                              <div className="text-xs font-semibold truncate">{tpl.name}</div>
                              <div className="flex items-center gap-1.5 mt-1">
                                <Badge variant="neutral" size="sm">{tpl.policyType}</Badge>
                                {tpl.autoApplyOnEnroll && <Badge variant="accent" size="sm">Auto-Enroll</Badge>}
                              </div>
                            </div>
                            <button
                              type="button"
                              onClick={() => runDeviceAction(async () => { await api.deleteMdmTemplate(tpl.id); return { message: `Deleted template '${tpl.name}'.` }; })}
                              className="p-1 text-[var(--text-muted)] hover:text-rose-500 cursor-pointer"
                            >
                              <Trash2 size={13} />
                            </button>
                          </div>
                          <div className="flex items-center justify-between pt-2 border-t border-[var(--border)]">
                            <button
                              type="button"
                              role="switch"
                              aria-checked={tpl.autoApplyOnEnroll}
                              onClick={() => runDeviceAction(async () => { await api.updateMdmTemplate(tpl.id, { autoApplyOnEnroll: !tpl.autoApplyOnEnroll }); return { message: 'Updated template.' }; })}
                              className="text-[11px] text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                            >
                              Auto-enroll: {tpl.autoApplyOnEnroll ? 'On' : 'Off'}
                            </button>
                            <Button size="sm" variant="secondary" icon={Send} onClick={() => runDeviceAction(() => api.deployMdmTemplate(tpl.id, []))}>
                              Deploy All
                            </Button>
                          </div>
                        </div>
                      ))}
                    </div>
                  </div>
                )}

                <div className="rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] p-5 space-y-4">
                  <div className="flex flex-wrap items-center justify-between gap-3">
                    <h3 className="text-xs font-semibold text-[var(--text-primary)]">Policy Builder</h3>
                    {enrolledDevices.length > 0 && (
                      <div className="w-60">
                        <CustomSelect
                          value={pushTargetUdid}
                          options={enrolledDevices.map(d => ({ value: d.udid, label: d.deviceName || d.serialNumber || d.udid }))}
                          onChange={setTargetUdidForGlobalPush}
                        />
                      </div>
                    )}
                  </div>
                  <div className="flex items-center gap-2 overflow-x-auto">
                    {[
                      { id: 'security', label: 'Security & Firewall', icon: Shield },
                      { id: 'restrictions', label: 'Restrictions', icon: Sliders },
                      { id: 'wifi', label: 'Wi-Fi', icon: Wifi },
                      { id: 'vpn', label: 'VPN (IKEv2)', icon: Network },
                      { id: 'proxy', label: 'HTTP Proxy', icon: Globe },
                    ].map(sub => {
                      const SubIcon = sub.icon;
                      const active = policySubTab === sub.id;
                      return (
                        <button
                          key={sub.id}
                          type="button"
                          onClick={() => setPolicySubTab(sub.id as any)}
                          className={`squircle h-8 px-3 rounded-[9px] text-xs font-medium inline-flex items-center gap-1.5 border cursor-pointer ${active ? 'bg-[var(--accent)] text-[var(--accent-fg)] border-transparent' : 'bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]'
                            }`}
                        >
                          <SubIcon size={13} />
                          <span>{sub.label}</span>
                        </button>
                      );
                    })}
                  </div>

                  {policySubTab === 'security' && (
                    <div className="space-y-4">
                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                        <MacSwitch label="macOS Firewall" checked={enableFirewall} onChange={setEnableFirewall} />
                        <MacSwitch label="Firewall Stealth Mode" checked={enableStealthMode} onChange={setEnableStealthMode} />
                        <MacSwitch label="Enforce Gatekeeper" checked={enforceGatekeeper} onChange={setEnforceGatekeeper} />
                        <MacSwitch label="Lock Zepwire Login Item" checked={lockAgentLoginItem} onChange={setLockAgentLoginItem} />
                      </div>
                      <div className="flex flex-wrap items-center justify-between gap-3 pt-2 border-t border-[var(--border)]">
                        <div className="flex items-center gap-2">
                          <input
                            type="text"
                            placeholder="Save as template…"
                            value={saveTemplateName}
                            onChange={e => setSaveTemplateName(e.target.value)}
                            className="h-8 px-2.5 bg-[var(--input-bg)] border border-[var(--border)] rounded-[8px] text-xs w-48"
                          />
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={!saveTemplateName.trim()}
                            onClick={() => {
                              const name = saveTemplateName.trim();
                              setSaveTemplateName('');
                              runDeviceAction(async () => {
                                await api.createMdmTemplate({
                                  name,
                                  policyType: 'security',
                                  payloadJson: JSON.stringify({ enableFirewall, enableStealthMode, enforceGatekeeper, minPasscodeLength, maxInactivityMinutes, lockAgentLoginItem }),
                                  autoApplyOnEnroll: false,
                                  organizationId: activeOrgId || adminUser?.organizationId,
                                });
                                return { message: `Saved template '${name}'.` };
                              });
                            }}
                          >
                            Save Template
                          </Button>
                        </div>
                        <Button
                          variant="primary"
                          disabled={!pushTargetUdid}
                          onClick={() =>
                            runDeviceAction(() =>
                              api.pushMdmSecurityPolicy(pushTargetUdid, {
                                enableFirewall,
                                enableStealthMode,
                                enforceGatekeeper,
                                minPasscodeLength,
                                maxInactivityMinutes,
                                lockAgentLoginItem,
                              })
                            )
                          }
                        >
                          Push to Selected Mac
                        </Button>
                      </div>
                    </div>
                  )}

                  {policySubTab === 'restrictions' && (
                    <div className="space-y-4">
                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                        <MacSwitch label="Allow AirDrop" checked={allowAirDrop} onChange={setAllowAirDrop} />
                        <MacSwitch label="Allow iCloud Drive Sync" checked={allowCloudDocumentSync} onChange={setAllowCloudDocumentSync} />
                        <MacSwitch label="Allow Camera" checked={allowCamera} onChange={setAllowCamera} />
                        <MacSwitch label="Allow Safari AutoFill" checked={allowSafariAutoFill} onChange={setAllowSafariAutoFill} />
                      </div>
                      <Button
                        variant="primary"
                        disabled={!pushTargetUdid}
                        onClick={() =>
                          runDeviceAction(() =>
                            api.pushMdmRestrictions(pushTargetUdid, {
                              allowAirDrop,
                              allowCloudDocumentSync,
                              allowCamera,
                              allowSafariAutoFill,
                              osUpdateDeferralDays,
                            })
                          )
                        }
                      >
                        Push Restrictions
                      </Button>
                    </div>
                  )}

                  {policySubTab === 'wifi' && (
                    <div className="space-y-4 max-w-xl">
                      <Input label="Network Name (SSID)" placeholder="Corp-WiFi" value={wifiSsid} onChange={e => setWifiSsid(e.target.value)} />
                      <Input label="Wi-Fi Password" type="password" value={wifiPassword} onChange={e => setWifiPassword(e.target.value)} />
                      <Button
                        variant="primary"
                        disabled={!pushTargetUdid || !wifiSsid.trim()}
                        onClick={() =>
                          runDeviceAction(() =>
                            api.pushMdmWifi(pushTargetUdid, {
                              ssid: wifiSsid.trim(),
                              encryptionType: wifiEncryption,
                              password: wifiPassword,
                              autoJoin: wifiAutoJoin,
                              isHidden: wifiHidden,
                            })
                          )
                        }
                      >
                        Push Wi-Fi Profile
                      </Button>
                    </div>
                  )}

                  {policySubTab === 'vpn' && (
                    <div className="space-y-4 max-w-2xl">
                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                        <Input label="Connection Name" placeholder="Zepwire Corporate VPN" value={vpnName} onChange={e => setVpnName(e.target.value)} />
                        <Input label="VPN Server Address" placeholder="vpn.company.com" value={vpnServer} onChange={e => setVpnServer(e.target.value)} />
                        <Input label="Remote Identifier" placeholder="vpn.company.com" value={vpnRemoteId} onChange={e => setVpnRemoteId(e.target.value)} />
                        <Input label="Local Identifier" placeholder="zepwire-client" value={vpnLocalId} onChange={e => setVpnLocalId(e.target.value)} />
                      </div>
                      <Input label="IKEv2 Shared Secret" type="password" value={vpnSharedSecret} onChange={e => setVpnSharedSecret(e.target.value)} />
                      <Button
                        variant="primary"
                        disabled={!pushTargetUdid || !vpnServer.trim()}
                        onClick={() =>
                          runDeviceAction(() =>
                            api.pushMdmVpn(pushTargetUdid, {
                              name: vpnName.trim() || 'Zepwire VPN',
                              serverAddress: vpnServer.trim(),
                              remoteIdentifier: vpnRemoteId.trim() || vpnServer.trim(),
                              localIdentifier: vpnLocalId.trim() || 'zepwire-client',
                              sharedSecret: vpnSharedSecret,
                            })
                          )
                        }
                      >
                        Push VPN Profile
                      </Button>
                    </div>
                  )}

                  {policySubTab === 'proxy' && (
                    <div className="space-y-4 max-w-2xl">
                      <CustomSelect
                        label="Proxy Mode"
                        value={proxyType}
                        options={[
                          { value: 'Manual', label: 'Manual HTTP Proxy' },
                          { value: 'Auto', label: 'Auto PAC URL' },
                        ]}
                        onChange={(val) => setProxyType(val as 'Manual' | 'Auto')}
                      />
                      {proxyType === 'Manual' ? (
                        <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                          <div className="sm:col-span-2">
                            <Input label="Proxy Server" placeholder="proxy.company.internal" value={proxyServer} onChange={e => setProxyServer(e.target.value)} />
                          </div>
                          <Input label="Port" type="number" value={proxyPort} onChange={e => setProxyPort(e.target.value)} />
                        </div>
                      ) : (
                        <Input label="PAC Configuration URL" placeholder="https://proxy.company.internal/proxy.pac" value={proxyPacUrl} onChange={e => setProxyPacUrl(e.target.value)} />
                      )}
                      <Button
                        variant="primary"
                        disabled={!pushTargetUdid || (proxyType === 'Manual' ? !proxyServer.trim() : !proxyPacUrl.trim())}
                        onClick={() =>
                          runDeviceAction(() =>
                            api.pushMdmProxy(pushTargetUdid, {
                              proxyType,
                              proxyServer: proxyServer.trim() || undefined,
                              proxyPort: Number(proxyPort) || 8080,
                              pacUrl: proxyPacUrl.trim() || undefined,
                            })
                          )
                        }
                      >
                        Push Global HTTP Proxy
                      </Button>
                    </div>
                  )}
                </div>
              </section>
            )}

            {railSection === 'apps' && (() => {
              const q = catalogSearch.trim().toLowerCase();
              const filteredCatalog = MDM_APP_CATALOG.filter(app => {
                if (catalogCategory !== 'All' && app.category !== catalogCategory) return false;
                if (!q) return true;
                return (
                  app.name.toLowerCase().includes(q) ||
                  app.bundleId.toLowerCase().includes(q) ||
                  app.vendorSource.toLowerCase().includes(q) ||
                  app.category.toLowerCase().includes(q)
                );
              });

              const handleSelectCatalog = (app: MdmCatalogApp) => {
                setSelectedCatalogApp(app);
                setPkgTitle(app.name);
                setPkgBundleId(app.bundleId.startsWith('/') ? '' : app.bundleId);
                setPkgUrl(app.pkgUrl || '');
              };

              return (
                <div className="grid grid-cols-1 xl:grid-cols-12 gap-6 items-start">
                  {/* Left: Deploy Signed macOS Package (.pkg) */}
                  <section className="xl:col-span-5 rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] p-6 space-y-4">
                    <div>
                      <h3 className="text-sm font-semibold text-[var(--text-primary)]">Deploy Signed macOS Package (.pkg)</h3>
                      <p className="text-xs text-[var(--text-muted)] mt-0.5">
                        Silently install any HTTPS-hosted signed .pkg via MDM InstallApplication across your enrolled Macs.
                      </p>
                    </div>
                    {selectedCatalogApp && (
                      <div className="p-3 rounded-xl bg-[var(--input-bg)] border border-[var(--border)] space-y-1">
                        <div className="flex items-center justify-between gap-2">
                          <span className="text-xs font-semibold text-[var(--text-primary)]">{selectedCatalogApp.name}</span>
                          <button
                            type="button"
                            onClick={() => setSelectedCatalogApp(null)}
                            className="text-[11px] text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                          >
                            Clear
                          </button>
                        </div>
                        <div className="text-[11px] text-[var(--text-muted)]">
                          {selectedCatalogApp.vendorSource} · {selectedCatalogApp.architecture}
                        </div>
                        {!selectedCatalogApp.pkgUrl && (
                          <div className="text-[11px] text-amber-500 pt-0.5">
                            Format: {selectedCatalogApp.packageFormat}. Paste a signed HTTPS .pkg URL below to deploy via MDM.
                          </div>
                        )}
                      </div>
                    )}
                    <Input label="HTTPS Package URL (.pkg)" placeholder="https://zoom.us/client/latest/ZoomInstallerIT.pkg" value={pkgUrl} onChange={e => setPkgUrl(e.target.value)} />
                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                      <Input label="Package Title (Optional)" placeholder="Zoom" value={pkgTitle} onChange={e => setPkgTitle(e.target.value)} />
                      <Input label="Bundle Identifier (Optional)" placeholder="Auto-detected from .pkg if blank" value={pkgBundleId} onChange={e => setPkgBundleId(e.target.value)} />
                    </div>
                    <Button
                      variant="primary"
                      icon={Package}
                      disabled={enrolledDevices.length === 0 || !pkgUrl.trim().startsWith('https://')}
                      onClick={() =>
                        runDeviceAction(() =>
                          api.installMdmApp({
                            udids: enrolledDevices.map(d => d.udid),
                            pkgUrl: pkgUrl.trim(),
                            title: pkgTitle.trim() || undefined,
                            bundleId: pkgBundleId.trim() || undefined,
                            bundleVersion: pkgVersion.trim() || undefined,
                            sha256: pkgSha256.trim() || undefined,
                          })
                        )
                      }
                    >
                      Deploy to All Enrolled Macs ({enrolledDevices.length})
                    </Button>
                  </section>

                  {/* Right: Enterprise App Catalog */}
                  <section className="xl:col-span-7 rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
                    <div className="p-4 border-b border-[var(--border)] bg-[var(--input-bg)] space-y-3">
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <div>
                          <h3 className="text-sm font-semibold text-[var(--text-primary)]">Enterprise App Catalog</h3>
                          <p className="text-[11px] text-[var(--text-muted)] mt-0.5">
                            Select an enterprise macOS app to populate bundle metadata and official .pkg installer URLs.
                          </p>
                        </div>
                        <Badge variant="neutral" size="sm">
                          {filteredCatalog.length} / {MDM_APP_CATALOG.length} apps
                        </Badge>
                      </div>
                      <div className="relative">
                        <Search size={14} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
                        <input
                          type="text"
                          value={catalogSearch}
                          onChange={e => setCatalogSearch(e.target.value)}
                          placeholder="Search app name, bundle ID, or vendor..."
                          className="w-full h-9 pl-9 pr-3 bg-[var(--bg-surface)] border border-[var(--border)] rounded-[10px] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--input-focus-border)]"
                        />
                      </div>
                      <div className="flex items-center gap-1.5 overflow-x-auto pb-0.5">
                        {MDM_APP_CATALOG_CATEGORIES.map(cat => {
                          const active = catalogCategory === cat;
                          return (
                            <button
                              key={cat}
                              type="button"
                              onClick={() => setCatalogCategory(cat)}
                              className={`squircle shrink-0 h-7 px-2.5 rounded-[8px] text-[11px] font-medium border cursor-pointer transition-colors ${active
                                  ? 'bg-[var(--accent)] text-[var(--accent-fg)] border-transparent'
                                  : 'bg-[var(--bg-surface)] text-[var(--text-muted)] border-[var(--border)] hover:text-[var(--text-primary)]'
                                }`}
                            >
                              {cat}
                            </button>
                          );
                        })}
                      </div>
                    </div>

                    <div className="divide-y divide-[var(--border)] max-h-[460px] overflow-y-auto">
                      {filteredCatalog.length === 0 ? (
                        <div className="p-8 text-center text-xs text-[var(--text-muted)]">
                          No apps match "{catalogSearch}".
                        </div>
                      ) : (
                        filteredCatalog.map(app => {
                          const isSelected = selectedCatalogApp?.id === app.id;
                          return (
                            <div
                              key={app.id}
                              className={`p-3.5 flex items-center justify-between gap-3 transition-colors ${isSelected ? 'bg-[var(--accent)]/5' : 'hover:bg-[var(--input-bg)]/60'
                                }`}
                            >
                              <div className="min-w-0 space-y-0.5">
                                <div className="flex flex-wrap items-center gap-2">
                                  <span className="text-xs font-semibold text-[var(--text-primary)] truncate">{app.name}</span>
                                  <Badge variant={app.pkgUrl ? 'success' : 'neutral'} size="sm">
                                    {app.pkgUrl ? 'Direct .pkg' : app.packageFormat}
                                  </Badge>
                                </div>
                                <div className="text-[11px] font-mono text-[var(--text-muted)] truncate">
                                  {app.bundleId} · {app.architecture}
                                </div>
                                <div className="text-[11px] text-[var(--text-muted)] truncate">
                                  {app.vendorSource}
                                </div>
                              </div>
                              <Button
                                size="sm"
                                variant={isSelected ? 'primary' : 'secondary'}
                                onClick={() => handleSelectCatalog(app)}
                              >
                                {isSelected ? 'Selected' : 'Select'}
                              </Button>
                            </div>
                          );
                        })
                      )}
                    </div>
                  </section>
                </div>
              );
            })()}

            {railSection === 'updates' && (
              <section className="rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] p-6 space-y-4">
                <div className="flex flex-wrap items-center justify-between gap-3">
                  <div>
                    <h3 className="text-sm font-semibold">Fleet OS Updates</h3>
                    <p className="text-xs text-[var(--text-muted)] mt-0.5">Scan or install available macOS updates across enrolled Macs.</p>
                  </div>
                  <div className="flex items-center gap-2">
                    <Button
                      size="sm"
                      variant="secondary"
                      icon={RefreshCw}
                      disabled={enrolledDevices.length === 0}
                      onClick={() => runDeviceAction(() => api.bulkMdmAction(enrolledDevices.map(d => d.udid), 'check-updates'))}
                    >
                      Check All Macs
                    </Button>
                    <Button
                      size="sm"
                      variant="primary"
                      icon={ArrowUpCircle}
                      disabled={enrolledDevices.length === 0}
                      onClick={() => runDeviceAction(() => api.bulkMdmAction(enrolledDevices.map(d => d.udid), 'install-updates'))}
                    >
                      Update All
                    </Button>
                  </div>
                </div>
                <div className="divide-y divide-[var(--border)] border border-[var(--border)] rounded-xl overflow-hidden">
                  {enrolledDevices.map(dev => {
                    let updates: any[] = [];
                    try { updates = dev.availableUpdatesJson ? JSON.parse(dev.availableUpdatesJson) : []; } catch { /* ignore invalid JSON */ }
                    return (
                      <div key={dev.udid} className="p-3.5 flex items-center justify-between gap-3">
                        <div>
                          <div className="text-xs font-medium">{dev.deviceName || dev.modelName || 'Mac'}</div>
                          <div className="text-[11px] font-mono text-[var(--text-muted)]">
                            macOS {dev.osVersion || '—'} · {updates.length} pending update(s)
                          </div>
                        </div>
                        <Button size="sm" variant="secondary" onClick={() => { setSelectedUdid(dev.udid); setDeviceTab('updates'); }}>
                          Inspect
                        </Button>
                      </div>
                    );
                  })}
                </div>
              </section>
            )}

            {railSection === 'security' && (
              <section className="rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
                <div className="p-4 border-b border-[var(--border)] bg-[var(--input-bg)] flex flex-wrap items-center justify-between gap-2">
                  <span className="text-xs font-semibold">Security &amp; Compliance Posture</span>
                  <div className="flex items-center gap-2">
                    <Button
                      size="sm"
                      variant="secondary"
                      icon={Download}
                      disabled={devices.length === 0}
                      onClick={exportComplianceCsv}
                    >
                      Export Compliance CSV
                    </Button>
                    <Button
                      size="sm"
                      variant="secondary"
                      icon={KeyRound}
                      disabled={enrolledDevices.length === 0}
                      onClick={() => runDeviceAction(() => api.bulkMdmAction(enrolledDevices.map(d => d.udid), 'push-filevault'))}
                    >
                      Enforce FileVault All
                    </Button>
                  </div>
                </div>
                <div className="divide-y divide-[var(--border)]">
                  {enrolledDevices.map(dev => (
                    <div key={dev.udid} className="p-4 flex flex-wrap items-center justify-between gap-3">
                      <div>
                        <div className="text-xs font-medium">{dev.deviceName || dev.modelName || 'Mac'}</div>
                        <div className="text-[11px] font-mono text-[var(--text-muted)]">
                          Recovery Key: {dev.fileVaultRecoveryKey ? 'Escrowed' : 'Not escrowed'}
                        </div>
                      </div>
                      <div className="flex items-center gap-2">
                        <Badge variant={dev.fileVaultEnabled ? 'success' : 'warning'} size="sm" dot>
                          {dev.fileVaultEnabled ? 'FileVault On' : 'FileVault Unknown'}
                        </Badge>
                        {typeof dev.sipEnabled === 'boolean' && (
                          <Badge variant={dev.sipEnabled ? 'success' : 'warning'} size="sm">
                            {dev.sipEnabled ? 'SIP On' : 'SIP Off'}
                          </Badge>
                        )}
                      </div>
                    </div>
                  ))}
                </div>
              </section>
            )}

            {railSection === 'certs' && (
              <section className="rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] p-6 space-y-4">
                <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
                  <div className="flex items-center gap-3.5">
                    <div className={`w-10 h-10 rounded-xl flex items-center justify-center ${config?.hasPushCert ? 'bg-emerald-500/10 text-emerald-500' : 'bg-amber-500/10 text-amber-500'}`}>
                      {config?.hasPushCert ? <CheckCircle2 size={20} /> : <ShieldCheck size={20} />}
                    </div>
                    <div>
                      <div className="text-xs font-semibold flex items-center gap-2">
                        <span>Apple Push Notification Service (APNs)</span>
                        <Badge variant={config?.hasPushCert ? 'success' : 'warning'} size="sm" dot>
                          {config?.hasPushCert ? 'Configured' : 'Setup Required'}
                        </Badge>
                      </div>
                      <div className="text-[11px] font-mono text-[var(--text-muted)] mt-0.5">
                        {config?.hasPushCert
                          ? `Topic: ${config.pushTopic} · Expires: ${formatShortDate(config.pushCertExpiresAt)}`
                          : 'Upload your Apple MDM Push Certificate (.p12) to enable enrollment.'}
                      </div>
                    </div>
                  </div>
                  <Button variant="primary" size="sm" icon={Upload} onClick={() => setShowCertModal(true)}>
                    {config?.hasPushCert ? 'Update Push Cert…' : 'Upload Push Cert…'}
                  </Button>
                </div>
              </section>
            )}

            {railSection === 'logs' && (
              <section className="rounded-2xl bg-[var(--bg-surface)] border border-[var(--border)] overflow-hidden">
                <div className="p-4 border-b border-[var(--border)] bg-[var(--input-bg)] flex items-center justify-between">
                  <span className="text-xs font-semibold">Recent MDM Commands ({allLogs.length})</span>
                  <Button size="sm" variant="secondary" icon={RefreshCw} onClick={loadData}>Refresh</Button>
                </div>
                {allLogs.length === 0 ? (
                  <div className="p-10 text-center text-xs text-[var(--text-muted)]">No MDM commands recorded yet.</div>
                ) : (
                  <>
                    <div
                      tabIndex={0}
                      role="region"
                      aria-label="Recent MDM Commands"
                      className="max-h-[calc(100dvh-21rem)] overflow-y-auto overscroll-contain [scrollbar-width:none] [-ms-overflow-style:none] [&::-webkit-scrollbar]:hidden divide-y divide-[var(--border)] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-[var(--ring)]"
                    >
                      {paginatedAllLogs.map(cmd => (
                        <div key={cmd.id} className="p-3.5 flex items-start justify-between gap-3 hover:bg-[var(--bg-hover)]/50 transition-colors duration-150">
                          <div className="min-w-0">
                            <div className="text-xs font-medium text-[var(--text-primary)]">{cmd.displayLabel}</div>
                            <div className="text-[11px] font-mono tabular-nums text-[var(--text-muted)] mt-0.5">
                              {cmd.deviceName ? `${cmd.deviceName} · ` : ''}{cmd.requestType} · {formatDateTime(cmd.createdAt)}
                            </div>
                            {cmd.errorMessage && <div className="text-[11px] text-rose-500 mt-1">{cmd.errorMessage}</div>}
                          </div>
                          <Badge size="sm" dot variant={cmd.status === 'Acknowledged' ? 'success' : cmd.status === 'Error' ? 'danger' : 'warning'}>
                            {cmd.status}
                          </Badge>
                        </div>
                      ))}
                    </div>
                    <TablePagination
                      currentPage={auditPage}
                      totalItems={allLogs.length}
                      pageSize={auditPageSize}
                      onPageChange={setAuditPage}
                      onPageSizeChange={setAuditPageSize}
                      itemLabel="commands"
                    />
                  </>
                )}
              </section>
            )}
          </>
        )}
      </main>

      {/* Upload APNs Push Cert Modal */}
      <Modal
        isOpen={showCertModal}
        onClose={() => setShowCertModal(false)}
        title="Upload Apple APNs MDM Push Certificate"
        description="Upload the .p12 file created from your Apple Push Certificates Portal (.pem + private key)."
        maxWidth="md"
      >
        <form onSubmit={handleUploadPushCert} className="space-y-4">
          <div className="space-y-1.5">
            <label className="block text-xs font-medium text-[var(--text-primary)]">
              Push Certificate (.p12 / .pfx)
            </label>
            <input
              type="file"
              accept=".p12,.pfx"
              required
              onChange={(e) => setCertFile(e.target.files?.[0] || null)}
              className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-[10px] px-3 py-2 text-xs text-[var(--text-primary)]"
            />
          </div>
          <Input
            label="Certificate Password"
            type="password"
            placeholder="Password used when exporting .p12"
            value={certPassword}
            onChange={(e) => setCertPassword(e.target.value)}
          />
          <div className="flex justify-end gap-2 pt-2">
            <Button variant="secondary" onClick={() => setShowCertModal(false)}>Cancel</Button>
            <Button type="submit" variant="primary" loading={isUploadingCert}>Save Certificate</Button>
          </div>
        </form>
      </Modal>

      {/* Confirm Restart / Shut Down / Disenroll Modal */}
      <Modal
        isOpen={Boolean(confirmAction)}
        onClose={() => setConfirmAction(null)}
        title={
          confirmAction?.type === 'restart'
            ? `Restart ${confirmAction.device.deviceName || 'Mac'}?`
            : confirmAction?.type === 'shutdown'
              ? `Shut down ${confirmAction.device.deviceName || 'Mac'}?`
              : `Disenroll ${confirmAction?.device.deviceName || 'Mac'}?`
        }
        description={
          confirmAction?.type === 'restart'
            ? 'The Mac will restart immediately if online, or as soon as it checks in.'
            : confirmAction?.type === 'shutdown'
              ? 'The Mac will shut down immediately if online, or as soon as it checks in.'
              : 'This removes the Zepwire MDM enrollment profile from the Mac and stops remote management.'
        }
        maxWidth="sm"
      >
        <div className="flex justify-end gap-2 pt-2">
          <Button variant="secondary" onClick={() => setConfirmAction(null)}>Cancel</Button>
          <Button
            variant={confirmAction?.type === 'disenroll' || confirmAction?.type === 'shutdown' ? 'danger' : 'primary'}
            onClick={() => {
              if (!confirmAction) return;
              const { type, device } = confirmAction;
              setConfirmAction(null);
              if (type === 'restart') {
                runDeviceAction(() => api.restartMdmDevice(device.udid));
              } else if (type === 'shutdown') {
                runDeviceAction(() => api.shutdownMdmDevice(device.udid));
              } else {
                runDeviceAction(() => api.disenrollMdmDevice(device.udid));
              }
            }}
          >
            {confirmAction?.type === 'restart'
              ? 'Restart Mac'
              : confirmAction?.type === 'shutdown'
                ? 'Shut Down Mac'
                : 'Disenroll Device'}
          </Button>
        </div>
      </Modal>

      {/* Lock Device Modal */}
      <Modal
        isOpen={Boolean(lockTarget)}
        onClose={() => setLockTarget(null)}
        title={`Lock ${lockTarget?.deviceName || 'Mac'}`}
        description="Mac will immediately lock to the recovery screen requiring this 6-digit PIN."
        maxWidth="sm"
      >
        <div className="space-y-4">
          <Input
            label="6-Digit Unlock PIN"
            inputMode="numeric"
            maxLength={6}
            placeholder="e.g. 482910"
            value={lockPin}
            onChange={(e) => setLockPin(e.target.value.replace(/\D/g, '').slice(0, 6))}
          />
          <Input label="Lock Screen Message (Optional)" value={lockMessage} onChange={(e) => setLockMessage(e.target.value)} />
          <div className="flex justify-end gap-2 pt-2">
            <Button variant="secondary" onClick={() => setLockTarget(null)}>Cancel</Button>
            <Button
              variant="danger"
              disabled={lockPin.length !== 6}
              onClick={() => {
                if (!lockTarget) return;
                const target = lockTarget;
                setLockTarget(null);
                runDeviceAction(() => api.lockMdmDevice(target.udid, lockPin, lockMessage));
              }}
            >
              Lock Mac
            </Button>
          </div>
        </div>
      </Modal>

      {/* Erase Device Modal */}
      <Modal
        isOpen={Boolean(eraseTarget)}
        onClose={() => setEraseTarget(null)}
        title={`Erase ${eraseTarget?.deviceName || 'Mac'}`}
        description="Warning: This will remotely factory-wipe all data on this Mac. This action cannot be undone."
        maxWidth="sm"
      >
        <div className="space-y-4">
          <Input
            label="6-Digit Confirmation PIN"
            inputMode="numeric"
            maxLength={6}
            placeholder="e.g. 918273"
            value={erasePin}
            onChange={(e) => setErasePin(e.target.value.replace(/\D/g, '').slice(0, 6))}
          />
          <div className="flex justify-end gap-2 pt-2">
            <Button variant="secondary" onClick={() => setEraseTarget(null)}>Cancel</Button>
            <Button
              variant="danger"
              disabled={erasePin.length !== 6}
              onClick={() => {
                if (!eraseTarget) return;
                const target = eraseTarget;
                setEraseTarget(null);
                runDeviceAction(() => api.eraseMdmDevice(target.udid, erasePin));
              }}
            >
              Erase Mac Now
            </Button>
          </div>
        </div>
      </Modal>
      {/* Reset Local User Password Modal */}
      <Modal
        isOpen={Boolean(resetPwdTarget)}
        onClose={() => setResetPwdTarget(null)}
        title={`Reset Password — @${resetPwdTarget || ''}`}
        description="Updates the local macOS user password via Zepwire Agent. Provide a Secure Token admin if FileVault is enabled."
        maxWidth="md"
      >
        <div className="space-y-3.5">
          <Input
            label="New Password"
            type="password"
            value={resetNewPassword}
            onChange={e => setResetNewPassword(e.target.value)}
          />
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <Input
              label="Secure Token Admin (Optional)"
              placeholder="admin"
              value={resetAdminUser}
              onChange={e => setResetAdminUser(e.target.value)}
            />
            <Input
              label="Admin Password (Optional)"
              type="password"
              value={resetAdminPassword}
              onChange={e => setResetAdminPassword(e.target.value)}
            />
          </div>
          <div className="flex justify-end gap-2 pt-2">
            <Button variant="secondary" onClick={() => setResetPwdTarget(null)}>Cancel</Button>
            <Button
              variant="primary"
              disabled={!resetNewPassword}
              onClick={() => {
                if (!activeDevice || !resetPwdTarget) return;
                const userName = resetPwdTarget;
                const payload = {
                  userName,
                  newPassword: resetNewPassword,
                  adminUser: resetAdminUser.trim() || undefined,
                  adminPassword: resetAdminPassword || undefined,
                };
                setResetPwdTarget(null);
                runDeviceAction(() => api.resetMdmUserPassword(activeDevice.udid, payload));
              }}
            >
              Update Password
            </Button>
          </div>
        </div>
      </Modal>

      {/* Switch Local User Group Modal */}
      <Modal
        isOpen={Boolean(roleTarget)}
        onClose={() => setRoleTarget(null)}
        title={`Switch Group — @${roleTarget || ''}`}
        description="Add or remove this local macOS user from the Administrators group via Zepwire Agent."
        maxWidth="sm"
      >
        <div className="space-y-3 pt-1">
          <div className="grid grid-cols-2 gap-2.5">
            <Button
              variant="secondary"
              onClick={() => {
                if (!activeDevice || !roleTarget) return;
                const u = roleTarget;
                setRoleTarget(null);
                runDeviceAction(() => api.updateMdmUserRole(activeDevice.udid, u, false));
              }}
            >
              Standard User
            </Button>
            <Button
              variant="primary"
              onClick={() => {
                if (!activeDevice || !roleTarget) return;
                const u = roleTarget;
                setRoleTarget(null);
                runDeviceAction(() => api.updateMdmUserRole(activeDevice.udid, u, true));
              }}
            >
              Administrator
            </Button>
          </div>
          <div className="flex justify-end pt-1">
            <Button variant="ghost" onClick={() => setRoleTarget(null)}>Cancel</Button>
          </div>
        </div>
      </Modal>

      {/* Edit Local User (Username / Full Name) Modal */}
      <Modal
        isOpen={Boolean(editUserTarget)}
        onClose={() => setEditUserTarget(null)}
        title={`Edit User — @${editUserTarget?.userName || ''}`}
        description={
          editUserTarget?.isLoggedIn
            ? 'This user is currently logged in. You can update their Full Name, but renaming the short username requires them to be logged out.'
            : 'Update the short username (and home folder) or display name via Zepwire Agent.'
        }
        maxWidth="sm"
      >
        <div className="space-y-3.5">
          <Input
            label="Short Username"
            value={editNewUserName}
            disabled={Boolean(editUserTarget?.isLoggedIn)}
            onChange={e => setEditNewUserName(e.target.value)}
          />
          <Input
            label="Full Name"
            value={editNewFullName}
            onChange={e => setEditNewFullName(e.target.value)}
          />
          <div className="flex justify-end gap-2 pt-2">
            <Button variant="secondary" onClick={() => setEditUserTarget(null)}>Cancel</Button>
            <Button
              variant="primary"
              disabled={
                !editUserTarget ||
                (!editNewUserName.trim() && !editNewFullName.trim()) ||
                (editNewUserName.trim() === editUserTarget.userName && editNewFullName.trim() === editUserTarget.fullName)
              }
              onClick={() => {
                if (!activeDevice || !editUserTarget) return;
                const payload = {
                  oldUserName: editUserTarget.userName,
                  newUserName: editUserTarget.isLoggedIn ? undefined : editNewUserName.trim() || undefined,
                  newFullName: editNewFullName.trim() || undefined,
                };
                setEditUserTarget(null);
                runDeviceAction(() => api.renameMdmUser(activeDevice.udid, payload));
              }}
            >
              Save Changes
            </Button>
          </div>
        </div>
      </Modal>

      {/* Delete Local User Confirmation Modal */}
      <Modal
        isOpen={Boolean(deleteUserTarget)}
        onClose={() => setDeleteUserTarget(null)}
        title={`Delete @${deleteUserTarget || ''}?`}
        description="This permanently removes the local macOS user account and its home folder via sysadminctl."
        maxWidth="sm"
      >
        <div className="flex justify-end gap-2 pt-2">
          <Button variant="secondary" onClick={() => setDeleteUserTarget(null)}>Cancel</Button>
          <Button
            variant="danger"
            onClick={() => {
              if (!activeDevice || !deleteUserTarget) return;
              const u = deleteUserTarget;
              setDeleteUserTarget(null);
              runDeviceAction(() => api.deleteMdmUser(activeDevice.udid, u));
            }}
          >
            Delete User
          </Button>
        </div>
      </Modal>
    </div>
  );
}
