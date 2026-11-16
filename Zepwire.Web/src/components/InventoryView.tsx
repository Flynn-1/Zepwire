/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useMemo, useEffect, useRef } from 'react';
import { createPortal } from 'react-dom';
import {
  Search,
  Download,
  Plus,
  ChevronDown,
  MoreVertical,
  ChevronLeft,
  ChevronRight,
  RefreshCw,
  Trash2,
  Eye,
  Settings,
  Check,
  AlertCircle,
  Upload,
  Terminal,
  MessageSquare,
  Monitor,
  Zap,
  PackageX,
  Loader2,
  X,
  Send,
  Layers,
  Film
} from 'lucide-react';
import { Asset, AdminUser } from '../types';
import ExportCSVModal from './ExportCSVModal';
import RecordingsModal from './RecordingsModal';
import InteractiveTerminal from './InteractiveTerminal';
import { getOnlineStatus } from '../lib/telemetry';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';
import { usePermissionProps } from '../hooks/usePermission';
import { PERMISSIONS } from '../lib/permissions';
// ME-10: Virtual scrolling hook for large device lists
import { useVirtualScroll } from '../hooks/useVirtualScroll';

interface InventoryViewProps {
  assets: Asset[];
  searchQuery: string;
  onSearchChange: (query: string) => void;
  onTabChange: (tab: string) => void;
  onSelectAssetAndTab: (assetId: string, tab: string) => void;
  onDeleteAsset: (assetId: string) => void;
  onRefreshData?: () => void;
  adminUser: AdminUser;
}

type SortField = 'id' | 'brandModel' | 'os' | 'serial' | 'status' | 'assignedTo' | 'group' | 'lastUser';
type SortOrder = 'asc' | 'desc';

// eslint-disable-next-line react-refresh/only-export-components
export const getOsDisplay = (asset: Asset) => {
  const osRaw = (asset.os || asset.specSummary || '').trim();
  const osLower = `${osRaw} ${asset.brandModel || ''} ${asset.manufacturer || ''}`.toLowerCase();

  let osType: 'Windows' | 'macOS' | 'Linux' = 'Windows';
  if (osLower.includes('mac') || osLower.includes('darwin') || osLower.includes('osx') || osLower.includes('apple')) {
    osType = 'macOS';
  } else if (osLower.includes('linux') || osLower.includes('ubuntu') || osLower.includes('debian') || osLower.includes('fedora') || osLower.includes('centos') || osLower.includes('redhat') || osLower.includes('arch') || osLower.includes('kali') || osLower.includes('mint')) {
    osType = 'Linux';
  } else if (osLower.includes('win') || osLower.includes('microsoft')) {
    osType = 'Windows';
  }

  let detail = osRaw || 'Microsoft Windows';

  if (osType === 'macOS') {
    if (asset.windowsVersion && asset.windowsVersion !== 'N/A') {
      // New agent logic sends actual sw_vers in windowsVersion
      const vers = asset.windowsVersion;
      const major = parseInt(vers.split('.')[0], 10);
      let name = 'macOS';
      if (major === 15) name = 'macOS Sequoia';
      else if (major === 14) name = 'macOS Sonoma';
      else if (major === 13) name = 'macOS Ventura';
      else if (major === 12) name = 'macOS Monterey';
      else if (major === 11) name = 'macOS Big Sur';
      else if (major === 10) {
        const minor = parseInt(vers.split('.')[1], 10);
        if (minor === 15) name = 'macOS Catalina';
        else if (minor === 14) name = 'macOS Mojave';
        else if (minor === 13) name = 'macOS High Sierra';
        else if (minor <= 12) name = 'macOS Sierra';
      }
      // For future versions (16+), name remains 'macOS', 
      // outputting "macOS 16.x" natively without mislabeling.
      detail = `${name} ${vers}`;
    } else if (osRaw.includes('Darwin')) {
      // Legacy agent fallback
      const match = osRaw.match(/Darwin (?:Kernel Version )?(\d+)\./);
      if (match) {
        const darwinMajor = parseInt(match[1], 10);
        let name = 'macOS';
        let version = '';
        
        if (darwinMajor >= 20) {
          // Starting with Darwin 20 (macOS 11 Big Sur), the macOS version is exactly (darwinMajor - 9).
          const calculatedVersion = darwinMajor - 9;
          version = calculatedVersion.toString();
          
          if (calculatedVersion === 15) name = 'macOS Sequoia';
          else if (calculatedVersion === 14) name = 'macOS Sonoma';
          else if (calculatedVersion === 13) name = 'macOS Ventura';
          else if (calculatedVersion === 12) name = 'macOS Monterey';
          else if (calculatedVersion === 11) name = 'macOS Big Sur';
          // For calculatedVersion >= 16, name remains 'macOS'
        } else {
          // For Darwin 19 and below (macOS 10.x series), the version is 10.(darwinMajor - 4)
          const minor = darwinMajor - 4;
          version = `10.${minor}`;
          
          if (minor === 15) name = 'macOS Catalina';
          else if (minor === 14) name = 'macOS Mojave';
          else if (minor === 13) name = 'macOS High Sierra';
          else if (minor === 12) name = 'macOS Sierra';
          else if (minor === 11) name = 'OS X El Capitan';
          else if (minor === 10) name = 'OS X Yosemite';
          else if (minor === 9) name = 'OS X Mavericks';
          // Anything older will just output 'macOS 10.x' without a marketing name
        }
        
        if (version) {
          detail = `${name} ${version} (Darwin ${darwinMajor}.x)`;
        } else {
          detail = `macOS (Darwin ${darwinMajor}.x)`;
        }
      }
    }
  } else if (osType === 'Windows') {
    if (asset.windowsVersion && asset.windowsVersion !== 'N/A') {
      detail = `Windows ${asset.windowsVersion.includes('11') ? '11' : asset.windowsVersion.includes('10') ? '10' : asset.windowsVersion.includes('Server') ? 'Server' : asset.windowsVersion}`;
      if (asset.windowsDisplayVersion && asset.windowsDisplayVersion !== 'N/A') {
        detail += ` (${asset.windowsDisplayVersion})`;
      }
    } else if (osLower.includes('windows 11')) {
      detail = 'Windows 11';
    } else if (osLower.includes('windows 10')) {
      detail = 'Windows 10';
    }
  }

  return { osType, detail };
};

export function OsPlatformIcon({ osType, size = 16, className = '' }: { osType: string; size?: number; className?: string }) {
  const normalized = (osType || '').toLowerCase();
  if (normalized.includes('mac') || normalized.includes('apple') || normalized.includes('darwin') || normalized.includes('osx')) {
    return (
      <svg
        width={size}
        height={size}
        viewBox="0 0 24 24"
        fill="currentColor"
        className={className}
        aria-label="macOS"
      >
        <path d="M18.71 19.5c-.83 1.24-1.71 2.45-3.05 2.47-1.34.03-1.77-.79-3.29-.79-1.53 0-2 .77-3.27.82-1.31.05-2.3-1.32-3.14-2.53C4.25 17 2.94 12.45 4.7 9.39c.87-1.52 2.43-2.48 4.12-2.51 1.28-.02 2.5.87 3.29.87.78 0 2.26-1.07 3.81-.91.65.03 2.47.26 3.64 1.98-.09.06-2.17 1.28-2.15 3.81.03 3.02 2.65 4.03 2.68 4.04-.03.07-.42 1.44-1.38 2.83M15.97 6.33c.64-.78 1.08-1.86.96-2.94-.93.04-2.06.62-2.72 1.4-.58.68-1.1 1.79-.96 2.84 1.04.08 2.08-.52 2.72-1.3" />
      </svg>
    );
  }

  if (normalized.includes('linux') || normalized.includes('ubuntu') || normalized.includes('debian')) {
    return (
      <svg
        width={size}
        height={size}
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        strokeWidth="1.75"
        strokeLinecap="round"
        strokeLinejoin="round"
        className={className}
        aria-label="Linux"
      >
        <path d="M12 3c-2.5 0-4 1.8-4 4.5 0 1.4.4 2.6.4 3.5 0 1.3-2.4 3.2-2.4 5.8 0 2.2 1.6 3.7 3.8 3.7.8 0 1.5-.2 2.2-.2s1.4.2 2.2.2c2.2 0 3.8-1.5 3.8-3.7 0-2.6-2.4-4.5-2.4-5.8 0-.9.4-2.1.4-3.5C16 4.8 14.5 3 12 3z" />
        <path d="M10.5 8.5L12 9.5l1.5-1" />
        <circle cx="10.5" cy="6.5" r="0.6" fill="currentColor" />
        <circle cx="13.5" cy="6.5" r="0.6" fill="currentColor" />
      </svg>
    );
  }

  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="currentColor"
      className={className}
      aria-label="Windows"
    >
      <path d="M3 5.557L10.355 4.5v7.11H3V5.557zm0 12.886L10.355 19.5v-7.02H3v5.963zm8.188 1.18L21 21v-8.52h-9.812v7.143zm0-15.246v7.233H21V3l-9.812 1.377z" />
    </svg>
  );
}

export default function InventoryView({
  assets,
  searchQuery,
  onSearchChange,
  onTabChange,
  onSelectAssetAndTab,
  onDeleteAsset,
  onRefreshData,
  adminUser
}: InventoryViewProps) {

  // Export CSV Modal State
  const [showExportModal, setShowExportModal] = useState<boolean>(false);

  // Recordings Modal State
  const [showRecordingsModal, setShowRecordingsModal] = useState<boolean>(false);
  const [selectedRecordingDevice, setSelectedRecordingDevice] = useState<{ id: string; name?: string; serial?: string } | null>(null);

  // Permission guards
  const { disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.INVENTORY_DELETE);
  const { disabledProps: exportProps } = usePermissionProps(PERMISSIONS.INVENTORY_EXPORT);
  const { disabledProps: uninstallProps } = usePermissionProps(PERMISSIONS.INVENTORY_UNINSTALL_AGENT);
  const { disabledProps: remoteControlProps } = usePermissionProps(PERMISSIONS.INVENTORY_REMOTE_CONTROL);
  const { disabledProps: viewOnlyProps } = usePermissionProps(PERMISSIONS.REMOTE_CONTROL_VIEW_ONLY);
  const { disabledProps: wakeProps } = usePermissionProps(PERMISSIONS.INVENTORY_WAKE);
  const { disabledProps: uploadProps } = usePermissionProps(PERMISSIONS.REMOTE_CONTROL_FILE_TRANSFER);
  const { disabledProps: chatProps } = usePermissionProps(PERMISSIONS.REMOTE_CONTROL_TERMINAL);

  // Local Filter States
  const [selectedCategory, setSelectedCategory] = useState<string>('all');
  const [selectedStatus, setSelectedStatus] = useState<string>('all');
  const [sortField, setSortField] = useState<SortField>('id');
  const [sortOrder, setSortOrder] = useState<SortOrder>('asc');

  const categoryOptions = useMemo(() => [
    { value: 'all', label: 'All categories' },
    { value: 'windows', label: 'Windows', icon: <OsPlatformIcon osType="Windows" size={14} className="text-[var(--text-secondary)]" /> },
    { value: 'macos', label: 'macOS', icon: <OsPlatformIcon osType="macOS" size={14} className="text-[var(--text-secondary)]" /> },
    { value: 'linux', label: 'Linux', icon: <OsPlatformIcon osType="Linux" size={14} className="text-[var(--text-secondary)]" /> },
  ], []);

  // Selection States
  const [selectedAssetIds, setSelectedAssetIds] = useState<Set<string>>(new Set());
  const [activeActionsMenuId, setActiveActionsMenuId] = useState<string | null>(null);
  const [menuAnchorRect, setMenuAnchorRect] = useState<{ top: number; left: number } | null>(null);

  // Pagination States
  const [currentPage, setCurrentPage] = useState<number>(1);
  const [pageSize, setPageSize] = useState<number>(25);

  // Custom Deletion Dialog Overlay States
  const [deleteConfirmTargetId, setDeleteConfirmTargetId] = useState<string | null>(null);
  const [deleteConfirmBulk, setDeleteConfirmBulk] = useState<boolean>(false);
  const [deleteSuccessMessage, setDeleteSuccessMessage] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  // --- Device Action Modal States ---
  // Chat
  type ChatMsg = { sender: string; text: string; time: string };
  const [chatTargetAsset, setChatTargetAsset] = useState<Asset | null>(null);
  const chatTargetAssetRef = useRef<Asset | null>(null);
  useEffect(() => {
    chatTargetAssetRef.current = chatTargetAsset;
  }, [chatTargetAsset]);
  const [chatMessages, setChatMessages] = useState<ChatMsg[]>([]);
  const [chatInput, setChatInput] = useState('');
  const chatEndRef = useRef<HTMLDivElement>(null);

  // Remote Control
  const [rcLoading, setRcLoading] = useState<string | null>(null); // assetId being connected

  // Wake
  const [wakeTargetAsset, setWakeTargetAsset] = useState<Asset | null>(null);
  const [wakeStatus, setWakeStatus] = useState<'idle' | 'sending' | 'sent' | 'error'>('idle');
  const [wakeError, setWakeError] = useState<string>('');

  // Upload File
  const [uploadTargetAsset, setUploadTargetAsset] = useState<Asset | null>(null);
  const [uploadProgress, setUploadProgress] = useState<number>(0);
  const [uploadStatus, setUploadStatus] = useState<'idle' | 'uploading' | 'done' | 'error'>('idle');
  const [uploadError, setUploadError] = useState<string>('');
  const [uploadDestPath, setUploadDestPath] = useState<string>('');
  const uploadInputRef = useRef<HTMLInputElement>(null);

  // Uninstall Confirm
  const [uninstallTargetAsset, setUninstallTargetAsset] = useState<Asset | null>(null);
  const [uninstallStatus, setUninstallStatus] = useState<'idle' | 'sending' | 'sent' | 'error'>('idle');
  const [uninstallError, setUninstallError] = useState<string>('');

  // Terminal States
  type TerminalLine = { text: string; cls: string };
  const [shellMode, setShellMode] = useState<string>('PSCore');
  const [terminalInput, setTerminalInput] = useState<string>('');
  const [terminalOutput, setTerminalOutput] = useState<TerminalLine[]>([
    { text: `REMOTE TERMINAL @ ${new Date().toLocaleString()}`, cls: 'font-weight-bold' },
    { text: 'Microsoft Windows [Version 10.0.26220.7523]', cls: '' },
    { text: '(c) Microsoft Corporation. All rights reserved.', cls: '' },
    { text: '', cls: '' },
  ]);
  const [isExecutingCommand, setIsExecutingCommand] = useState<boolean>(false);
  const [isInteractiveSessionActive, setIsInteractiveSessionActive] = useState<boolean>(false);
  const terminalEndRef = useRef<HTMLDivElement>(null);
  const terminalContainerRef = useRef<HTMLDivElement>(null);
  const [signalRConnection, setSignalRConnection] = useState<any>(null);
  const executionTimeoutRef = useRef<any>(null);

  // Update shell mode and terminal banner when selected assets change
  useEffect(() => {
    if (selectedAssetIds.size === 0) return;
    const firstAsset = assets.find(a => selectedAssetIds.has(a.id));
    if (!firstAsset) return;
    const { osType } = getOsDisplay(firstAsset);
    const defaultShell = osType === 'Windows' ? 'PSCore' : 'Bash';
    const bannerLine = osType === 'macOS'
      ? `macOS ${firstAsset.os || 'Darwin'}`
      : osType === 'Linux'
        ? `Linux ${firstAsset.os || 'GNU/Linux'}`
        : 'Microsoft Windows [Version 10.0.26220.7523]';
    const bannerLine2 = osType === 'Windows'
      ? '(c) Microsoft Corporation. All rights reserved.'
      : 'Type a command or click "Connect Interactive Terminal"';
    setShellMode(defaultShell);
    setTerminalOutput([
      { text: `REMOTE TERMINAL @ ${new Date().toLocaleString()}`, cls: 'font-weight-bold' },
      { text: bannerLine, cls: '' },
      { text: bannerLine2, cls: '' },
      { text: '', cls: '' },
    ]);
    setIsInteractiveSessionActive(false);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [selectedAssetIds]);

  // Connect to SignalR on mount
  useEffect(() => {
    let conn: any;
    async function setupSignalR() {
      try {
        conn = await api.startTerminalSession((text: string, className: string) => {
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

        // Register ChatReceived handler
        conn.on("ChatReceived", (deviceId: string, deviceName: string, messageText: string, disconnected: boolean) => {
          if (chatTargetAssetRef.current?.id === deviceId) {
            setChatMessages(prev => {
              const msg = {
                sender: disconnected ? 'System' : deviceName,
                text: disconnected ? `${deviceName} has disconnected.` : messageText,
                time: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
              };
              return [...prev, msg];
            });
            setTimeout(() => chatEndRef.current?.scrollIntoView({ behavior: 'smooth' }), 100);
          }
        });

        setSignalRConnection(conn);
      } catch (err) {
        console.error('SignalR failed to connect:', err);
      }
    }
    setupSignalR();

    return () => {
      if (executionTimeoutRef.current) clearTimeout(executionTimeoutRef.current);
      if (conn) conn.stop();
    };
  }, []);

  const executeTerminalCommand = async function () {
    if (selectedAssetIds.size === 0 || !terminalInput.trim()) return;
    const cmd = terminalInput.trim();
    setTerminalInput('');
    setIsExecutingCommand(true);

    const targetAssets = assets.filter(a => selectedAssetIds.has(a.id));

    const firstAsset = targetAssets[0];
    const { osType } = getOsDisplay(firstAsset);
    const osPrompt = osType === 'macOS'
      ? `${firstAsset.brandModel || 'macOS'}:~ $ `
      : osType === 'Linux'
        ? `${firstAsset.brandModel || 'linux'}:~ $ `
        : `C:\\Program Files\\Zepwire>`;

    if (targetAssets.length === 0) {
      setTerminalOutput(prev => [
        ...prev,
        { text: '', cls: '' },
        { text: `${osPrompt}${cmd}`, cls: '' },
        { text: 'ERROR: No devices selected.', cls: 'text-danger' }
      ]);
      setIsExecutingCommand(false);
      return;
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

    setTerminalOutput(prev => [
      ...prev,
      { text: '', cls: '' },
      { text: `${osPrompt}${cmd}`, cls: '' }
    ]);

    try {
      if (signalRConnection) {
        for (const asset of targetAssets) {
          await api.joinTerminalSession(signalRConnection, asset.id);
          await api.executeCommandSignalR(signalRConnection, asset.id, shellMode, cmd);
          api.addActivity({
            type: 'maintenance',
            text: `Executed terminal command '${cmd}' via ${shellMode}`,
            entityName: asset.brandModel || asset.id,
            statusLabel: 'Command Executed'
          });
        }
      } else {
        throw new Error('SignalR not connected. Please refresh the page.');
      }
    } catch (err: any) {
      if (executionTimeoutRef.current) {
        clearTimeout(executionTimeoutRef.current);
        executionTimeoutRef.current = null;
      }
      setTerminalOutput(prev => [
        ...prev,
        { text: 'ERROR: ' + (err.message || 'Command failed'), cls: 'text-danger' }
      ]);
      setIsExecutingCommand(false);
    } finally {
      setTimeout(() => {
        if (terminalContainerRef.current) {
          terminalContainerRef.current.scrollTop = terminalContainerRef.current.scrollHeight;
        }
      }, 50);
    }
  };

  // Clear all filters
  const handleResetFilters = () => {
    onSearchChange('');
    setSelectedCategory('all');
    setSelectedStatus('all');
    setSortField('id');
    setSortOrder('asc');
    setCurrentPage(1);
    setSelectedAssetIds(new Set());
  };

  // --- Device Action Handlers ---

  const handleStartChat = (asset: Asset) => {
    setChatTargetAsset(asset);
    setChatMessages([{
      sender: 'System',
      text: `Chat session started for device: ${asset.brandModel} (${asset.id})`,
      time: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
    }]);
    setChatInput('');
    setActiveActionsMenuId(null);
  };

  const handleSendChatMessage = () => {
    if (!chatInput.trim() || !chatTargetAsset) return;
    const msg: ChatMsg = {
      sender: 'You',
      text: chatInput.trim(),
      time: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
    };
    setChatMessages(prev => [...prev, msg]);
    setChatInput('');

    if (signalRConnection) {
      signalRConnection.invoke("SendChat", chatTargetAsset.id, msg.text, false)
        .catch((err: any) => console.error("Failed to send chat message:", err));
    }

    setTimeout(() => chatEndRef.current?.scrollIntoView({ behavior: 'smooth' }), 100);
  };

  const handleCloseChat = () => {
    if (chatTargetAsset && signalRConnection) {
      signalRConnection.invoke("SendChat", chatTargetAsset.id, "", true)
        .catch((err: any) => console.error("Failed to send disconnect chat:", err));
    }
    setChatTargetAsset(null);
  };

  const handleRemoteControl = async (asset: Asset, viewOnly = false) => {
    setActiveActionsMenuId(null);
    setRcLoading(asset.id);
    const newTab = window.open('about:blank', '_blank');
    if (newTab) {
      const safeTargetName = (asset.brandModel || asset.hostname || asset.id || 'Device')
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
      const rawUrl = await api.startRemoteControl(asset.id);
      // rawUrl is like "http://host/Viewer?mode=Unattended&sessionId=...&accessKey=...&otp=..."
      let viewerUrl = rawUrl;
      if (viewOnly) {
        viewerUrl = `${rawUrl}&viewonly=true`;
      }

      api.addActivity({
        type: 'maintenance',
        text: `Started ${viewOnly ? 'view-only ' : ''}remote control session`,
        entityName: asset.brandModel || asset.id,
        statusLabel: 'Session Active'
      });

      if (newTab && !newTab.closed) {
        newTab.location.href = viewerUrl;
      } else {
        window.open(viewerUrl, '_blank');
      }
    } catch (err: any) {
      const msg = err.message || 'Failed to start remote control. Device may be offline.';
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
        closeBtn.onclick = () => newTab.close();

        card.append(icon, title, text, closeBtn);
        container.appendChild(card);
        newTab.document.body.replaceChildren(container);
      }
      setErrorMessage(msg);
    } finally {
      setRcLoading(null);
    }
  };

  const handleWake = async (asset: Asset) => {
    setWakeTargetAsset(asset);
    setWakeStatus('idle');
    setWakeError('');
    setActiveActionsMenuId(null);
  };

  const executeWake = async () => {
    if (!wakeTargetAsset || !signalRConnection) {
      setWakeError('No active SignalR connection. Please select at least one device to establish a session first.');
      setWakeStatus('error');
      return;
    }
    setWakeStatus('sending');
    try {
      await api.wakeDevice(signalRConnection, wakeTargetAsset.id);
      setWakeStatus('sent');
    } catch (err: any) {
      setWakeError(err.message || 'Failed to send Wake-on-LAN signal.');
      setWakeStatus('error');
    }
  };

  const handleUploadFile = (asset: Asset) => {
    setUploadTargetAsset(asset);
    setUploadProgress(0);
    setUploadStatus('idle');
    setUploadError('');
    setUploadDestPath('');
    setActiveActionsMenuId(null);
  };

  const executeUploadFile = async (file: File) => {
    if (!uploadTargetAsset) return;
    setUploadStatus('uploading');
    setUploadProgress(0);
    try {
      const fileIds = await api.uploadFileToDevice(uploadTargetAsset.id, file, (pct) => setUploadProgress(pct));
      if (signalRConnection && signalRConnection.state === "Connected") {
        const transferId = Math.random().toString(36).substring(2, 15);
        await signalRConnection.invoke("TransferFileFromBrowserToAgent", uploadTargetAsset.id, transferId, fileIds, uploadDestPath || "");
        setUploadStatus('done');
        setUploadProgress(100);
      } else {
        throw new Error("SignalR connection not active. Cannot notify agent.");
      }
    } catch (err: any) {
      setUploadError(err.message || 'File upload failed.');
      setUploadStatus('error');
    }
  };

  const handleUninstall = (asset: Asset) => {
    setUninstallTargetAsset(asset);
    setUninstallStatus('idle');
    setUninstallError('');
    setActiveActionsMenuId(null);
  };

  const executeUninstall = async () => {
    if (!uninstallTargetAsset || !signalRConnection) {
      setUninstallError('No active SignalR connection. Please select at least one device to establish a session first.');
      setUninstallStatus('error');
      return;
    }
    setUninstallStatus('sending');
    try {
      await api.uninstallAgent(signalRConnection, uninstallTargetAsset.id);
      setUninstallStatus('sent');
      onDeleteAsset(uninstallTargetAsset.id);
      setTimeout(() => {
        setUninstallTargetAsset(null);
      }, 1000);
    } catch (err: any) {
      setUninstallError(err.message || 'Failed to uninstall agent.');
      setUninstallStatus('error');
    }
  };

  // Advanced inline multi-criteria search filtering
  const filteredAssets = useMemo(() => {
    let result = [...assets];

    // 1. Text Search Box (ID, Model, Serial, Assigned User, specs)
    if (searchQuery.trim().length > 0) {
      const query = searchQuery.toLowerCase().trim();
      result = result.filter(asset =>
        asset.id.toLowerCase().includes(query) ||
        asset.brandModel.toLowerCase().includes(query) ||
        asset.serial.toLowerCase().includes(query) ||
        asset.assignedTo.toLowerCase().includes(query) ||
        (asset.lastUser && asset.lastUser.toLowerCase().includes(query)) ||
        asset.specSummary.toLowerCase().includes(query) ||
        (asset.group && asset.group.toLowerCase().includes(query))
      );
    }

    // 2. Select Category Filter
    if (selectedCategory !== 'all') {
      result = result.filter(asset => getOsDisplay(asset).osType.toLowerCase() === selectedCategory.toLowerCase());
    }

    // 3. Select Status Filter (Online / Offline)
    if (selectedStatus !== 'all') {
      result = result.filter(asset => {
        const isOnline = getOnlineStatus(asset.lastSeen) === 'Online';
        return selectedStatus === 'online' ? isOnline : !isOnline;
      });
    }

    // Sort Handler
    result.sort((a, b) => {
      const valA = a[sortField] || '';
      const valB = b[sortField] || '';

      if (typeof valA === 'string' && typeof valB === 'string') {
        return sortOrder === 'asc'
          ? valA.localeCompare(valB)
          : valB.localeCompare(valA);
      }
      return 0;
    });

    return result;
  }, [assets, searchQuery, selectedCategory, selectedStatus, sortField, sortOrder]);

  // Pagination chunk slice
  const paginatedAssets = useMemo(() => {
    const startIndex = (currentPage - 1) * pageSize;
    return filteredAssets.slice(startIndex, startIndex + pageSize);
  }, [filteredAssets, currentPage, pageSize]);

  const totalPages = Math.max(1, Math.ceil(filteredAssets.length / pageSize));

  // If filtered asset size changes, clamp page
  React.useEffect(() => {
    if (currentPage > totalPages) {
      setCurrentPage(totalPages);
    }
  }, [filteredAssets.length, totalPages, currentPage]);

  // ME-10: Virtual scrolling — activate when filtered list exceeds 200 items.
  // Below that threshold, the existing paginated table is more ergonomic.
  const VIRTUAL_SCROLL_THRESHOLD = 200;
  const VIRTUAL_ROW_HEIGHT = 53; // px — must match the rendered <tr> height
  const VIRTUAL_CONTAINER_HEIGHT = 560; // px visible viewport height
  const useVirtualMode = filteredAssets.length > VIRTUAL_SCROLL_THRESHOLD;

  const virtualScroll = useVirtualScroll({
    items: useVirtualMode ? filteredAssets : [],
    rowHeight: VIRTUAL_ROW_HEIGHT,
    containerHeight: VIRTUAL_CONTAINER_HEIGHT,
    overscan: 5,
  });

  // In virtual mode, "display assets" is derived from the virtual engine
  const displayAssets = useVirtualMode ? [] : paginatedAssets;


  // Row selection handlers
  const handleSelectAll = (checked: boolean) => {
    if (checked) {
      const ids = paginatedAssets.map(a => a.id);
      setSelectedAssetIds(new Set(ids));
    } else {
      setSelectedAssetIds(new Set());
    }
  };

  const handleSelectRow = (assetId: string, checked: boolean) => {
    const nextSet = new Set(selectedAssetIds);
    if (checked) {
      nextSet.add(assetId);
    } else {
      nextSet.delete(assetId);
    }
    setSelectedAssetIds(nextSet);
  };

  const isAllSelected = paginatedAssets.length > 0 && paginatedAssets.every(a => selectedAssetIds.has(a.id));

  // Sort direction clicker
  const handleSort = (field: SortField) => {
    if (sortField === field) {
      setSortOrder(sortOrder === 'asc' ? 'desc' : 'asc');
    } else {
      setSortField(field);
      setSortOrder('asc');
    }
    setCurrentPage(1);
  };

  // Open Export CSV field-selector modal
  const handleExportCSV = () => {
    if (filteredAssets.length === 0) {
      setErrorMessage('No assets available to export.');
      return;
    }
    setShowExportModal(true);
  };

  const handleBulkDelete = () => {
    if (selectedAssetIds.size === 0) return;
    setDeleteConfirmBulk(true);
  };

  const executeBulkDelete = async () => {
    try {
      const ids = Array.from(selectedAssetIds);
      await Promise.all(ids.map(id => onDeleteAsset(id)));
      setSelectedAssetIds(new Set());
      setDeleteConfirmBulk(false);
      setDeleteSuccessMessage('Assets removed successfully.');
    } catch (err: any) {
      setDeleteConfirmBulk(false);
      setErrorMessage(err.message || 'Failed to delete selected assets.');
    }
  };

  const executeIndividualDelete = async () => {
    if (!deleteConfirmTargetId) return;
    try {
      await onDeleteAsset(deleteConfirmTargetId);
      const deletedId = deleteConfirmTargetId;
      setDeleteConfirmTargetId(null);
      setDeleteSuccessMessage(`Asset "${deletedId}" has been deleted successfully.`);
    } catch (err: any) {
      setDeleteConfirmTargetId(null);
      setErrorMessage(err.message || `Failed to delete device "${deleteConfirmTargetId}"`);
    }
  };

  return (
 <div className="w-full space-y-4">

      {/* Interactive Breadcrumb Trail Navigation */}
      <div className="flex items-center gap-2 text-xs font-semibold pb-1 select-none" style={{ color: 'var(--text-muted)' }}>
        <button
          type="button"
          onClick={() => onTabChange('inventory')}
          className="hover:underline transition-colors cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
        >
          Devices
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <span className="font-bold" style={{ color: 'var(--text-primary)' }}>All</span>
      </div>

      {/* Consolidated Filter & Action Toolbar */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
        {/* Left: Compact Filters */}
        <div className="flex flex-wrap items-center gap-2">
          <div className="w-44">
            <CustomSelect
              value={selectedCategory}
              options={categoryOptions}
              searchable={false}
              onChange={(val) => {
                setSelectedCategory(val);
                setCurrentPage(1);
              }}
            />
          </div>

          <div className="w-36">
            <CustomSelect
              value={selectedStatus}
              options={[
                { value: 'all', label: 'All statuses' },
                { value: 'online', label: 'Online' },
                { value: 'offline', label: 'Offline' }
              ]}
              searchable={false}
              onChange={(val) => {
                setSelectedStatus(val);
                setCurrentPage(1);
              }}
            />
          </div>

          {(selectedCategory !== 'all' || selectedStatus !== 'all' || Boolean(searchQuery)) && (
            <button
              onClick={handleResetFilters}
              className="h-9 px-3 flex items-center gap-1.5 text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] font-sans text-xs font-medium rounded-lg transition-colors cursor-pointer"
              type="button"
              title="Reset filters"
            >
              <RefreshCw size={14} strokeWidth={1.5} />
              <span>Reset</span>
            </button>
          )}
        </div>

        {/* Right: Actions */}
        <div className="flex flex-wrap items-center gap-2">
          {selectedAssetIds.size > 0 && (
            <button
              onClick={handleBulkDelete}
              className="h-9 px-3.5 flex items-center gap-2 bg-rose-500/10 text-rose-400 hover:bg-rose-500/15 font-sans text-xs font-medium rounded-lg border border-rose-500/20 transition-colors cursor-pointer"
              type="button"
              {...deleteProps}
            >
              <Trash2 size={15} strokeWidth={1.5} />
              <span>Delete selected ({selectedAssetIds.size})</span>
            </button>
          )}

          <button
            onClick={handleExportCSV}
            className="h-9 px-3.5 flex items-center gap-2 bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-primary)] font-sans text-xs font-medium rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
            type="button"
            {...exportProps}
          >
            <Download size={15} strokeWidth={1.5} className="text-[var(--text-muted)]" />
            <span>Export CSV</span>
          </button>

          <button
            onClick={() => {
              setSelectedRecordingDevice(null);
              setShowRecordingsModal(true);
            }}
            className="h-9 px-3.5 flex items-center gap-2 bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-primary)] font-sans text-xs font-medium rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
            type="button"
            title="View remote control session recordings"
          >
            <Film size={15} strokeWidth={1.5} className="text-[var(--text-muted)]" />
            <span>Recordings</span>
          </button>
        </div>
      </div>

      {/* Main Asset Data Box */}
 <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg shadow-3xs flex flex-col overflow-hidden">
 <div className="overflow-x-auto custom-scrollbar">
 <table className="w-full text-left border-collapse min-w-[900px]">
            <thead>
 <tr className="bg-[var(--input-bg)] border-b border-[var(--border)]">
 <th className="px-4 py-2.5 w-11 text-center">
                  <input
                    type="checkbox"
 className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] w-4 h-4 cursor-pointer"
                    checked={isAllSelected}
                    onChange={(e) => handleSelectAll(e.target.checked)}
                  />
                </th>

                {/* Hostname Column Header */}
                <th
                  onClick={() => handleSort('id')}
 className="px-4 py-2.5 font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] cursor-pointer hover:bg-[var(--bg-hover)] select-none transition-colors"
                >
 <div className="flex items-center gap-1.5">
                    <span>Hostname</span>
 <span className="text-[var(--text-muted)]">⇅</span>
                  </div>
                </th>

                {/* OS Type Column Header */}
                <th
                  onClick={() => handleSort('os')}
 className="px-4 py-2.5 font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] cursor-pointer hover:bg-[var(--bg-hover)] select-none transition-colors"
                >
 <div className="flex items-center gap-1.5">
                    <span>OS Type</span>
 <span className="text-[var(--text-muted)]">⇅</span>
                  </div>
                </th>

                {/* Device Group Column Header */}
                <th
                  onClick={() => handleSort('group')}
 className="px-4 py-2.5 font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] cursor-pointer hover:bg-[var(--bg-hover)] select-none transition-colors"
                >
 <div className="flex items-center gap-1.5">
                    <span>Device Group</span>
 <span className="text-[var(--text-muted)]">⇅</span>
                  </div>
                </th>

                {/* Serial Column Header */}
                <th
                  onClick={() => handleSort('serial')}
 className="px-4 py-2.5 font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] cursor-pointer hover:bg-[var(--bg-hover)] select-none transition-colors"
                >
 <div className="flex items-center gap-1.5">
                    <span>Serial Number</span>
 <span className="text-[var(--text-muted)]">⇅</span>
                  </div>
                </th>

                {/* Status Column Header */}
                <th
                  onClick={() => handleSort('status')}
 className="px-4 py-2.5 font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] cursor-pointer hover:bg-[var(--bg-hover)] select-none transition-colors"
                >
 <div className="flex items-center gap-1.5">
                    <span>Status</span>
 <span className="text-[var(--text-muted)]">⇅</span>
                  </div>
                </th>

                {/* Last User Header */}
                <th
                  onClick={() => handleSort('lastUser')}
 className="px-4 py-2.5 font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] cursor-pointer hover:bg-[var(--bg-hover)] select-none transition-colors"
                >
 <div className="flex items-center gap-1.5">
                    <span>Last User</span>
 <span className="text-[var(--text-muted)]">⇅</span>
                  </div>
                </th>

 <th className="px-4 py-2.5 font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] text-right w-20 pr-6">
                  Actions
                </th>
              </tr>
            </thead>
 <tbody className="divide-y divide-[var(--border)]">

              {/* ME-10: Virtual scroll mode (>200 devices) */}
              {useVirtualMode ? (
                <tr>
                  <td colSpan={8} style={{ padding: 0, border: 'none' }}>
                    <div {...virtualScroll.containerProps} style={{ ...virtualScroll.containerProps.style, width: '100%' }}>
                      <div {...virtualScroll.innerProps}>
                        {virtualScroll.virtualItems.map(({ item: asset, index, offsetTop }) => {
                          let badgeStyle = "bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]";
                          if (asset.status === 'Assigned') {
                            badgeStyle = "bg-emerald-50 dark:bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 border-emerald-200/50 dark:border-emerald-500/20";
                          } else if (asset.status === 'Available') {
                            if (getOnlineStatus(asset.lastSeen) === 'Online') {
                              badgeStyle = "bg-green-50 dark:bg-green-500/10 text-green-700 dark:text-green-400 border-green-200/50 dark:border-green-500/20";
                            } else {
                              badgeStyle = "bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]";
                            }
                          } else if (asset.status === 'Maintenance') {
                            badgeStyle = "bg-amber-50 dark:bg-amber-500/10 text-amber-700 dark:text-amber-400 border-amber-200/50 dark:border-amber-500/20";
                          } else if (asset.status === 'Retired') {
                            badgeStyle = "bg-rose-50 dark:bg-rose-500/10 text-rose-700 dark:text-rose-400 border-rose-200/50 dark:border-rose-500/20";
                          }
                          const isChecked = selectedAssetIds.has(asset.id);
                          return (
                            <div
                              key={asset.id}
                              style={{ position: 'absolute', top: offsetTop, height: VIRTUAL_ROW_HEIGHT, width: '100%', display: 'flex', alignItems: 'center', borderBottom: '1px solid var(--border)' }}
 className="hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                              role="row"
                              aria-rowindex={index + 1}
                              onClick={() => onSelectAssetAndTab(asset.id, 'hardware-details')}
                            >
                              {/* Minimal columns for virtual mode — same data, flex layout */}
                              <div style={{ width: 48, flexShrink: 0 }} onClick={(e) => e.stopPropagation()}>
                                <input
                                  type="checkbox"
 className="rounded border-[var(--border)] text-[var(--accent)] w-4 h-4 cursor-pointer"
                                  checked={isChecked}
                                  onChange={(e) => handleSelectRow(asset.id, e.target.checked)}
                                  aria-label={`Select device ${asset.hostname || asset.id}`}
                                />
                              </div>
 <div className="flex-1 min-w-0 flex items-center gap-2 px-2 text-xs font-medium truncate" style={{ color: 'var(--text-primary)' }}>
                                {getOnlineStatus(asset.lastSeen) === 'Online' ? (
 <span className="relative flex h-2 w-2 shrink-0" aria-label="Online">
 <span className=" absolute inline-flex h-full w-full rounded-full bg-emerald-400 opacity-75" />
 <span className="relative inline-flex rounded-full h-2 w-2 bg-emerald-500" />
                                  </span>
                                ) : (
 <span className="h-2 w-2 rounded-full shrink-0 bg-gray-300" aria-label="Offline" />
                                )}
 <span className="truncate">{asset.hostname || asset.brandModel || asset.id}</span>
                              </div>
                              <div
                                className="w-28 hidden md:flex items-center px-2 text-[var(--text-primary)]"
                                title={`${getOsDisplay(asset).osType} — ${getOsDisplay(asset).detail}`}
                              >
                                <OsPlatformIcon osType={getOsDisplay(asset).osType} size={16} />
                              </div>
                              <div className="w-24 hidden lg:flex items-center px-2">
                                <span
                                  className={`text-xs font-medium ${
                                    getOnlineStatus(asset.lastSeen) === 'Online'
                                      ? 'text-emerald-400'
                                      : 'text-[var(--text-muted)]'
                                  }`}
                                >
                                  {getOnlineStatus(asset.lastSeen) === 'Online' ? 'Online' : 'Offline'}
                                </span>
                              </div>
 <div className="w-32 text-xs truncate hidden xl:block px-2" style={{ color: 'var(--text-muted)' }}>
                                {asset.assignedTo || '—'}
                              </div>
                            </div>
                          );
                        })}
                      </div>
                    </div>
                    {/* Virtual scroll status bar */}
 <div className="text-center text-xs py-1 border-t" style={{ color: 'var(--text-muted)', borderColor: 'var(--border)' }}>
                      Showing all {filteredAssets.length.toLocaleString()} devices (virtual scroll active)
                    </div>
                  </td>
                </tr>
              ) : (
                /* Standard paginated mode (<= 200 devices) */
                paginatedAssets.length === 0 ? (
                  <tr>
 <td colSpan={8} className="px-6 py-12 text-center text-[var(--text-muted)] font-sans text-xs">
                      No hardware assets match the selected criteria. Try adjusting your search query or filters.
                    </td>
                  </tr>
                ) : (
                  paginatedAssets.map((asset) => {

                    // Style configurations matching the mockup status badge rules perfectly (Light Fill Style)
                    let badgeStyle = "bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]";
                    if (asset.status === 'Assigned') {
                      // Mapped: Light green filling
                      badgeStyle = "bg-emerald-50 dark:bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 border-emerald-200/50 dark:border-emerald-500/20";
                    } else if (asset.status === 'Available') {
                      if (getOnlineStatus(asset.lastSeen) === 'Online') {
                        badgeStyle = "bg-green-50 dark:bg-green-500/10 text-green-700 dark:text-green-400 border-green-200/50 dark:border-green-500/20";
                      } else {
                        badgeStyle = "bg-[var(--input-bg)] text-[var(--text-muted)] border-[var(--border)]";
                      }
                    } else if (asset.status === 'Maintenance') {
                      // Mapped: Light amber / amber warning filling
                      badgeStyle = "bg-amber-50 dark:bg-amber-500/10 text-amber-700 dark:text-amber-400 border-amber-200/50 dark:border-amber-500/20";
                    } else if (asset.status === 'Retired') {
                      // Mapped: Light red alert retired filling
                      badgeStyle = "bg-rose-50 dark:bg-rose-500/10 text-rose-700 dark:text-rose-400 border-rose-200/50 dark:border-rose-500/20";
                    }

                    const isChecked = selectedAssetIds.has(asset.id);

                    return (
                      <tr
                        key={asset.id}
 className="hover:bg-[var(--bg-hover)] transition-colors group relative cursor-pointer"
                        onClick={() => onSelectAssetAndTab(asset.id, 'hardware-details')}
                      >
                        {/* Checkbox column */}
                        <td
 className="px-4 py-3 text-center"
                          onClick={(e) => e.stopPropagation()} // Stop row level selection details click trigger
                        >
                          <input
                            type="checkbox"
 className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--input-focus-ring)] w-4 h-4 cursor-pointer"
                            checked={isChecked}
                            onChange={(e) => handleSelectRow(asset.id, e.target.checked)}
                          />
                        </td>

                        {/* Hostname Column */}
 <td className="px-4 py-3">
 <div className="flex items-center gap-1.5">
                            {getOnlineStatus(asset.lastSeen) === 'Online' ? (
 <span className="relative flex h-2 w-2 shrink-0">
 <span className=" absolute inline-flex h-full w-full rounded-full bg-emerald-400 opacity-75"></span>
 <span className="relative inline-flex rounded-full h-2 w-2 bg-emerald-500" title="Online (Active)"></span>
                              </span>
                            ) : (
 <span className="inline-flex rounded-full h-2 w-2 bg-slate-500 shrink-0" title="Offline (Inactive)"></span>
                            )}
 <span className="font-mono tabular-nums text-xs text-[var(--text-primary)] font-medium hover:text-sky-500 underline decoration-slate-500/40 decoration-dotted underline-offset-4 transition-colors">
                              {asset.hostname || asset.id}
                            </span>
                          </div>
                        </td>

                        {/* OS Type Display */}
                        <td className="px-4 py-3 align-middle">
                          <span
                            className="inline-flex items-center text-[var(--text-primary)]"
                            title={`${getOsDisplay(asset).osType} — ${getOsDisplay(asset).detail}`}
                          >
                            <OsPlatformIcon osType={getOsDisplay(asset).osType} size={16} />
                          </span>
                        </td>

                        {/* Device Group Column */}
                        <td className="px-4 py-3 align-middle">
                          {asset.group ? (
                            <span className="font-sans text-xs font-medium text-[var(--text-primary)]">
                              {asset.group}
                            </span>
                          ) : (
                            <span className="font-sans text-xs text-[var(--text-muted)]">
                              Unassigned
                            </span>
                          )}
                        </td>

                        {/* Serial Display */}
                        <td className="px-4 py-3 align-middle">
                          <span className="font-mono tabular-nums text-xs text-[var(--text-muted)] font-medium">
                            {asset.serial}
                          </span>
                        </td>

                        {/* Status Column (Online / Offline Telemetry) */}
                        <td className="px-4 py-3 align-middle">
                          {getOnlineStatus(asset.lastSeen) === 'Online' ? (
                            <span className="font-sans text-xs font-medium text-emerald-400">
                              Online
                            </span>
                          ) : (
                            <span className="font-sans text-xs font-medium text-[var(--text-muted)]">
                              Offline
                            </span>
                          )}
                        </td>

                        {/* Last User Column */}
                        <td className="px-4 py-3 align-middle">
                          <span className="font-mono tabular-nums text-xs text-[var(--text-muted)] font-medium">
                            {asset.lastUser || (asset.status === 'Assigned' ? asset.assignedTo : 'Unassigned')}
                          </span>
                        </td>

                        {/* Actions dot dropdown element */}
                        <td
 className="px-4 py-3 text-right pr-6 relative"
                          onClick={(e) => e.stopPropagation()} // Prevent row selection trigger
                        >
                          <button
                            onClick={(e) => {
                              e.stopPropagation();
                              if (activeActionsMenuId === asset.id) {
                                setActiveActionsMenuId(null);
                                return;
                              }
                              const rect = (e.currentTarget as HTMLButtonElement).getBoundingClientRect();
                              const menuHeight = 310;
                              const menuWidth = 208;
                              const spaceBelow = window.innerHeight - rect.bottom;
                              const spaceAbove = rect.top;

                              let top = rect.bottom + 4;
                              if (spaceBelow < menuHeight && spaceAbove > spaceBelow) {
                                top = Math.max(10, rect.top - menuHeight - 4);
                              }
                              top = Math.max(10, Math.min(top, window.innerHeight - menuHeight - 10));
                              const left = Math.max(10, Math.min(rect.right - menuWidth - 28, window.innerWidth - menuWidth - 10));

                              setMenuAnchorRect({ top, left });
                              setActiveActionsMenuId(asset.id);
                            }}
 className="p-1 text-[var(--text-muted)] hover:text-[var(--text-primary)] rounded transition-colors cursor-pointer"
                            style={{ background: 'transparent', border: 'none' }}
                            title="Actions menu"
                            type="button"
                          >
                            <MoreVertical size={16} />
                          </button>

                          {/* Rich Actions Popup Menu */}
                          {activeActionsMenuId === asset.id && menuAnchorRect && createPortal(
                            <>
                              {/* Backdrop dismissal overlay */}
                              <div
 className="fixed inset-0 z-[99998]"
                                onClick={() => setActiveActionsMenuId(null)}
                              />
                              <div
                                style={{
                                  position: 'fixed',
                                  top: `${menuAnchorRect.top}px`,
                                  left: `${menuAnchorRect.left}px`,
                                  width: '13rem',
                                  maxHeight: 'calc(100vh - 20px)',
                                  zIndex: 99999
                                }}
 className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-2xl py-1.5 text-left text-xs text-[var(--text-primary)] animate-in fade-in duration-100 overflow-y-auto custom-scrollbar"
                              >
                                {/* Section: Remote Actions */}
 <div className="px-3.5 py-1.5 mb-0.5">
 <span className="font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] block">Remote Actions</span>
                                </div>

                                {!chatProps.disabled && (
                                  <button
                                    onClick={() => {
                                      handleStartChat(asset);
                                      setActiveActionsMenuId(null);
                                    }}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                    type="button"
                                    {...chatProps}
                                  >
 <MessageSquare size={13} className="text-blue-500 shrink-0" />
 <span className="font-medium">Chat</span>
                                  </button>
                                )}

                                {!remoteControlProps.disabled && (
                                  <button
                                    onClick={() => {
                                      handleRemoteControl(asset, false);
                                      setActiveActionsMenuId(null);
                                    }}
                                    disabled={rcLoading === asset.id || remoteControlProps.disabled}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors disabled:opacity-50 cursor-pointer"
                                    type="button"
                                    {...remoteControlProps}
                                  >
 {rcLoading === asset.id ? <Loader2 size={13} className="text-sky-500 animate-spin shrink-0" /> : <Monitor size={13} className="text-sky-500 shrink-0" />}
 <span className="font-medium">Remote Control</span>
                                  </button>
                                )}

                                {!viewOnlyProps.disabled && (
                                  <button
                                    onClick={() => {
                                      handleRemoteControl(asset, true);
                                      setActiveActionsMenuId(null);
                                    }}
                                    disabled={rcLoading === asset.id || viewOnlyProps.disabled}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors disabled:opacity-50 cursor-pointer"
                                    type="button"
                                    {...viewOnlyProps}
                                  >
 <Eye size={13} className="text-[var(--text-muted)] shrink-0" />
 <span className="font-medium">View Only</span>
                                  </button>
                                )}

                                <button
                                  onClick={() => {
                                    setSelectedRecordingDevice({ id: asset.id, name: asset.hostname || asset.brandModel, serial: asset.serial });
                                    setShowRecordingsModal(true);
                                    setActiveActionsMenuId(null);
                                  }}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                  type="button"
                                >
 <Film size={13} className="text-violet-500 shrink-0" />
 <span className="font-medium">Recordings</span>
                                </button>

                                {!wakeProps.disabled && (
                                  <button
                                    onClick={() => {
                                      handleWake(asset);
                                      setActiveActionsMenuId(null);
                                    }}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                    type="button"
                                    {...wakeProps}
                                  >
 <Zap size={13} className="text-amber-500 shrink-0" />
 <span className="font-medium">Wake</span>
                                  </button>
                                )}

                                {!uploadProps.disabled && (
                                  <button
                                    onClick={() => {
                                      handleUploadFile(asset);
                                      setActiveActionsMenuId(null);
                                    }}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                    type="button"
                                    {...uploadProps}
                                  >
 <Upload size={13} className="text-emerald-500 shrink-0" />
 <span className="font-medium">Upload File</span>
                                  </button>
                                )}

 <div className="h-px bg-[var(--border)] my-1" />

                                {/* Section: Asset Management */}
 <div className="px-3.5 py-1.5 mb-0.5">
 <span className="font-mono tabular-nums text-[11px] font-medium text-[var(--text-muted)] block">Asset Management</span>
                                </div>

                                <button
                                  onClick={() => {
                                    onSelectAssetAndTab(asset.id, 'hardware-details');
                                    setActiveActionsMenuId(null);
                                  }}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                                  type="button"
                                >
 <Eye size={13} className="text-[var(--text-muted)] shrink-0" />
 <span className="font-medium">View Details</span>
                                </button>

 <div className="h-px bg-[var(--border)] my-1" />

                                {!uninstallProps.disabled && (
                                  <button
                                    onClick={() => {
                                      handleUninstall(asset);
                                      setActiveActionsMenuId(null);
                                    }}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-rose-500 hover:bg-rose-500/10 transition-colors font-medium cursor-pointer"
                                    type="button"
                                    {...uninstallProps}
                                  >
 <PackageX size={13} className="shrink-0" />
                                    <span>Uninstall Agent</span>
                                  </button>
                                )}

                                {!deleteProps.disabled && (
                                  <button
                                    onClick={() => {
                                      setDeleteConfirmTargetId(asset.id);
                                      setActiveActionsMenuId(null);
                                    }}
 className="w-full flex items-center gap-2.5 px-3.5 py-2 text-xs text-rose-500 hover:bg-rose-500/10 transition-colors font-medium cursor-pointer"
                                    type="button"
                                  >
 <Trash2 size={13} className="shrink-0" />
                                    <span>Delete Record</span>
                                  </button>
                                )}
                              </div>
                            </>,
                            document.body
                          )}
                        </td>
                      </tr>
                    );
                  })
                )
                /* end virtual/paginated ternary — ME-10 */
              )}

            </tbody>
          </table>
        </div>

        {/* Dynamic Pagination Footer */}
        <div className="flex flex-col sm:flex-row items-center justify-between px-5 py-3 border-t border-[var(--border)] bg-[var(--bg-surface)] gap-3 text-xs text-[var(--text-muted)]">

          {/* Left: Range summary + rows per page */}
          <div className="flex items-center gap-3 flex-wrap">
            <span className="tabular-nums">
              {filteredAssets.length === 0 ? (
                <>0 devices</>
              ) : (
                <>
                  Showing{' '}
                  <span className="font-medium text-[var(--text-primary)]">
                    {(currentPage - 1) * pageSize + 1}–{Math.min(currentPage * pageSize, filteredAssets.length)}
                  </span>{' '}
                  of{' '}
                  <span className="font-medium text-[var(--text-primary)]">
                    {filteredAssets.length}
                  </span>{' '}
                  {filteredAssets.length === 1 ? 'device' : 'devices'}
                </>
              )}
            </span>

            <span className="text-[var(--border-hover)] select-none">·</span>

            <div className="flex items-center gap-1.5">
              <span>Rows</span>
              <div className="inline-flex items-center p-0.5 rounded-lg bg-[var(--bg-elevated)] border border-[var(--border)]">
                {[10, 25, 50].map(size => {
                  const isActive = pageSize === size;
                  return (
                    <button
                      key={size}
                      type="button"
                      onClick={() => {
                        setPageSize(size);
                        setCurrentPage(1);
                      }}
                      className={`h-6 px-2 rounded-md text-[11px] font-medium tabular-nums transition-colors cursor-pointer ${
                        isActive
                          ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-2xs border border-[var(--border)]'
                          : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                      }`}
                    >
                      {size}
                    </button>
                  );
                })}
              </div>
            </div>
          </div>

          {/* Right: Page indicator + Navigation controls */}
          <div className="flex items-center gap-1.5 select-none">
            <span className="tabular-nums mr-1.5 hidden sm:inline">
              Page <span className="font-medium text-[var(--text-primary)]">{currentPage}</span> of{' '}
              <span className="font-medium text-[var(--text-primary)]">{totalPages}</span>
            </span>

            {/* Prev button */}
            <button
              onClick={() => setCurrentPage(Math.max(1, currentPage - 1))}
              disabled={currentPage === 1}
              className="h-7 w-7 flex items-center justify-center rounded-md border border-[var(--border)] bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] transition-colors disabled:opacity-35 disabled:pointer-events-none cursor-pointer"
              type="button"
              title="Previous page"
            >
              <ChevronLeft size={14} strokeWidth={1.5} />
            </button>

            {/* Page number buttons */}
            {Array.from({ length: totalPages }).map((_, i) => {
              const pageIdx = i + 1;
              const isFirstOrLast = pageIdx === 1 || pageIdx === totalPages;
              const isNearSelected = Math.abs(pageIdx - currentPage) <= 1;

              if (!isFirstOrLast && !isNearSelected) {
                if (pageIdx === 2 || pageIdx === totalPages - 1) {
                  return <span key={pageIdx} className="text-[var(--text-muted)] px-1 text-xs">…</span>;
                }
                return null;
              }

              const isCurrent = currentPage === pageIdx;
              return (
                <button
                  key={pageIdx}
                  onClick={() => setCurrentPage(pageIdx)}
                  className={`h-7 min-w-[28px] px-2 flex items-center justify-center text-xs font-medium tabular-nums rounded-md transition-colors cursor-pointer ${
                    isCurrent
                      ? 'bg-[var(--text-primary)] text-[var(--bg-base)] font-semibold'
                      : 'border border-transparent text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
                  }`}
                  type="button"
                >
                  {pageIdx}
                </button>
              );
            })}

            {/* Next button */}
            <button
              onClick={() => setCurrentPage(Math.min(totalPages, currentPage + 1))}
              disabled={currentPage === totalPages}
              className="h-7 w-7 flex items-center justify-center rounded-md border border-[var(--border)] bg-[var(--bg-elevated)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] transition-colors disabled:opacity-35 disabled:pointer-events-none cursor-pointer"
              type="button"
              title="Next page"
            >
              <ChevronRight size={14} strokeWidth={1.5} />
            </button>
          </div>

        </div>
      </div>

      {/* Remote Diagnostic Terminal - Matches Old UI Dashboard Terminal */}
      {selectedAssetIds.size > 0 && (
        (() => {
          const selectedCount = selectedAssetIds.size;
          const targetAssets = assets.filter(a => selectedAssetIds.has(a.id));
          const onlineAssets = targetAssets.filter(a => getOnlineStatus(a.lastSeen) === 'Online');
          const onlineCount = onlineAssets.length;
          const offlineCount = selectedCount - onlineCount;

          return (
 <section className="bg-[#2d2d2d] rounded-md shadow-xs flex flex-col overflow-hidden border border-[#3e3e42] mt-6">
              {/* Terminal Header */}
 <div className="flex items-center justify-between bg-[#1e1e1e] text-slate-300 px-3 py-2 border-b border-[#3e3e42] text-xs">
 <div className="flex items-center gap-2 font-semibold">
                  <Terminal size={14} />
                  <span>Remote Diagnostic Terminal ({selectedCount} selected)</span>
                </div>
 <div className="flex items-center gap-4">
                  {onlineCount === 1 && !isInteractiveSessionActive && (
                    <button
                      onClick={() => setIsInteractiveSessionActive(true)}
 className="px-3 py-1 bg-[#007acc] hover:bg-[#005f9e] text-white font-medium rounded shadow transition-colors flex items-center gap-1.5"
                    >
                      <Terminal size={12} /> Connect Interactive Terminal
                    </button>
                  )}
 <div className="flex items-center gap-1.5">
 <span className={`w-2 h-2 rounded-full ${onlineCount > 0 ? 'bg-emerald-500' : 'bg-rose-500'}`} />
 <span className="font-mono tabular-nums text-xs text-[var(--text-muted)]">
                      {onlineCount} Online {offlineCount > 0 ? `| ${offlineCount} Offline` : ''}
                    </span>
                  </div>
                  <button
                    type="button"
                    onClick={() => setSelectedAssetIds(new Set())}
 className="flex items-center gap-1 text-[var(--text-muted)] hover:text-white transition-colors"
                  >
                    <span>Deselect All</span>
                  </button>
                </div>
              </div>

              {/* Terminal Output */}
 <div ref={terminalContainerRef} className="p-4 font-mono tabular-nums text-[13px] h-[300px] overflow-y-auto whitespace-pre-wrap flex flex-col gap-0.5 relative text-left">
                {isInteractiveSessionActive ? (
 <div className="absolute inset-0 z-10 bg-[#1e1e1e]">
                    <InteractiveTerminal
                      deviceId={onlineAssets[0].id}
                      shellMode={shellMode}
                      signalRConnection={signalRConnection}
                      onClose={() => setIsInteractiveSessionActive(false)}
                    />
                  </div>
                ) : (
                  <>
                    {terminalOutput.map(function (line, i) {
                      if (line.cls === 'font-weight-bold') {
 return <div key={i} className="text-white font-medium mt-2">{line.text}</div>;
                      }
                      if (line.cls === 'text-danger') {
 return <div key={i} className="text-rose-400">{line.text}</div>;
                      }
                      if (line.cls === 'text-info') {
 return <div key={i} className="text-[#4ec9b0]">{line.text}</div>;
                      }
 return <div key={i} className="text-[#569cd6]">{line.text || <>&nbsp;</>}</div>;
                    })}

                    {isExecutingCommand && (
 <div className="flex items-center gap-2 text-[#6a9955] mt-2">
 <div className="w-1.5 h-3 bg-[#6a9955] " /> Running...
                      </div>
                    )}
                    <div ref={terminalEndRef} />

                    {terminalOutput.length > 4 && (
                      <button
                        type="button"
                        onClick={function () {
                          // Detect OS from the first selected asset
                          const firstAsset = onlineAssets[0] || targetAssets[0];
                          const { osType } = firstAsset ? getOsDisplay(firstAsset) : { osType: 'Windows' };
                          const bannerLine = osType === 'macOS'
                            ? `macOS ${firstAsset?.os || 'Darwin'}`
                            : osType === 'Linux'
                              ? `Linux ${firstAsset?.os || 'GNU/Linux'}`
                              : 'Microsoft Windows [Version 10.0.26220.7523]';
                          const bannerLine2 = osType === 'Windows'
                            ? '(c) Microsoft Corporation. All rights reserved.'
                            : 'Type a command or click "Connect Interactive Terminal"';
                          setTerminalOutput([
                            { text: `REMOTE TERMINAL @ ${new Date().toLocaleString()}`, cls: 'font-weight-bold' },
                            { text: bannerLine, cls: '' },
                            { text: bannerLine2, cls: '' },
                            { text: '', cls: '' },
                          ]);
                        }}
 className="absolute top-2.5 right-4 px-3 py-1 bg-transparent hover:bg-slate-700 text-[var(--text-muted)] hover:text-slate-200 text-xs rounded border border-slate-700 transition-colors cursor-pointer"
                      >
                        Clear Log
                      </button>
                    )}
                  </>
                )}
              </div>

              {/* Terminal Input Bar */}
 <div className="p-2 bg-[#252526] border-t border-[#454545] flex items-center gap-2 rounded-b-md">
                <button
 className="bg-[#454545] hover:bg-[#505050] text-white px-3 py-1.5 rounded shadow-sm text-sm font-medium transition-colors disabled:opacity-40"
                  disabled={isInteractiveSessionActive}
                >
                  ?
                </button>
 <div className={`w-32 ${isInteractiveSessionActive ? 'opacity-40 pointer-events-none' : ''}`}>
                  <CustomSelect
                    value={shellMode}
                    theme="dark"
                    searchable={false}
                    buttonClassName="h-8 !rounded text-xs font-mono tabular-nums !border-[#555] !bg-[#3c3c3c] hover:!bg-[#484848] !text-slate-200"
                    options={(() => {
                      // Detect OS from the first selected online asset to show correct shells
                      const firstOnline = onlineAssets[0] || targetAssets[0];
                      const { osType } = firstOnline ? getOsDisplay(firstOnline) : { osType: 'Windows' };
                      if (osType === 'Windows') {
                        return [
                          { value: 'PSCore', label: 'PSCore' },
                          { value: 'WinPS', label: 'WinPS' },
                          { value: 'CMD', label: 'CMD' },
                          { value: 'Bash', label: 'Bash' }
                        ];
                      }
                      return [
                        { value: 'Bash', label: 'Bash' },
                        { value: 'Zsh', label: 'Zsh' }
                      ];
                    })()}
                    onChange={val => {
                      setShellMode(val);
                      setIsInteractiveSessionActive(false);
                    }}
                  />
                </div>
                <input
                  type="text"
                  placeholder={isInteractiveSessionActive ? "Input is handled directly in the interactive terminal canvas above" : "Enter a terminal command to run on selected online devices"}
 className="flex-1 bg-[#3c3c3c] text-slate-200 border border-[#555] placeholder-slate-500 px-3 py-1.5 rounded shadow-sm outline-none text-sm font-mono tabular-nums disabled:opacity-50 disabled:bg-[#2a2a2a]"
                  value={terminalInput}
                  onChange={function (e) { setTerminalInput(e.target.value); }}
                  onKeyDown={function (e) {
                    if (e.key === 'Enter' && !isInteractiveSessionActive) {
                      e.preventDefault();
                      executeTerminalCommand();
                    }
                  }}
                  disabled={isExecutingCommand || onlineCount === 0 || isInteractiveSessionActive}
                />
                {isInteractiveSessionActive && (
                  <button
                    onClick={() => setIsInteractiveSessionActive(false)}
 className="bg-rose-500 hover:bg-rose-600 text-white px-3 py-1.5 rounded shadow-sm text-sm font-medium transition-colors ml-2"
                  >
                    Disconnect
                  </button>
                )}
              </div>
            </section>
          );
        })()
      )}

      {/* Individual Asset Delete Confirmation Modal */}
      {deleteConfirmTargetId && (
 <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
 <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-5 space-y-4 animate-in zoom-in-95 duration-200">
 <h4 className="text-sm font-medium text-[var(--text-primary)]">Delete Asset</h4>
 <p className="text-xs text-[var(--text-muted)]">
 Are you sure you want to permanently delete the asset <span className="font-medium text-[var(--text-primary)]">"{deleteConfirmTargetId}"</span>? This action cannot be undone.
            </p>
 <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                onClick={() => setDeleteConfirmTargetId(null)}
 className="px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-muted)] hover:bg-[var(--input-bg)] rounded text-xs font-semibold cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={executeIndividualDelete}
 className="px-3.5 py-1.5 bg-rose-600 text-white rounded text-xs font-medium hover:bg-rose-500 transition-colors cursor-pointer"
              >
                Delete
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Bulk Delete Confirmation Modal */}
      {deleteConfirmBulk && (
 <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
 <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-5 space-y-4 animate-in zoom-in-95 duration-200">
 <h4 className="text-sm font-medium text-[var(--text-primary)] font-sans">Delete Selected Assets</h4>
 <p className="text-xs text-[var(--text-muted)] font-sans">
 Are you sure you want to delete <span className="font-medium text-[var(--text-primary)]">{selectedAssetIds.size}</span> selected asset(s)? This action cannot be undone.
            </p>
 <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                onClick={() => setDeleteConfirmBulk(false)}
 className="px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-muted)] hover:bg-[var(--input-bg)] rounded text-xs font-semibold cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={executeBulkDelete}
 className="px-3.5 py-1.5 bg-rose-600 text-white rounded text-xs font-medium hover:bg-rose-500 transition-colors cursor-pointer"
              >
                Delete
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Success Notification Modal */}
      {deleteSuccessMessage && (
 <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
 <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200">
 <div className="w-12 h-12 rounded-full bg-emerald-50 text-emerald-600 flex items-center justify-center mx-auto">
              <Check size={24} />
            </div>
            <div>
 <h4 className="text-base font-medium text-[var(--text-primary)]">Success</h4>
 <p className="text-xs text-[var(--text-muted)] mt-1">{deleteSuccessMessage}</p>
            </div>
 <div className="pt-2">
              <button
                type="button"
                onClick={() => setDeleteSuccessMessage(null)}
 className="w-full py-2 bg-slate-950 text-white rounded text-xs font-medium hover:bg-slate-800 transition-colors cursor-pointer"
              >
                Close
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Error/Warning Notification Modal */}
      {errorMessage && (
 <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
 <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200">
 <div className="w-12 h-12 rounded-full bg-rose-50 text-rose-600 flex items-center justify-center mx-auto">
              <AlertCircle size={24} />
            </div>
            <div>
 <h4 className="text-base font-medium text-[var(--text-primary)] font-sans">Alert</h4>
 <p className="text-xs text-[var(--text-muted)] mt-1 font-sans">{errorMessage}</p>
            </div>
 <div className="pt-2">
              <button
                type="button"
                onClick={() => setErrorMessage(null)}
 className="w-full py-2 bg-slate-950 text-white rounded text-xs font-medium hover:bg-slate-800 transition-colors cursor-pointer"
              >
                Close
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Export CSV Field-Selector Modal */}
      {showExportModal && (
        <ExportCSVModal
          assets={filteredAssets}
          onClose={() => setShowExportModal(false)}
        />
      )}

      {/* Remote Control Session Recordings Modal */}
      {showRecordingsModal && (
        <RecordingsModal
          isOpen={showRecordingsModal}
          onClose={() => {
            setShowRecordingsModal(false);
            setSelectedRecordingDevice(null);
          }}
          selectedDevice={selectedRecordingDevice}
        />
      )}

      {/* ===== DEVICE ACTION MODALS ===== */}

      {/* CHAT MODAL */}
      {chatTargetAsset && (
 <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-end sm:items-center justify-center p-4">
          <div
 className="rounded-xl shadow-2xl border w-full max-w-md flex flex-col overflow-hidden animate-in zoom-in-95 duration-150"
            style={{
              maxHeight: '80vh',
              backgroundColor: 'var(--bg-surface)',
              borderColor: 'var(--border)',
              color: 'var(--text-primary)'
            }}
          >
            {/* Header */}
            <div
 className="flex items-center justify-between px-5 py-3.5 shadow-xs"
              style={{
                backgroundColor: 'var(--accent)',
                color: 'var(--accent-fg)'
              }}
            >
 <div className="flex items-center gap-2.5">
                <MessageSquare size={16} />
                <div>
 <div className="font-medium text-sm leading-tight">Chat Session</div>
 <div className="text-[11px] opacity-80 font-mono tabular-nums mt-0.5">{chatTargetAsset.id} · {chatTargetAsset.brandModel}</div>
                </div>
              </div>
              <button
                onClick={handleCloseChat}
 className="p-1.5 rounded-lg opacity-80 hover:opacity-100 hover:bg-white/15 transition-colors cursor-pointer"
                title="Close Chat"
              >
                <X size={16} />
              </button>
            </div>

            {/* Messages */}
            <div
 className="flex-1 overflow-y-auto p-4 space-y-3"
              style={{
                minHeight: '220px',
                backgroundColor: 'var(--bg-app)'
              }}
            >
              {chatMessages.map((msg, i) => (
 <div key={i} className={`flex ${msg.sender === 'You' ? 'justify-end' : 'justify-start'}`}>
                  <div
 className={`max-w-[82%] px-4 py-2.5 text-xs shadow-xs transition-colors ${msg.sender === 'You'
                      ? 'rounded-xl rounded-tr-xs font-medium'
                      : msg.sender === 'System'
                        ? 'w-full text-center italic rounded-xl py-2 px-3.5 border my-1 text-[11px]'
                        : 'rounded-xl rounded-tl-xs border'
                      }`}
                    style={
                      msg.sender === 'You'
                        ? { backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }
                        : msg.sender === 'System'
                          ? { backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)', color: 'var(--text-muted)' }
                          : { backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)', color: 'var(--text-primary)' }
                    }
                  >
                    {msg.sender !== 'You' && msg.sender !== 'System' && (
 <div className="font-medium text-xs mb-1 opacity-75 font-mono tabular-nums">
                        {msg.sender}
                      </div>
                    )}
 <div className="leading-relaxed whitespace-pre-wrap">{msg.text}</div>
                    <div
 className="text-xs mt-1 text-right opacity-60 font-mono tabular-nums"
                      style={{ color: msg.sender === 'You' ? 'var(--accent-fg)' : 'var(--text-muted)' }}
                    >
                      {msg.time}
                    </div>
                  </div>
                </div>
              ))}
              <div ref={chatEndRef} />
            </div>

            {/* Input Bar */}
            <div
 className="flex items-center gap-2.5 p-3 border-t"
              style={{
                backgroundColor: 'var(--bg-surface)',
                borderColor: 'var(--border)'
              }}
            >
              <input
                type="text"
                placeholder="Type a message..."
 className="flex-1 rounded-full px-4 py-2 text-xs font-sans outline-none transition-colors"
                style={{
                  backgroundColor: 'var(--bg-app)',
                  borderColor: 'var(--border)',
                  color: 'var(--text-primary)'
                }}
                value={chatInput}
                onChange={e => setChatInput(e.target.value)}
                onKeyDown={e => { if (e.key === 'Enter') handleSendChatMessage(); }}
              />
              <button
                type="button"
                onClick={handleSendChatMessage}
 className="w-8 h-8 flex items-center justify-center rounded-full shrink-0 shadow-xs transition-colors active:scale-95 cursor-pointer hover:opacity-90"
                style={{
                  backgroundColor: 'var(--accent)',
                  color: 'var(--accent-fg)'
                }}
                title="Send Message"
              >
                <Send size={13} />
              </button>
            </div>
          </div>
        </div>
      )}

      {/* WAKE MODAL */}
      {wakeTargetAsset && (
 <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
 <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-6 space-y-4 animate-in zoom-in-95 duration-200">
 <div className="flex items-center gap-3">
 <div className="w-10 h-10 rounded-full bg-amber-50 text-amber-600 flex items-center justify-center shrink-0">
                <Zap size={20} />
              </div>
              <div>
 <h4 className="text-sm font-medium text-[var(--text-primary)]">Wake Device</h4>
 <p className="text-xs text-[var(--text-muted)] font-mono tabular-nums mt-0.5">{wakeTargetAsset.id}</p>
              </div>
            </div>
 <p className="text-xs text-[var(--text-muted)]">
 Send a <span className="font-semibold text-[var(--text-primary)]">Wake-on-LAN</span> magic packet to <span className="font-semibold text-[var(--text-primary)]">{wakeTargetAsset.brandModel}</span>. The device must be on the same network segment and have WoL enabled in BIOS.
            </p>
            {wakeStatus === 'error' && (
 <div className="bg-rose-50 border border-rose-200 text-rose-700 text-xs rounded-lg px-3 py-2 flex items-center gap-2">
                <AlertCircle size={13} /> {wakeError}
              </div>
            )}
            {wakeStatus === 'sent' && (
 <div className="bg-emerald-50 border border-emerald-200 text-emerald-700 text-xs rounded-lg px-3 py-2 flex items-center gap-2">
                <Check size={13} /> Wake-on-LAN packet sent successfully!
              </div>
            )}
 <div className="flex justify-end gap-2.5 pt-1">
              <button
                type="button"
                onClick={() => { setWakeTargetAsset(null); setWakeStatus('idle'); }}
 className="px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-muted)] hover:bg-[var(--input-bg)] rounded-lg text-xs font-semibold cursor-pointer"
              >
                {wakeStatus === 'sent' ? 'Close' : 'Cancel'}
              </button>
              {wakeStatus !== 'sent' && (
                <button
                  type="button"
                  onClick={executeWake}
                  disabled={wakeStatus === 'sending'}
 className="px-3.5 py-1.5 bg-amber-500 text-white rounded-lg text-xs font-medium hover:bg-amber-400 transition-colors cursor-pointer disabled:opacity-50 flex items-center gap-1.5"
                >
 {wakeStatus === 'sending' ? <><Loader2 size={12} className="animate-spin" /> Sending...</> : <><Zap size={12} /> Send WoL Packet</>}
                </button>
              )}
            </div>
          </div>
        </div>
      )}

      {/* UPLOAD FILE MODAL */}
      {uploadTargetAsset && (
 <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div
 className="rounded-xl shadow-2xl border max-w-sm w-full p-6 space-y-4 animate-in zoom-in-95 duration-200"
            style={{
              backgroundColor: 'var(--bg-surface)',
              color: 'var(--text-primary)',
              borderColor: 'var(--border)'
            }}
          >
 <div className="flex items-center gap-3">
 <div className="w-10 h-10 rounded-full bg-emerald-500/10 text-emerald-500 flex items-center justify-center shrink-0">
                <Upload size={20} />
              </div>
              <div>
 <h4 className="text-sm font-medium" style={{ color: 'var(--text-primary)' }}>Upload File to Device</h4>
 <p className="text-xs font-mono tabular-nums mt-0.5" style={{ color: 'var(--text-muted)' }}>{uploadTargetAsset.id}</p>
              </div>
              <button
                onClick={() => setUploadTargetAsset(null)}
 className="ml-auto p-1 hover:opacity-70"
                style={{ color: 'var(--text-muted)' }}
              >
                <X size={16} />
              </button>
            </div>
            {uploadStatus === 'idle' && (
              <>
 <p className="text-xs" style={{ color: 'var(--text-muted)' }}>
 Select a file to upload to <span className="font-semibold" style={{ color: 'var(--text-primary)' }}>{uploadTargetAsset.brandModel}</span>. The file will be transferred to the device.
                </p>
 <div className="space-y-1.5">
 <label className="text-xs font-semibold" style={{ color: 'var(--text-primary)' }}>
                    Destination Directory Path (Optional)
                  </label>
                  <input
                    type="text"
                    placeholder="e.g. C:\Temp or leave empty for default"
                    value={uploadDestPath}
                    onChange={(e) => setUploadDestPath(e.target.value)}
 className="w-full px-3 py-1.5 rounded-lg border text-xs focus:outline-none focus:ring-2"
                    style={{
                      backgroundColor: 'var(--bg-app)',
                      color: 'var(--text-primary)',
                      borderColor: 'var(--border)',
                    }}
                  />
 <p className="text-xs" style={{ color: 'var(--text-muted)' }}>
                    If empty, files will be saved in the default shared folder on the device.
                  </p>
                </div>
                <div
 className="border-2 border-dashed rounded-xl p-6 text-center cursor-pointer hover:border-emerald-500 transition-colors group"
                  style={{
                    borderColor: 'var(--border)',
                    backgroundColor: 'var(--bg-app)'
                  }}
                  onClick={() => uploadInputRef.current?.click()}
                >
 <Upload size={28} className="mx-auto text-[var(--text-muted)] group-hover:text-emerald-500 mb-2 transition-colors" />
 <p className="text-xs font-semibold group-hover:text-emerald-500" style={{ color: 'var(--text-primary)' }}>Click to browse files</p>
 <p className="text-xs mt-1" style={{ color: 'var(--text-muted)' }}>Any file type supported</p>
                </div>
                <input
                  ref={uploadInputRef}
                  type="file"
 className="hidden"
                  onChange={e => { if (e.target.files?.[0]) executeUploadFile(e.target.files[0]); }}
                />
              </>
            )}
            {uploadStatus === 'uploading' && (
 <div className="space-y-3">
 <p className="text-xs font-semibold" style={{ color: 'var(--text-primary)' }}>Uploading...</p>
 <div className="w-full bg-slate-500/10 rounded-full h-2.5 overflow-hidden">
                  <div
 className="h-full bg-emerald-500 rounded-full transition-colors duration-300"
                    style={{ width: `${uploadProgress}%` }}
                  />
                </div>
 <p className="text-xs text-right font-mono tabular-nums" style={{ color: 'var(--text-muted)' }}>{uploadProgress}%</p>
              </div>
            )}
            {uploadStatus === 'done' && (
 <div className="bg-emerald-500/10 border border-emerald-500/20 text-emerald-500 text-xs rounded-lg px-3 py-2 flex items-center gap-2">
                <Check size={13} /> File uploaded successfully!
              </div>
            )}
            {uploadStatus === 'error' && (
 <div className="bg-rose-500/10 border border-rose-500/20 text-rose-500 text-xs rounded-lg px-3 py-2 flex items-center gap-2">
                <AlertCircle size={13} /> {uploadError}
              </div>
            )}
 <div className="flex justify-end">
              <button
                type="button"
                onClick={() => { setUploadTargetAsset(null); setUploadStatus('idle'); }}
 className="px-3.5 py-1.5 border rounded-lg text-xs font-semibold cursor-pointer hover:opacity-80"
                style={{
                  borderColor: 'var(--border)',
                  color: 'var(--text-primary)',
                  backgroundColor: 'var(--bg-app)'
                }}
              >
                Close
              </button>
            </div>
          </div>
        </div>
      )}

      {/* UNINSTALL AGENT MODAL */}
      {uninstallTargetAsset && (
 <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
 <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-6 space-y-4 animate-in zoom-in-95 duration-200">
 <div className="flex items-center gap-3">
 <div className="w-10 h-10 rounded-full bg-rose-50 text-rose-600 flex items-center justify-center shrink-0">
                <PackageX size={20} />
              </div>
              <div>
 <h4 className="text-sm font-medium text-[var(--text-primary)]">Uninstall Agent</h4>
 <p className="text-xs text-[var(--text-muted)] font-mono tabular-nums mt-0.5">{uninstallTargetAsset.id}</p>
              </div>
            </div>
            {uninstallStatus === 'idle' && (
              <>
 <p className="text-xs text-[var(--text-muted)]">
 This will <span className="font-medium text-rose-700">permanently uninstall</span> the Zepwire agent from <span className="font-semibold">{uninstallTargetAsset.brandModel}</span>. The device will no longer appear in the dashboard after the agent is removed.
                </p>
 <div className="bg-rose-50 border border-rose-200 text-rose-700 text-[11px] rounded-lg px-3 py-2 flex items-start gap-2">
 <AlertCircle size={13} className="shrink-0 mt-0.5" />
                  <span>This action cannot be easily undone. You will need to manually reinstall the agent on the device.</span>
                </div>
              </>
            )}
            {uninstallStatus === 'error' && (
 <div className="bg-rose-50 border border-rose-200 text-rose-700 text-xs rounded-lg px-3 py-2 flex items-center gap-2">
                <AlertCircle size={13} /> {uninstallError}
              </div>
            )}
            {uninstallStatus === 'sent' && (
 <div className="bg-emerald-50 border border-emerald-200 text-emerald-700 text-xs rounded-lg px-3 py-2 flex items-center gap-2">
                <Check size={13} /> Uninstall command sent to the device successfully.
              </div>
            )}
 <div className="flex justify-end gap-2.5 pt-1">
              <button
                type="button"
                onClick={() => { setUninstallTargetAsset(null); setUninstallStatus('idle'); }}
 className="px-3.5 py-1.5 border border-[var(--border)] text-[var(--text-muted)] hover:bg-[var(--input-bg)] rounded-lg text-xs font-semibold cursor-pointer"
              >
                {uninstallStatus === 'sent' ? 'Close' : 'Cancel'}
              </button>
              {uninstallStatus !== 'sent' && (
                <button
                  type="button"
                  onClick={executeUninstall}
                  disabled={uninstallStatus === 'sending'}
 className="px-3.5 py-1.5 bg-rose-600 text-white rounded-lg text-xs font-medium hover:bg-rose-500 transition-colors cursor-pointer disabled:opacity-50 flex items-center gap-1.5"
                >
 {uninstallStatus === 'sending' ? <><Loader2 size={12} className="animate-spin" /> Sending...</> : <><PackageX size={12} /> Uninstall Agent</>}
                </button>
              )}
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
