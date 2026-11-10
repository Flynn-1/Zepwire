/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
 
 
 
 
 

import React, { useState, useEffect, useRef, useMemo } from 'react';
import * as signalR from '@microsoft/signalr';
import { 
  Terminal, Folder, FileCode, Play, Calendar, Plus, Trash2, Save, 
  ChevronDown, ChevronRight, ShieldAlert, RefreshCw
} from 'lucide-react';
import { api } from '../lib/api';
import { API_URL } from '../lib/api';
import CustomSelect from './CustomSelect';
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

// Tree view helper structures
interface TreeNode {
  name: string;
  path: string;
  isFolder: boolean;
  children: { [key: string]: TreeNode };
  script?: SavedScript;
}

const SHELLS = [
  { value: 0, label: 'PowerShell Core' },
  { value: 1, label: 'Windows PowerShell' },
  { value: 2, label: 'Bash' },
  { value: 3, label: 'CMD' }
];

const INTERVALS = [
  { value: 0, label: 'Hourly' },
  { value: 1, label: 'Daily' },
  { value: 2, label: 'Weekly' },
  { value: 3, label: 'Monthly' },
  { value: 4, label: 'Once' }
];

// Tree Node Renderer Component
const TreeNodeRenderer = ({ node, level, onSelect, activeId }: { 
  node: TreeNode; 
  level: number; 
  onSelect: (scriptId: string) => void;
  activeId: string;
}) => {
  const [isOpen, setIsOpen] = useState<boolean>(true);
  const hasChildren = Object.keys(node.children).length > 0;

  return (
    <div className="select-none" style={{ marginLeft: `${level * 12}px` }}>
      <div 
        onClick={() => {
          if (node.isFolder) {
            setIsOpen(!isOpen);
          } else if (node.script) {
            onSelect(node.script.id);
          }
        }}
        className={`flex items-center gap-1.5 py-1.5 px-2.5 rounded-lg text-xs cursor-pointer transition-all ${
          !node.isFolder && node.script?.id === activeId 
            ? 'bg-slate-900 text-white font-semibold shadow-xs' 
            : 'hover:bg-slate-100 text-slate-700'
        }`}
      >
        {node.isFolder ? (
          <>
            {isOpen ? <ChevronDown size={14} className="text-slate-400" /> : <ChevronRight size={14} className="text-slate-400" />}
            <Folder size={14} className="text-amber-500 fill-amber-500/20" />
            <span className="font-semibold text-slate-800 truncate">{node.name}</span>
          </>
        ) : (
          <>
            <FileCode size={14} className="text-indigo-500" />
            <span className="truncate text-slate-700">{node.name}</span>
          </>
        )}
      </div>
      {node.isFolder && isOpen && hasChildren && (
        <div className="border-l border-slate-200 ml-2.5 pl-1.5 space-y-0.5">
          {Object.values(node.children).map(child => (
            <TreeNodeRenderer 
              key={child.path + '-' + child.name} 
              node={child} 
              level={level + 1} 
              onSelect={onSelect}
              activeId={activeId}
            />
          ))}
        </div>
      )}
    </div>
  );
};

export default function ScriptsView() {
  const [activeTab, setActiveTab] = useState<'saved-scripts' | 'run-script' | 'script-schedules' | 'script-history'>('saved-scripts');
  const [scripts, setScripts] = useState<SavedScript[]>([]);
  const [schedules, setSchedules] = useState<ScriptSchedule[]>([]);
  const [deviceGroups, setDeviceGroups] = useState<DeviceGroup[]>([]);
  const [devices, setDevices] = useState<Device[]>([]);

  // Permission guards
  const { disabledProps: runProps }      = usePermissionProps(PERMISSIONS.SCRIPTS_RUN);
  const { disabledProps: createProps }   = usePermissionProps(PERMISSIONS.SCRIPTS_CREATE);
  const { disabledProps: deleteProps }   = usePermissionProps(PERMISSIONS.SCRIPTS_DELETE);
  const { disabledProps: scheduleProps } = usePermissionProps(PERMISSIONS.SCRIPTS_SCHEDULE);
  
  const [showOnlyMine, setShowOnlyMine] = useState<boolean>(false);
  const [currentUserId, setCurrentUserId] = useState<string>('');
  
  const [isLoading, setIsLoading] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [successInfo, setSuccessInfo] = useState<string | null>(null);

  const [scriptHistory, setScriptHistory] = useState<any[]>([]);
  const [selectedHistoryResult, setSelectedHistoryResult] = useState<any | null>(null);

  // SignalR for live script output
  const signalRRef = useRef<signalR.HubConnection | null>(null);
  const [viewerConnectionId, setViewerConnectionId] = useState<string>('');
  const [liveOutput, setLiveOutput] = useState<{ text: string; cls: string }[]>([]);
  const terminalBottomRef = useRef<HTMLDivElement>(null);

  // Failed device tracking for live execution & history
  const [completedDeviceRuns, setCompletedDeviceRuns] = useState<{ deviceId: string; deviceName?: string; hadErrors: boolean; savedScriptId?: string }[]>([]);
  const [failedDeviceIds, setFailedDeviceIds] = useState<string[]>([]);
  const [historyFilter, setHistoryFilter] = useState<'all' | 'failed' | 'success'>('all');

  // Tab 1: Saved Scripts Form State
  const [selectedScript, setSelectedScript] = useState<SavedScript>({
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
    generateAlertOnError: false
  });
  const [showAlertOpts, setShowAlertOpts] = useState<boolean>(false);
  const [showEnvVars, setShowEnvVars] = useState<boolean>(false);

  // Tab 2: Run Script State
  const [runScriptId, setRunScriptId] = useState<string>('');
  const [runOnNextConnect, setRunOnNextConnect] = useState<boolean>(true);
  const [runAsSystem, setRunAsSystem] = useState<boolean>(true);
  const [selectedDevices, setSelectedDevices] = useState<string[]>([]);
  const [selectedDeviceGroups, setSelectedDeviceGroups] = useState<string[]>([]);

  // Tab 3: Script Schedules State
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
    interval: 1, // Daily default
    savedScriptId: '',
    runOnNextConnect: true,
    deviceIds: [],
    deviceGroupIds: []
  });

  // Load initial data
  useEffect(() => {
    fetchUserDataAndScripts();
    fetchDeviceAndGroupData();
    fetchSchedules();
    startSignalR();
    return () => { signalRRef.current?.stop(); };
  }, []);

  // Reload data on organization switch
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

  // Auto-scroll terminal to bottom
  useEffect(() => {
    terminalBottomRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [liveOutput]);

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
      conn.onreconnected((newConnectionId) => {
        if (newConnectionId) {
          setViewerConnectionId(newConnectionId);
        }
      });
      await conn.start();
      signalRRef.current = conn;
      setViewerConnectionId(conn.connectionId ?? '');
    } catch (e) {
      console.warn('ViewerHub SignalR failed to connect', e);
    }
  };

  useEffect(() => {
    if (activeTab === 'script-history') {
      fetchScriptHistory();
    }
  }, [activeTab]);

  const fetchScriptHistory = async () => {
    try {
      setIsLoading(true);
      const data = await api.getScriptHistory();
      setScriptHistory(Array.isArray(data) ? data : (data.$values || []));
    } catch (err: any) {
      setError(err.message || 'Failed to load script history');
    } finally {
      setIsLoading(false);
    }
  };

  const fetchUserDataAndScripts = async () => {
    try {
      setIsLoading(true);
      const me = await api.getMe();
      setCurrentUserId(me.id);
      
      const savedScripts = await api.getSavedScripts();
      setScripts(savedScripts);
    } catch (err: any) {
      setError(err.message || 'Failed to load scripts');
    } finally {
      setIsLoading(false);
    }
  };

  const fetchDeviceAndGroupData = async () => {
    try {
      const groups = await api.getScriptDeviceGroups();
      const devList = await api.getScriptDevices();
      setDeviceGroups(groups);
      setDevices(devList);
    } catch (err: any) {
      console.error('Failed to load devices/groups', err);
    }
  };

  const fetchSchedules = async () => {
    try {
      const list = await api.getScriptSchedules();
      setSchedules(list);
    } catch (err: any) {
      console.error('Failed to load schedules', err);
    }
  };

  const handleSelectScript = async (scriptId: string) => {
    try {
      setIsLoading(true);
      const scriptDetail = await api.getSavedScript(scriptId);
      setSelectedScript(scriptDetail);
    } catch (err: any) {
      setError(err.message || 'Failed to load script details');
    } finally {
      setIsLoading(false);
    }
  };

  const handleNewScript = () => {
    setSelectedScript({
      id: '',
      name: '',
      folderPath: '',
      content: '',
      shell: 0,
      isPublic: false,
      isQuickScript: false,
      creatorId: currentUserId,
      sendEmailOnError: false,
      sendErrorEmailTo: '',
      generateAlertOnError: false
    });
  };

  const handleSaveScript = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedScript.name.trim() || !selectedScript.content.trim()) {
      setError('Script Name and Content are required.');
      return;
    }

    try {
      setIsLoading(true);
      await api.saveScript({
        ...selectedScript,
        id: selectedScript.id || '00000000-0000-0000-0000-000000000000'
      });
      setSuccessInfo('Script saved successfully!');
      fetchUserDataAndScripts();
      setTimeout(() => setSuccessInfo(null), 3000);
    } catch (err: any) {
      setError(err.message || 'Failed to save script');
    } finally {
      setIsLoading(false);
    }
  };

  const handleDeleteScript = async () => {
    if (!selectedScript.id) return;
    if (!window.confirm(`Are you sure you want to delete script "${selectedScript.name}"?`)) return;

    try {
      setIsLoading(true);
      await api.deleteScript(selectedScript.id);
      setSuccessInfo('Script deleted successfully.');
      handleNewScript();
      fetchUserDataAndScripts();
      setTimeout(() => setSuccessInfo(null), 3000);
    } catch (err: any) {
      setError(err.message || 'Failed to delete script');
    } finally {
      setIsLoading(false);
    }
  };

  // Select failed devices from live run for re-running
  const handleSelectFailedDevices = () => {
    if (failedDeviceIds.length === 0) return;
    setSelectedDevices([...failedDeviceIds]);
    setSelectedDeviceGroups([]);
    setSuccessInfo(`Selected ${failedDeviceIds.length} failed device(s) for rerun.`);
    setTimeout(() => setSuccessInfo(null), 4000);
  };

  // Re-run script from history on a specific failed device
  const handleRerunHistoryItem = (run: any) => {
    if (run.savedScriptId) {
      setRunScriptId(run.savedScriptId);
    }
    if (run.deviceID) {
      setSelectedDevices([run.deviceID]);
      setSelectedDeviceGroups([]);
    }
    setActiveTab('run-script');
    const devName = devices.find(d => d.id === run.deviceID)?.deviceName || run.deviceID;
    setSuccessInfo(`Loaded failed device "${devName}" in Run Script tab. Ready to execute.`);
    setTimeout(() => setSuccessInfo(null), 4000);
  };

  const filteredScriptHistory = useMemo(() => {
    if (historyFilter === 'failed') return scriptHistory.filter(r => r.hadErrors);
    if (historyFilter === 'success') return scriptHistory.filter(r => !r.hadErrors);
    return scriptHistory;
  }, [scriptHistory, historyFilter]);

  // Run Script triggers
  const handleExecuteScript = async () => {
    if (!runScriptId) {
      setError('You must select a script to run.');
      return;
    }
    if (selectedDevices.length === 0 && selectedDeviceGroups.length === 0) {
      setError('You must select at least one device or group.');
      return;
    }

    try {
      setIsLoading(true);
      setCompletedDeviceRuns([]);
      setFailedDeviceIds([]);
      setLiveOutput([
        { text: `[${new Date().toLocaleTimeString()}] Initializing script execution...`, cls: 'font-bold' }
      ]);

      let activeConnId = viewerConnectionId;
      if (signalRRef.current?.state === signalR.HubConnectionState.Connected) {
        activeConnId = signalRRef.current.connectionId || activeConnId;
        setViewerConnectionId(activeConnId);
        // Subscribe to device-terminal groups for live output
        for (const devId of selectedDevices) {
          signalRRef.current.invoke('JoinTerminalSession', devId).catch(() => {});
        }
      }

      const res = await api.runScript(runScriptId, selectedDevices, selectedDeviceGroups, runOnNextConnect, runAsSystem, activeConnId);
      
      const online = res.onlineCount ?? 0;
      if (online === 0) {
        setLiveOutput(prev => [
          ...prev,
          { text: `[Notice] No target devices currently online. Script queued to execute automatically when device(s) connect.`, cls: 'text-amber-400 font-bold' }
        ]);
      } else {
        setLiveOutput(prev => [
          ...prev,
          { text: `[Status] Dispatched script to ${online} online device(s). Waiting for agent execution output...`, cls: 'text-emerald-400 font-bold' }
        ]);
      }
      setSuccessInfo(res.message);
      setTimeout(() => setSuccessInfo(null), 6000);
    } catch (err: any) {
      setError(err.message || 'Failed to run script');
      setLiveOutput(prev => [
        ...prev,
        { text: `[Error] ${err.message || 'Failed to trigger script execution.'}`, cls: 'text-rose-400 font-bold' }
      ]);
    } finally {
      setIsLoading(false);
    }
  };

  // Schedules handlers
  const handleSaveSchedule = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!scheduleForm.name.trim()) {
      setError('Schedule Name is required.');
      return;
    }
    if (!scheduleForm.savedScriptId) {
      setError('Please select a script for the schedule.');
      return;
    }
    if (scheduleForm.deviceIds.length === 0 && scheduleForm.deviceGroupIds.length === 0) {
      setError('Please select at least one device or group.');
      return;
    }

    try {
      setIsLoading(true);
      await api.saveScriptSchedule({
        ...scheduleForm,
        startAt: new Date(scheduleForm.startAt).toISOString()
      });
      setSuccessInfo('Script schedule saved.');
      fetchSchedules();
      handleNewSchedule();
      setTimeout(() => setSuccessInfo(null), 3000);
    } catch (err: any) {
      setError(err.message || 'Failed to save script schedule');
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
      deviceGroupIds: []
    });
  };

  const handleDeleteSchedule = async () => {
    if (scheduleForm.id === 0) return;
    if (!window.confirm(`Are you sure you want to delete schedule "${scheduleForm.name}"?`)) return;

    try {
      setIsLoading(true);
      await api.deleteScriptSchedule(scheduleForm.id);
      setSuccessInfo('Schedule deleted successfully.');
      handleNewSchedule();
      fetchSchedules();
      setTimeout(() => setSuccessInfo(null), 3000);
    } catch (err: any) {
      setError(err.message || 'Failed to delete schedule');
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
      deviceGroupIds: sched.deviceGroupIds
    });
  };

  // Parse scripts list into tree hierarchy
  const scriptTree = useMemo(() => {
    const root: TreeNode = { name: 'Scripts', path: '', isFolder: true, children: {} };

    scripts.forEach(script => {
      // Filter if "Show only mine" is active
      const isMine = script.creatorId === currentUserId;
      if (showOnlyMine && !isMine) return;

      const pathParts = script.folderPath ? script.folderPath.split('/').filter(Boolean) : [];
      let current = root;

      pathParts.forEach((part, idx) => {
        const fullPath = pathParts.slice(0, idx + 1).join('/');
        if (!current.children[part]) {
          current.children[part] = { name: part, path: fullPath, isFolder: true, children: {} };
        }
        current = current.children[part];
      });

      current.children[script.name] = {
        name: script.name,
        path: (script.folderPath ? script.folderPath + '/' : '') + script.name,
        isFolder: false,
        children: {},
        script
      };
    });

    return root;
  }, [scripts, showOnlyMine, currentUserId]);


  const handleDeviceGroupToggle = (groupId: string, state: 'run' | 'schedule') => {
    if (state === 'run') {
      setSelectedDeviceGroups(prev => 
        prev.includes(groupId) ? prev.filter(x => x !== groupId) : [...prev, groupId]
      );
    } else {
      setScheduleForm(prev => {
        const exist = prev.deviceGroupIds.includes(groupId);
        return {
          ...prev,
          deviceGroupIds: exist 
            ? prev.deviceGroupIds.filter(x => x !== groupId) 
            : [...prev.deviceGroupIds, groupId]
        };
      });
    }
  };

  const handleDeviceToggle = (deviceId: string, state: 'run' | 'schedule') => {
    if (state === 'run') {
      setSelectedDevices(prev => 
        prev.includes(deviceId) ? prev.filter(x => x !== deviceId) : [...prev, deviceId]
      );
    } else {
      setScheduleForm(prev => {
        const exist = prev.deviceIds.includes(deviceId);
        return {
          ...prev,
          deviceIds: exist 
            ? prev.deviceIds.filter(x => x !== deviceId) 
            : [...prev.deviceIds, deviceId]
        };
      });
    }
  };

  return (
    <div className="space-y-6 animate-in fade-in duration-200">
      {/* Header section */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 border-b border-slate-200 pb-5">
        <div>
          <h2 className="font-sans text-xl font-bold text-slate-900 tracking-tight flex items-center gap-2.5">
            <div className="p-2 rounded-lg bg-indigo-500/10 text-indigo-600 border border-indigo-500/20">
              <Terminal size={22} />
            </div>
            <span>Scripts Engine</span>
            {isLoading && <span className="text-xs text-slate-400 font-normal ml-2 animate-pulse">(loading...)</span>}
          </h2>
          <p className="font-sans text-xs text-slate-500 mt-1">
            Build PowerShell, CMD, or Bash scripts and execute them on schedule or on demand.
          </p>
        </div>
      </div>

      {/* Tabs headers */}
      <div className="flex border border-slate-200 gap-1.5 shrink-0 bg-white p-1.5 rounded-xl overflow-x-auto shadow-xs">
        <button
          onClick={() => setActiveTab('saved-scripts')}
          className={`flex items-center gap-2 px-4 py-2 text-xs font-bold rounded-lg transition-all cursor-pointer ${
            activeTab === 'saved-scripts' 
              ? 'bg-slate-900 text-white shadow-xs' 
              : 'text-slate-500 hover:text-slate-900 hover:bg-slate-50'
          }`}
        >
          <FileCode size={15} />
          <span>Saved Scripts</span>
        </button>
        <button
          onClick={() => setActiveTab('run-script')}
          className={`flex items-center gap-2 px-4 py-2 text-xs font-bold rounded-lg transition-all cursor-pointer ${
            activeTab === 'run-script' 
              ? 'bg-slate-900 text-white shadow-xs' 
              : 'text-slate-500 hover:text-slate-900 hover:bg-slate-50'
          }`}
        >
          <Play size={15} />
          <span>Run Script</span>
        </button>
        <button
          onClick={() => setActiveTab('script-schedules')}
          className={`flex items-center gap-2 px-4 py-2 text-xs font-bold rounded-lg transition-all cursor-pointer ${
            activeTab === 'script-schedules' 
              ? 'bg-slate-900 text-white shadow-xs' 
              : 'text-slate-500 hover:text-slate-900 hover:bg-slate-50'
          }`}
        >
          <Calendar size={15} />
          <span>Script Schedules</span>
        </button>
        <button
          onClick={() => setActiveTab('script-history')}
          className={`flex items-center gap-2 px-4 py-2 text-xs font-bold rounded-lg transition-all cursor-pointer ${
            activeTab === 'script-history' 
              ? 'bg-slate-900 text-white shadow-xs' 
              : 'text-slate-500 hover:text-slate-900 hover:bg-slate-50'
          }`}
        >
          <Terminal size={15} />
          <span>Script History</span>
        </button>
      </div>

      {/* Success banner alert */}
      {successInfo && (
        <div className="p-3.5 bg-emerald-500/10 border border-emerald-500/30 text-emerald-600 rounded-xl text-xs font-sans flex items-center gap-2">
          <span>{successInfo}</span>
        </div>
      )}

      {/* Dynamic Tabs Content */}
      <div className="min-h-[500px]">
        {activeTab === 'saved-scripts' && (
          <div className="grid grid-cols-1 lg:grid-cols-4 gap-6 items-start">
            {/* Left tree navigation */}
            <div className="bg-white border border-slate-200 rounded-xl p-4 shadow-xs space-y-4">
              <div className="flex justify-between items-center pb-2.5 border-b border-slate-200">
                <h4 className="font-sans text-[10px] font-bold text-slate-500 uppercase tracking-wider">Saved scripts</h4>
                <button
                  onClick={handleNewScript}
                  className="p-1 px-2 hover:bg-slate-100 rounded-md text-slate-700 hover:text-slate-900 inline-flex items-center gap-1 text-[10px] font-bold transition-colors cursor-pointer"
                >
                  <Plus size={12} />
                  <span>New</span>
                </button>
              </div>

              <label className="flex items-center gap-2 text-xs text-slate-500 cursor-pointer hover:text-slate-900">
                <input 
                  type="checkbox"
                  checked={showOnlyMine}
                  onChange={(e) => setShowOnlyMine(e.target.checked)}
                  className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                />
                <span>Show only mine</span>
              </label>

              <div className="max-h-[350px] overflow-y-auto pr-1">
                {Object.values(scriptTree.children).map(node => (
                  <TreeNodeRenderer 
                    key={node.path + '-' + node.name} 
                    node={node} 
                    level={0} 
                    onSelect={handleSelectScript}
                    activeId={selectedScript.id}
                  />
                ))}
              </div>
            </div>

            {/* Right script edit area */}
            <form onSubmit={handleSaveScript} className="lg:col-span-3 bg-white border border-slate-200 rounded-xl p-6 shadow-xs space-y-4">
              <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
                <div className="space-y-1.5">
                  <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Script Name</label>
                  <input
                    type="text"
                    required
                    placeholder="Enter script name"
                    className="w-full bg-slate-50 border border-slate-200 rounded-lg px-3 py-2 text-xs text-slate-900 focus:border-indigo-500 outline-none transition-all placeholder:text-slate-400"
                    value={selectedScript.name}
                    onChange={(e) => setSelectedScript({...selectedScript, name: e.target.value})}
                  />
                </div>
                
                <div className="space-y-1.5">
                  <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Folder Path</label>
                  <input
                    type="text"
                    placeholder="e.g. windows/diagnostics"
                    className="w-full bg-slate-50 border border-slate-200 rounded-lg px-3 py-2 text-xs text-slate-900 focus:border-indigo-500 outline-none transition-all placeholder:text-slate-400"
                    value={selectedScript.folderPath || ''}
                    onChange={(e) => setSelectedScript({...selectedScript, folderPath: e.target.value})}
                  />
                </div>

                <div className="space-y-1.5">
                  <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Shell</label>
                  <CustomSelect
                    value={String(selectedScript.shell)}
                    options={SHELLS.map(shell => ({ value: String(shell.value), label: shell.label }))}
                    onChange={val => setSelectedScript({...selectedScript, shell: Number(val)})}
                  />
                </div>
              </div>

              {/* Checkboxes & Action Buttons bar */}
              <div className="flex items-center justify-between gap-4 flex-wrap py-2.5 border-t border-b border-slate-200">
                <div className="flex items-center gap-6 flex-wrap">
                  <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer hover:text-slate-900">
                    <input 
                      type="checkbox"
                      checked={selectedScript.isPublic}
                      onChange={(e) => setSelectedScript({...selectedScript, isPublic: e.target.checked})}
                      className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                    />
                    <span>Public Script?</span>
                  </label>
                  
                  <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer hover:text-slate-900">
                    <input 
                      type="checkbox"
                      checked={selectedScript.isQuickScript}
                      onChange={(e) => setSelectedScript({...selectedScript, isQuickScript: e.target.checked})}
                      className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                    />
                    <span>Quick Script?</span>
                  </label>
                </div>

                <div className="flex items-center gap-2">
                  {selectedScript.id && (
                    <button
                      type="button"
                      onClick={handleDeleteScript}
                      className="px-4 h-9 flex items-center gap-1.5 bg-rose-600 hover:bg-rose-500 text-white font-sans text-xs font-bold rounded-lg transition-all shadow-xs cursor-pointer active:scale-95"
                      {...deleteProps}
                    >
                      <Trash2 size={14} />
                      <span>Delete</span>
                    </button>
                  )}
                  <button
                    type="submit"
                    className="px-4 h-9 flex items-center gap-1.5 bg-indigo-600 hover:bg-indigo-500 text-white font-sans text-xs font-bold rounded-lg transition-all shadow-xs cursor-pointer active:scale-95"
                    {...createProps}
                  >
                    <Save size={14} />
                    <span>Save</span>
                  </button>
                  <button
                    type="button"
                    onClick={handleNewScript}
                    className="px-4 h-9 flex items-center gap-1.5 border border-slate-200 bg-white hover:bg-slate-50 text-slate-700 font-sans text-xs font-bold rounded-lg transition-all cursor-pointer active:scale-95"
                    {...createProps}
                  >
                    <Plus size={14} />
                    <span>New</span>
                  </button>
                </div>
              </div>

              {/* Collapsibles */}
              <div className="space-y-2 pt-2">
                {/* Alert Options */}
                <div className="border border-[var(--border)] rounded-xl overflow-hidden">
                  <button
                    type="button"
                    onClick={() => setShowAlertOpts(!showAlertOpts)}
                    className="w-full px-4 py-2.5 bg-[var(--input-bg)] flex justify-between items-center text-xs font-bold text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
                  >
                    <span>Alert Options</span>
                    <ChevronDown size={14} className={`transform transition-transform ${showAlertOpts ? 'rotate-180' : ''}`} />
                  </button>
                  {showAlertOpts && (
                    <div className="p-4 bg-[var(--bg-surface)] border-t border-[var(--border)] space-y-4 text-xs text-[var(--text-primary)]">
                      <p className="text-[11px] text-[var(--text-muted)] leading-relaxed">
                        A script triggers alerts if there is anything written to the error output, or if the process exits with a non-zero exit code.
                      </p>
                      
                      <div className="flex gap-6 flex-wrap">
                        <label className="flex items-center gap-2 cursor-pointer text-[var(--text-primary)]">
                          <input 
                            type="checkbox"
                            checked={selectedScript.generateAlertOnError}
                            onChange={(e) => setSelectedScript({...selectedScript, generateAlertOnError: e.target.checked})}
                            className="rounded border-[var(--border)] text-indigo-600 focus:ring-indigo-500"
                          />
                          <span>Generate Alert on Error</span>
                        </label>
                        
                        <label className="flex items-center gap-2 cursor-pointer text-[var(--text-primary)]">
                          <input 
                            type="checkbox"
                            checked={selectedScript.sendEmailOnError}
                            onChange={(e) => setSelectedScript({...selectedScript, sendEmailOnError: e.target.checked})}
                            className="rounded border-[var(--border)] text-indigo-600 focus:ring-indigo-500"
                          />
                          <span>Send Email on Error</span>
                        </label>
                      </div>

                      {selectedScript.sendEmailOnError && (
                        <div className="space-y-1.5 max-w-md">
                          <label className="block text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase">Send Error Email To</label>
                          <input
                            type="email"
                            placeholder="alerts@company.com"
                            className="w-full bg-[var(--input-bg)] border border-[var(--border)] rounded-lg px-3 py-2 text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:border-indigo-500 outline-none"
                            value={selectedScript.sendErrorEmailTo || ''}
                            onChange={(e) => setSelectedScript({...selectedScript, sendErrorEmailTo: e.target.value})}
                          />
                        </div>
                      )}
                    </div>
                  )}
                </div>

                {/* Env Vars */}
                <div className="border border-[var(--border)] rounded-xl overflow-hidden">
                  <button
                    type="button"
                    onClick={() => setShowEnvVars(!showEnvVars)}
                    className="w-full px-4 py-2.5 bg-[var(--input-bg)] flex justify-between items-center text-xs font-bold text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer"
                  >
                    <span>Environment Variables</span>
                    <ChevronDown size={14} className={`transform transition-transform ${showEnvVars ? 'rotate-180' : ''}`} />
                  </button>
                  {showEnvVars && (
                    <div className="p-4 bg-[var(--bg-surface)] border-t border-[var(--border)] grid grid-cols-1 sm:grid-cols-2 gap-4 text-xs">
                      <div>
                        <div className="font-bold text-[var(--text-primary)]">DeviceId</div>
                        <div className="text-[var(--text-muted)] mt-0.5">The unique ID (GUID) of the computer executing the script.</div>
                      </div>
                      <div>
                        <div className="font-bold text-[var(--text-primary)]">ServerUrl</div>
                        <div className="text-[var(--text-muted)] mt-0.5">The primary URL endpoint of the connecting server.</div>
                      </div>
                    </div>
                  )}
                </div>
              </div>

              {/* Code Editor */}
              <div className="space-y-1.5 pt-2">
                <div className="flex justify-between items-center">
                  <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Script Source Code</label>
                  <label className="cursor-pointer px-3 py-1.5 bg-white hover:bg-slate-50 text-slate-700 border border-slate-200 rounded-lg text-xs font-medium transition-all flex items-center gap-1.5 shadow-xs active:scale-95">
                    <Folder size={14} className="text-indigo-500" />
                    <span>Upload File</span>
                    <input 
                      type="file" 
                      className="hidden" 
                      accept=".ps1,.bat,.cmd,.sh,.txt,.py,.js"
                      onChange={(e) => {
                        const file = e.target.files?.[0];
                        if (!file) return;
                        const reader = new FileReader();
                        reader.onload = (ev) => {
                          if (typeof ev.target?.result === 'string') {
                            setSelectedScript({...selectedScript, content: ev.target.result});
                          }
                        };
                        reader.readAsText(file);
                        e.target.value = ''; // reset
                      }} 
                    />
                  </label>
                </div>
                <textarea
                  spellCheck={false}
                  autoComplete="off"
                  placeholder="Write script content here..."
                  className="w-full h-80 font-mono text-xs p-4 rounded-xl border focus:outline-none focus:ring-1 focus:ring-sky-500 leading-relaxed transition-colors shadow-inner select-text"
                  style={{ 
                    backgroundColor: '#090b10', 
                    color: '#38bdf8', 
                    borderColor: '#1e293b' 
                  }}
                  value={selectedScript.content}
                  onChange={(e) => setSelectedScript({...selectedScript, content: e.target.value})}
                />
              </div>
            </form>
          </div>
        )}

        {activeTab === 'run-script' && (
          <div className="grid grid-cols-1 lg:grid-cols-4 gap-6 items-start">
            {/* Script selector */}
            <div className="bg-white border border-slate-200 rounded-xl p-4 shadow-xs space-y-4">
              <h4 className="font-sans text-[10px] font-bold text-slate-500 uppercase tracking-wider border-b border-slate-200 pb-2.5">Select Script</h4>
              
              <label className="flex items-center gap-2 text-xs text-slate-500 cursor-pointer hover:text-slate-900">
                <input 
                  type="checkbox"
                  checked={showOnlyMine}
                  onChange={(e) => setShowOnlyMine(e.target.checked)}
                  className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                />
                <span>Show only mine</span>
              </label>

              <div className="max-h-[350px] overflow-y-auto pr-1">
                {Object.values(scriptTree.children).map(node => (
                  <TreeNodeRenderer 
                    key={'run-' + node.path + '-' + node.name} 
                    node={node} 
                    level={0} 
                    onSelect={(id) => setRunScriptId(id)}
                    activeId={runScriptId}
                  />
                ))}
              </div>
            </div>

            {/* Targets selection & Run */}
            <div className="lg:col-span-3 bg-white border border-slate-200 rounded-xl p-6 shadow-xs space-y-6">
              <div className="flex items-center gap-4 flex-wrap pb-4 border-b border-slate-200">
                <button
                  type="button"
                  onClick={handleExecuteScript}
                  className="px-6 h-10 flex items-center gap-2 bg-indigo-600 hover:bg-indigo-500 text-white font-sans text-xs font-bold rounded-lg transition-all shadow-xs cursor-pointer active:scale-95"
                >
                  <Play size={16} />
                  <span>Execute Script</span>
                </button>

                <div className="flex items-center gap-1 bg-slate-50 border border-slate-200 rounded-lg p-1">
                  <span className="text-[9px] font-bold font-mono text-slate-500 uppercase px-2">Context:</span>
                  <button
                    type="button"
                    onClick={() => setRunAsSystem(true)}
                    className={`px-3 py-1.5 text-[10px] font-bold rounded transition-all cursor-pointer ${
                      runAsSystem 
                        ? 'bg-slate-900 text-white shadow-xs' 
                        : 'text-slate-500 hover:text-slate-900'
                    }`}
                  >
                    SYSTEM
                  </button>
                  <button
                    type="button"
                    onClick={() => setRunAsSystem(false)}
                    className={`px-3 py-1.5 text-[10px] font-bold rounded transition-all cursor-pointer ${
                      !runAsSystem 
                        ? 'bg-slate-900 text-white shadow-xs' 
                        : 'text-slate-500 hover:text-slate-900'
                    }`}
                  >
                    Current User
                  </button>
                </div>

                <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer hover:text-slate-900">
                  <input 
                    type="checkbox"
                    checked={runOnNextConnect}
                    onChange={(e) => setRunOnNextConnect(e.target.checked)}
                    className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                  />
                  <span>If offline, run immediately when next connected</span>
                </label>
              </div>

              {/* Group / Device columns */}
              <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
                {/* Groups */}
                <div className="space-y-2">
                  <div className="flex items-center justify-between">
                    <h5 className="font-sans text-[10px] font-bold text-slate-500 uppercase tracking-wider">Target Device Groups</h5>
                    {deviceGroups.length > 0 && (
                      <button
                        type="button"
                        onClick={() => {
                          const allGroupIds = deviceGroups.map(g => g.id);
                          const isAllSelected = allGroupIds.every(id => selectedDeviceGroups.includes(id));
                          setSelectedDeviceGroups(isAllSelected ? [] : allGroupIds);
                        }}
                        className="text-[10px] font-bold text-indigo-600 hover:text-indigo-700 hover:underline cursor-pointer transition-colors"
                      >
                        {deviceGroups.every(g => selectedDeviceGroups.includes(g.id)) ? 'Deselect All' : 'Select All'}
                      </button>
                    )}
                  </div>
                  <div className="border border-slate-200 rounded-xl p-4 max-h-[300px] overflow-y-auto space-y-2 bg-slate-50">
                    {deviceGroups.length === 0 ? (
                      <div className="text-center py-8 text-slate-400 text-xs italic">No groups defined</div>
                    ) : (
                      deviceGroups.map(group => {
                        const isChecked = selectedDeviceGroups.includes(group.id);
                        return (
                          <label key={group.id} className="flex items-center gap-2.5 text-xs text-slate-700 cursor-pointer hover:text-slate-900">
                            <input
                              type="checkbox"
                              checked={isChecked}
                              onChange={() => handleDeviceGroupToggle(group.id, 'run')}
                              className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                            />
                            <span>{group.name}</span>
                          </label>
                        );
                      })
                    )}
                  </div>
                </div>

                {/* Devices */}
                <div className="space-y-2">
                  <div className="flex items-center justify-between">
                    <h5 className="font-sans text-[10px] font-bold text-slate-500 uppercase tracking-wider">Target Devices</h5>
                    {devices.length > 0 && (
                      <button
                        type="button"
                        onClick={() => {
                          const allDeviceIds = devices.map(d => d.id);
                          const isAllSelected = allDeviceIds.every(id => selectedDevices.includes(id));
                          setSelectedDevices(isAllSelected ? [] : allDeviceIds);
                        }}
                        className="text-[10px] font-bold text-indigo-600 hover:text-indigo-700 hover:underline cursor-pointer transition-colors"
                      >
                        {devices.every(d => selectedDevices.includes(d.id)) ? 'Deselect All' : 'Select All'}
                      </button>
                    )}
                  </div>
                  <div className="border border-slate-200 rounded-xl p-4 max-h-[300px] overflow-y-auto space-y-2 bg-slate-50">
                    {devices.length === 0 ? (
                      <div className="text-center py-8 text-slate-400 text-xs italic">No devices found</div>
                    ) : (
                      devices.map(dev => {
                        const isChecked = selectedDevices.includes(dev.id);
                        return (
                          <label key={dev.id} className="flex items-center gap-2.5 text-xs text-slate-700 cursor-pointer hover:text-slate-900">
                            <input
                              type="checkbox"
                              checked={isChecked}
                              onChange={() => handleDeviceToggle(dev.id, 'run')}
                              className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                            />
                            <span>{dev.deviceName}</span>
                          </label>
                        );
                      })
                    )}
                  </div>
                </div>
              </div>

              {/* Live Terminal Output */}
              <div className="space-y-2 mt-2">
                {/* Failed Devices Alert Banner */}
                {failedDeviceIds.length > 0 && (
                  <div className="flex items-center justify-between p-3 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-400 text-xs animate-in fade-in duration-200">
                    <div className="flex items-center gap-2 font-bold">
                      <ShieldAlert size={16} />
                      <span>{failedDeviceIds.length} device(s) failed execution: {failedDeviceIds.map(id => devices.find(d => d.id === id)?.deviceName || id).join(', ')}</span>
                    </div>
                    <button
                      type="button"
                      onClick={handleSelectFailedDevices}
                      className="px-3 py-1 bg-rose-600 hover:bg-rose-500 text-white rounded-md text-xs font-bold transition-all shadow-xs flex items-center gap-1 cursor-pointer active:scale-95"
                    >
                      <RefreshCw size={12} />
                      Select Failed Devices ({failedDeviceIds.length})
                    </button>
                  </div>
                )}

                <div className="flex items-center justify-between">
                  <h5 className="font-sans text-[10px] font-bold text-slate-500 uppercase tracking-wider flex items-center gap-1.5">
                    <Terminal size={12} />
                    Live Output
                    {viewerConnectionId
                      ? <span className="text-emerald-600 font-bold ml-1">• Connected</span>
                      : <span className="text-slate-400 ml-1">○ Not connected</span>
                    }
                  </h5>
                  <div className="flex items-center gap-2">
                    {liveOutput.length > 0 && (
                      <button
                        type="button"
                        onClick={() => {
                          const content = liveOutput.map(l => l.text).join('\n');
                          const blob = new Blob([content], { type: 'text/plain;charset=utf-8' });
                          const url = URL.createObjectURL(blob);
                          const a = document.createElement('a');
                          a.href = url;
                          a.download = `script_execution_${new Date().toISOString().replace(/[:.]/g, '-')}.log`;
                          document.body.appendChild(a);
                          a.click();
                          URL.revokeObjectURL(url);
                          document.body.removeChild(a);
                        }}
                        className="text-[10px] text-indigo-600 hover:text-indigo-500 font-semibold flex items-center gap-1 cursor-pointer"
                      >
                        <Save size={10} /> Export Log File
                      </button>
                    )}
                    <button
                      type="button"
                      onClick={() => setLiveOutput([])}
                      className="text-[10px] text-slate-400 hover:text-slate-700 flex items-center gap-1 cursor-pointer"
                    >
                      <RefreshCw size={10} /> Clear
                    </button>
                  </div>
                </div>
                <div 
                  className="rounded-xl border p-4 h-64 overflow-y-auto font-mono text-xs leading-relaxed select-text custom-scrollbar shadow-inner"
                  style={{
                    backgroundColor: '#090b10',
                    borderColor: '#1e293b',
                    color: '#cbd5e1'
                  }}
                >
                  {liveOutput.length === 0 ? (
                    <div className="text-slate-600 italic">
                      Run a script above — live output will appear here for each device.
                    </div>
                  ) : (
                    liveOutput.map((line, i) => {
                      const isError = line.cls?.includes('danger');
                      const isBold = line.cls?.includes('bold');
                      return (
                        <div
                          key={i}
                          className={`whitespace-pre-wrap ${
                            isError ? 'text-rose-400' :
                            isBold  ? 'text-slate-300 font-bold border-b border-slate-800 pb-1 mb-1' :
                            'text-cyan-300'
                          }`}
                        >
                          {line.text}
                        </div>
                      );
                    })
                  )}
                  <div ref={terminalBottomRef} />
                </div>
              </div>
            </div>
          </div>
        )}

        {activeTab === 'script-schedules' && (
          <div className="space-y-6">
            {/* Add/Edit Schedule */}
            <div className="bg-white border border-slate-200 rounded-xl p-6 shadow-xs space-y-6">
              <h4 className="font-sans text-xs font-bold text-slate-900 uppercase tracking-wider border-b border-slate-200 pb-3">Add or Edit Schedule</h4>
              
              <form onSubmit={handleSaveSchedule} className="space-y-6">
                <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Schedule Name</label>
                    <input
                      type="text"
                      required
                      placeholder="e.g. Daily Health Check"
                      className="w-full bg-slate-50 border border-slate-200 rounded-lg px-3 py-2 text-xs text-slate-900 focus:border-indigo-500 outline-none transition-all placeholder:text-slate-400"
                      value={scheduleForm.name}
                      onChange={(e) => setScheduleForm({...scheduleForm, name: e.target.value})}
                    />
                  </div>
                  
                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Start At</label>
                    <input
                      type="datetime-local"
                      required
                      className="w-full bg-slate-50 border border-slate-200 rounded-lg px-3 py-2 text-xs text-slate-900 focus:border-indigo-500 outline-none transition-all"
                      value={scheduleForm.startAt}
                      onChange={(e) => setScheduleForm({...scheduleForm, startAt: e.target.value})}
                    />
                  </div>

                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Repeat Interval</label>
                    <CustomSelect
                      value={String(scheduleForm.interval)}
                      options={INTERVALS.map(int => ({ value: String(int.value), label: int.label }))}
                      onChange={val => setScheduleForm({...scheduleForm, interval: Number(val)})}
                    />
                  </div>
                </div>

                <div className="flex gap-2 items-center flex-wrap">
                  <button
                    type="submit"
                    className="px-5 h-9 flex items-center gap-1.5 bg-indigo-600 hover:bg-indigo-500 text-white font-sans text-xs font-bold rounded-lg transition-all shadow-xs cursor-pointer active:scale-95"
                  >
                    <Save size={14} />
                    <span>Save Schedule</span>
                  </button>
                  <button
                    type="button"
                    onClick={handleNewSchedule}
                    className="px-5 h-9 flex items-center gap-1.5 border border-slate-200 bg-white hover:bg-slate-50 text-slate-700 font-sans text-xs font-bold rounded-lg transition-all cursor-pointer active:scale-95"
                  >
                    <Plus size={14} />
                    <span>New</span>
                  </button>
                  {scheduleForm.id !== 0 && (
                    <button
                      type="button"
                      onClick={handleDeleteSchedule}
                      className="px-5 h-9 flex items-center gap-1.5 bg-rose-600 hover:bg-rose-500 text-white font-sans text-xs font-bold rounded-lg transition-all cursor-pointer active:scale-95"
                      {...scheduleProps}
                    >
                      <Trash2 size={14} />
                      <span>Delete</span>
                    </button>
                  )}
                  
                  <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer ml-2 hover:text-slate-900">
                    <input 
                      type="checkbox"
                      checked={scheduleForm.runOnNextConnect}
                      onChange={(e) => setScheduleForm({...scheduleForm, runOnNextConnect: e.target.checked})}
                      className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                    />
                    <span>If devices are offline, run immediately when next connected</span>
                  </label>
                </div>

                {/* Script & Device checklist selector split */}
                <div className="grid grid-cols-1 lg:grid-cols-3 gap-6 pt-4 border-t border-slate-200">
                  {/* Tree node scripts */}
                  <div className="space-y-2">
                    <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Saved Scripts</label>
                    <div className="border border-slate-200 rounded-xl p-4 max-h-[300px] overflow-y-auto bg-slate-50">
                      {Object.values(scriptTree.children).map(node => (
                        <TreeNodeRenderer 
                          key={'sched-' + node.path + '-' + node.name} 
                          node={node} 
                          level={0} 
                          onSelect={(id) => setScheduleForm({...scheduleForm, savedScriptId: id})}
                          activeId={scheduleForm.savedScriptId}
                        />
                      ))}
                    </div>
                  </div>

                  {/* Device groups */}
                  <div className="space-y-2">
                    <div className="flex items-center justify-between">
                      <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Device Groups</label>
                      {deviceGroups.length > 0 && (
                        <button
                          type="button"
                          onClick={() => {
                            const allGroupIds = deviceGroups.map(g => g.id);
                            const isAllSelected = allGroupIds.every(id => scheduleForm.deviceGroupIds.includes(id));
                            setScheduleForm(prev => ({
                              ...prev,
                              deviceGroupIds: isAllSelected ? [] : allGroupIds
                            }));
                          }}
                          className="text-[10px] font-bold text-indigo-600 hover:text-indigo-700 hover:underline cursor-pointer transition-colors"
                        >
                          {deviceGroups.every(g => scheduleForm.deviceGroupIds.includes(g.id)) ? 'Deselect All' : 'Select All'}
                        </button>
                      )}
                    </div>
                    <div className="border border-slate-200 rounded-xl p-4 max-h-[300px] overflow-y-auto space-y-2 bg-slate-50">
                      {deviceGroups.map(group => {
                        const isChecked = scheduleForm.deviceGroupIds.includes(group.id);
                        return (
                          <label key={group.id} className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer hover:text-slate-900">
                            <input
                              type="checkbox"
                              checked={isChecked}
                              onChange={() => handleDeviceGroupToggle(group.id, 'schedule')}
                              className="rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                            />
                            <span>{group.name}</span>
                          </label>
                        );
                      })}
                    </div>
                  </div>

                  {/* Devices */}
                  <div className="space-y-2">
                    <div className="flex items-center justify-between">
                      <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase tracking-wider">Devices</label>
                      {devices.length > 0 && (
                        <button
                          type="button"
                          onClick={() => {
                            const allDeviceIds = devices.map(d => d.id);
                            const isAllSelected = allDeviceIds.every(id => scheduleForm.deviceIds.includes(id));
                            setScheduleForm(prev => ({
                              ...prev,
                              deviceIds: isAllSelected ? [] : allDeviceIds
                            }));
                          }}
                          className="text-[10px] font-bold text-indigo-600 hover:text-indigo-700 hover:underline cursor-pointer transition-colors"
                        >
                          {devices.every(d => scheduleForm.deviceIds.includes(d.id)) ? 'Deselect All' : 'Select All'}
                        </button>
                      )}
                    </div>
                    <div className="border border-[var(--border)] rounded-xl p-4 max-h-[300px] overflow-y-auto space-y-2 bg-[var(--input-bg)]">
                      {devices.map(dev => {
                        const isChecked = scheduleForm.deviceIds.includes(dev.id);
                        return (
                          <label key={dev.id} className="flex items-center gap-2 text-xs text-[var(--text-primary)] cursor-pointer">
                            <input
                              type="checkbox"
                              checked={isChecked}
                              onChange={() => handleDeviceToggle(dev.id, 'schedule')}
                              className="rounded border-[var(--border)] text-indigo-600 focus:ring-indigo-500"
                            />
                            <span>{dev.deviceName}</span>
                          </label>
                        );
                      })}
                    </div>
                  </div>
                </div>
              </form>
            </div>

            {/* List of Schedules */}
            <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-xs overflow-hidden">
              <div className="p-5 border-b border-[var(--border)]">
                <h4 className="font-sans text-xs font-bold text-[var(--text-primary)] uppercase tracking-wider">Saved Schedules</h4>
              </div>

              {schedules.length === 0 ? (
                <div className="p-12 text-center text-[var(--text-muted)] text-xs italic">
                  No script schedules created yet.
                </div>
              ) : (
                <div className="overflow-x-auto text-xs">
                  <table className="w-full text-left border-collapse">
                    <thead>
                      <tr className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-mono uppercase text-[10px] tracking-wider">
                        <th className="p-4 font-bold">Script Name</th>
                        <th className="p-4 font-bold">Repeat Interval</th>
                        <th className="p-4 font-bold">Next Run</th>
                        <th className="p-4 font-bold">Last Run</th>
                        <th className="p-4 font-bold">Created At</th>
                        <th className="p-4 font-bold">Created By</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
                      {schedules.map((sched) => {
                        const scriptObj = scripts.find(s => s.id === sched.savedScriptId);
                        const repeatLabel = INTERVALS.find(i => i.value === sched.interval)?.label || 'Once';
                        const isSelected = scheduleForm.id === sched.id;

                        return (
                          <tr 
                            key={sched.id} 
                            onClick={() => handleSelectScheduleRow(sched)}
                            className={`cursor-pointer transition-colors ${
                              isSelected ? 'bg-indigo-500/10 text-indigo-400 font-semibold' : 'hover:bg-[var(--bg-hover)]'
                            }`}
                          >
                            <td className="p-4 font-bold">
                              {sched.name} <span className="text-[var(--text-muted)] font-normal">({scriptObj?.name || 'Unknown Script'})</span>
                            </td>
                            <td className="p-4">{repeatLabel}</td>
                            <td className="p-4 text-[var(--text-muted)]">{new Date(sched.nextRun).toLocaleString()}</td>
                            <td className="p-4 text-[var(--text-muted)]">
                              {sched.lastRun ? new Date(sched.lastRun).toLocaleString() : 'Never'}
                            </td>
                            <td className="p-4 text-[var(--text-muted)]">{new Date(sched.createdAt).toLocaleString()}</td>
                            <td className="p-4 text-[var(--text-muted)]">{sched.creatorName || 'Unknown'}</td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          </div>
        )}

        {activeTab === 'script-history' && (
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-xs p-6 space-y-4">
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
              <div>
                <h3 className="font-sans text-base font-bold text-[var(--text-primary)] tracking-tight">Script Execution History</h3>
                <p className="font-sans text-xs text-[var(--text-muted)] mt-0.5">
                  Record of script executions. Click "View Output" to inspect results or "Rerun" on failed devices.
                </p>
              </div>
              <button
                type="button"
                onClick={fetchScriptHistory}
                className="px-3 py-1.5 text-xs font-semibold rounded-lg border border-[var(--border)] bg-[var(--input-bg)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-all flex items-center gap-1.5 self-start cursor-pointer"
              >
                <RefreshCw size={12} /> Refresh History
              </button>
            </div>

            {/* History Summary Stats */}
            <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
              <div className="p-3.5 rounded-xl border border-[var(--border)] bg-[var(--input-bg)] flex items-center justify-between">
                <div>
                  <div className="text-[11px] font-medium text-[var(--text-muted)]">Total Runs</div>
                  <div className="text-lg font-bold text-[var(--text-primary)]">{scriptHistory.length}</div>
                </div>
                <button
                  type="button"
                  onClick={() => setHistoryFilter('all')}
                  className={`px-2.5 py-1 text-[10px] font-bold rounded-lg border transition-all cursor-pointer ${
                    historyFilter === 'all'
                      ? 'bg-indigo-600 text-white border-indigo-600 shadow-xs'
                      : 'border-[var(--border)] text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                  }`}
                >
                  Show All
                </button>
              </div>

              <div className="p-3.5 rounded-xl border border-emerald-500/20 bg-emerald-500/5 flex items-center justify-between">
                <div>
                  <div className="text-[11px] font-medium text-emerald-600 dark:text-emerald-400">Successful</div>
                  <div className="text-lg font-bold text-emerald-700 dark:text-emerald-400">
                    {scriptHistory.filter(r => !r.hadErrors).length}
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setHistoryFilter('success')}
                  className={`px-2.5 py-1 text-[10px] font-bold rounded-lg border transition-all cursor-pointer ${
                    historyFilter === 'success'
                      ? 'bg-emerald-600 text-white border-emerald-600 shadow-xs'
                      : 'border-emerald-500/30 text-emerald-600 dark:text-emerald-400 hover:bg-emerald-500/10'
                  }`}
                >
                  Success Only
                </button>
              </div>

              <div className="p-3.5 rounded-xl border border-rose-500/20 bg-rose-500/5 flex items-center justify-between">
                <div>
                  <div className="text-[11px] font-medium text-rose-600 dark:text-rose-400">Failed</div>
                  <div className="text-lg font-bold text-rose-700 dark:text-rose-400">
                    {scriptHistory.filter(r => r.hadErrors).length}
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setHistoryFilter('failed')}
                  className={`px-2.5 py-1 text-[10px] font-bold rounded-lg border transition-all cursor-pointer ${
                    historyFilter === 'failed'
                      ? 'bg-rose-600 text-white border-rose-600 shadow-xs'
                      : 'border-rose-500/30 text-rose-600 dark:text-rose-400 hover:bg-rose-500/10'
                  }`}
                >
                  Failed Only
                </button>
              </div>
            </div>

            {filteredScriptHistory.length === 0 ? (
              <div className="text-center py-12 text-[var(--text-muted)] text-xs italic">
                {historyFilter === 'all' ? 'No script runs recorded yet.' : `No ${historyFilter} script runs found.`}
              </div>
            ) : (
              <div className="overflow-x-auto rounded-xl border border-[var(--border)]">
                <table className="w-full text-left border-collapse text-xs">
                  <thead>
                    <tr className="bg-[var(--input-bg)] border-b border-[var(--border)] text-[var(--text-muted)] font-bold uppercase tracking-wider">
                      <th className="p-4">Timestamp</th>
                      <th className="p-4">Script</th>
                      <th className="p-4">Device</th>
                      <th className="p-4">Run By</th>
                      <th className="p-4">Runtime</th>
                      <th className="p-4">Status</th>
                      <th className="p-4 text-right">Actions</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
                    {filteredScriptHistory.map((run: any) => {
                      const scriptObj = scripts.find(s => s.id === run.savedScriptId);
                      const deviceObj = devices.find(d => d.id === run.deviceID);
                      const isFailed = run.hadErrors;
                      
                      return (
                        <tr key={run.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                          <td className="p-4 font-mono text-[var(--text-muted)]">
                            {new Date(run.timeStamp).toLocaleString()}
                          </td>
                          <td className="p-4 font-bold text-[var(--text-primary)]">
                            {scriptObj?.name || run.scriptInput || 'Ad-hoc Command'}
                          </td>
                          <td className="p-4 text-[var(--text-primary)]">
                            {deviceObj?.deviceName || run.deviceID}
                          </td>
                          <td className="p-4 text-[var(--text-muted)]">
                            {run.senderUserName || 'System'}
                          </td>
                          <td className="p-4 text-[var(--text-muted)]">
                            {run.runTime || '00:00:00'}
                          </td>
                          <td className="p-4">
                            <span className={`inline-flex items-center px-2 py-0.5 rounded-full text-[10px] font-bold ${
                              isFailed 
                                ? 'bg-rose-50 dark:bg-rose-500/10 text-rose-700 dark:text-rose-400 border border-rose-200 dark:border-rose-500/20' 
                                : 'bg-emerald-50 dark:bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 border border-emerald-200 dark:border-emerald-500/20'
                            }`}>
                              {isFailed ? 'Failed' : 'Success'}
                            </span>
                          </td>
                          <td className="p-4 text-right">
                            <div className="flex items-center justify-end gap-2">
                              {isFailed && (
                                <button
                                  type="button"
                                  onClick={() => handleRerunHistoryItem(run)}
                                  className="px-2.5 py-1.5 bg-rose-600/20 hover:bg-rose-600/30 text-rose-400 border border-rose-500/30 rounded-lg text-[10px] font-bold transition-all shadow-xs cursor-pointer flex items-center gap-1 active:scale-95"
                                  title="Select this device and script in Run Script tab to rerun"
                                >
                                  <RefreshCw size={10} />
                                  Rerun
                                </button>
                              )}
                              <button
                                type="button"
                                onClick={() => setSelectedHistoryResult(run)}
                                className="px-3 py-1.5 bg-indigo-600 hover:bg-indigo-500 text-white rounded-lg text-[10px] font-bold transition-all shadow-xs cursor-pointer active:scale-95"
                              >
                                View Output
                              </button>
                            </div>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        )}
      </div>

      {/* Global Error Modal */}
      {error && (
        <div className="fixed inset-0 bg-black/60 backdrop-blur-xs z-55 flex items-center justify-center p-4">
          <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200 text-[var(--text-primary)]">
            <div className="w-12 h-12 rounded-full bg-rose-500/10 text-rose-500 border border-rose-500/20 flex items-center justify-center mx-auto">
              <ShieldAlert size={24} />
            </div>
            <div>
              <h4 className="text-base font-bold text-[var(--text-primary)]">Notice</h4>
              <p className="text-xs text-[var(--text-muted)] mt-1">{error}</p>
            </div>
            <div className="pt-2">
              <button
                type="button"
                onClick={() => setError(null)}
                className="w-full py-2 bg-indigo-600 text-white rounded-lg text-xs font-bold hover:bg-indigo-500 transition-colors cursor-pointer"
              >
                Dismiss
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Script Output Modal */}
      {selectedHistoryResult && (
        <div className="fixed inset-0 bg-black/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div className="bg-[var(--bg-surface)] rounded-xl shadow-2xl border border-[var(--border)] max-w-4xl w-full flex flex-col max-h-[85vh] animate-in zoom-in-95 duration-200">
            {/* Modal Header */}
            <div className="flex items-center justify-between p-4 border-b border-[var(--border)]">
              <div>
                <h3 className="font-sans text-sm font-bold text-[var(--text-primary)]">
                  Execution Output
                </h3>
                <p className="font-sans text-[10px] text-[var(--text-muted)] mt-0.5">
                  Device: {devices.find(d => d.id === selectedHistoryResult.deviceID)?.deviceName || selectedHistoryResult.deviceID} | Executed at: {new Date(selectedHistoryResult.timeStamp).toLocaleString()}
                </p>
              </div>
              <button
                type="button"
                onClick={() => setSelectedHistoryResult(null)}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] font-bold text-xs p-1 cursor-pointer"
              >
                ✕
              </button>
            </div>

            {/* Modal Content - Terminal theme */}
            <div 
              className="p-6 flex-1 overflow-y-auto font-mono text-xs space-y-2 select-text leading-relaxed min-h-[300px] custom-scrollbar"
              style={{
                backgroundColor: '#090b10',
                color: '#cbd5e1'
              }}
            >
              {/* Header Info */}
              <div className="text-slate-400 border-b border-slate-800 pb-2 mb-2">
                $ Run By: {selectedHistoryResult.senderUserName || 'System'} | Shell: {
                  selectedHistoryResult.shell === 0 ? 'PowerShell Core' :
                  selectedHistoryResult.shell === 1 ? 'Windows PowerShell' :
                  selectedHistoryResult.shell === 2 ? 'Bash' :
                  selectedHistoryResult.shell === 3 ? 'CMD' : 'Default'
                }
              </div>

              {/* Standard Output */}
              {selectedHistoryResult.standardOutput && selectedHistoryResult.standardOutput.length > 0 && (
                <div className="space-y-1">
                  {selectedHistoryResult.standardOutput.map((line: string, i: number) => (
                    <div key={'stdout-' + i} className="text-cyan-400 font-mono whitespace-pre-wrap">{line}</div>
                  ))}
                </div>
              )}

              {/* Error Output */}
              {selectedHistoryResult.errorOutput && selectedHistoryResult.errorOutput.length > 0 && (
                <div className="space-y-1 pt-2 border-t border-slate-800">
                  <div className="text-rose-500 font-bold font-mono">Errors:</div>
                  {selectedHistoryResult.errorOutput.map((line: string, i: number) => (
                    <div key={'stderr-' + i} className="text-rose-400 font-mono whitespace-pre-wrap">{line}</div>
                  ))}
                </div>
              )}

              {/* Empty Outputs */}
              {(!selectedHistoryResult.standardOutput || selectedHistoryResult.standardOutput.length === 0) &&
               (!selectedHistoryResult.errorOutput || selectedHistoryResult.errorOutput.length === 0) && (
                <div className="text-slate-500 italic font-mono">[No output returned by script]</div>
              )}
            </div>

            {/* Modal Footer */}
            <div className="p-4 border-t border-[var(--border)] flex justify-end">
              <button
                type="button"
                onClick={() => setSelectedHistoryResult(null)}
                className="px-4 py-2 bg-indigo-600 hover:bg-indigo-500 text-white rounded-lg text-xs font-bold transition-all cursor-pointer"
              >
                Close
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}



