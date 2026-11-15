/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useEffect, useRef, useMemo } from 'react';
import * as signalR from '@microsoft/signalr';
import {
  Terminal,
  Folder,
  FileCode,
  Play,
  Calendar,
  Plus,
  Trash2,
  Save,
  ChevronDown,
  ChevronRight,
  RefreshCw,
  Search,
  Check,
  Copy,
  RotateCcw,
  AlertCircle,
  CheckCircle2,
  Eye,
  Clock,
  Laptop,
  Layers,
} from 'lucide-react';
import { api, API_URL } from '../lib/api';
import CustomSelect from './CustomSelect';
import { Button, Badge, Modal } from './ui';
import { usePermissionProps } from '../hooks/usePermission';
import { PERMISSIONS } from '../lib/permissions';

interface SavedScript {
  id: string;
  name: string;
  folderPath: string | null;
  content: string;
  shell: number;
  isPublic: boolean;
  isQuickScript: boolean;
  creatorId: string;
  sendEmailOnError: boolean;
  sendErrorEmailTo: string | null;
  generateAlertOnError: boolean;
}

interface ScriptSchedule {
  id: number;
  name: string;
  interval: number;
  startAt: string;
  nextRun: string;
  lastRun: string | null;
  createdAt: string;
  creatorId: string;
  creatorName: string | null;
  savedScriptId: string;
  runOnNextConnect: boolean;
  deviceIds: string[];
  deviceGroupIds: string[];
}

interface DeviceGroup {
  id: string;
  name: string;
}

interface Device {
  id: string;
  deviceName: string;
}

interface ScriptHistoryItem {
  id: string;
  timeStamp: string;
  savedScriptId?: string;
  scriptInput?: string;
  deviceID: string;
  senderUserName?: string;
  runTime?: string;
  hadErrors?: boolean;
  shell?: number;
  standardOutput?: string[];
  errorOutput?: string[];
}

function getErrorMessage(err: unknown, fallback: string): string {
  return err instanceof Error && err.message ? err.message : fallback;
}

interface TreeNode {
  name: string;
  path: string;
  isFolder: boolean;
  children: Record<string, TreeNode>;
  script?: SavedScript;
}

const SHELLS = [
  { value: 0, label: 'PowerShell Core' },
  { value: 1, label: 'Windows PowerShell' },
  { value: 2, label: 'Bash' },
  { value: 3, label: 'CMD' },
];

const INTERVALS = [
  { value: 0, label: 'Hourly' },
  { value: 1, label: 'Daily' },
  { value: 2, label: 'Weekly' },
  { value: 3, label: 'Monthly' },
  { value: 4, label: 'Once' },
];

const EMPTY_SCRIPT: SavedScript = {
  id: '',
  name: '',
  folderPath: '',
  content: '',
  shell: 0,
  isPublic: false,
  isQuickScript: false,
  creatorId: '',
  sendEmailOnError: false,
  sendErrorEmailTo: '',
  generateAlertOnError: false,
};

function getShellLabel(shell: number | string | undefined): string {
  if (typeof shell === 'string') {
    const normalized = shell.trim().toLowerCase();
    if (normalized === 'pscore' || normalized === '0') return 'PowerShell Core';
    if (normalized === 'winps' || normalized === '1') return 'Windows PowerShell';
    if (normalized === 'bash' || normalized === '2') return 'Bash';
    if (normalized === 'cmd' || normalized === '3') return 'CMD';
  }
  return SHELLS.find(s => s.value === shell)?.label ?? 'Default';
}

function getIntervalLabel(interval: number): string {
  return INTERVALS.find(i => i.value === interval)?.label ?? 'Custom';
}

/**
 * Recursive folder/script tree item for the Saved Scripts explorer rail.
 */
function ScriptTreeNode({
  node,
  level,
  activeId,
  onSelect,
}: {
  node: TreeNode;
  level: number;
  activeId: string;
  onSelect: (scriptId: string) => void;
}) {
  const [isOpen, setIsOpen] = useState(true);
  const sortedChildren = useMemo(
    () =>
      Object.values(node.children).sort((a, b) => {
        if (a.isFolder !== b.isFolder) return a.isFolder ? -1 : 1;
        return a.name.localeCompare(b.name);
      }),
    [node.children]
  );

  const isSelected = !node.isFolder && node.script?.id === activeId;

  return (
    <div className="select-none">
      <button
        type="button"
        onClick={() => {
          if (node.isFolder) {
            setIsOpen(prev => !prev);
          } else if (node.script) {
            onSelect(node.script.id);
          }
        }}
        style={{ paddingLeft: `${level * 12 + 8}px` }}
        className={`w-full h-8 pr-2.5 rounded-md flex items-center gap-2 text-xs text-left transition-colors cursor-pointer focus:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)] ${
          isSelected
            ? 'bg-[var(--input-bg)] text-[var(--text-primary)] font-medium'
            : 'text-[var(--text-secondary)] hover:bg-[var(--bg-hover)] hover:text-[var(--text-primary)]'
        }`}
      >
        <span className="w-4 flex items-center justify-center shrink-0 text-[var(--text-muted)]">
          {node.isFolder ? (
            isOpen ? <ChevronDown size={14} strokeWidth={1.5} /> : <ChevronRight size={14} strokeWidth={1.5} />
          ) : (
            <FileCode size={15} strokeWidth={1.5} className={isSelected ? 'text-[var(--accent)]' : ''} />
          )}
        </span>
        {node.isFolder && (
          <Folder size={15} strokeWidth={1.5} className="shrink-0 text-[var(--text-muted)]" />
        )}
        <span className="truncate flex-1">{node.name}</span>
        {!node.isFolder && node.script && (
          <span className="text-[11px] font-mono text-[var(--text-muted)] shrink-0">
            {node.script.shell === 2 ? 'sh' : node.script.shell === 3 ? 'cmd' : 'ps1'}
          </span>
        )}
      </button>

      {node.isFolder && isOpen && sortedChildren.length > 0 && (
        <div className="mt-0.5 space-y-0.5">
          {sortedChildren.map(child => (
            <ScriptTreeNode
              key={child.path}
              node={child}
              level={level + 1}
              activeId={activeId}
              onSelect={onSelect}
            />
          ))}
        </div>
      )}
    </div>
  );
}

/**
 * Shared target selector for Device Groups and Individual Devices (used in Run Script & Schedules).
 */
function TargetPicker({
  deviceGroups,
  devices,
  selectedGroupIds,
  selectedDeviceIds,
  onToggleGroup,
  onToggleDevice,
}: {
  deviceGroups: DeviceGroup[];
  devices: Device[];
  selectedGroupIds: string[];
  selectedDeviceIds: string[];
  onToggleGroup: (id: string) => void;
  onToggleDevice: (id: string) => void;
}) {
  const [targetSearch, setTargetSearch] = useState('');
  const query = targetSearch.trim().toLowerCase();

  const filteredGroups = useMemo(
    () => (query ? deviceGroups.filter(g => g.name.toLowerCase().includes(query)) : deviceGroups),
    [deviceGroups, query]
  );
  const filteredDevices = useMemo(
    () => (query ? devices.filter(d => d.deviceName.toLowerCase().includes(query)) : devices),
    [devices, query]
  );

  return (
    <div className="space-y-3">
      <div className="flex items-center justify-between gap-2">
        <span className="text-xs font-medium text-[var(--text-primary)]">Target endpoints</span>
        <span className="text-xs font-mono tabular-nums text-[var(--text-muted)]">
          {selectedGroupIds.length} groups · {selectedDeviceIds.length} devices
        </span>
      </div>

      <div className="relative">
        <Search size={15} strokeWidth={1.5} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)] pointer-events-none" />
        <input
          type="text"
          value={targetSearch}
          onChange={e => setTargetSearch(e.target.value)}
          placeholder="Filter groups or devices"
          className="w-full h-9 pl-9 pr-3 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
        />
      </div>

      <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
        <div className="border border-[var(--border)] rounded-lg bg-[var(--bg-canvas)] overflow-hidden">
          <div className="px-3 py-2 border-b border-[var(--border)] flex items-center justify-between bg-[var(--bg-surface)]">
            <span className="text-xs font-medium text-[var(--text-secondary)] flex items-center gap-1.5">
              <Layers size={14} strokeWidth={1.5} className="text-[var(--text-muted)]" />
              Device groups
            </span>
            <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">{filteredGroups.length}</span>
          </div>
          <div className="max-h-44 overflow-y-auto p-1.5 space-y-0.5">
            {filteredGroups.length === 0 ? (
              <p className="px-2 py-4 text-center text-xs text-[var(--text-muted)]">No groups found</p>
            ) : (
              filteredGroups.map(group => {
                const checked = selectedGroupIds.includes(group.id);
                return (
                  <label
                    key={group.id}
                    className={`flex items-center gap-2.5 px-2.5 py-1.5 rounded-md text-xs cursor-pointer transition-colors ${
                      checked
                        ? 'bg-[var(--input-bg)] text-[var(--text-primary)] font-medium'
                        : 'text-[var(--text-secondary)] hover:bg-[var(--bg-hover)]'
                    }`}
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={() => onToggleGroup(group.id)}
                      className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
                    />
                    <span className="truncate">{group.name}</span>
                  </label>
                );
              })
            )}
          </div>
        </div>

        <div className="border border-[var(--border)] rounded-lg bg-[var(--bg-canvas)] overflow-hidden">
          <div className="px-3 py-2 border-b border-[var(--border)] flex items-center justify-between bg-[var(--bg-surface)]">
            <span className="text-xs font-medium text-[var(--text-secondary)] flex items-center gap-1.5">
              <Laptop size={14} strokeWidth={1.5} className="text-[var(--text-muted)]" />
              Devices
            </span>
            <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">{filteredDevices.length}</span>
          </div>
          <div className="max-h-44 overflow-y-auto p-1.5 space-y-0.5">
            {filteredDevices.length === 0 ? (
              <p className="px-2 py-4 text-center text-xs text-[var(--text-muted)]">No devices found</p>
            ) : (
              filteredDevices.map(dev => {
                const checked = selectedDeviceIds.includes(dev.id);
                return (
                  <label
                    key={dev.id}
                    className={`flex items-center gap-2.5 px-2.5 py-1.5 rounded-md text-xs cursor-pointer transition-colors ${
                      checked
                        ? 'bg-[var(--input-bg)] text-[var(--text-primary)] font-medium'
                        : 'text-[var(--text-secondary)] hover:bg-[var(--bg-hover)]'
                    }`}
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={() => onToggleDevice(dev.id)}
                      className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
                    />
                    <span className="truncate">{dev.deviceName}</span>
                  </label>
                );
              })
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

export default function ScriptsView() {
  const [activeTab, setActiveTab] = useState<'saved-scripts' | 'run-script' | 'script-schedules' | 'script-history'>('saved-scripts');
  const [scripts, setScripts] = useState<SavedScript[]>([]);
  const [schedules, setSchedules] = useState<ScriptSchedule[]>([]);
  const [deviceGroups, setDeviceGroups] = useState<DeviceGroup[]>([]);
  const [devices, setDevices] = useState<Device[]>([]);

  const { disabledProps: runProps } = usePermissionProps(PERMISSIONS.SCRIPTS_RUN);
  const { disabledProps: createProps } = usePermissionProps(PERMISSIONS.SCRIPTS_CREATE);
  const { disabledProps: deleteProps } = usePermissionProps(PERMISSIONS.SCRIPTS_DELETE);
  const { disabledProps: scheduleProps } = usePermissionProps(PERMISSIONS.SCRIPTS_SCHEDULE);

  const [librarySearch, setLibrarySearch] = useState('');
  const [showOnlyMine, setShowOnlyMine] = useState(false);
  const [currentUserId, setCurrentUserId] = useState('');
  const [currentUserEmail, setCurrentUserEmail] = useState('');
  const [usernameToEmailMap, setUsernameToEmailMap] = useState<Record<string, string>>({});

  const [isLoading, setIsLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [successInfo, setSuccessInfo] = useState<string | null>(null);

  const [scriptHistory, setScriptHistory] = useState<ScriptHistoryItem[]>([]);
  const [selectedHistoryResult, setSelectedHistoryResult] = useState<ScriptHistoryItem | null>(null);
  const [historyFilter, setHistoryFilter] = useState<'all' | 'failed' | 'success'>('all');

  const signalRRef = useRef<signalR.HubConnection | null>(null);
  const [viewerConnectionId, setViewerConnectionId] = useState('');
  const [liveOutput, setLiveOutput] = useState<{ text: string; cls: string }[]>([]);
  const [copiedOutput, setCopiedOutput] = useState(false);
  const terminalBottomRef = useRef<HTMLDivElement | null>(null);

  const [completedDeviceRuns, setCompletedDeviceRuns] = useState<
    { deviceId: string; deviceName?: string; hadErrors: boolean; savedScriptId?: string }[]
  >([]);
  const [failedDeviceIds, setFailedDeviceIds] = useState<string[]>([]);

  const [selectedScript, setSelectedScript] = useState<SavedScript>({ ...EMPTY_SCRIPT });
  const [showAlertOpts, setShowAlertOpts] = useState(false);
  const [showEnvVars, setShowEnvVars] = useState(false);

  const [runScriptId, setRunScriptId] = useState('');
  const [runOnNextConnect, setRunOnNextConnect] = useState(true);
  const [runAsSystem, setRunAsSystem] = useState(true);
  const [selectedDevices, setSelectedDevices] = useState<string[]>([]);
  const [selectedDeviceGroups, setSelectedDeviceGroups] = useState<string[]>([]);

  const [scheduleForm, setScheduleForm] = useState<{
    id: number;
    name: string;
    startAt: string;
    interval: number;
    savedScriptId: string;
    runOnNextConnect: boolean;
    deviceIds: string[];
    deviceGroupIds: string[];
  }>({
    id: 0,
    name: '',
    startAt: new Date().toISOString().slice(0, 16),
    interval: 1,
    savedScriptId: '',
    runOnNextConnect: true,
    deviceIds: [],
    deviceGroupIds: [],
  });

  const startSignalR = async () => {
    try {
      const conn = new signalR.HubConnectionBuilder()
        .withUrl(`${API_URL}/hubs/viewer`, { withCredentials: true })
        .configureLogging(signalR.LogLevel.Warning)
        .withAutomaticReconnect()
        .build();

      conn.on('TerminalOutput', (text: string, cls: string) => {
        setLiveOutput(prev => [...prev, { text, cls: cls || '' }]);
      });

      conn.on('ScriptCompleted', (data: { deviceId: string; deviceName?: string; hadErrors: boolean; savedScriptId?: string }) => {
        if (data && data.deviceId) {
          setCompletedDeviceRuns(prev => {
            const next = prev.filter(p => p.deviceId !== data.deviceId);
            return [...next, data];
          });
          if (data.hadErrors) {
            setFailedDeviceIds(prev => Array.from(new Set([...prev, data.deviceId])));
          }
        }
      });

      conn.onreconnected(newConnectionId => {
        if (newConnectionId) setViewerConnectionId(newConnectionId);
      });

      await conn.start();
      signalRRef.current = conn;
      setViewerConnectionId(conn.connectionId ?? '');
    } catch (e) {
      console.warn('ViewerHub SignalR failed to connect', e);
    }
  };

  const fetchScriptHistory = async () => {
    try {
      setIsLoading(true);
      const data = await api.getScriptHistory();
      setScriptHistory(Array.isArray(data) ? data : data.$values || []);
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to load script history'));
    } finally {
      setIsLoading(false);
    }
  };

  const fetchUserDataAndScripts = async () => {
    try {
      setIsLoading(true);
      const [me, savedScripts, users] = await Promise.all([
        api.getMe(),
        api.getSavedScripts(),
        api.getUsers().catch(() => []),
      ]);
      setCurrentUserId(me.id || '');
      if (me.email) {
        setCurrentUserEmail(me.email);
      }
      const nextMap: Record<string, string> = {};
      if (Array.isArray(users)) {
        for (const u of users) {
          if (u.username && u.email) {
            nextMap[String(u.username).trim().toLowerCase()] = u.email;
          }
          if (u.name && u.email) {
            nextMap[String(u.name).trim().toLowerCase()] = u.email;
          }
        }
      }
      if (me.name && me.email) {
        nextMap[String(me.name).trim().toLowerCase()] = me.email;
      }
      setUsernameToEmailMap(nextMap);
      setScripts(savedScripts);
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to load scripts'));
    } finally {
      setIsLoading(false);
    }
  };

  const resolveTriggeredBy = (senderUserName?: string): string => {
    const raw = (senderUserName || '').trim();
    if (!raw) return 'System';
    const lower = raw.toLowerCase();
    if (usernameToEmailMap[lower]) {
      return usernameToEmailMap[lower];
    }
    if (!raw.includes('@') && lower !== 'system' && lower !== 'zepwire server' && currentUserEmail) {
      return currentUserEmail;
    }
    return raw;
  };

  const fetchDeviceAndGroupData = async () => {
    try {
      const [groups, devList] = await Promise.all([api.getScriptDeviceGroups(), api.getScriptDevices()]);
      setDeviceGroups(groups);
      setDevices(devList);
    } catch (err: unknown) {
      console.error('Failed to load devices/groups', err);
    }
  };

  const fetchSchedules = async () => {
    try {
      const list = await api.getScriptSchedules();
      setSchedules(list);
    } catch (err: unknown) {
      console.error('Failed to load schedules', err);
    }
  };

  useEffect(() => {
    fetchUserDataAndScripts();
    fetchDeviceAndGroupData();
    fetchSchedules();
    startSignalR();
    return () => {
      signalRRef.current?.stop();
    };
  }, []);

  useEffect(() => {
    const handleOrgSwitch = () => {
      fetchUserDataAndScripts();
      fetchDeviceAndGroupData();
      fetchSchedules();
      if (activeTab === 'script-history') {
        fetchScriptHistory();
      }
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [activeTab]);

  useEffect(() => {
    terminalBottomRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [liveOutput]);

  useEffect(() => {
    if (activeTab === 'script-history') {
      fetchScriptHistory();
    }
  }, [activeTab]);

  const showToast = (msg: string, ms = 3500) => {
    setSuccessInfo(msg);
    setTimeout(() => setSuccessInfo(null), ms);
  };

  const handleSelectScript = async (scriptId: string) => {
    try {
      setIsLoading(true);
      const scriptDetail = await api.getSavedScript(scriptId);
      setSelectedScript(scriptDetail);
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to load script details'));
    } finally {
      setIsLoading(false);
    }
  };

  const handleNewScript = () => {
    setSelectedScript({ ...EMPTY_SCRIPT, creatorId: currentUserId });
  };

  const handleSaveScript = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    if (!selectedScript.name.trim() || !selectedScript.content.trim()) {
      setError('Script name and content are required');
      return;
    }

    try {
      setIsLoading(true);
      await api.saveScript({
        ...selectedScript,
        id: selectedScript.id || '00000000-0000-0000-0000-000000000000',
      });
      showToast('Script saved');
      fetchUserDataAndScripts();
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to save script'));
    } finally {
      setIsLoading(false);
    }
  };

  const handleDeleteScript = async () => {
    if (!selectedScript.id) return;
    if (!window.confirm(`Delete script "${selectedScript.name}"?`)) return;

    try {
      setIsLoading(true);
      await api.deleteScript(selectedScript.id);
      handleNewScript();
      fetchUserDataAndScripts();
      showToast('Script deleted');
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to delete script'));
    } finally {
      setIsLoading(false);
    }
  };

  const handleSelectFailedDevices = () => {
    if (failedDeviceIds.length === 0) return;
    setSelectedDevices([...failedDeviceIds]);
    setSelectedDeviceGroups([]);
    showToast(`Selected ${failedDeviceIds.length} failed device(s) for rerun`, 4000);
  };

  const handleRerunHistoryItem = (run: ScriptHistoryItem) => {
    if (run.savedScriptId) setRunScriptId(run.savedScriptId);
    if (run.deviceID) {
      setSelectedDevices([run.deviceID]);
      setSelectedDeviceGroups([]);
    }
    setActiveTab('run-script');
    const devName = devices.find(d => d.id === run.deviceID)?.deviceName || run.deviceID;
    showToast(`Loaded "${devName}" in Run Script`, 4000);
  };

  const handleExecuteScript = async () => {
    setError(null);
    if (!runScriptId) {
      setError('Select a script to execute');
      return;
    }
    if (selectedDevices.length === 0 && selectedDeviceGroups.length === 0) {
      setError('Select at least one device or device group');
      return;
    }

    try {
      setIsLoading(true);
      setCompletedDeviceRuns([]);
      setFailedDeviceIds([]);
      setLiveOutput([{ text: `[${new Date().toLocaleTimeString()}] Initializing script dispatch...`, cls: 'text-slate-300' }]);

      let activeConnId = viewerConnectionId;
      if (signalRRef.current?.state === signalR.HubConnectionState.Connected) {
        activeConnId = signalRRef.current.connectionId || activeConnId;
        setViewerConnectionId(activeConnId);
        for (const devId of selectedDevices) {
          signalRRef.current.invoke('JoinTerminalSession', devId).catch(() => {});
        }
      }

      const res = await api.runScript(runScriptId, selectedDevices, selectedDeviceGroups, runOnNextConnect, runAsSystem, activeConnId);
      const online = res.onlineCount ?? 0;

      setLiveOutput(prev => [
        ...prev,
        online === 0
          ? { text: '[Queued] No target devices currently online. Script will run on next connect.', cls: 'text-amber-400' }
          : { text: `[Dispatched] Sent to ${online} online device(s). Streaming output...`, cls: 'text-emerald-400' },
      ]);
      showToast(res.message || 'Script dispatched', 5000);
    } catch (err: unknown) {
      const msg = getErrorMessage(err, 'Failed to run script');
      setError(msg);
      setLiveOutput(prev => [...prev, { text: `[Error] ${msg}`, cls: 'text-rose-400' }]);
    } finally {
      setIsLoading(false);
    }
  };

  const handleSaveSchedule = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    if (!scheduleForm.name.trim()) {
      setError('Schedule name is required');
      return;
    }
    if (!scheduleForm.savedScriptId) {
      setError('Select a script for this schedule');
      return;
    }
    if (scheduleForm.deviceIds.length === 0 && scheduleForm.deviceGroupIds.length === 0) {
      setError('Select at least one target device or group');
      return;
    }

    try {
      setIsLoading(true);
      await api.saveScriptSchedule({
        ...scheduleForm,
        startAt: new Date(scheduleForm.startAt).toISOString(),
      });
      fetchSchedules();
      handleNewSchedule();
      showToast('Schedule saved');
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to save script schedule'));
    } finally {
      setIsLoading(false);
    }
  };

  const handleNewSchedule = () => {
    setScheduleForm({
      id: 0,
      name: '',
      startAt: new Date().toISOString().slice(0, 16),
      interval: 1,
      savedScriptId: '',
      runOnNextConnect: true,
      deviceIds: [],
      deviceGroupIds: [],
    });
  };

  const handleDeleteSchedule = async () => {
    if (scheduleForm.id === 0) return;
    if (!window.confirm(`Delete schedule "${scheduleForm.name}"?`)) return;

    try {
      setIsLoading(true);
      await api.deleteScriptSchedule(scheduleForm.id);
      handleNewSchedule();
      fetchSchedules();
      showToast('Schedule deleted');
    } catch (err: unknown) {
      setError(getErrorMessage(err, 'Failed to delete schedule'));
    } finally {
      setIsLoading(false);
    }
  };

  const handleSelectScheduleRow = (sched: ScriptSchedule) => {
    setScheduleForm({
      id: sched.id,
      name: sched.name,
      startAt: new Date(sched.startAt).toISOString().slice(0, 16),
      interval: sched.interval,
      savedScriptId: sched.savedScriptId,
      runOnNextConnect: sched.runOnNextConnect,
      deviceIds: sched.deviceIds,
      deviceGroupIds: sched.deviceGroupIds,
    });
  };

  const handleDeviceGroupToggle = (groupId: string, state: 'run' | 'schedule') => {
    if (state === 'run') {
      setSelectedDeviceGroups(prev => (prev.includes(groupId) ? prev.filter(x => x !== groupId) : [...prev, groupId]));
    } else {
      setScheduleForm(prev => ({
        ...prev,
        deviceGroupIds: prev.deviceGroupIds.includes(groupId)
          ? prev.deviceGroupIds.filter(x => x !== groupId)
          : [...prev.deviceGroupIds, groupId],
      }));
    }
  };

  const handleDeviceToggle = (deviceId: string, state: 'run' | 'schedule') => {
    if (state === 'run') {
      setSelectedDevices(prev => (prev.includes(deviceId) ? prev.filter(x => x !== deviceId) : [...prev, deviceId]));
    } else {
      setScheduleForm(prev => ({
        ...prev,
        deviceIds: prev.deviceIds.includes(deviceId)
          ? prev.deviceIds.filter(x => x !== deviceId)
          : [...prev.deviceIds, deviceId],
      }));
    }
  };

  const filteredScriptHistory = useMemo(() => {
    if (historyFilter === 'failed') return scriptHistory.filter(r => r.hadErrors);
    if (historyFilter === 'success') return scriptHistory.filter(r => !r.hadErrors);
    return scriptHistory;
  }, [scriptHistory, historyFilter]);

  const historyCounts = useMemo(
    () => ({
      all: scriptHistory.length,
      success: scriptHistory.filter(r => !r.hadErrors).length,
      failed: scriptHistory.filter(r => r.hadErrors).length,
    }),
    [scriptHistory]
  );

  const scriptTree = useMemo(() => {
    const root: TreeNode = { name: 'Library', path: '', isFolder: true, children: {} };
    const q = librarySearch.trim().toLowerCase();

    scripts.forEach(script => {
      if (showOnlyMine && script.creatorId !== currentUserId) return;
      if (q && !script.name.toLowerCase().includes(q) && !(script.folderPath || '').toLowerCase().includes(q)) return;

      const pathParts = script.folderPath ? script.folderPath.split('/').filter(Boolean) : [];
      let current = root;
      pathParts.forEach((part, idx) => {
        const fullPath = pathParts.slice(0, idx + 1).join('/');
        if (!current.children[part]) {
          current.children[part] = { name: part, path: fullPath, isFolder: true, children: {} };
        }
        current = current.children[part];
      });

      current.children[script.id || script.name] = {
        name: script.name,
        path: (script.folderPath ? `${script.folderPath}/` : '') + script.name,
        isFolder: false,
        children: {},
        script,
      };
    });

    return root;
  }, [scripts, showOnlyMine, currentUserId, librarySearch]);

  const scriptOptions = useMemo(
    () => scripts.map(s => ({ value: s.id, label: `${s.name} (${getShellLabel(s.shell)})` })),
    [scripts]
  );

  const rootTreeChildren = useMemo(
    () =>
      Object.values(scriptTree.children).sort((a, b) => {
        if (a.isFolder !== b.isFolder) return a.isFolder ? -1 : 1;
        return a.name.localeCompare(b.name);
      }),
    [scriptTree]
  );

  const lineCount = selectedScript.content ? selectedScript.content.split('\n').length : 0;

  const tabs = [
    { id: 'saved-scripts' as const, label: 'Saved Scripts', icon: FileCode, count: scripts.length },
    { id: 'run-script' as const, label: 'Run Script', icon: Play },
    { id: 'script-schedules' as const, label: 'Schedules', icon: Calendar, count: schedules.length },
    { id: 'script-history' as const, label: 'History', icon: Clock, count: scriptHistory.length > 0 ? scriptHistory.length : undefined },
  ];

  return (
    <div className="space-y-6">
      {/* Navigation Tabs & Status Bar */}
      <div className="border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-1 overflow-x-auto">
          {tabs.map(tab => {
            const Icon = tab.icon;
            const isActive = activeTab === tab.id;
            return (
              <button
                key={tab.id}
                type="button"
                onClick={() => setActiveTab(tab.id)}
                className={`relative flex items-center gap-2 px-3.5 py-2.5 text-xs font-medium whitespace-nowrap transition-colors cursor-pointer focus:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)] rounded-t-md ${
                  isActive
                    ? 'text-[var(--text-primary)]'
                    : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                }`}
              >
                <Icon size={15} strokeWidth={1.5} className={isActive ? 'text-[var(--accent)]' : ''} />
                <span>{tab.label}</span>
                {tab.count !== undefined && (
                  <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                    {tab.count}
                  </span>
                )}
                {isActive && (
                  <span className="absolute inset-x-0 bottom-0 h-0.5 bg-[var(--accent)]" />
                )}
              </button>
            );
          })}
        </div>

        <div className="flex items-center gap-3 pb-2">
          <div className="flex items-center gap-2 px-2.5 h-8 rounded-md border border-[var(--border)] bg-[var(--bg-surface)] text-xs text-[var(--text-muted)]">
            <span
              className={`w-2 h-2 rounded-full ${viewerConnectionId ? 'bg-emerald-500' : 'bg-slate-400'}`}
            />
            <span>{viewerConnectionId ? 'Relay connected' : 'Relay offline'}</span>
          </div>

          {activeTab === 'saved-scripts' && (
            <Button variant="primary" size="sm" icon={Plus} onClick={handleNewScript} {...createProps}>
              New Script
            </Button>
          )}
        </div>
      </div>

      {/* Feedback Banners */}
      {error && (
        <div className="flex items-center justify-between gap-3 px-4 py-2.5 rounded-lg border border-rose-500/30 bg-rose-500/10 text-xs text-rose-500">
          <div className="flex items-center gap-2">
            <AlertCircle size={15} strokeWidth={1.5} className="shrink-0" />
            <span>{error}</span>
          </div>
          <button type="button" onClick={() => setError(null)} className="text-rose-400 hover:text-rose-300 cursor-pointer">
            Dismiss
          </button>
        </div>
      )}

      {successInfo && (
        <div className="flex items-center justify-between gap-3 px-4 py-2.5 rounded-lg border border-emerald-500/30 bg-emerald-500/10 text-xs text-emerald-500">
          <div className="flex items-center gap-2">
            <CheckCircle2 size={15} strokeWidth={1.5} className="shrink-0" />
            <span>{successInfo}</span>
          </div>
          <button type="button" onClick={() => setSuccessInfo(null)} className="text-emerald-400 hover:text-emerald-300 cursor-pointer">
            Dismiss
          </button>
        </div>
      )}

      {/* TAB 1: SAVED SCRIPTS */}
      {activeTab === 'saved-scripts' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
          {/* Explorer Rail */}
          <div className="lg:col-span-4 xl:col-span-3 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl overflow-hidden">
            <div className="p-3 border-b border-[var(--border)] space-y-2.5">
              <div className="flex items-center justify-between">
                <span className="text-xs font-medium text-[var(--text-primary)]">Library</span>
                <button
                  type="button"
                  onClick={() => setShowOnlyMine(prev => !prev)}
                  className={`px-2 py-0.5 rounded text-[11px] font-medium transition-colors cursor-pointer ${
                    showOnlyMine
                      ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                      : 'bg-[var(--input-bg)] text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                  }`}
                >
                  Mine only
                </button>
              </div>
              <div className="relative">
                <Search size={14} strokeWidth={1.5} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] pointer-events-none" />
                <input
                  type="text"
                  value={librarySearch}
                  onChange={e => setLibrarySearch(e.target.value)}
                  placeholder="Search scripts"
                  className="w-full h-8 pl-8 pr-3 rounded-md border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
                />
              </div>
            </div>

            <div className="p-2 max-h-[560px] overflow-y-auto space-y-0.5">
              {rootTreeChildren.length === 0 ? (
                <div className="py-10 px-4 text-center space-y-2">
                  <p className="text-xs text-[var(--text-muted)]">No saved scripts match</p>
                </div>
              ) : (
                rootTreeChildren.map(node => (
                  <ScriptTreeNode
                    key={node.path}
                    node={node}
                    level={0}
                    activeId={selectedScript.id}
                    onSelect={handleSelectScript}
                  />
                ))
              )}
            </div>
          </div>

          {/* Script Editor */}
          <form
            onSubmit={handleSaveScript}
            className="lg:col-span-8 xl:col-span-9 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl overflow-hidden"
          >
            <div className="px-5 py-4 border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3">
              <div>
                <h2 className="text-sm font-medium text-[var(--text-primary)]">
                  {selectedScript.id ? selectedScript.name || 'Edit script' : 'New script'}
                </h2>
                <p className="text-xs text-[var(--text-muted)] mt-0.5">
                  {selectedScript.id ? 'Update source, shell runtime, and error alert policies' : 'Create a reusable script for on-demand or scheduled runs'}
                </p>
              </div>

              <div className="flex items-center gap-2">
                {selectedScript.id && (
                  <>
                    <Button
                      variant="secondary"
                      size="sm"
                      icon={Play}
                      onClick={() => {
                        setRunScriptId(selectedScript.id);
                        setActiveTab('run-script');
                      }}
                    >
                      Run
                    </Button>
                    <Button
                      variant="danger"
                      size="sm"
                      icon={Trash2}
                      onClick={handleDeleteScript}
                      disabled={isLoading}
                      {...deleteProps}
                    >
                      Delete
                    </Button>
                  </>
                )}
                <Button variant="primary" size="sm" type="submit" icon={Save} loading={isLoading} {...createProps}>
                  Save Script
                </Button>
              </div>
            </div>

            <div className="p-5 space-y-5">
              <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
                <div className="space-y-1.5">
                  <label htmlFor="script-name" className="block text-xs font-medium text-[var(--text-muted)]">
                    Script name
                  </label>
                  <input
                    id="script-name"
                    type="text"
                    required
                    value={selectedScript.name}
                    onChange={e => setSelectedScript({ ...selectedScript, name: e.target.value })}
                    placeholder="Clear temp cache"
                    className="w-full h-9 px-3 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
                  />
                </div>

                <div className="space-y-1.5">
                  <label htmlFor="script-folder" className="block text-xs font-medium text-[var(--text-muted)]">
                    Folder path
                  </label>
                  <input
                    id="script-folder"
                    type="text"
                    value={selectedScript.folderPath || ''}
                    onChange={e => setSelectedScript({ ...selectedScript, folderPath: e.target.value })}
                    placeholder="Maintenance/Windows"
                    className="w-full h-9 px-3 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
                  />
                </div>

                <div className="space-y-1.5">
                  <label className="block text-xs font-medium text-[var(--text-muted)]">Shell runtime</label>
                  <CustomSelect
                    value={String(selectedScript.shell)}
                    onChange={val => setSelectedScript({ ...selectedScript, shell: Number(val) })}
                    options={SHELLS.map(s => ({ value: String(s.value), label: s.label }))}
                  />
                </div>
              </div>

              {/* Code Surface */}
              <div className="space-y-1.5">
                <div className="flex items-center justify-between">
                  <label htmlFor="script-content" className="text-xs font-medium text-[var(--text-muted)]">
                    Script source
                  </label>
                  <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                    {lineCount} lines · {selectedScript.content.length} chars
                  </span>
                </div>
                <textarea
                  id="script-content"
                  required
                  rows={14}
                  value={selectedScript.content}
                  onChange={e => setSelectedScript({ ...selectedScript, content: e.target.value })}
                  spellCheck={false}
                  placeholder="# Enter script commands..."
                  className="w-full p-3.5 rounded-lg border border-[var(--border)] bg-[#0d1117] text-slate-100 font-mono text-xs leading-relaxed placeholder:text-slate-500 focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors resize-y"
                />
              </div>

              {/* Visibility & Quick Script */}
              <div className="flex flex-wrap items-center gap-6 pt-1">
                <label className="flex items-center gap-2 text-xs text-[var(--text-secondary)] cursor-pointer">
                  <input
                    type="checkbox"
                    checked={selectedScript.isPublic}
                    onChange={e => setSelectedScript({ ...selectedScript, isPublic: e.target.checked })}
                    className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
                  />
                  <span>Shared across organization</span>
                </label>

                <label className="flex items-center gap-2 text-xs text-[var(--text-secondary)] cursor-pointer">
                  <input
                    type="checkbox"
                    checked={selectedScript.isQuickScript}
                    onChange={e => setSelectedScript({ ...selectedScript, isQuickScript: e.target.checked })}
                    className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
                  />
                  <span>Pin to Quick Scripts</span>
                </label>
              </div>

              {/* Collapsible Alert & Env Sections */}
              <div className="pt-3 border-t border-[var(--border)] space-y-3">
                <div className="flex flex-wrap items-center gap-4">
                  <button
                    type="button"
                    onClick={() => setShowAlertOpts(prev => !prev)}
                    className="flex items-center gap-1.5 text-xs font-medium text-[var(--text-secondary)] hover:text-[var(--text-primary)] cursor-pointer"
                  >
                    {showAlertOpts ? <ChevronDown size={14} strokeWidth={1.5} /> : <ChevronRight size={14} strokeWidth={1.5} />}
                    <span>Error alert options</span>
                  </button>

                  <button
                    type="button"
                    onClick={() => setShowEnvVars(prev => !prev)}
                    className="flex items-center gap-1.5 text-xs font-medium text-[var(--text-secondary)] hover:text-[var(--text-primary)] cursor-pointer"
                  >
                    {showEnvVars ? <ChevronDown size={14} strokeWidth={1.5} /> : <ChevronRight size={14} strokeWidth={1.5} />}
                    <span>Environment variables</span>
                  </button>
                </div>

                {showAlertOpts && (
                  <div className="p-4 rounded-lg border border-[var(--border)] bg-[var(--bg-canvas)] space-y-3">
                    <div className="flex flex-wrap items-center gap-6">
                      <label className="flex items-center gap-2 text-xs text-[var(--text-secondary)] cursor-pointer">
                        <input
                          type="checkbox"
                          checked={selectedScript.generateAlertOnError}
                          onChange={e => setSelectedScript({ ...selectedScript, generateAlertOnError: e.target.checked })}
                          className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
                        />
                        <span>Generate portal alert on error</span>
                      </label>

                      <label className="flex items-center gap-2 text-xs text-[var(--text-secondary)] cursor-pointer">
                        <input
                          type="checkbox"
                          checked={selectedScript.sendEmailOnError}
                          onChange={e => setSelectedScript({ ...selectedScript, sendEmailOnError: e.target.checked })}
                          className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
                        />
                        <span>Send email on error</span>
                      </label>
                    </div>

                    {selectedScript.sendEmailOnError && (
                      <div className="max-w-sm space-y-1.5">
                        <label htmlFor="script-error-email" className="block text-xs font-medium text-[var(--text-muted)]">
                          Notification recipient
                        </label>
                        <input
                          id="script-error-email"
                          type="email"
                          value={selectedScript.sendErrorEmailTo || ''}
                          onChange={e => setSelectedScript({ ...selectedScript, sendErrorEmailTo: e.target.value })}
                          placeholder="alerts@company.com"
                          className="w-full h-9 px-3 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
                        />
                      </div>
                    )}
                  </div>
                )}

                {showEnvVars && (
                  <div className="p-4 rounded-lg border border-[var(--border)] bg-[var(--bg-canvas)] grid grid-cols-1 sm:grid-cols-2 gap-2.5 text-xs">
                    {[
                      { name: '$env:DeviceId', desc: 'Target device identifier' },
                      { name: '$env:DeviceName', desc: 'Target endpoint hostname' },
                      { name: '$env:OrganizationId', desc: 'Active organization ID' },
                      { name: '$env:ServerUrl', desc: 'Zepwire server base URL' },
                    ].map(v => (
                      <div key={v.name} className="flex items-center justify-between gap-2 px-3 py-2 rounded-md border border-[var(--border)] bg-[var(--bg-surface)]">
                        <code className="font-mono text-[var(--text-primary)]">{v.name}</code>
                        <span className="text-[var(--text-muted)] truncate">{v.desc}</span>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </div>
          </form>
        </div>
      )}

      {/* TAB 2: RUN SCRIPT */}
      {activeTab === 'run-script' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
          {/* Dispatch Panel */}
          <div className="lg:col-span-5 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-5 space-y-5">
            <div className="pb-3 border-b border-[var(--border)]">
              <h2 className="text-sm font-medium text-[var(--text-primary)]">Execution configuration</h2>
              <p className="text-xs text-[var(--text-muted)] mt-0.5">Select a script and target endpoints</p>
            </div>

            <div className="space-y-1.5">
              <label className="block text-xs font-medium text-[var(--text-muted)]">Script</label>
              <CustomSelect
                value={runScriptId}
                onChange={setRunScriptId}
                options={[{ value: '', label: 'Select a saved script' }, ...scriptOptions]}
              />
            </div>

            <div className="space-y-2.5 pt-1">
              <label className="flex items-center gap-2.5 text-xs text-[var(--text-secondary)] cursor-pointer">
                <input
                  type="checkbox"
                  checked={runOnNextConnect}
                  onChange={e => setRunOnNextConnect(e.target.checked)}
                  className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
                />
                <span>Queue for offline devices (run on next connect)</span>
              </label>

              <label className="flex items-center gap-2.5 text-xs text-[var(--text-secondary)] cursor-pointer">
                <input
                  type="checkbox"
                  checked={runAsSystem}
                  onChange={e => setRunAsSystem(e.target.checked)}
                  className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
                />
                <span>Execute with elevated SYSTEM / root privileges</span>
              </label>
            </div>

            <div className="pt-2 border-t border-[var(--border)]">
              <TargetPicker
                deviceGroups={deviceGroups}
                devices={devices}
                selectedGroupIds={selectedDeviceGroups}
                selectedDeviceIds={selectedDevices}
                onToggleGroup={id => handleDeviceGroupToggle(id, 'run')}
                onToggleDevice={id => handleDeviceToggle(id, 'run')}
              />
            </div>

            <div className="pt-2 flex items-center justify-end gap-2">
              <Button
                variant="primary"
                size="md"
                icon={Play}
                loading={isLoading}
                onClick={handleExecuteScript}
                className="w-full"
                {...runProps}
              >
                Execute Script
              </Button>
            </div>
          </div>

          {/* Live Output Console */}
          <div className="lg:col-span-7 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl overflow-hidden flex flex-col">
            <div className="px-4 py-3 border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3">
              <div className="flex items-center gap-2">
                <Terminal size={16} strokeWidth={1.5} className="text-[var(--text-muted)]" />
                <span className="text-xs font-medium text-[var(--text-primary)]">Live output</span>
                {completedDeviceRuns.length > 0 && (
                  <span className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                    {completedDeviceRuns.length} completed
                  </span>
                )}
              </div>

              <div className="flex items-center gap-2">
                {failedDeviceIds.length > 0 && (
                  <Button variant="danger" size="sm" icon={RotateCcw} onClick={handleSelectFailedDevices}>
                    Select {failedDeviceIds.length} Failed
                  </Button>
                )}
                <Button
                  variant="ghost"
                  size="sm"
                  icon={copiedOutput ? Check : Copy}
                  onClick={() => {
                    navigator.clipboard.writeText(liveOutput.map(l => l.text).join('\n'));
                    setCopiedOutput(true);
                    setTimeout(() => setCopiedOutput(false), 1800);
                  }}
                  disabled={liveOutput.length === 0}
                >
                  {copiedOutput ? 'Copied' : 'Copy'}
                </Button>
                <Button variant="ghost" size="sm" onClick={() => setLiveOutput([])} disabled={liveOutput.length === 0}>
                  Clear
                </Button>
              </div>
            </div>

            {completedDeviceRuns.length > 0 && (
              <div className="px-4 py-2 border-b border-[var(--border)] bg-[var(--bg-canvas)] flex flex-wrap items-center gap-2">
                {completedDeviceRuns.map(run => (
                  <Badge key={run.deviceId} variant={run.hadErrors ? 'danger' : 'success'} dot pill>
                    {run.deviceName || devices.find(d => d.id === run.deviceId)?.deviceName || run.deviceId}
                  </Badge>
                ))}
              </div>
            )}

            <div className="p-4 bg-[#0d1117] text-slate-200 font-mono text-xs leading-relaxed h-[460px] overflow-y-auto space-y-1">
              {liveOutput.length === 0 ? (
                <p className="text-slate-500">Ready for execution. Select a script and targets, then click Execute Script.</p>
              ) : (
                liveOutput.map((line, idx) => (
                  <div key={idx} className={`whitespace-pre-wrap break-words ${line.cls}`}>
                    {line.text}
                  </div>
                ))
              )}
              <div ref={terminalBottomRef} />
            </div>
          </div>
        </div>
      )}

      {/* TAB 3: SCRIPT SCHEDULES */}
      {activeTab === 'script-schedules' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
          {/* Schedule Form */}
          <form
            onSubmit={handleSaveSchedule}
            className="lg:col-span-5 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-5 space-y-4"
          >
            <div className="pb-3 border-b border-[var(--border)] flex items-center justify-between">
              <div>
                <h2 className="text-sm font-medium text-[var(--text-primary)]">
                  {scheduleForm.id ? 'Edit schedule' : 'New schedule'}
                </h2>
                <p className="text-xs text-[var(--text-muted)] mt-0.5">Automate recurring script execution</p>
              </div>
              {scheduleForm.id !== 0 && (
                <Button variant="ghost" size="sm" icon={Plus} onClick={handleNewSchedule}>
                  New
                </Button>
              )}
            </div>

            <div className="space-y-1.5">
              <label htmlFor="sched-name" className="block text-xs font-medium text-[var(--text-muted)]">
                Schedule name
              </label>
              <input
                id="sched-name"
                type="text"
                required
                value={scheduleForm.name}
                onChange={e => setScheduleForm({ ...scheduleForm, name: e.target.value })}
                placeholder="Nightly disk cleanup"
                className="w-full h-9 px-3 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
              />
            </div>

            <div className="space-y-1.5">
              <label className="block text-xs font-medium text-[var(--text-muted)]">Script</label>
              <CustomSelect
                value={scheduleForm.savedScriptId}
                onChange={val => setScheduleForm({ ...scheduleForm, savedScriptId: val })}
                options={[{ value: '', label: 'Select a saved script' }, ...scriptOptions]}
              />
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div className="space-y-1.5">
                <label htmlFor="sched-start" className="block text-xs font-medium text-[var(--text-muted)]">
                  Start at
                </label>
                <input
                  id="sched-start"
                  type="datetime-local"
                  required
                  value={scheduleForm.startAt}
                  onChange={e => setScheduleForm({ ...scheduleForm, startAt: e.target.value })}
                  className="w-full h-9 px-3 rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-xs text-[var(--text-primary)] focus:outline-none focus:border-[var(--ring)] focus:ring-2 focus:ring-[var(--input-focus-ring)] transition-colors"
                />
              </div>

              <div className="space-y-1.5">
                <label className="block text-xs font-medium text-[var(--text-muted)]">Interval</label>
                <CustomSelect
                  value={String(scheduleForm.interval)}
                  onChange={val => setScheduleForm({ ...scheduleForm, interval: Number(val) })}
                  options={INTERVALS.map(i => ({ value: String(i.value), label: i.label }))}
                />
              </div>
            </div>

            <label className="flex items-center gap-2 text-xs text-[var(--text-secondary)] cursor-pointer pt-1">
              <input
                type="checkbox"
                checked={scheduleForm.runOnNextConnect}
                onChange={e => setScheduleForm({ ...scheduleForm, runOnNextConnect: e.target.checked })}
                className="rounded border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]"
              />
              <span>Run on next connect if offline</span>
            </label>

            <div className="pt-2 border-t border-[var(--border)]">
              <TargetPicker
                deviceGroups={deviceGroups}
                devices={devices}
                selectedGroupIds={scheduleForm.deviceGroupIds}
                selectedDeviceIds={scheduleForm.deviceIds}
                onToggleGroup={id => handleDeviceGroupToggle(id, 'schedule')}
                onToggleDevice={id => handleDeviceToggle(id, 'schedule')}
              />
            </div>

            <div className="pt-2 flex items-center justify-end gap-2">
              {scheduleForm.id !== 0 && (
                <Button variant="danger" size="sm" icon={Trash2} onClick={handleDeleteSchedule} disabled={isLoading} {...scheduleProps}>
                  Delete
                </Button>
              )}
              <Button variant="primary" size="sm" type="submit" icon={Save} loading={isLoading} {...scheduleProps}>
                Save Schedule
              </Button>
            </div>
          </form>

          {/* Schedules Table */}
          <div className="lg:col-span-7 bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl overflow-hidden">
            <div className="px-5 py-3.5 border-b border-[var(--border)] flex items-center justify-between">
              <h2 className="text-sm font-medium text-[var(--text-primary)]">Active schedules</h2>
              <span className="text-xs font-mono tabular-nums text-[var(--text-muted)]">{schedules.length} total</span>
            </div>

            <div className="overflow-x-auto">
              <table className="w-full text-left border-collapse">
                <thead>
                  <tr className="border-b border-[var(--border)] text-[11px] font-medium text-[var(--text-muted)]">
                    <th className="py-2.5 px-4">Schedule</th>
                    <th className="py-2.5 px-4">Script</th>
                    <th className="py-2.5 px-4">Interval</th>
                    <th className="py-2.5 px-4">Next run</th>
                    <th className="py-2.5 px-4 text-right">Targets</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)] text-xs">
                  {schedules.length === 0 ? (
                    <tr>
                      <td colSpan={5} className="py-10 text-center text-[var(--text-muted)]">
                        No schedules configured
                      </td>
                    </tr>
                  ) : (
                    schedules.map(sched => {
                      const scriptName = scripts.find(s => s.id === sched.savedScriptId)?.name || 'Unknown script';
                      const isSelected = scheduleForm.id === sched.id;
                      const targetCount = sched.deviceIds.length + sched.deviceGroupIds.length;
                      return (
                        <tr
                          key={sched.id}
                          onClick={() => handleSelectScheduleRow(sched)}
                          className={`cursor-pointer transition-colors ${
                            isSelected ? 'bg-[var(--input-bg)]' : 'hover:bg-[var(--bg-hover)]'
                          }`}
                        >
                          <td className="py-3 px-4 font-medium text-[var(--text-primary)]">{sched.name}</td>
                          <td className="py-3 px-4 text-[var(--text-secondary)]">{scriptName}</td>
                          <td className="py-3 px-4">
                            <Badge variant="neutral">{getIntervalLabel(sched.interval)}</Badge>
                          </td>
                          <td className="py-3 px-4 font-mono tabular-nums text-[var(--text-muted)]">
                            {new Date(sched.nextRun).toLocaleString()}
                          </td>
                          <td className="py-3 px-4 text-right font-mono tabular-nums text-[var(--text-secondary)]">
                            {targetCount}
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {/* TAB 4: EXECUTION HISTORY */}
      {activeTab === 'script-history' && (
        <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl overflow-hidden">
          <div className="px-5 py-3.5 border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3">
            <div className="flex items-center gap-1.5">
              {[
                { id: 'all' as const, label: 'All', count: historyCounts.all },
                { id: 'success' as const, label: 'Succeeded', count: historyCounts.success },
                { id: 'failed' as const, label: 'Failed', count: historyCounts.failed },
              ].map(f => (
                <button
                  key={f.id}
                  type="button"
                  onClick={() => setHistoryFilter(f.id)}
                  className={`px-3 py-1.5 rounded-md text-xs font-medium transition-colors cursor-pointer flex items-center gap-1.5 ${
                    historyFilter === f.id
                      ? 'bg-[var(--input-bg)] text-[var(--text-primary)]'
                      : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                  }`}
                >
                  <span>{f.label}</span>
                  <span className="font-mono tabular-nums text-[11px] text-[var(--text-muted)]">{f.count}</span>
                </button>
              ))}
            </div>

            <Button variant="secondary" size="sm" icon={RefreshCw} onClick={fetchScriptHistory} loading={isLoading}>
              Refresh
            </Button>
          </div>

          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="border-b border-[var(--border)] text-[11px] font-medium text-[var(--text-muted)]">
                  <th className="py-2.5 px-4">Executed</th>
                  <th className="py-2.5 px-4">Script</th>
                  <th className="py-2.5 px-4">Device</th>
                  <th className="py-2.5 px-4">Triggered by</th>
                  <th className="py-2.5 px-4">Duration</th>
                  <th className="py-2.5 px-4">Status</th>
                  <th className="py-2.5 px-4 text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)] text-xs">
                {filteredScriptHistory.length === 0 ? (
                  <tr>
                    <td colSpan={7} className="py-12 text-center text-[var(--text-muted)]">
                      No script executions recorded
                    </td>
                  </tr>
                ) : (
                  filteredScriptHistory.map(run => {
                    const scriptObj = scripts.find(s => s.id === run.savedScriptId);
                    const deviceObj = devices.find(d => d.id === run.deviceID);
                    const isFailed = !!run.hadErrors;
                    return (
                      <tr key={run.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                        <td className="py-3 px-4 font-mono tabular-nums text-[var(--text-muted)] whitespace-nowrap">
                          {new Date(run.timeStamp).toLocaleString()}
                        </td>
                        <td className="py-3 px-4 font-medium text-[var(--text-primary)]">
                          {scriptObj?.name || run.scriptInput || 'Ad-hoc command'}
                        </td>
                        <td className="py-3 px-4 text-[var(--text-secondary)]">
                          {deviceObj?.deviceName || run.deviceID}
                        </td>
                        <td className="py-3 px-4 text-[var(--text-muted)]">
                          {resolveTriggeredBy(run.senderUserName)}
                        </td>
                        <td className="py-3 px-4 font-mono tabular-nums text-[var(--text-muted)]">
                          {run.runTime || '00:00:00'}
                        </td>
                        <td className="py-3 px-4">
                          <Badge variant={isFailed ? 'danger' : 'success'} dot pill>
                            {isFailed ? 'Failed' : 'Success'}
                          </Badge>
                        </td>
                        <td className="py-3 px-4 text-right">
                          <div className="inline-flex items-center gap-1.5">
                            <Button
                              variant="ghost"
                              size="sm"
                              icon={Eye}
                              onClick={() => setSelectedHistoryResult(run)}
                            >
                              Output
                            </Button>
                            {isFailed && (
                              <Button
                                variant="secondary"
                                size="sm"
                                icon={RotateCcw}
                                onClick={() => handleRerunHistoryItem(run)}
                              >
                                Rerun
                              </Button>
                            )}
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

      {/* History Output Modal */}
      <Modal
        isOpen={Boolean(selectedHistoryResult)}
        onClose={() => setSelectedHistoryResult(null)}
        title={
          selectedHistoryResult
            ? scripts.find(s => s.id === selectedHistoryResult.savedScriptId)?.name ||
              selectedHistoryResult.scriptInput ||
              'Execution output'
            : 'Execution output'
        }
        description={
          selectedHistoryResult
            ? `${devices.find(d => d.id === selectedHistoryResult.deviceID)?.deviceName || selectedHistoryResult.deviceID} · ${new Date(selectedHistoryResult.timeStamp).toLocaleString()}`
            : undefined
        }
        maxWidth="2xl"
        footer={
          selectedHistoryResult ? (
            <div className="flex items-center justify-end gap-2 w-full">
              <Button
                variant="secondary"
                size="sm"
                icon={RotateCcw}
                onClick={() => {
                  const target = selectedHistoryResult;
                  setSelectedHistoryResult(null);
                  handleRerunHistoryItem(target);
                }}
              >
                Rerun on Device
              </Button>
              <Button variant="primary" size="sm" onClick={() => setSelectedHistoryResult(null)}>
                Close
              </Button>
            </div>
          ) : undefined
        }
      >
        {selectedHistoryResult && (
          <div className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-[var(--text-muted)]">
              <span>
                Run by <strong className="font-medium text-[var(--text-primary)]">{resolveTriggeredBy(selectedHistoryResult.senderUserName)}</strong> ·{' '}
                {getShellLabel(selectedHistoryResult.shell)}
              </span>
              <Badge variant={selectedHistoryResult.hadErrors ? 'danger' : 'success'} dot pill>
                {selectedHistoryResult.hadErrors ? 'Failed' : 'Succeeded'}
              </Badge>
            </div>

            <div className="p-4 rounded-lg bg-[#0d1117] border border-[var(--border)] font-mono text-xs leading-relaxed max-h-[380px] overflow-y-auto space-y-1">
              {selectedHistoryResult.standardOutput?.map((line: string, i: number) => (
                <div key={`out-${i}`} className="text-slate-200 whitespace-pre-wrap break-words">
                  {line}
                </div>
              ))}
              {selectedHistoryResult.errorOutput?.map((line: string, i: number) => (
                <div key={`err-${i}`} className="text-rose-400 whitespace-pre-wrap break-words">
                  {line}
                </div>
              ))}
              {(!selectedHistoryResult.standardOutput || selectedHistoryResult.standardOutput.length === 0) &&
                (!selectedHistoryResult.errorOutput || selectedHistoryResult.errorOutput.length === 0) && (
                  <p className="text-slate-500">No output captured for this execution.</p>
                )}
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}
