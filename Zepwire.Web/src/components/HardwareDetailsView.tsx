/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */

import React, { useState, useEffect, useRef, useCallback } from 'react';
import {
  Laptop,
  Monitor,
  UserPlus,
  Sparkles,
  Wrench,
  Calendar,
  Layers,
  Save,
  Undo2,
  DollarSign,
  Plus,
  ShieldAlert,
  Check,
  Terminal,
  Power,
  Folder,
  History,
  MoreHorizontal,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  FolderInput,
  FolderX,
  ExternalLink,
  Package,
  Activity,
  Sliders,
  FileText,
  CalendarClock,
  HeartPulse,
  ShieldCheck,
  Network,
  X
} from 'lucide-react';
import { Asset, MaintenanceLog, TeamMember, DevicePatch, comparePatchesLatestFirst } from '../types';
import { api } from '../lib/api';
import { Button, Badge, Modal, Input, Card } from './ui';
import CustomSelect from './CustomSelect';
import InteractiveTerminal from './InteractiveTerminal';
import FileManagerView from './FileManagerView';
import SystemChangeLogsModal from './SystemChangeLogsModal';
import { getOnlineStatus } from '../lib/telemetry';
import { getOsDisplay } from './InventoryView';
import { useToast } from './Toast';
import { usePermissionProps } from '../hooks/usePermission';
import { PERMISSIONS } from '../lib/permissions';

interface HardwareDetailsProps {
  selectedAssetId: string | null;
  assets: Asset[];
  logs: MaintenanceLog[];
  teamMembers: TeamMember[];
  onDecommissionAsset: (assetId: string) => void;
  onReassignAsset: (assetId: string, teamUserId: string | 'unassigned') => void;
  onUpdateSpecs: (assetId: string, updatedSpecs: Partial<Asset>) => void;
  onAddMaintenanceLog: (log: Omit<MaintenanceLog, 'id'>) => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

export default function HardwareDetailsView({
  selectedAssetId,
  assets,
  logs,
  teamMembers,
  onDecommissionAsset,
  onReassignAsset,
  onUpdateSpecs,
  onAddMaintenanceLog,
  onTabChange,
  onSearchChange
}: HardwareDetailsProps) {

  const { addToast } = useToast();
  const { disabledProps: reassignProps } = usePermissionProps(PERMISSIONS.GROUPS_ASSIGN);
  const { disabledProps: remoteControlProps } = usePermissionProps(PERMISSIONS.INVENTORY_REMOTE_CONTROL);
  const asset = assets.find(function (a) { return a.id === selectedAssetId; }) || assets[0];

  const [categories, setCategories] = useState<Array<{ id: string; name: string }>>([]);
  const [groups, setGroups] = useState<Array<{ id: string; name: string }>>([]);

  useEffect(function () {
    async function loadData() {
      try {
        const [cats, localGrps, orgGrps] = await Promise.all([
          api.getCategories().catch(() => []),
          api.getGroups().catch(() => []),
          api.getDeviceGroupsForOrg().catch(() => [])
        ]);
        setCategories(cats);
        const combinedMap = new Map<string, { id: string; name: string }>();
        orgGrps.forEach(g => combinedMap.set(g.name, g));
        localGrps.forEach(g => {
          if (!combinedMap.has(g.name)) combinedMap.set(g.name, g);
        });
        setGroups(Array.from(combinedMap.values()));
      } catch (err) {
        console.error('Failed to load categories/groups in HardwareDetailsView:', err);
      }
    }
    loadData();
  }, []);

  const [devicePatches, setDevicePatches] = useState<DevicePatch[]>([]);
  const [loadingPatches, setLoadingPatches] = useState<boolean>(false);
  const [upgradeProgress, setUpgradeProgress] = useState<{ status: string; percent: number } | null>(null);
  const [upgrading, setUpgrading] = useState<boolean>(false);
  const [patchPage, setPatchPage] = useState<number>(1);
  const [patchesPerPage, setPatchesPerPage] = useState<number>(10);

  const totalPatchPages = Math.ceil(devicePatches.length / patchesPerPage) || 1;
  const validPatchPage = Math.min(Math.max(1, patchPage), totalPatchPages);
  const patchStartIndex = (validPatchPage - 1) * patchesPerPage;
  const paginatedPatches = devicePatches.slice(patchStartIndex, patchStartIndex + patchesPerPage);

  useEffect(function () {
    if (!selectedAssetId) return;
    setPatchPage(1);
    async function loadPatches() {
      try {
        setLoadingPatches(true);
        const data = await api.getDevicePatches();
        const filtered = data
          .filter(function (p: DevicePatch) {
            return p.deviceId === selectedAssetId;
          })
          .sort(comparePatchesLatestFirst);
        setDevicePatches(filtered);
      } catch (err) {
        console.error('Failed to load patches for device:', err);
      } finally {
        setLoadingPatches(false);
      }
    }
    loadPatches();

    // Poll live patch upgrade progress only when upgrading
    if (!upgrading) return;

    async function checkProgress() {
      try {
        const progress = await api.getPatchUpgradeProgress(selectedAssetId);
        if (!progress || progress.active === false || progress.status === 'Idle') {
          setUpgrading(false);
          setUpgradeProgress(null);
          return;
        }

        setUpgradeProgress(progress);

        if (progress.status === 'Completed' || progress.status.startsWith('Failed') || progress.percent >= 100) {
          setUpgrading(false);
          // Re-load patches once completed
          const data = await api.getDevicePatches();
          const filtered = data
            .filter(function (p: DevicePatch) {
              return p.deviceId === selectedAssetId;
            })
            .sort(comparePatchesLatestFirst);
          setDevicePatches(filtered);
          // Keep showing status for 3 seconds then clear
          setTimeout(() => {
            setUpgradeProgress(null);
          }, 3000);
        }
      } catch (err) {
        setUpgrading(false);
        setUpgradeProgress(null);
      }
    }

    checkProgress();
    const intervalId = setInterval(checkProgress, 3000);

    return () => clearInterval(intervalId);
  }, [selectedAssetId, upgrading]);

  const [isEditingSpecs, setIsEditingSpecs] = useState<boolean>(false);
  const [editedSerial, setEditedSerial] = useState<string>('');
  const [editedBrand, setEditedBrand] = useState<string>('');
  const [editedModel, setEditedModel] = useState<string>('');
  const [editedCategory, setEditedCategory] = useState<string>('');
  const [editedGroup, setEditedGroup] = useState<string>('');
  const [editedPurchaseDate, setEditedPurchaseDate] = useState<string>('');
  const [editedWarrantyExpiration, setEditedWarrantyExpiration] = useState<string>('');
  const [editedCost, setEditedCost] = useState<number>(0);
  const [editedHostname, setEditedHostname] = useState<string>('');
  const [editedDepartment, setEditedDepartment] = useState<string>('');

  // System Info edited states
  const [editedOS, setEditedOS] = useState<string>('');
  const [editedArchitecture, setEditedArchitecture] = useState<string>('');
  const [editedWindowsVersion, setEditedWindowsVersion] = useState<string>('');
  const [editedWindowsDisplayVersion, setEditedWindowsDisplayVersion] = useState<string>('');
  const [editedWindowsInstallationType, setEditedWindowsInstallationType] = useState<string>('');
  const [editedLastUser, setEditedLastUser] = useState<string>('');
  const [editedDomain, setEditedDomain] = useState<string>('');
  const [editedAntivirus, setEditedAntivirus] = useState<string>('');
  const [editedManufacturer, setEditedManufacturer] = useState<string>('');
  const [editedMotherboard, setEditedMotherboard] = useState<string>('');
  const [editedProcessor, setEditedProcessor] = useState<string>('');
  const [editedCores, setEditedCores] = useState<string>('');
  const [editedMemoryUsable, setEditedMemoryUsable] = useState<string>('');
  const [editedBios, setEditedBios] = useState<string>('');
  const [editedBiosReleaseDate, setEditedBiosReleaseDate] = useState<string>('');
  const [editedDisplayAdapters, setEditedDisplayAdapters] = useState<string>('');
  const [editedFirewall, setEditedFirewall] = useState<string>('');
  const [editedNetVersion, setEditedNetVersion] = useState<string>('');
  const [editedActiveServices, setEditedActiveServices] = useState<number>(0);

  const [isReassignmentOpen, setIsReassignmentOpen] = useState<boolean>(false);
  const [selectedRecipientId, setSelectedRecipientId] = useState<string>('');


  // Terminal lines store {text, className} to mirror the old Blazor UI exactly
  type TerminalLine = { text: string; cls: string };

  // Detect OS from asset to set correct default shell and terminal banner
  const getAssetOsType = (a: typeof asset): 'Windows' | 'macOS' | 'Linux' => {
    const osRaw = (a?.os || a?.specSummary || '').toLowerCase();
    if (osRaw.includes('mac') || osRaw.includes('darwin') || osRaw.includes('osx') || osRaw.includes('apple')) return 'macOS';
    if (osRaw.includes('linux') || osRaw.includes('ubuntu') || osRaw.includes('debian') || osRaw.includes('fedora') || osRaw.includes('centos') || osRaw.includes('arch')) return 'Linux';
    return 'Windows';
  };
  const assetOsType = getAssetOsType(asset);
  const isOnline = Boolean(asset && getOnlineStatus(asset.lastSeen) === 'Online');
  const defaultShell = assetOsType === 'Windows' ? 'PSCore' : 'Bash';
  const terminalBannerLine = assetOsType === 'macOS'
    ? `macOS ${asset?.os || 'Darwin'}`
    : assetOsType === 'Linux'
      ? `Linux ${asset?.os || 'GNU/Linux'}`
      : 'Microsoft Windows [Version 10.0.26220.7523]';
  const terminalBannerLine2 = assetOsType === 'Windows'
    ? '(c) Microsoft Corporation. All rights reserved.'
    : assetOsType === 'macOS'
      ? 'Type a command or click "Connect Interactive Terminal"'
      : 'Type a command or click "Connect Interactive Terminal"';

  const [shellMode, setShellMode] = useState<string>(defaultShell);
  const [terminalInput, setTerminalInput] = useState<string>('');
  const [terminalOutput, setTerminalOutput] = useState<TerminalLine[]>([
    { text: `${asset ? asset.brandModel.toUpperCase() : 'DEVICE'} @ ${new Date().toLocaleString()}`, cls: 'font-weight-bold' },
    { text: terminalBannerLine, cls: '' },
    {
      text: !isOnline
        ? 'Device is OFFLINE. Terminal is locked to OFF.'
        : 'Terminal is OFF. Switch power to ON or click "Connect Interactive Terminal".',
      cls: !isOnline ? 'text-danger' : 'text-info'
    },
    { text: '', cls: '' },
  ]);
  const [isExecutingCommand, setIsExecutingCommand] = useState<boolean>(false);
  const [isInteractiveSessionActive, setIsInteractiveSessionActive] = useState<boolean>(false);
  const [isTerminalActive, setIsTerminalActive] = useState<boolean>(false);
  const [isTerminalConnecting, setIsTerminalConnecting] = useState<boolean>(false);
  const terminalEndRef = useRef<HTMLDivElement>(null);
  const terminalContainerRef = useRef<HTMLDivElement>(null);
  const [signalRConnection, setSignalRConnection] = useState<any>(null);
  const signalRConnectionRef = useRef<any>(null);
  const activeDeviceIdRef = useRef<string | null>(null);
  const executionTimeoutRef = useRef<any>(null);

  const activateTerminal = useCallback(async (): Promise<any> => {
    if (!asset?.id || !isOnline) return null;
    if (signalRConnectionRef.current && isTerminalActive) {
      return signalRConnectionRef.current;
    }

    setIsTerminalConnecting(true);
    setTerminalOutput(prev => [
      ...prev,
      { text: `[Powering ON] Connecting terminal session for ${asset.brandModel || 'device'}...`, cls: 'text-info' }
    ]);

    try {
      const conn = await api.startTerminalSession((text: string, className: string) => {
        if (executionTimeoutRef.current) {
          clearTimeout(executionTimeoutRef.current);
          executionTimeoutRef.current = null;
        }
        setIsExecutingCommand(false);
        setTerminalOutput(prev => [...prev, { text, cls: className }]);
        setTimeout(() => {
          if (terminalContainerRef.current) {
            terminalContainerRef.current.scrollTop = terminalContainerRef.current.scrollHeight;
          }
        }, 50);
      });

      await api.joinTerminalSession(conn, asset.id);
      conn.onreconnected(async () => {
        if (asset?.id) {
          await api.joinTerminalSession(conn, asset.id);
        }
      });

      signalRConnectionRef.current = conn;
      activeDeviceIdRef.current = asset.id;
      setSignalRConnection(conn);
      setIsTerminalActive(true);
      setIsTerminalConnecting(false);
      setTerminalOutput(prev => [
        ...prev,
        { text: `[Terminal is ON - ${shellMode}] Connected to ${asset.brandModel || 'device'}. Ready for commands.`, cls: 'text-info' },
        { text: '', cls: '' }
      ]);
      return conn;
    } catch (err: any) {
      console.error('SignalR Terminal failed to connect:', err);
      setIsTerminalConnecting(false);
      setIsTerminalActive(false);
      setTerminalOutput(prev => [
        ...prev,
        { text: `[Failed to connect terminal session: ${err?.message || 'Connection error'}]`, cls: 'text-danger' }
      ]);
      return null;
    }
  }, [asset?.id, asset?.brandModel, isOnline, isTerminalActive, shellMode]);

  const deactivateTerminal = useCallback(async () => {
    setIsInteractiveSessionActive(false);
    const conn = signalRConnectionRef.current;
    const devId = activeDeviceIdRef.current || asset?.id;
    if (conn) {
      try {
        if (devId) {
          await api.leaveTerminalSession(conn, devId);
        }
        await conn.stop();
      } catch (err) {
        console.warn('Error disconnecting terminal session:', err);
      }
    }
    signalRConnectionRef.current = null;
    activeDeviceIdRef.current = null;
    setSignalRConnection(null);
    setIsTerminalActive(false);
    setIsTerminalConnecting(false);
    setTerminalOutput(prev => [
      ...prev,
      { text: '[Terminal is OFF - Disconnected]', cls: 'text-danger' },
      { text: '', cls: '' }
    ]);
  }, [asset?.id]);

  // If device becomes offline while active, force terminal to OFF
  useEffect(() => {
    if (!isOnline && isTerminalActive) {
      deactivateTerminal();
    }
  }, [isOnline, isTerminalActive, deactivateTerminal]);

  useEffect(() => {
    // Lazy activation: when device changes or view unmounts, clean up any active connection
    const prevConn = signalRConnectionRef.current;
    const prevDevId = activeDeviceIdRef.current;
    if (prevConn) {
      if (prevDevId) {
        api.leaveTerminalSession(prevConn, prevDevId).catch(() => {});
      }
      prevConn.stop().catch(() => {});
      signalRConnectionRef.current = null;
      activeDeviceIdRef.current = null;
    }
    setSignalRConnection(null);
    setIsTerminalActive(false);
    setIsTerminalConnecting(false);
    setIsInteractiveSessionActive(false);
    setTerminalOutput([
      { text: `${asset ? asset.brandModel.toUpperCase() : 'DEVICE'} @ ${new Date().toLocaleString()}`, cls: 'font-weight-bold' },
      { text: terminalBannerLine, cls: '' },
      {
        text: !isOnline
          ? 'Device is OFFLINE. Terminal is locked to OFF.'
          : 'Terminal is OFF. Switch power to ON or click "Connect Interactive Terminal".',
        cls: !isOnline ? 'text-danger' : 'text-info'
      },
      { text: '', cls: '' },
    ]);

    return () => {
      if (executionTimeoutRef.current) clearTimeout(executionTimeoutRef.current);
      const conn = signalRConnectionRef.current;
      const devId = activeDeviceIdRef.current;
      if (conn) {
        if (devId) {
          api.leaveTerminalSession(conn, devId).catch(() => {});
        }
        conn.stop().catch(() => {});
      }
    };
  }, [asset, isOnline, terminalBannerLine]);

  const executeTerminalCommand = async function () {
    if (!asset || !terminalInput.trim() || !isOnline) return;
    const cmd = terminalInput.trim();
    setTerminalInput('');
    setIsExecutingCommand(true);

    let conn = signalRConnectionRef.current;
    if (!conn || !isTerminalActive) {
      conn = await activateTerminal();
      if (!conn) {
        setIsExecutingCommand(false);
        return;
      }
    }

    if (executionTimeoutRef.current) clearTimeout(executionTimeoutRef.current);
    executionTimeoutRef.current = setTimeout(() => {
      setIsExecutingCommand(prev => {
        if (prev) {
          setTerminalOutput(out => [
            ...out,
            { text: 'Command timed out waiting for agent response. Ensure the device is online and the agent service is running.', cls: 'text-danger' }
          ]);
          return false;
        }
        return false;
      });
    }, 30000);

    const isMac = asset.os?.toLowerCase().includes('mac') || asset.os?.toLowerCase().includes('darwin');
    const isLinux = asset.os?.toLowerCase().includes('linux') || asset.os?.toLowerCase().includes('ubuntu');
    const osPrompt = isMac
      ? `${asset.brandModel || 'macOS'}:~ $ `
      : isLinux
        ? `${asset.brandModel || 'linux'}:~ $ `
        : `C:\\Program Files\\Zepwire>`;

    // Echo the command typed — OS-aware prompt + command
    setTerminalOutput(function (prev) {
      return [
        ...prev,
        { text: '', cls: '' },
        { text: `${osPrompt}${cmd}`, cls: '' }
      ];
    });
    try {
      await api.executeCommandSignalR(conn, asset.id, shellMode, cmd);
      api.addActivity({
        type: 'maintenance',
        text: `Executed terminal command '${cmd}' via ${shellMode}`,
        entityName: asset.brandModel || asset.id,
        statusLabel: 'Command Executed'
      });
    } catch (err: any) {
      if (executionTimeoutRef.current) {
        clearTimeout(executionTimeoutRef.current);
        executionTimeoutRef.current = null;
      }
      setTerminalOutput(function (prev) {
        return [...prev,
        { text: 'ERROR: ' + (err.message || 'Command failed'), cls: 'text-danger' },
        { text: 'Make sure the device is online and the agent is running.', cls: 'text-danger' }
        ];
      });
      setIsExecutingCommand(false);
    } finally {
      setTimeout(function () {
        if (terminalContainerRef.current) {
          terminalContainerRef.current.scrollTop = terminalContainerRef.current.scrollHeight;
        }
      }, 50);
    }
  };

  const handleStartInteractiveSession = async () => {
    if (!asset || !isOnline) return;
    let conn = signalRConnectionRef.current;
    if (!conn || !isTerminalActive) {
      conn = await activateTerminal();
      if (!conn) return;
    }
    setIsInteractiveSessionActive(true);
  };

  const [isDecommissionConfirmOpen, setIsDecommissionConfirmOpen] = useState<boolean>(false);
  const [isFileManagerOpen, setIsFileManagerOpen] = useState<boolean>(false);
  const [isChangeLogsOpen, setIsChangeLogsOpen] = useState<boolean>(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);

  // Device Group state & handlers
  const [isGroupSelectOpen, setIsGroupSelectOpen] = useState<boolean>(false);
  const [isGroupMenuOpen, setIsGroupMenuOpen] = useState<boolean>(false);
  const [isMoveGroupModalOpen, setIsMoveGroupModalOpen] = useState<boolean>(false);
  const [targetMoveGroup, setTargetMoveGroup] = useState<string>('');
  const groupMenuRef = useRef<HTMLDivElement>(null);
  const groupSelectDropdownRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    function handleClickOutside(e: MouseEvent) {
      if (groupMenuRef.current && !groupMenuRef.current.contains(e.target as Node)) {
        setIsGroupMenuOpen(false);
      }
      if (groupSelectDropdownRef.current && !groupSelectDropdownRef.current.contains(e.target as Node)) {
        setIsGroupSelectOpen(false);
      }
    }
    document.addEventListener('mousedown', handleClickOutside);
    return () => document.removeEventListener('mousedown', handleClickOutside);
  }, []);

  // Tags & Notes State
  const [editedTags, setEditedTags] = useState<string>(asset?.tags || '');
  const [editedNotes, setEditedNotes] = useState<string>(asset?.notes || '');
  const [isSavingTags, setIsSavingTags] = useState(false);
  const [isSavingNotes, setIsSavingNotes] = useState(false);

  const handleSaveTags = async () => {
    if (!asset) return;
    setIsSavingTags(true);
    try {
      await api.updateDeviceTags(asset.id, editedTags);
      setSuccessMessage('Tags saved successfully.');
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to save tags.');
    } finally {
      setIsSavingTags(false);
    }
  };

  const handleSaveNotes = async () => {
    if (!asset) return;
    setIsSavingNotes(true);
    try {
      await api.updateDeviceNotes(asset.id, editedNotes);
      setSuccessMessage('Notes saved successfully.');
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to save notes.');
    } finally {
      setIsSavingNotes(false);
    }
  };

  const enterEditingMode = function () {
    if (!asset) return;
    const spaceIndex = asset.brandModel.indexOf(' ');
    if (spaceIndex !== -1) {
      setEditedBrand(asset.brandModel.substring(0, spaceIndex));
      setEditedModel(asset.brandModel.substring(spaceIndex + 1));
    } else {
      setEditedBrand(asset.brandModel);
      setEditedModel('');
    }
    setEditedSerial(asset.serial);
    setEditedCategory(asset.category.toLowerCase());
    setEditedGroup(asset.group || '');
    setEditedPurchaseDate(asset.purchaseDate);
    setEditedWarrantyExpiration(asset.warrantyExpiration);
    setEditedCost(asset.cost);
    setEditedHostname(asset.hostname || asset.id);

    // Set edit states for system info fields
    setEditedOS(asset.os || '');
    setEditedArchitecture(asset.architecture || '');
    setEditedWindowsVersion(asset.windowsVersion || '');
    setEditedWindowsDisplayVersion(asset.windowsDisplayVersion || '');
    setEditedWindowsInstallationType(asset.windowsInstallationType || '');
    setEditedLastUser(asset.lastUser || '');
    setEditedDomain(asset.domain || '');
    setEditedAntivirus(asset.antivirus || '');
    setEditedManufacturer(asset.manufacturer || '');
    setEditedMotherboard(asset.motherboard || '');
    setEditedProcessor(asset.processor || '');
    setEditedCores(asset.cores || '');
    setEditedMemoryUsable(asset.memoryUsable || '');
    setEditedBios(asset.bios || '');
    setEditedBiosReleaseDate(asset.biosReleaseDate || '');
    setEditedDisplayAdapters(asset.displayAdapters?.join(', ') || '');
    setEditedFirewall(asset.firewall || '');
    setEditedNetVersion(asset.netVersion || '');
    setEditedActiveServices(asset.activeServices || 0);

    setIsEditingSpecs(true);
  };

  const handleSaveSpecs = function () {
    if (!asset) return;
    onUpdateSpecs(asset.id, {
      brandModel: (editedBrand + ' ' + editedModel).trim(),
      serial: editedSerial,
      category: (editedCategory.charAt(0).toUpperCase() + editedCategory.slice(1)) as any,
      group: editedGroup || undefined,
      purchaseDate: editedPurchaseDate,
      warrantyExpiration: editedWarrantyExpiration,
      cost: Number(editedCost) || 0,
      hostname: editedHostname,

      // Save new system info overrides
      os: editedOS,
      architecture: editedArchitecture,
      windowsVersion: editedWindowsVersion,
      windowsDisplayVersion: editedWindowsDisplayVersion,
      windowsInstallationType: editedWindowsInstallationType,
      lastUser: editedLastUser,
      domain: editedDomain,
      antivirus: editedAntivirus,
      manufacturer: editedManufacturer,
      motherboard: editedMotherboard,
      processor: editedProcessor,
      cores: editedCores,
      memoryUsable: editedMemoryUsable,
      bios: editedBios,
      biosReleaseDate: editedBiosReleaseDate,
      displayAdapters: editedDisplayAdapters.split(',').map(s => s.trim()).filter(Boolean),
      firewall: editedFirewall,
      netVersion: editedNetVersion,
      activeServices: Number(editedActiveServices) || 0
    });
    setIsEditingSpecs(false);
    setSuccessMessage('Asset details updated successfully.');
  };

  const handleReassignSubmit = function () {
    if (!asset) return;
    onReassignAsset(asset.id, selectedRecipientId);
    setIsReassignmentOpen(false);
    setSuccessMessage('Asset ownership has been reassigned.');
  };

  const executeDecommission = function () {
    onDecommissionAsset(asset.id);
    setIsDecommissionConfirmOpen(false);
    setSuccessMessage('Hardware asset decommissioned.');
  };

  const handleUpgrade = async () => {
    if (!asset) return;
    try {
      setUpgrading(true);
      setUpgradeProgress({ status: 'Triggering upgrade...', percent: 0 });
      await api.triggerPatchUpgrade(asset.id);
      addToast({ message: 'Upgrade triggered successfully.', type: 'success' });
    } catch (err) {
      console.error('Failed to trigger upgrade', err);
      addToast({ message: 'Failed to trigger upgrade.', type: 'error' });
      setUpgrading(false);
      setUpgradeProgress(null);
    }
  };

  const handleRemoteControlLaunch = async function () {
    if (!asset) return;
    const newTab = window.open('about:blank', '_blank');
    if (newTab) {
      const targetName = String(asset.brandModel || asset.hostname || asset.id || '');
      const safeTargetName = targetName
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#39;');

      newTab.document.write(`<!DOCTYPE html>
<html>
<head>
  <title>Connecting Remote Control - Zepwire</title>
  <style>
    body { background-color: black; margin: 0; padding: 0; font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif; height: 100vh; display: flex; align-items: center; justify-content: center; overflow: hidden; }
    .background-layers { position: fixed; top: 0; bottom: 0; left: 0; right: 0; z-index: -1; }
    .background-layer-1 { position: absolute; width: 100%; height: 100%; background-image: radial-gradient(#fafafa 1%, transparent 2.8%); background-color: black; background-position: 0 0; background-size: 40px 40px; }
    .status-message { font-size: 1.1em; color: deepskyblue; white-space: nowrap; }
  </style>
</head>
<body>
  <div class="background-layers">
    <div class="background-layer-1"></div>
  </div>
  <div class="status-message">
    Connecting to ${safeTargetName}...
  </div>
</body>
</html>`);
      newTab.document.close();
    }

    try {
      const sessionUrl = await api.startRemoteControl(asset.id);
      api.addActivity({
        type: 'maintenance',
        text: `Started remote control session`,
        entityName: asset.brandModel || asset.id,
        statusLabel: 'Session Active'
      });
      if (newTab && !newTab.closed) {
        newTab.location.href = sessionUrl;
      } else {
        window.open(sessionUrl, '_blank');
      }
    } catch (e: any) {
      const msg = e.message || "Could not start remote control.";
      if (newTab && !newTab.closed) {
        const container = newTab.document.createElement('div');
        container.style.cssText = "background:#0b0f19;color:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;display:flex;align-items:center;justify-content:center;height:100vh;margin:0;";

        const card = newTab.document.createElement('div');
        card.style.cssText = "text-align:center;max-width:440px;padding:36px;background:#131b2e;border:1px solid #ef444455;border-radius:14px;box-shadow:0 20px 40px rgba(0,0,0,0.6);";

        const icon = newTab.document.createElement('div');
        icon.textContent = "⚠️";
        icon.style.cssText = "font-size:36px;margin-bottom:12px;";

        const title = newTab.document.createElement('h2');
        title.textContent = "Remote Control Failed";
        title.style.cssText = "margin:0 0 10px;font-size:18px;color:#f87171;font-weight:600;";

        const text = newTab.document.createElement('p');
        text.textContent = msg;
        text.style.cssText = "margin:0 0 24px;color:#94a3b8;font-size:14px;line-height:1.5;";

        const closeBtn = newTab.document.createElement('button');
        closeBtn.textContent = "Close Tab";
        closeBtn.style.cssText = "background:#1e293b;border:1px solid #334155;color:#f8fafc;padding:9px 20px;border-radius:8px;font-size:13px;font-weight:500;cursor:pointer;transition:background 0.2s;";
        closeBtn.onclick = function () {
          newTab.close();
        };

        card.appendChild(icon);
        card.appendChild(title);
        card.appendChild(text);
        card.appendChild(closeBtn);
        container.appendChild(card);
        newTab.document.body.replaceChildren(container);
      }
      setErrorMessage(msg);
    }
  };

  if (!asset) {
    return (
      <Card className="p-12 text-center text-[var(--text-muted)] text-sm">
        No asset available. Go back to Inventory and add or select an asset.
      </Card>
    );
  }

  const osLower = (asset?.os || '').toLowerCase();
  const isLinux = osLower.includes('linux') || osLower.includes('ubuntu') || osLower.includes('kali') || osLower.includes('debian') || osLower.includes('fedora') || osLower.includes('centos') || osLower.includes('rhel') || osLower.includes('arch') || osLower.includes('manjaro') || osLower.includes('mint') || osLower.includes('alpine');
  const isMac = osLower.includes('mac') || osLower.includes('darwin') || osLower.includes('osx') || osLower.includes('apple');
  const isWindows = !isLinux && !isMac;

  const assetLogs = logs.filter(function (l) { return l.assetId === asset.id; });
  const CategoryIcon = asset.category === 'Laptops' ? Laptop : Monitor;

  const getAssetStatusVariant = (status: string): 'accent' | 'info' | 'warning' | 'danger' | 'neutral' => {
    switch (status) {
      case 'Assigned': return 'accent';
      case 'Available': return 'info';
      case 'Maintenance': return 'warning';
      case 'Retired': return 'danger';
      default: return 'neutral';
    }
  };

  return (
    <div className="w-full space-y-6">

      {/* Interactive Breadcrumb Trail Navigation */}
      {onTabChange && (
        <div className="flex items-center gap-2 text-xs font-semibold text-[var(--text-muted)] pb-1 select-none">
          <button
            onClick={() => {
              localStorage.removeItem('zepwire_target_group');
              onTabChange('groups');
            }}
            className="hover:underline transition-colors cursor-pointer text-[var(--sidebar-active-ind)] font-bold"
            title="Open Device Groups Tab"
          >
            Group
          </button>
          <span className="text-[var(--text-muted)] font-mono text-[11px]">\</span>
          <button
            onClick={() => {
              const grp = asset.group || asset.department || 'Unassigned';
              localStorage.setItem('zepwire_target_group', grp);
              onTabChange('groups');
            }}
            className="hover:underline transition-colors cursor-pointer text-[var(--sidebar-active-ind)]"
            title={`Open group view for: ${asset.group || asset.department || 'Unassigned'}`}
          >
            {asset.group || asset.department || 'Unassigned'}
          </button>
          <span className="text-[var(--text-muted)] font-mono text-[11px]">\</span>
          <span className="text-[var(--text-primary)] font-bold">
            {asset.hostname || asset.brandModel || asset.id}
          </span>
        </div>
      )}

      {/* Page Header */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4 border-b border-[var(--border)]">
        <div className="flex items-center gap-4">
          <div className="w-12 h-12 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] flex items-center justify-center shrink-0 shadow-2xs">
            <CategoryIcon size={24} className="text-[var(--text-muted)]" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold text-[var(--text-primary)] tracking-tight m-0 select-all">
                {asset.hostname || asset.id}
              </h2>
              <Badge variant={isOnline ? 'success' : 'neutral'} dot dotPulse={isOnline}>
                {isOnline ? 'Online' : 'Offline'}
              </Badge>
              <Badge variant={getAssetStatusVariant(asset.status)}>
                {asset.status}
              </Badge>
            </div>
            <div className="flex items-center gap-2 text-xs text-[var(--text-muted)] font-mono">
              <span>{asset.brandModel || 'Workstation'}</span>
              {(asset.publicIp || asset.ip) && (
                <>
                  <span>•</span>
                  <span>{asset.publicIp || asset.ip}</span>
                </>
              )}
            </div>
          </div>
        </div>

        {/* Header CTA Buttons */}
        <div className="flex items-center gap-2 flex-wrap">
          {asset.status !== 'Retired' && (
            <Button
              variant="secondary"
              size="sm"
              icon={Monitor}
              onClick={handleRemoteControlLaunch}
              {...remoteControlProps}
            >
              Remote Control
            </Button>
          )}

          <Button
            variant="secondary"
            size="sm"
            icon={UserPlus}
            onClick={() => setIsReassignmentOpen(!isReassignmentOpen)}
          >
            Reassign
          </Button>

          {asset.status !== 'Retired' && (
            <Button
              variant="danger"
              size="sm"
              icon={Power}
              onClick={() => setIsDecommissionConfirmOpen(true)}
            >
              Decommission
            </Button>
          )}

          {isEditingSpecs ? (
            <div className="flex items-center gap-1.5">
              <Button
                variant="ghost"
                size="sm"
                icon={Undo2}
                onClick={() => setIsEditingSpecs(false)}
              >
                Cancel
              </Button>
              <Button
                variant="primary"
                size="sm"
                icon={Save}
                onClick={handleSaveSpecs}
              >
                Save Specs
              </Button>
            </div>
          ) : (
            <Button
              variant="primary"
              size="sm"
              icon={Sparkles}
              onClick={enterEditingMode}
            >
              Edit Specs
            </Button>
          )}
        </div>
      </div>

      {/* Reassignment Panel */}
      {isReassignmentOpen && (
        <Card className="p-5 flex flex-col gap-4 animate-in fade-in duration-200 max-w-xl">
          <div className="flex justify-between items-center pb-2 border-b border-[var(--border)]">
            <h4 className="text-xs font-bold font-sans text-[var(--text-primary)] flex items-center gap-2">
              <UserPlus size={14} className="text-[var(--text-muted)]" />
              <span>Reassign Hardware Ownership</span>
            </h4>
            <Button
              variant="ghost"
              size="sm"
              onClick={() => setIsReassignmentOpen(false)}
            >
              Dismiss
            </Button>
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-3 items-end">
            <div className="sm:col-span-2 space-y-1">
              <label className="block text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase">Assigned User</label>
              <CustomSelect
                value={selectedRecipientId}
                options={[
                  { value: '', label: 'Select individual recipient...' },
                  { value: 'unassigned', label: 'Unassigned (Return to Available Pool)' },
                  ...teamMembers.map(t => ({ value: t.id, label: `${t.name} (${t.department})` }))
                ]}
                onChange={val => setSelectedRecipientId(val)}
              />
            </div>
            <Button
              variant="primary"
              size="sm"
              onClick={handleReassignSubmit}
              className="w-full h-9"
            >
              Apply Reassignment
            </Button>
          </div>
        </Card>
      )}

      {/* Main Grid */}
      <div className="space-y-6">

        {/* System Information - full width theme-reactive card */}
        <section className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-6 md:p-8 shadow-xs text-[var(--text-primary)] flex flex-col transition-all">
          <div className="pb-6 border-b border-[var(--border)] mb-6 flex flex-col sm:flex-row justify-between items-start sm:items-center gap-4">
            <div>
              <h3 className="font-sans text-xl font-bold text-[var(--text-primary)] tracking-tight m-0">System Information</h3>
              <p className="font-sans text-xs text-[var(--text-muted)] mt-1">Detailed hardware and software specifications for this workstation.</p>
            </div>

            <div className="text-[var(--text-muted)] text-[11px] self-end sm:auto font-mono">
              Last Sync: {asset.lastSync || 'N/A'}
            </div>

            <div className="flex items-center gap-2.5 shrink-0 flex-wrap">
              {/* Organization Device Group Selector + 3-dots Menu */}
              <div className="relative flex items-center gap-1.5">
                {/* Theme-Reactive Custom Group Selector Button */}
                <div className="relative" ref={groupSelectDropdownRef}>
                  <button
                    onClick={() => setIsGroupSelectOpen(!isGroupSelectOpen)}
                    title="Click to select or change device group"
                    className="flex items-center gap-2 px-3.5 py-1.5 rounded-lg text-xs font-semibold bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer transition-all shadow-2xs group"
                    type="button">
                    <Layers size={14} className="text-[var(--sidebar-active-ind)] shrink-0" />
                    <span>{asset?.group ? `Group: ${asset.group}` : 'No Group Assigned'}</span>
                    <ChevronDown size={12} className={`text-[var(--text-muted)] group-hover:text-[var(--text-primary)] transition-transform duration-150 shrink-0 ${isGroupSelectOpen ? 'rotate-180' : ''}`} />
                  </button>

                  {/* Custom Group Dropdown Popover */}
                  {isGroupSelectOpen && (
                    <div className="absolute left-0 mt-2 w-56 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-xl z-50 py-1.5 text-xs text-[var(--text-primary)] animate-in fade-in duration-100">
                      <div className="px-3.5 py-1 text-[10px] font-mono text-[var(--text-muted)] uppercase tracking-wider font-bold">
                        Select Device Group
                      </div>

                      <button
                        onClick={async () => {
                          setIsGroupSelectOpen(false);
                          try {
                            await onUpdateSpecs(asset.id, { group: '' });
                            addToast({ message: 'Removed from group', type: 'success' });
                          } catch (err: any) {
                            addToast({ message: err.message || 'Failed to update group', type: 'error' });
                          }
                        }}
                        className={`w-full text-left px-3.5 py-2 flex items-center justify-between transition-colors cursor-pointer ${!asset?.group ? 'bg-[var(--sidebar-active-bg)] text-[var(--sidebar-active-txt)] font-bold' : 'hover:bg-[var(--bg-hover)] text-[var(--text-primary)]'
                          }`}
                        type="button"
                      >
                        <span className="flex items-center gap-2">
                          <FolderX size={14} className="text-[var(--text-muted)] shrink-0" />
                          No Group Assigned
                        </span>
                        {!asset?.group && <Check size={14} className="text-[var(--sidebar-active-ind)]" />}
                      </button>

                      {groups.map(g => {
                        const isSelected = asset?.group === g.name;
                        return (
                          <button
                            key={g.id}
                            onClick={async () => {
                              setIsGroupSelectOpen(false);
                              try {
                                await onUpdateSpecs(asset.id, { group: g.name });
                                addToast({ message: `Moved to group '${g.name}'`, type: 'success' });
                              } catch (err: any) {
                                addToast({ message: err.message || 'Failed to update group', type: 'error' });
                              }
                            }}
                            className={`w-full text-left px-3.5 py-2 flex items-center justify-between transition-colors cursor-pointer ${isSelected ? 'bg-[var(--sidebar-active-bg)] text-[var(--sidebar-active-txt)] font-bold' : 'hover:bg-[var(--bg-hover)] text-[var(--text-primary)]'
                              }`}
                            type="button"
                          >
                            <span className="flex items-center gap-2 truncate">
                              <Layers size={14} className={isSelected ? 'text-[var(--sidebar-active-ind)]' : 'text-[var(--text-muted)]'} />
                              <span className="truncate">{g.name}</span>
                            </span>
                            {isSelected && <Check size={14} className="text-[var(--sidebar-active-ind)] shrink-0" />}
                          </button>
                        );
                      })}

                      <div className="my-1 border-t border-[var(--border)]"></div>

                      <button
                        onClick={() => {
                          setIsGroupSelectOpen(false);
                          if (onTabChange) onTabChange('groups');
                        }}
                        className="w-full text-left px-3.5 py-2 flex items-center gap-2 text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                        type="button"
                      >
                        <ExternalLink size={14} className="text-[var(--text-muted)]" />
                        <span>Manage Organization Groups</span>
                      </button>
                    </div>
                  )}
                </div>

                {/* Theme-Reactive 3 Horizontal Dots Action Button */}
                <div className="relative" ref={groupMenuRef}>
                  <button
                    onClick={() => setIsGroupMenuOpen(!isGroupMenuOpen)}
                    title="Group Actions"
                    className="p-1.5 rounded-lg text-xs font-semibold bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer transition-all shadow-2xs flex items-center justify-center"
                    type="button"
                  >
                    <MoreHorizontal size={14} className="text-[var(--text-muted)] hover:text-[var(--text-primary)]" />
                  </button>

                  {/* Dropdown Menu */}
                  {isGroupMenuOpen && (
                    <div className="absolute right-0 mt-2 w-52 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-xl z-50 py-1 text-xs text-[var(--text-primary)] animate-in fade-in duration-100">
                      <button
                        onClick={() => {
                          setIsGroupMenuOpen(false);
                          setTargetMoveGroup(asset?.group || '');
                          setIsMoveGroupModalOpen(true);
                        }}
                        className="w-full text-left px-3.5 py-2 flex items-center gap-2 text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                        type="button"
                      >
                        <FolderInput size={14} className="text-[var(--sidebar-active-ind)]" />
                        <span>Move to Group...</span>
                      </button>

                      {asset?.group && (
                        <button
                          onClick={async () => {
                            setIsGroupMenuOpen(false);
                            try {
                              await onUpdateSpecs(asset.id, { group: '' });
                              addToast({ message: 'Device removed from group.', type: 'success' });
                            } catch (err: any) {
                              addToast({ message: err.message || 'Failed to remove from group.', type: 'error' });
                            }
                          }}
                          className="w-full text-left px-3.5 py-2 flex items-center gap-2 text-rose-500 hover:bg-rose-500/10 transition-colors cursor-pointer"
                          type="button"
                        >
                          <FolderX size={14} className="text-rose-500" />
                          <span>Remove from Group</span>
                        </button>
                      )}

                      <div className="my-1 border-t border-[var(--border)]"></div>

                      <button
                        onClick={() => {
                          setIsGroupMenuOpen(false);
                          if (onTabChange) onTabChange('groups');
                        }}
                        className="w-full text-left px-3.5 py-2 flex items-center gap-2 text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                        type="button"
                      >
                        <ExternalLink size={14} className="text-[var(--text-muted)]" />
                        <span>Manage Organization Groups</span>
                      </button>
                    </div>
                  )}
                </div>
              </div>

              <button
                onClick={() => onTabChange && onTabChange('device-logs')}
                className="flex items-center gap-2 px-3.5 py-1.5 rounded-lg text-xs font-semibold bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer transition-all shadow-2xs"
                type="button"
              >
                <History size={14} className="text-amber-500" />
                <span>Change Logs</span>
              </button>
            </div>
          </div>

          {isEditingSpecs ? (
            <div className="space-y-6">
              {/* Telemetry Notice Banner */}
              <div className="p-4 rounded-xl bg-amber-500/10 border border-amber-500/20 text-amber-500 text-xs flex items-center gap-3">
                <ShieldAlert size={18} className="shrink-0" />
                <div className="space-y-0.5">
                  <p className="font-bold m-0 text-xs">Live Telemetry Protected (Read-Only Specs)</p>
                  <p className="m-0 text-[11px] opacity-90">
                    Operating System, Hardware, CPU, Memory, BIOS, Motherboard, and Network specifications are live telemetry reported directly from the device and update automatically when system changes occur on the endpoint. You can manage administrative metadata below.
                  </p>
                </div>
              </div>

              {/* EDITABLE ADMINISTRATIVE METADATA */}
              <div className="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-3 gap-4 p-4 bg-[var(--input-bg)] border border-[var(--border)] rounded-xl">
                <div className="space-y-1">
                  <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase">Asset Group</label>
                  <CustomSelect
                    value={editedGroup}
                    options={[
                      { value: '', label: 'Select group...' },
                      ...groups.map(g => ({ value: g.name, label: g.name }))
                    ]}
                    onChange={val => setEditedGroup(val)}
                  />
                </div>

                <div className="space-y-1">
                  <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase">Department</label>
                  <input
                    type="text"
                    className="w-full bg-[var(--bg-surface)] text-[var(--text-primary)] border border-[var(--border)] rounded px-3 py-1.5 text-xs outline-none focus:border-[var(--input-focus-border)] transition-colors"
                    value={editedDepartment}
                    onChange={e => setEditedDepartment(e.target.value)}
                  />
                </div>

                <div className="space-y-1">
                  <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase">Warranty Expiration</label>
                  <input
                    type="date"
                    className="w-full bg-[var(--bg-surface)] text-[var(--text-primary)] border border-[var(--border)] rounded px-3 py-1.5 text-xs outline-none focus:border-[var(--input-focus-border)] transition-colors"
                    value={editedWarrantyExpiration}
                    onChange={e => setEditedWarrantyExpiration(e.target.value)}
                  />
                </div>

                <div className="space-y-1">
                  <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase">Purchase Cost ($)</label>
                  <input
                    type="number"
                    className="w-full bg-[var(--bg-surface)] text-[var(--text-primary)] border border-[var(--border)] rounded px-3 py-1.5 text-xs outline-none focus:border-[var(--input-focus-border)] transition-colors"
                    value={editedCost}
                    onChange={e => setEditedCost(Number(e.target.value) || 0)}
                  />
                </div>

                <div className="space-y-1 sm:col-span-2">
                  <label className="block text-[10px] font-mono text-[var(--text-muted)] uppercase">Asset Tags</label>
                  <input
                    type="text"
                    placeholder="e.g. VIP, Executive, Production"
                    className="w-full bg-[var(--bg-surface)] text-[var(--text-primary)] border border-[var(--border)] rounded px-3 py-1.5 text-xs outline-none focus:border-[var(--input-focus-border)] transition-colors"
                    value={editedTags}
                    onChange={e => setEditedTags(e.target.value)}
                  />
                </div>
              </div>
            </div>
          ) : (
            <>
              {/* VIEW MODE: Two columns */}
              <div className="grid grid-cols-1 md:grid-cols-2 gap-x-12 gap-y-8">

                {/* SOFTWARE & OS COLUMN */}
                <div className="flex flex-col">
                  <h4 className="text-[10px] font-black text-[var(--sidebar-active-ind)] uppercase tracking-widest border-b border-[var(--border)] pb-2 mb-4 font-mono">Software &amp; OS</h4>

                  <div className="space-y-3.5">
                    <div className="flex justify-between items-start text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Operating System</span>
                      <span className="font-semibold text-[var(--text-primary)] text-right max-w-[280px]">{getOsDisplay(asset).detail || 'N/A'}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Architecture</span>
                      <span className="font-semibold text-[var(--text-primary)]">{asset.architecture || 'N/A'}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">
                        {isLinux ? 'Kernel Version' : isMac ? 'macOS Version' : 'Windows Version'}
                      </span>
                      <span className="font-semibold text-[var(--text-primary)]">
                        {asset.windowsVersion && asset.windowsVersion !== 'N/A'
                          ? asset.windowsVersion
                          : 'N/A'}
                      </span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">
                        {isLinux ? 'Desktop Environment' : isMac ? 'macOS Build' : 'Windows Display Version'}
                      </span>
                      <span className="font-semibold text-[var(--text-primary)]">
                        {asset.windowsDisplayVersion && asset.windowsDisplayVersion !== 'N/A'
                          ? asset.windowsDisplayVersion
                          : 'N/A'}
                      </span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">
                        {isLinux ? 'Package Manager' : isMac ? 'FileVault Status' : 'Windows Installation Type'}
                      </span>
                      <span className="font-semibold text-[var(--text-primary)]">
                        {asset.windowsInstallationType && asset.windowsInstallationType !== 'N/A'
                          ? asset.windowsInstallationType
                          : 'N/A'}
                      </span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Last User</span>
                      <span className="font-mono font-semibold text-[var(--text-primary)] select-all">{asset.lastUser || 'N/A'}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Domain</span>
                      <span className="font-mono font-semibold text-[var(--text-primary)]">{asset.domain === 'N/A' ? 'N/A' : (asset.domain || 'N/A')}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Antivirus Product</span>
                      <div className="flex items-center gap-1.5">
                        <span className="font-semibold text-[var(--text-primary)]">{asset.antivirus || 'N/A'}</span>
                        <button type="button" className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-0.5 rounded transition-colors cursor-pointer">
                          <svg className="w-3.5 h-3.5" fill="currentColor" viewBox="0 0 24 24">
                            <path d="M12 8c1.1 0 2-.9 2-2s-.9-2-2-2-2 .9-2 2 .9 2 2 2zm0 2c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2zm0 6c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2z" />
                          </svg>
                        </button>
                      </div>
                    </div>

                    <div className="flex justify-between items-start text-xs pb-1">
                      <span className="text-[var(--text-muted)] font-medium">Warranty Expiration</span>
                      <div className="flex flex-col items-end gap-1.5">
                        <div className="flex items-center gap-1.5 bg-[var(--input-bg)] border border-[var(--border)] rounded-md px-2.5 py-1 text-xs text-[var(--text-primary)]">
                          <span className="font-mono font-bold tracking-wide">{asset.warrantyExpiration || 'N/A'}</span>
                          <Calendar size={12} className="text-[var(--text-muted)]" />
                        </div>
                      </div>
                    </div>
                  </div>
                </div>

                {/* HARDWARE & SYSTEM COLUMN */}
                <div className="flex flex-col">
                  <h4 className="text-[10px] font-black text-[var(--sidebar-active-ind)] uppercase tracking-widest border-b border-[var(--border)] pb-2 mb-4 font-mono">Hardware &amp; System</h4>

                  <div className="space-y-3.5">
                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Manufacturer</span>
                      <span className="font-semibold text-[var(--text-primary)]">{asset.manufacturer || 'Unknown'}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Model</span>
                      <span className="font-semibold text-[var(--text-primary)]">{asset.model || 'Unknown'}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Serial Number</span>
                      <span className="font-mono font-semibold text-[var(--text-primary)] select-all">{asset.serial || 'N/A'}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Motherboard</span>
                      <span className="font-mono font-semibold text-[var(--text-primary)]">{asset.motherboard || 'Unknown'}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Processor</span>
                      <div className="flex items-center gap-1.5 max-w-[300px]">
                        <span className="font-semibold text-[var(--text-primary)] text-right leading-right">{asset.processor || 'Unknown'}</span>
                      </div>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">Total Physical Cores</span>
                      <span className="font-bold text-[var(--sidebar-active-ind)] font-mono">{asset.cores || 'N/A'}</span>
                    </div>

                    <div className="flex justify-between items-center text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium flex items-center gap-1.5">
                        <span>Memory (Installed / Usable)</span>
                      </span>
                      <div className="flex items-center gap-2">
                        <span className="font-semibold text-[var(--text-primary)] font-mono">{asset.ram || 'N/A'}</span>
                        {asset.memoryUsable && asset.memoryUsable !== 'N/A' && (
                          <Badge variant="success" size="sm" className="font-mono font-bold">
                            {asset.memoryUsable}
                          </Badge>
                        )}
                      </div>
                    </div>

                    <div className="flex justify-between items-start text-xs border-b border-[var(--border)]/45 pb-2">
                      <span className="text-[var(--text-muted)] font-medium">BIOS</span>
                      <div className="text-right">
                        <div className="font-semibold text-[var(--text-primary)] font-mono">{asset.bios || 'N/A'}</div>
                        <div className="text-[10px] text-[var(--text-muted)]">Released: {asset.biosReleaseDate || 'N/A'}</div>
                      </div>
                    </div>

                    <div className="flex justify-between items-start text-xs pb-1">
                      <span className="text-[var(--text-muted)] font-medium">Display Adapters</span>
                      <div className="space-y-1 text-right flex flex-col items-end">
                        {(asset.displayAdapters && asset.displayAdapters.length > 0 ? asset.displayAdapters : ['N/A']).map((adapter, idx) => (
                          <div key={idx} className="flex items-center gap-1.5 text-xs text-[var(--text-primary)]">
                            <span>{adapter}</span>
                          </div>
                        ))}
                      </div>
                    </div>
                  </div>
                </div>

              </div>

              {/* Telemetry Diagnostics Toolbar */}
              <div className="mt-8 border-t border-[var(--border)] pt-5 space-y-4">
                <div className="flex flex-wrap items-center justify-between gap-3">
                  <div className="flex items-center gap-2">
                    <Activity size={15} className="text-[var(--sidebar-active-ind)]" />
                    <span className="text-xs font-bold font-sans text-[var(--text-primary)] uppercase tracking-wider">
                      Endpoint Diagnostics &amp; Tools
                    </span>
                  </div>

                  <div className="flex items-center gap-4 text-xs font-mono">
                    <div className="flex items-center gap-1.5">
                      <span className="text-[var(--text-muted)] text-[11px] uppercase">Firewall:</span>
                      <span className="font-semibold text-[var(--text-primary)]">{asset.firewall || 'Active'}</span>
                    </div>
                    {isWindows && asset.netVersion && (
                      <div className="flex items-center gap-1.5 border-l border-[var(--border)] pl-4">
                        <span className="text-[var(--text-muted)] text-[11px] uppercase">.NET:</span>
                        <span className="font-semibold text-[var(--text-primary)]">{asset.netVersion}</span>
                      </div>
                    )}
                  </div>
                </div>

                <div className="flex flex-wrap items-center gap-2">
                  {isWindows && (
                    <Button
                      variant="secondary"
                      size="sm"
                      icon={Sliders}
                      onClick={() => onTabChange && onTabChange('device-services')}
                      title="View active background services"
                    >
                      Services {asset.activeServices ? `(${asset.activeServices})` : ''}
                    </Button>
                  )}

                  <Button
                    variant="secondary"
                    size="sm"
                    icon={Folder}
                    onClick={() => onTabChange && onTabChange('device-files')}
                    title="Browse device file system"
                  >
                    Files
                  </Button>

                  <Button
                    variant="secondary"
                    size="sm"
                    icon={Package}
                    onClick={() => onTabChange && onTabChange('device-software')}
                    title="View installed software packages"
                  >
                    Software
                  </Button>

                  <Button
                    variant="secondary"
                    size="sm"
                    icon={Activity}
                    onClick={() => onTabChange && onTabChange('device-processes')}
                    title="View running processes"
                  >
                    Processes
                  </Button>

                  {isWindows && (
                    <Button
                      variant="secondary"
                      size="sm"
                      icon={Sliders}
                      onClick={() => onTabChange && onTabChange('device-registry')}
                      title="Open Windows Registry editor"
                    >
                      Registry
                    </Button>
                  )}

                  {!isMac && (
                    <Button
                      variant="secondary"
                      size="sm"
                      icon={FileText}
                      onClick={() => onTabChange && onTabChange('device-events')}
                      title={isLinux ? 'View Linux system logs' : 'View Windows event logs'}
                    >
                      {isLinux ? 'System Logs' : 'Event Viewer'}
                    </Button>
                  )}

                  {!isMac && (
                    <Button
                      variant="secondary"
                      size="sm"
                      icon={CalendarClock}
                      onClick={() => onTabChange && onTabChange('device-tasks')}
                      title={isLinux ? 'View cron jobs' : 'View scheduled tasks'}
                    >
                      {isLinux ? 'Cron Jobs' : 'Scheduled Tasks'}
                    </Button>
                  )}

                  <Button
                    variant="secondary"
                    size="sm"
                    icon={HeartPulse}
                    onClick={() => onTabChange && onTabChange('device-health')}
                    title="Check hardware health, temperatures and SMART metrics"
                  >
                    Health
                  </Button>

                  <Button
                    variant="secondary"
                    size="sm"
                    icon={ShieldCheck}
                    onClick={() => onTabChange && onTabChange('device-security')}
                    title={isLinux ? 'LUKS & Security Keys' : isMac ? 'FileVault & Keys' : 'BitLocker & Keys'}
                  >
                    {isLinux ? 'LUKS & Keys' : isMac ? 'FileVault & Keys' : 'BitLocker & Keys'}
                  </Button>

                  <Button
                    variant="secondary"
                    size="sm"
                    icon={Network}
                    onClick={() => onTabChange && onTabChange('device-network')}
                    title="Inspect live network configuration and adapters"
                  >
                    Network
                  </Button>
                </div>
              </div>
            </>
          )}
        </section>

        {/* Purchase Details + Terminal stacked */}
        <div className="flex flex-col gap-6 items-stretch">

          {/* Remote Diagnostic Terminal - Matches Old UI */}
          <section className="bg-[#2d2d2d] rounded-xl shadow-md flex flex-col overflow-hidden border border-[#3e3e42]">
            {/* Terminal Header */}
            <div className="flex items-center justify-between bg-[#1e1e1e] text-slate-300 px-3.5 py-2.5 border-b border-[#3e3e42] text-xs">
              <div className="flex items-center gap-2.5 font-semibold">
                <Terminal size={14} className="text-slate-400" />
                <span className="font-mono text-xs tracking-wider uppercase font-bold text-slate-200">Terminal</span>

                {/* Explicit ON / OFF Switch */}
                <div className="flex items-center ml-2 bg-[#121212] p-0.5 rounded-md border border-[#3e3e42] shadow-inner" role="group" aria-label="Terminal Power Switch">
                  <button
                    type="button"
                    onClick={() => {
                      if (isTerminalActive) deactivateTerminal();
                    }}
                    disabled={!isTerminalActive || isTerminalConnecting}
                    className={`px-2.5 py-1 rounded text-[11px] font-bold font-mono transition-all flex items-center gap-1 ${
                      !isTerminalActive
                        ? 'bg-rose-500/20 text-rose-400 border border-rose-500/30 shadow-xs'
                        : 'text-slate-400 hover:text-slate-200 cursor-pointer'
                    } disabled:cursor-not-allowed`}
                    title={!isOnline ? "Device is offline — Terminal is OFF" : "Turn Terminal OFF"}
                  >
                    <span className={`w-1.5 h-1.5 rounded-full ${!isTerminalActive ? 'bg-rose-400' : 'bg-slate-600'}`} />
                    OFF
                  </button>

                  <button
                    type="button"
                    onClick={() => {
                      if (!isTerminalActive && isOnline) activateTerminal();
                    }}
                    disabled={isTerminalActive || isTerminalConnecting || !isOnline}
                    className={`px-2.5 py-1 rounded text-[11px] font-bold font-mono transition-all flex items-center gap-1 ${
                      isTerminalActive
                        ? 'bg-emerald-600 text-white font-bold'
                        : !isOnline
                          ? 'text-slate-600 cursor-not-allowed opacity-40'
                          : 'text-slate-400 hover:text-emerald-400 cursor-pointer'
                    } disabled:cursor-not-allowed`}
                    title={!isOnline ? "Device is offline — Cannot turn ON" : "Turn Terminal ON"}
                  >
                    <span className={`w-1.5 h-1.5 rounded-full ${isTerminalActive ? 'bg-white' : !isOnline ? 'bg-slate-600' : 'bg-slate-500'}`} />
                    ON
                  </button>
                </div>

                {/* Status Indicator */}
                {isTerminalConnecting ? (
                  <Badge variant="warning" size="sm" dot dotPulse className="font-mono">
                    Connecting...
                  </Badge>
                ) : isTerminalActive ? (
                  <Badge variant="success" size="sm" dot className="font-mono">
                    Active
                  </Badge>
                ) : (
                  <Badge variant="neutral" size="sm" dot className="font-mono">
                    {!isOnline ? 'Locked (Offline)' : 'Standby'}
                  </Badge>
                )}
              </div>

              {/* Header Right Actions */}
              <div className="flex items-center gap-3">
                {/* Connect Interactive Terminal Button - Along side ON/OFF option when device is online */}
                {isOnline && !isInteractiveSessionActive && (
                  <Button
                    variant="primary"
                    size="sm"
                    icon={Terminal}
                    onClick={handleStartInteractiveSession}
                    disabled={isTerminalConnecting}
                    title="Connect full interactive xterm terminal"
                  >
                    Connect Interactive Terminal
                  </Button>
                )}

                {isInteractiveSessionActive && (
                  <Button
                    variant="secondary"
                    size="sm"
                    onClick={() => setIsInteractiveSessionActive(false)}
                  >
                    Exit Interactive
                  </Button>
                )}

                <div className="flex items-center gap-1.5 pl-2 border-l border-[#3e3e42]">
                  <Badge variant={isOnline ? 'success' : 'danger'} size="sm" dot dotPulse={isOnline}>
                    {isOnline ? 'Online' : 'Offline'}
                  </Badge>
                </div>

                <button className="flex items-center gap-1.5 hover:text-white transition-colors cursor-pointer text-xs">
                  <Terminal size={14} className="opacity-70" />
                  <span>Quick Scripts</span>
                </button>
              </div>
            </div>

            {/* Terminal Output */}
            <div ref={terminalContainerRef} className="p-4 font-mono text-[13px] h-[350px] overflow-y-auto whitespace-pre-wrap flex flex-col gap-0.5 relative text-left">
              {isInteractiveSessionActive && asset ? (
                <div className="absolute inset-0 z-10 bg-[#1e1e1e]">
                  <InteractiveTerminal
                    deviceId={asset.id}
                    shellMode={shellMode}
                    signalRConnection={signalRConnection}
                    onClose={() => setIsInteractiveSessionActive(false)}
                  />
                </div>
              ) : (
                <>
                  {terminalOutput.map(function (line, i) {
                    // Mirror the exact class names from the Blazor DevicesFrame terminal
                    if (line.cls === 'font-weight-bold') {
                      return <div key={i} className="text-white font-bold mt-2">{line.text}</div>;
                    }
                    if (line.cls === 'text-danger') {
                      return <div key={i} className="text-rose-400">{line.text}</div>;
                    }
                    if (line.cls === 'text-info') {
                      return <div key={i} className="text-[#4ec9b0]">{line.text}</div>;
                    }
                    // Default: command prompt lines / blank lines
                    return <div key={i} className="text-[#569cd6]">{line.text || <>&nbsp;</>}</div>;
                  })}

                  {isExecutingCommand && (
                    <div className="flex items-center gap-2 text-[#6a9955] mt-2">
                      <div className="w-1.5 h-3 bg-[#6a9955] animate-pulse" /> Running...
                    </div>
                  )}
                  <div ref={terminalEndRef} />

                  {terminalOutput.length > 4 && (
                    <Button
                      variant="ghost"
                      size="sm"
                      onClick={function () {
                        setTerminalOutput([
                          { text: `${asset?.brandModel.toUpperCase()} @ ${new Date().toLocaleString()}`, cls: 'font-weight-bold' },
                          { text: terminalBannerLine, cls: '' },
                          {
                            text: !isOnline
                              ? 'Device is OFFLINE. Terminal is locked to OFF.'
                              : !isTerminalActive
                                ? 'Terminal is OFF. Switch power to ON or click "Connect Interactive Terminal".'
                                : `Terminal is ON (${shellMode}). Ready for commands.`,
                            cls: !isOnline ? 'text-danger' : 'text-info'
                          },
                          { text: '', cls: '' },
                        ]);
                      }}
                      className="absolute top-2.5 right-4 text-xs text-slate-400 hover:text-slate-200"
                    >
                      Clear Log
                    </Button>
                  )}
                </>
              )}
            </div>{/* end terminal output */}

            {/* Terminal Input Bar */}
            <div className="p-2 bg-[#252526] border-t border-[#454545] flex items-center gap-2 rounded-b-xl">
              <button
                className="bg-[#454545] hover:bg-[#505050] text-white px-3 py-1.5 rounded shadow-sm text-sm font-bold transition-colors disabled:opacity-40"
                disabled={isInteractiveSessionActive || !isTerminalActive}
                title="Help"
              >
                ?
              </button>
              <div className={`w-32 ${isInteractiveSessionActive || !isTerminalActive ? 'opacity-40 pointer-events-none' : ''}`}>
                <CustomSelect
                  value={shellMode}
                  theme="dark"
                  searchable={false}
                  buttonClassName="h-8 !rounded text-xs font-mono !border-[#555] !bg-[#3c3c3c] hover:!bg-[#484848] !text-slate-200"
                  options={assetOsType === 'Windows' ? [
                    { value: 'PSCore', label: 'PSCore' },
                    { value: 'WinPS', label: 'WinPS' },
                    { value: 'CMD', label: 'CMD' },
                    { value: 'Bash', label: 'Bash' }
                  ] : [
                    { value: 'Bash', label: 'Bash' },
                    { value: 'Zsh', label: 'Zsh' }
                  ]}
                  onChange={val => {
                    setShellMode(val);
                    setIsInteractiveSessionActive(false);
                  }}
                />
              </div>
              <input
                type="text"
                placeholder={
                  isInteractiveSessionActive
                    ? "Input is handled directly in the interactive terminal canvas above"
                    : !isOnline
                      ? "Device is offline — terminal is OFF"
                      : !isTerminalActive
                        ? "Terminal is OFF — Switch to ON above to execute commands"
                        : isTerminalConnecting
                          ? "Connecting terminal session..."
                          : "Enter a terminal command..."
                }
                className="flex-1 bg-[#3c3c3c] text-slate-200 border border-[#555] placeholder-slate-400 px-3 py-1.5 rounded shadow-sm outline-none text-sm font-mono disabled:opacity-50 disabled:bg-[#2a2a2a]"
                value={terminalInput}
                onChange={function (e) { setTerminalInput(e.target.value); }}
                onKeyDown={function (e) {
                  if (e.key === 'Enter' && !isInteractiveSessionActive && isTerminalActive) {
                    e.preventDefault();
                    executeTerminalCommand();
                  }
                }}
                disabled={isExecutingCommand || isInteractiveSessionActive || !isTerminalActive || isTerminalConnecting || !isOnline}
              />
              {!isInteractiveSessionActive && (
                <button
                  type="button"
                  onClick={() => {
                    if (isTerminalActive && terminalInput.trim()) {
                      executeTerminalCommand();
                    } else if (!isTerminalActive && isOnline) {
                      activateTerminal();
                    }
                  }}
                  disabled={isExecutingCommand || isTerminalConnecting || !isOnline}
                  className={`px-3 py-1.5 text-xs font-bold rounded shadow transition-colors disabled:opacity-40 disabled:cursor-not-allowed flex items-center gap-1 ${
                    !isTerminalActive
                      ? 'bg-emerald-700/80 hover:bg-emerald-600 text-white'
                      : 'bg-[#007acc] hover:bg-[#005f9e] text-white'
                  }`}
                >
                  {isExecutingCommand ? (
                    'Running...'
                  ) : isTerminalConnecting ? (
                    'Connecting...'
                  ) : !isTerminalActive ? (
                    'Turn ON'
                  ) : (
                    'Run'
                  )}
                </button>
              )}
            </div>
          </section>

        </div>{/* end 2-col grid */}

        {/* Patch Management History - full width */}
        <section className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-3xs overflow-hidden flex flex-col transition-colors">
          <div className="px-6 py-4 flex justify-between items-center border-b border-[var(--border)] bg-[var(--bg-surface)]">
            <div className="flex items-center gap-2">
              <Calendar size={16} className="text-[var(--text-muted)]" />
              <h3 className="font-sans text-xs font-bold text-[var(--text-primary)] uppercase tracking-wide">Patch Management History (30-Day Audit)</h3>
            </div>
            {devicePatches.some(p => !p.isInstalled) && (
              <Button
                variant="primary"
                size="sm"
                onClick={handleUpgrade}
                disabled={upgrading || !isOnline}
                loading={upgrading}
                loadingText="Upgrading All..."
              >
                Push All Updates
              </Button>
            )}
          </div>

          <div className="w-full overflow-x-auto">
            <table className="w-full text-left border-collapse min-w-[750px] text-xs">
              <thead>
                <tr className="bg-[var(--input-bg)] border-b border-[var(--border)]">
                  <th className="px-5 py-2.5 font-mono text-[9px] font-black text-[var(--text-muted)] tracking-wider uppercase">Patch Name / ID</th>
                  <th className="px-5 py-2.5 font-mono text-[9px] font-black text-[var(--text-muted)] tracking-wider uppercase">Type</th>
                  <th className="px-5 py-2.5 font-mono text-[9px] font-black text-[var(--text-muted)] tracking-wider uppercase">Version (Current → New)</th>
                  <th className="px-5 py-2.5 font-mono text-[9px] font-black text-[var(--text-muted)] tracking-wider uppercase">Severity</th>
                  <th className="px-5 py-2.5 font-mono text-[9px] font-black text-[var(--text-muted)] tracking-wider uppercase">Status</th>
                  <th className="px-5 py-2.5 font-mono text-[9px] font-black text-[var(--text-muted)] tracking-wider uppercase text-right pr-6">Action</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
                {loadingPatches ? (
                  <tr>
                    <td colSpan={6} className="px-6 py-10 text-center text-[var(--text-muted)] text-xs font-sans animate-pulse">
                      Loading patches...
                    </td>
                  </tr>
                ) : devicePatches.length === 0 ? (
                  <tr>
                    <td colSpan={6} className="px-6 py-10 text-center text-[var(--text-muted)] text-xs font-sans">
                      No patches recorded for this device in the last 30 days.
                    </td>
                  </tr>
                ) : (
                  (() => {
                    const pendingPatches = devicePatches.filter(p => !p.isInstalled);
                    return paginatedPatches.map(function (patch) {
                      const isUpgradingThisPatch = (() => {
                        if (!upgradeProgress) return false;
                        if (pendingPatches.length === 1 && pendingPatches[0].id === patch.id) return true;

                        const statusLower = (upgradeProgress.status || '').toLowerCase();
                        const titleLower = patch.patchName.toLowerCase();
                        const pIdLower = (patch.patchId || patch.id).toLowerCase();

                        if (patch.severity === 'OS Update' && (statusLower.includes('windows update') || statusLower.includes('os update') || statusLower.includes('initiating windows'))) {
                          return true;
                        }
                        if (statusLower.includes(titleLower) || titleLower.includes(statusLower)) {
                          return true;
                        }
                        if (statusLower.includes(pIdLower) || pIdLower.includes(statusLower)) {
                          return true;
                        }
                        return false;
                      })();

                      const currentVer = patch.currentVersion || 'Installed';
                      const availVer = patch.availableVersion || 'Latest';
                      const patchType = patch.patchType || (patch.severity === 'App Update' ? 'Application' : 'OS');

                      const handleSingleUpgrade = async (e: React.MouseEvent) => {
                        e.stopPropagation();
                        try {
                          addToast({ message: `Triggered upgrade for ${patch.patchName}...`, type: 'info' });
                          await api.triggerSinglePatchUpgrade(asset.id, patch.patchId || patch.id, patchType);
                          addToast({ message: `Upgrade dispatched for ${patch.patchName}`, type: 'success' });
                        } catch (err) {
                          addToast({ message: `Failed to upgrade ${patch.patchName}`, type: 'error' });
                        }
                      };

                      return (
                        <tr key={patch.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                          <td className="px-5 py-3 font-sans text-xs font-semibold text-[var(--text-primary)]">
                            <div>{patch.patchName}</div>
                            <div className="text-[10px] font-mono text-[var(--text-muted)] mt-0.5">{patch.patchId || patch.id}</div>
                          </td>
                          <td className="px-5 py-3 font-sans text-xs">
                            <Badge variant="neutral" size="sm" className="font-mono uppercase">
                              {patchType}
                            </Badge>
                          </td>
                          <td className="px-5 py-3 font-mono text-[11px] text-[var(--text-muted)]">
                            {patch.isInstalled ? (
                              <span>{currentVer}</span>
                            ) : (
                              <span className="flex items-center gap-1 font-semibold text-[var(--text-primary)]">
                                <span className="text-amber-500">{currentVer}</span>
                                <span>→</span>
                                <span className="text-emerald-500">{availVer}</span>
                              </span>
                            )}
                          </td>
                          <td className="px-5 py-3 font-sans text-xs">
                            <Badge
                              variant={patch.severity === 'Critical' ? 'danger' : 'neutral'}
                              size="sm"
                            >
                              {patch.severity || 'Normal'}
                            </Badge>
                          </td>
                          <td className="px-5 py-3 font-sans text-xs">
                            {patch.isInstalled || patch.status === 'Completed' ? (
                              <Badge variant="success" size="sm">
                                <Check size={10} className="mr-0.5 inline" /> Completed
                              </Badge>
                            ) : isUpgradingThisPatch || patch.status === 'In Progress' ? (
                              <div className="space-y-1 max-w-[180px]">
                                <div className="flex justify-between items-center gap-2 text-[10px] text-sky-500 font-bold">
                                  <span className="flex items-center gap-1 truncate max-w-[130px]" title={upgradeProgress?.status}>
                                    <span className="w-1.5 h-1.5 rounded-full bg-sky-500 animate-ping mr-1"></span>
                                    {upgradeProgress?.status || 'Upgrading...'}
                                  </span>
                                  <span>{upgradeProgress?.percent || 0}%</span>
                                </div>
                                <div className="w-full bg-[var(--input-bg)] rounded-full h-1 overflow-hidden border border-[var(--border)]">
                                  <div
                                    className="bg-sky-500 h-1 rounded-full transition-all duration-300"
                                    style={{ width: `${upgradeProgress?.percent || 0}%` }}
                                  ></div>
                                </div>
                              </div>
                            ) : patch.status === 'Failed' ? (
                              <Badge variant="danger" size="sm">
                                Failed
                              </Badge>
                            ) : (
                              <Badge variant="warning" size="sm">
                                Available
                              </Badge>
                            )}
                          </td>
                          <td className="px-5 py-3 text-right pr-6">
                            {!patch.isInstalled && patch.status !== 'Completed' && (
                              <Button
                                variant="outline"
                                size="sm"
                                onClick={handleSingleUpgrade}
                                disabled={upgrading || !isOnline}
                                loading={isUpgradingThisPatch}
                                loadingText="DEPLOYING..."
                                className="text-[10px] h-6 px-2 text-sky-600 dark:text-sky-400 border-sky-500/30 hover:bg-sky-500/10"
                              >
                                PUSH PATCH
                              </Button>
                            )}
                          </td>
                        </tr>
                      );
                    });
                  })()
                )}
              </tbody>
            </table>
          </div>

          {/* Footer with Pagination */}
          {!loadingPatches && devicePatches.length > 0 && (
            <div className="px-6 py-3.5 bg-[var(--bg-surface)] border-t border-[var(--border)] flex flex-wrap items-center justify-between gap-3 text-xs text-[var(--text-muted)]">
              <div className="flex items-center gap-2">
                <span>
                  Showing <strong className="text-[var(--text-primary)] font-semibold">{patchStartIndex + 1}</strong> to <strong className="text-[var(--text-primary)] font-semibold">{Math.min(patchStartIndex + patchesPerPage, devicePatches.length)}</strong> of <strong className="text-[var(--text-primary)] font-semibold">{devicePatches.length}</strong> patches
                </span>
              </div>

              <div className="flex items-center gap-3">
                <div className="flex items-center gap-1.5 mr-2">
                  <span className="text-[11px]">Show:</span>
                  <select
                    value={patchesPerPage}
                    onChange={(e) => {
                      setPatchesPerPage(Number(e.target.value));
                      setPatchPage(1);
                    }}
                    className="bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] rounded px-2 py-0.5 text-xs outline-none cursor-pointer"
                  >
                    <option value={5}>5 / page</option>
                    <option value={10}>10 / page</option>
                    <option value={25}>25 / page</option>
                    <option value={50}>50 / page</option>
                  </select>
                </div>

                <div className="flex items-center gap-1">
                  <Button
                    variant="secondary"
                    size="sm"
                    icon={ChevronLeft}
                    disabled={validPatchPage <= 1}
                    onClick={() => setPatchPage(p => Math.max(1, p - 1))}
                  >
                    Previous
                  </Button>
                  <span className="font-mono text-[var(--text-primary)] font-semibold px-2">
                    Page {validPatchPage} of {totalPatchPages}
                  </span>
                  <Button
                    variant="secondary"
                    size="sm"
                    icon={ChevronRight}
                    iconPosition="right"
                    disabled={validPatchPage >= totalPatchPages}
                    onClick={() => setPatchPage(p => Math.min(totalPatchPages, p + 1))}
                  >
                    Next
                  </Button>
                </div>
              </div>
            </div>
          )}
        </section>
      </div>

      {/* Decommission Confirmation Modal */}
      <Modal
        isOpen={isDecommissionConfirmOpen}
        onClose={() => setIsDecommissionConfirmOpen(false)}
        title="Decommission Asset"
        maxWidth="sm"
        footer={
          <>
            <Button
              variant="secondary"
              size="sm"
              onClick={() => setIsDecommissionConfirmOpen(false)}
            >
              Cancel
            </Button>
            <Button
              variant="danger"
              size="sm"
              onClick={executeDecommission}
            >
              Decommission
            </Button>
          </>
        }
      >
        <p className="text-xs text-[var(--text-muted)]">
          Decommissioning this asset will clear assignment ownership and mark the hardware unit as retired. Proceed?
        </p>
      </Modal>

      {/* Error Message Modal */}
      <Modal
        isOpen={!!errorMessage}
        onClose={() => setErrorMessage(null)}
        title="Notice"
        maxWidth="sm"
        footer={
          <Button
            variant="primary"
            size="sm"
            className="w-full"
            onClick={() => setErrorMessage(null)}
          >
            Dismiss
          </Button>
        }
      >
        <div className="flex flex-col items-center text-center space-y-3 py-2">
          <div className="w-12 h-12 rounded-full bg-rose-500/10 text-rose-500 border border-rose-500/20 flex items-center justify-center mx-auto">
            <ShieldAlert size={24} />
          </div>
          <p className="text-xs text-[var(--text-muted)]">{errorMessage}</p>
        </div>
      </Modal>

      {/* Success Notification Modal */}
      <Modal
        isOpen={!!successMessage}
        onClose={() => setSuccessMessage(null)}
        title="Success"
        maxWidth="sm"
        footer={
          <Button
            variant="primary"
            size="sm"
            className="w-full"
            onClick={() => setSuccessMessage(null)}
          >
            Close
          </Button>
        }
      >
        <div className="flex flex-col items-center text-center space-y-3 py-2">
          <div className="w-12 h-12 rounded-full bg-emerald-500/10 text-emerald-500 border border-emerald-500/20 flex items-center justify-center mx-auto">
            <Check size={24} />
          </div>
          <p className="text-xs text-[var(--text-muted)]">{successMessage}</p>
        </div>
      </Modal>

      {/* Move Group Modal */}
      <Modal
        isOpen={isMoveGroupModalOpen}
        onClose={() => setIsMoveGroupModalOpen(false)}
        title="Move Device to Group"
        description={`Reassign ${asset?.brandModel || 'device'} to another organization group.`}
        icon={FolderInput}
        maxWidth="md"
        footer={
          <>
            <Button
              variant="secondary"
              size="sm"
              onClick={() => setIsMoveGroupModalOpen(false)}
            >
              Cancel
            </Button>
            <Button
              variant="primary"
              size="sm"
              onClick={async () => {
                try {
                  await onUpdateSpecs(asset.id, { group: targetMoveGroup });
                  setIsMoveGroupModalOpen(false);
                  addToast({
                    message: targetMoveGroup ? `Successfully moved device to group '${targetMoveGroup}'` : 'Removed device from group',
                    type: 'success'
                  });
                } catch (err: any) {
                  addToast({ message: err.message || 'Failed to move group', type: 'error' });
                }
              }}
            >
              Apply Move
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <div className="space-y-1.5">
            <label className="block text-xs font-semibold text-[var(--text-muted)]">Select Target Group</label>
            <CustomSelect
              value={targetMoveGroup}
              options={[
                { value: '', label: 'No Group (Clear Assignment)' },
                ...groups.map(g => ({
                  value: g.name,
                  label: `${g.name} ${g.name === asset?.group ? '(Current)' : ''}`
                }))
              ]}
              onChange={val => setTargetMoveGroup(val)}
            />
          </div>

          <div className="p-3 rounded-xl bg-[var(--input-bg)] border border-[var(--border)] text-xs text-[var(--text-primary)] flex items-center justify-between">
            <span className="text-[var(--text-muted)]">Current Group:</span>
            <span className="font-bold text-[var(--sidebar-active-ind)]">{asset?.group || 'None'}</span>
          </div>
        </div>
      </Modal>

      {/* System Change Logs Modal */}

    </div>
  );
}



