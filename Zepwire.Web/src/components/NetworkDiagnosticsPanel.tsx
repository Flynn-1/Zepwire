/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */

import React, { useState, useEffect, useRef, useMemo, useCallback } from 'react';
import {
  Globe,
  Network,
  Radio,
  Wifi,
  Terminal,
  RotateCw,
  Loader2,
  ChevronLeft,
  Search,
  Check,
  Copy,
  X,
  Play,
  Layers,
  ArrowUpDown,
  Filter,
  CheckCircle2,
  Trash2
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface NetworkAdapterItem {
  name?: string;
  description?: string;
  type?: string;
  status?: string;
  speedMbps?: number;
  macAddress?: string;
  ipv4?: string[];
  ipv6?: string[];
  gateways?: string[];
  dnsServers?: string[];
}

interface SocketItem {
  protocol?: string;
  local?: string;
  localPort?: number;
  remote?: string;
  remotePort?: number;
  state?: string;
  pid?: number;
  processName?: string;
}

interface NetworkDiagnosticsData {
  adapters?: NetworkAdapterItem[];
  sockets?: SocketItem[];
  totalSockets?: number;
  timestamp?: string;
  error?: string;
}

interface NetworkDiagnosticsPanelProps {
  deviceId: string;
  deviceOS: string;
  deviceName: string;
  deviceGroup?: string;
  onClose: () => void;
  onTabChange?: (tab: string) => void;
  onSearchChange?: (query: string) => void;
}

const AUTO_REFRESH_OPTIONS = [
  { value: 'off', label: 'Auto-Refresh: Off' },
  { value: '15', label: 'Every 15s' },
  { value: '30', label: 'Every 30s' },
  { value: '60', label: 'Every 60s' }
];

export default function NetworkDiagnosticsPanel({
  deviceId,
  deviceOS,
  deviceName,
  deviceGroup,
  onClose,
  onTabChange,
  onSearchChange
}: NetworkDiagnosticsPanelProps) {
  const [data, setData] = useState<NetworkDiagnosticsData | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  const [autoRefreshInterval, setAutoRefreshInterval] = useState('off');

  // Filters
  const [searchQuery, setSearchQuery] = useState('');
  const [stateFilter, setStateFilter] = useState<'ALL' | 'LISTENING' | 'ESTABLISHED' | 'OTHER'>('ALL');
  const [protocolFilter, setProtocolFilter] = useState<'ALL' | 'TCP' | 'UDP'>('ALL');

  // Action states
  const [flushingDns, setFlushingDns] = useState(false);

  // Ping & Traceroute Tool Modal
  const [showToolModal, setShowToolModal] = useState(false);
  const [toolTargetHost, setToolTargetHost] = useState('8.8.8.8');
  const [toolMode, setToolMode] = useState<'ping' | 'traceroute'>('ping');
  const [runningTool, setRunningTool] = useState(false);
  const [toolOutput, setToolOutput] = useState<string[]>([]);
  const [copiedOutput, setCopiedOutput] = useState(false);

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();
  const activeRequestId = useRef(0);

  const loadNetworkData = useCallback(async (isSilentRefresh: boolean = false) => {
    const currentReqId = ++activeRequestId.current;

    try {
      if (!isSilentRefresh) {
        setLoading(true);
        setError(null);
      }

      const res = await api.getNetworkDiagnostics(deviceId);

      if (currentReqId === activeRequestId.current) {
        if (res && (res.adapters || res.sockets)) {
          setData(res);
          setError(null);
        } else if (res && res.error) {
          setError({ message: res.error, type: 'generic' });
        } else {
          setData(null);
        }
      }
    } catch (err: any) {
      if (currentReqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to fetch network diagnostics.';
        if (msg.includes('504') || msg.includes('timed out')) {
          setError({ message: 'Request timed out waiting for network diagnostics. Ensure the Zepwire agent is running.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log in again.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You do not have permissions to view network diagnostics.', type: 'auth' });
        } else if (msg.toLowerCase().includes('not online') || msg.includes('404')) {
          setError({ message: 'Device is offline or not connected to the server.', type: 'offline' });
        } else {
          setError({ message: msg, type: 'generic' });
        }
      }
    } finally {
      if (currentReqId === activeRequestId.current && !isSilentRefresh) {
        setLoading(false);
      }
    }
  }, [deviceId]);

  useEffect(() => {
    loadNetworkData();
  }, [loadNetworkData]);

  // Auto-refresh
  useEffect(() => {
    if (autoRefreshInterval === 'off') return;
    const sec = parseInt(autoRefreshInterval, 10);
    if (isNaN(sec) || sec <= 0) return;

    const timer = setInterval(() => {
      loadNetworkData(true);
    }, sec * 1000);

    return () => clearInterval(timer);
  }, [autoRefreshInterval, loadNetworkData]);

  const handleFlushDns = async () => {
    setFlushingDns(true);
    try {
      const res = await api.flushDnsCache(deviceId);
      if (res.success) {
        addToast({ message: res.message || 'DNS resolver cache flushed successfully.', type: 'success' });
      } else {
        addToast({ message: res.message || 'Failed to flush DNS cache.', type: 'error' });
      }
    } catch (err: any) {
      addToast({ message: err.message || 'Failed to flush DNS cache.', type: 'error' });
    } finally {
      setFlushingDns(false);
    }
  };

  const handleExecuteTool = async () => {
    if (!toolTargetHost.trim()) {
      addToast({ message: 'Please enter a valid IP or target host name.', type: 'error' });
      return;
    }

    setRunningTool(true);
    setToolOutput([`Executing ${toolMode.toUpperCase()} to ${toolTargetHost}...`]);

    try {
      if (toolMode === 'ping') {
        const res = await api.runPing(deviceId, toolTargetHost.trim(), 4);
        setToolOutput(res.output && res.output.length > 0 ? res.output : ['Ping completed without output.']);
      } else {
        const res = await api.runTraceroute(deviceId, toolTargetHost.trim());
        setToolOutput(res.output && res.output.length > 0 ? res.output : ['Traceroute completed without output.']);
      }
    } catch (err: any) {
      setToolOutput([`Execution failed: ${err.message || 'Unknown error'}`]);
      addToast({ message: err.message || 'Diagnostic tool execution failed.', type: 'error' });
    } finally {
      setRunningTool(false);
    }
  };

  const handleCopyToolOutput = () => {
    if (toolOutput.length === 0) return;
    navigator.clipboard.writeText(toolOutput.join('\n'));
    setCopiedOutput(true);
    setTimeout(() => setCopiedOutput(false), 2000);
    addToast({ message: 'Diagnostic output copied to clipboard', type: 'info' });
  };

  // Filtered sockets
  const filteredSockets = useMemo(() => {
    if (!data?.sockets) return [];

    return data.sockets.filter((s) => {
      // Protocol filter
      if (protocolFilter !== 'ALL' && s.protocol?.toUpperCase() !== protocolFilter) return false;

      // State filter
      const st = s.state?.toUpperCase() || '';
      if (stateFilter === 'LISTENING' && st !== 'LISTENING' && st !== 'LISTEN') return false;
      if (stateFilter === 'ESTABLISHED' && st !== 'ESTABLISHED') return false;
      if (stateFilter === 'OTHER' && (st === 'LISTENING' || st === 'LISTEN' || st === 'ESTABLISHED')) return false;

      // Search Query
      if (searchQuery.trim()) {
        const q = searchQuery.toLowerCase();
        const procMatch = (s.processName || '').toLowerCase().includes(q);
        const pidMatch = (s.pid?.toString() || '').includes(q);
        const localMatch = (s.local || '').toLowerCase().includes(q);
        const remoteMatch = (s.remote || '').toLowerCase().includes(q);
        const stateMatch = st.toLowerCase().includes(q);
        return procMatch || pidMatch || localMatch || remoteMatch || stateMatch;
      }

      return true;
    });
  }, [data, protocolFilter, stateFilter, searchQuery]);

  const primaryAdapter = useMemo(() => {
    if (!data?.adapters || data.adapters.length === 0) return null;
    return data.adapters.find(a => a.status === 'Up' && a.ipv4 && a.ipv4.length > 0) || data.adapters[0];
  }, [data]);

  return (
    <div ref={panelRef} className="w-full space-y-6 font-sans">
      {/* Interactive Breadcrumb Trail Navigation */}
      <div className="flex items-center gap-2 text-xs font-semibold pb-1 select-none" style={{ color: 'var(--text-muted)' }}>
        <button
          onClick={() => {
            localStorage.removeItem('zepwire_target_group');
            if (onTabChange) onTabChange('groups');
            else onClose();
          }}
          className="hover:underline transition-colors cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
          title="Open Device Groups Tab"
        >
          Group
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <button
          onClick={() => {
            const grp = deviceGroup || 'Unassigned';
            localStorage.setItem('zepwire_target_group', grp);
            if (onTabChange) onTabChange('groups');
            else onClose();
          }}
          className="hover:underline transition-colors cursor-pointer text-sky-600 dark:text-sky-400 font-bold"
          title={`Open group view for: ${deviceGroup || 'Unassigned'}`}
        >
          {deviceGroup || 'Unassigned'}
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <button onClick={onClose} className="hover:underline transition-colors cursor-pointer font-bold" style={{ color: 'var(--text-primary)' }}>
          {deviceName || deviceId}
        </button>
        <span className="font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>\</span>
        <span className="text-blue-500 dark:text-blue-400 font-bold">Live Network</span>
      </div>

      {/* Page Header matching Services & TaskManager Panels */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <Network size={24} className="text-blue-500" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Live Network
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-blue-500/10 text-blue-500 border-blue-500/20">
                Ports &amp; Sockets
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName} • Network Telemetry
            </p>
          </div>
        </div>

        {/* Top Actions */}
        <div className="flex items-center gap-2 flex-wrap">
          <CustomSelect
            value={autoRefreshInterval}
            onChange={(val) => setAutoRefreshInterval(val)}
            options={AUTO_REFRESH_OPTIONS}
            className="w-40"
          />

          <button
            onClick={() => setShowToolModal(true)}
            className="px-3 py-1.5 bg-blue-500/10 hover:bg-blue-500/20 text-blue-500 border border-blue-500/30 rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors cursor-pointer"
          >
            <Terminal size={13} />
            <span>Ping / Traceroute</span>
          </button>

          <button
            onClick={handleFlushDns}
            disabled={flushingDns}
            className="px-3 py-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
            title="Flush DNS Resolver Cache"
          >
            <Trash2 size={13} className={flushingDns ? 'animate-spin' : ''} />
            <span>Flush DNS</span>
          </button>

          <button
            onClick={() => loadNetworkData()}
            disabled={loading}
            className="px-3 py-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
          >
            <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
            <span>Refresh</span>
          </button>
        </div>
      </div>

      {loading && !data ? (
        <div className="flex flex-col items-center justify-center py-20 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] gap-3 shadow-sm">
          <Loader2 size={32} className="animate-spin text-blue-500" />
          <span className="text-xs font-mono text-[var(--text-muted)]">Scanning active sockets, network interfaces, and route tables...</span>
        </div>
      ) : error ? (
        <div className="flex flex-col items-center justify-center py-16 px-4 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] text-center gap-3 shadow-sm">
          <Globe size={36} className="text-rose-500" />
          <div className="max-w-md">
            <h3 className="text-sm font-bold text-[var(--text-primary)]">Unable to fetch network diagnostics</h3>
            <p className="text-xs text-[var(--text-muted)] mt-1">{error.message}</p>
          </div>
          <button
            onClick={() => loadNetworkData()}
            className="mt-2 px-4 py-1.5 bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold hover:bg-[var(--border)] transition-colors"
          >
            Retry Network Scan
          </button>
        </div>
      ) : (
        <div className="space-y-6">
          {/* Primary Network Overview Cards */}
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
            <div className="p-4 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-sm space-y-1">
              <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                <Network size={13} className="text-blue-500" /> Primary IPv4 Address
              </div>
              <div className="text-base font-bold font-mono text-[var(--text-primary)]">
                {primaryAdapter?.ipv4?.[0] || '127.0.0.1'}
              </div>
              <div className="text-[10px] font-mono text-[var(--text-muted)] truncate">
                MAC: {primaryAdapter?.macAddress || 'N/A'}
              </div>
            </div>

            <div className="p-4 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-sm space-y-1">
              <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                <Globe size={13} className="text-cyan-500" /> Default Gateway
              </div>
              <div className="text-base font-bold font-mono text-[var(--text-primary)]">
                {primaryAdapter?.gateways?.[0] || '0.0.0.0'}
              </div>
              <div className="text-[10px] font-mono text-[var(--text-muted)] truncate">
                Interface: {primaryAdapter?.name || 'Primary'}
              </div>
            </div>

            <div className="p-4 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-sm space-y-1">
              <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                <Radio size={13} className="text-purple-500" /> DNS Servers
              </div>
              <div className="text-base font-bold font-mono text-[var(--text-primary)] truncate">
                {primaryAdapter?.dnsServers?.slice(0, 2).join(', ') || 'Auto (DHCP)'}
              </div>
              <div className="text-[10px] font-mono text-[var(--text-muted)]">
                {primaryAdapter?.dnsServers?.length || 0} DNS servers configured
              </div>
            </div>

            <div className="p-4 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-sm space-y-1">
              <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                <Layers size={13} className="text-emerald-500" /> Active Sockets / Ports
              </div>
              <div className="text-base font-bold font-mono text-[var(--text-primary)]">
                {data?.totalSockets || data?.sockets?.length || 0} Sockets
              </div>
              <div className="text-[10px] font-mono text-[var(--text-muted)]">
                {data?.sockets?.filter(s => s.state === 'LISTENING' || s.state === 'LISTEN').length || 0} Open Listening Ports
              </div>
            </div>
          </div>

          {/* Network Adapters Grid */}
          {data?.adapters && data.adapters.length > 0 && (
            <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm space-y-3">
              <div className="flex items-center justify-between border-b border-[var(--border)] pb-2.5">
                <h3 className="text-xs font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                  <Wifi size={14} className="text-blue-500" /> Physical &amp; Virtual Network Interfaces
                </h3>
                <span className="text-[10px] font-mono text-[var(--text-muted)]">{data.adapters.length} Interfaces</span>
              </div>

              <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
                {data.adapters.map((ad, idx) => (
                  <div key={idx} className="p-3 bg-[var(--input-bg)] rounded-lg border border-[var(--border)] space-y-2 text-xs">
                    <div className="flex items-start justify-between gap-2">
                      <div className="font-bold text-[var(--text-primary)] truncate">{ad.name}</div>
                      <span className={`px-2 py-0.5 rounded text-[9px] font-mono font-bold uppercase ${
                        ad.status === 'Up' ? 'bg-emerald-500/15 text-emerald-500 border border-emerald-500/30' : 'bg-slate-500/15 text-slate-400 border border-slate-500/30'
                      }`}>
                        {ad.status || 'Down'}
                      </span>
                    </div>

                    <div className="text-[10px] font-mono text-[var(--text-muted)] truncate">{ad.description}</div>

                    <div className="grid grid-cols-2 gap-1 pt-1.5 border-t border-[var(--border)] text-[10px] font-mono">
                      <div>
                        <span className="text-[var(--text-muted)]">Type:</span> {ad.type}
                      </div>
                      <div>
                        <span className="text-[var(--text-muted)]">Speed:</span> {ad.speedMbps ? `${ad.speedMbps} Mbps` : 'Auto'}
                      </div>
                      <div className="col-span-2 truncate">
                        <span className="text-[var(--text-muted)]">IPv4:</span> {ad.ipv4?.join(', ') || 'None'}
                      </div>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          )}

          {/* Active Sockets & Open Ports Table */}
          <div className="bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] shadow-sm overflow-hidden">
            {/* Table Controls */}
            <div className="p-4 border-b border-[var(--border)] flex flex-col md:flex-row md:items-center justify-between gap-3 bg-[var(--bg-hover)]">
              <div className="flex items-center gap-2">
                <div className="relative">
                  <Search size={14} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
                  <input
                    type="text"
                    placeholder="Filter by process, port, IP..."
                    value={searchQuery}
                    onChange={(e) => setSearchQuery(e.target.value)}
                    className="pl-9 pr-3 py-1.5 bg-[var(--input-bg)] border border-[var(--border)] rounded-lg text-xs text-[var(--text-primary)] placeholder-[var(--text-muted)] w-60 focus:outline-hidden focus:border-blue-500"
                  />
                  {searchQuery && (
                    <button
                      onClick={() => setSearchQuery('')}
                      className="absolute right-2.5 top-1/2 -translate-y-1/2 text-[var(--text-muted)] hover:text-[var(--text-primary)]"
                    >
                      <X size={12} />
                    </button>
                  )}
                </div>

                {/* State Filters */}
                <div className="flex items-center bg-[var(--input-bg)] border border-[var(--border)] rounded-lg p-0.5 text-xs">
                  <button
                    onClick={() => setStateFilter('ALL')}
                    className={`px-2.5 py-1 rounded text-[11px] font-bold transition-colors ${stateFilter === 'ALL' ? 'bg-blue-500 text-white' : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'}`}
                  >
                    All
                  </button>
                  <button
                    onClick={() => setStateFilter('LISTENING')}
                    className={`px-2.5 py-1 rounded text-[11px] font-bold transition-colors ${stateFilter === 'LISTENING' ? 'bg-blue-500 text-white' : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'}`}
                  >
                    Listening
                  </button>
                  <button
                    onClick={() => setStateFilter('ESTABLISHED')}
                    className={`px-2.5 py-1 rounded text-[11px] font-bold transition-colors ${stateFilter === 'ESTABLISHED' ? 'bg-blue-500 text-white' : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'}`}
                  >
                    Established
                  </button>
                </div>
              </div>

              {/* Protocol Filters & Count */}
              <div className="flex items-center gap-3">
                <div className="flex items-center gap-1">
                  <button
                    onClick={() => setProtocolFilter('ALL')}
                    className={`px-2 py-0.5 rounded text-[10px] font-mono font-bold ${protocolFilter === 'ALL' ? 'bg-[var(--border)] text-[var(--text-primary)]' : 'text-[var(--text-muted)]'}`}
                  >
                    ALL
                  </button>
                  <button
                    onClick={() => setProtocolFilter('TCP')}
                    className={`px-2 py-0.5 rounded text-[10px] font-mono font-bold ${protocolFilter === 'TCP' ? 'bg-[var(--border)] text-[var(--text-primary)]' : 'text-[var(--text-muted)]'}`}
                  >
                    TCP
                  </button>
                  <button
                    onClick={() => setProtocolFilter('UDP')}
                    className={`px-2 py-0.5 rounded text-[10px] font-mono font-bold ${protocolFilter === 'UDP' ? 'bg-[var(--border)] text-[var(--text-primary)]' : 'text-[var(--text-muted)]'}`}
                  >
                    UDP
                  </button>
                </div>

                <span className="text-xs font-mono text-[var(--text-muted)]">
                  Showing {filteredSockets.length} of {data?.sockets?.length || 0} sockets
                </span>
              </div>
            </div>

            {/* Table */}
            <div className="overflow-x-auto max-h-[500px]">
              <table className="w-full text-left text-xs border-collapse">
                <thead className="sticky top-0 bg-[var(--bg-surface)] border-b border-[var(--border)] font-mono text-[10px] text-[var(--text-muted)] uppercase tracking-wider z-10">
                  <tr>
                    <th className="py-2.5 px-4">Protocol</th>
                    <th className="py-2.5 px-4">Local Address:Port</th>
                    <th className="py-2.5 px-4">Remote Address:Port</th>
                    <th className="py-2.5 px-4">State</th>
                    <th className="py-2.5 px-4">PID</th>
                    <th className="py-2.5 px-4">Process Name</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[var(--border)] font-mono">
                  {filteredSockets.length > 0 ? (
                    filteredSockets.map((s, idx) => {
                      const isListening = s.state === 'LISTENING' || s.state === 'LISTEN';
                      const isEstablished = s.state === 'ESTABLISHED';
                      return (
                        <tr key={idx} className="hover:bg-[var(--bg-hover)] transition-colors">
                          <td className="py-2 px-4 font-bold text-[var(--text-primary)]">
                            <span className={`px-1.5 py-0.5 rounded text-[10px] ${
                              s.protocol === 'TCP' ? 'bg-cyan-500/10 text-cyan-500 border border-cyan-500/20' : 'bg-purple-500/10 text-purple-500 border border-purple-500/20'
                            }`}>
                              {s.protocol}
                            </span>
                          </td>
                          <td className="py-2 px-4 font-bold text-[var(--text-primary)]">{s.local}</td>
                          <td className="py-2 px-4 text-[var(--text-muted)]">{s.remote || '*:*'}</td>
                          <td className="py-2 px-4">
                            <span className={`px-2 py-0.5 rounded text-[10px] font-bold ${
                              isListening ? 'bg-emerald-500/15 text-emerald-500 border border-emerald-500/30' : isEstablished ? 'bg-blue-500/15 text-blue-500 border border-blue-500/30' : 'bg-slate-500/15 text-slate-400 border border-slate-500/30'
                            }`}>
                              {s.state}
                            </span>
                          </td>
                          <td className="py-2 px-4 text-[var(--text-muted)]">{s.pid || '-'}</td>
                          <td className="py-2 px-4 font-bold text-[var(--text-primary)] truncate max-w-[200px]">
                            {s.processName || 'System'}
                          </td>
                        </tr>
                      );
                    })
                  ) : (
                    <tr>
                      <td colSpan={6} className="py-8 text-center text-xs text-[var(--text-muted)] font-mono">
                        No active sockets match the selected filters.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {/* Ping & Traceroute Diagnostic Modal */}
      {showToolModal && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-xs p-4">
          <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl w-full max-w-2xl shadow-2xl overflow-hidden animate-in fade-in zoom-in-95 duration-150 flex flex-col max-h-[85vh]">
            {/* Header */}
            <div className="flex items-center justify-between px-5 py-3.5 border-b border-[var(--border)] bg-[var(--bg-hover)]">
              <div className="flex items-center gap-2">
                <Terminal size={16} className="text-blue-500" />
                <h3 className="text-sm font-bold text-[var(--text-primary)]">
                  Remote Network Tool (Ping &amp; Traceroute)
                </h3>
              </div>
              <button
                onClick={() => setShowToolModal(false)}
                className="text-[var(--text-muted)] hover:text-[var(--text-primary)] p-1 rounded-lg hover:bg-[var(--border)] transition-colors"
              >
                <X size={16} />
              </button>
            </div>

            {/* Controls */}
            <div className="p-4 border-b border-[var(--border)] bg-[var(--input-bg)] flex flex-wrap items-center gap-3">
              <div className="flex items-center bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg p-0.5 text-xs">
                <button
                  onClick={() => setToolMode('ping')}
                  className={`px-3 py-1 rounded text-xs font-bold transition-colors ${toolMode === 'ping' ? 'bg-blue-500 text-white' : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'}`}
                >
                  ICMP Ping
                </button>
                <button
                  onClick={() => setToolMode('traceroute')}
                  className={`px-3 py-1 rounded text-xs font-bold transition-colors ${toolMode === 'traceroute' ? 'bg-blue-500 text-white' : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'}`}
                >
                  Traceroute
                </button>
              </div>

              <div className="flex-1 min-w-[200px]">
                <input
                  type="text"
                  placeholder="Target IP or hostname (e.g. 8.8.8.8, google.com)"
                  value={toolTargetHost}
                  onChange={(e) => setToolTargetHost(e.target.value)}
                  onKeyDown={(e) => e.key === 'Enter' && !runningTool && handleExecuteTool()}
                  className="w-full px-3 py-1.5 bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg text-xs font-mono text-[var(--text-primary)] placeholder-[var(--text-muted)] focus:outline-hidden focus:border-blue-500"
                />
              </div>

              <button
                onClick={handleExecuteTool}
                disabled={runningTool || !toolTargetHost.trim()}
                className="px-4 py-1.5 bg-blue-500 hover:bg-blue-600 text-white rounded-lg text-xs font-bold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
              >
                {runningTool ? <Loader2 size={13} className="animate-spin" /> : <Play size={13} />}
                <span>{runningTool ? 'Executing...' : 'Run Test'}</span>
              </button>
            </div>

            {/* Output Console */}
            <div className="p-4 bg-slate-950 text-slate-200 font-mono text-xs overflow-y-auto flex-1 min-h-[220px] max-h-[360px] space-y-1">
              {toolOutput.length > 0 ? (
                toolOutput.map((line, idx) => (
                  <div key={idx} className="leading-relaxed whitespace-pre-wrap">{line}</div>
                ))
              ) : (
                <div className="text-slate-500 italic">Output will appear here after running a test...</div>
              )}
            </div>

            {/* Footer */}
            <div className="flex items-center justify-between px-5 py-3 border-t border-[var(--border)] bg-[var(--bg-hover)]">
              <button
                onClick={handleCopyToolOutput}
                disabled={toolOutput.length === 0}
                className="px-3 py-1.5 bg-[var(--bg-surface)] hover:bg-[var(--border)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
              >
                {copiedOutput ? <Check size={13} /> : <Copy size={13} />}
                <span>{copiedOutput ? 'Copied' : 'Copy Output'}</span>
              </button>

              <button
                onClick={() => setShowToolModal(false)}
                className="px-4 py-1.5 bg-[var(--border)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] rounded-lg text-xs font-bold transition-colors cursor-pointer"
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
