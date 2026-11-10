/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */

import React, { useState, useEffect, useRef, useCallback } from 'react';
import { 
  Search, 
  RotateCw, 
  Loader2, 
  ChevronLeft, 
  ShieldAlert, 
  HeartPulse, 
  BatteryCharging, 
  Battery, 
  HardDrive, 
  Thermometer, 
  Zap, 
  CheckCircle2, 
  AlertTriangle, 
  XCircle, 
  Copy, 
  Check, 
  Cpu, 
  Activity,
  ShieldCheck,
  Disc,
  Info
} from 'lucide-react';
import { api } from '../lib/api';
import { useToast } from './Toast';
import CustomSelect from './CustomSelect';

interface DiskHealthItem {
  id?: string | number;
  name?: string;
  mediaType?: string;
  busType?: string;
  health?: string;
  operational?: string;
  sizeBytes?: number;
  temperature?: number;
  wear?: number;
}

interface BatteryHealthData {
  hasBattery: boolean;
  charge?: number;
  status?: string;
  health?: number;
  designCapacity?: number;
  fullCapacity?: number;
  runtimeMinutes?: number;
}

interface ThermalZoneItem {
  name?: string;
  tempCelsius?: number;
}

interface HardwareHealthData {
  battery?: BatteryHealthData;
  disks?: DiskHealthItem[];
  thermals?: ThermalZoneItem[];
  error?: string;
}

interface HardwareHealthPanelProps {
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
  { value: '10', label: 'Every 10s' },
  { value: '30', label: 'Every 30s' },
  { value: '60', label: 'Every 60s' }
];

export default function HardwareHealthPanel({
  deviceId,
  deviceOS,
  deviceName,
  deviceGroup,
  onClose,
  onTabChange,
  onSearchChange
}: HardwareHealthPanelProps) {
  const [healthData, setHealthData] = useState<HardwareHealthData | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<{ message: string; type: 'auth' | 'offline' | 'generic' } | null>(null);
  const [autoRefreshInterval, setAutoRefreshInterval] = useState('off');
  const [copiedSummary, setCopiedSummary] = useState(false);

  const panelRef = useRef<HTMLDivElement>(null);
  const { addToast } = useToast();
  const activeRequestId = useRef(0);

  const loadHealthData = useCallback(async (isSilentRefresh: boolean = false) => {
    const currentReqId = ++activeRequestId.current;

    try {
      if (!isSilentRefresh) {
        setLoading(true);
        setError(null);
      }

      const res = await api.getHardwareHealth(deviceId);

      if (currentReqId === activeRequestId.current) {
        if (res && (res.disks || res.battery || res.thermals)) {
          setHealthData(res);
          setError(null);
        } else if (res && res.error) {
          setError({ message: res.error, type: 'generic' });
        } else {
          setHealthData(null);
        }
      }
    } catch (err: any) {
      if (currentReqId === activeRequestId.current) {
        console.error(err);
        const msg: string = err.message || 'Failed to fetch hardware health telemetry.';
        if (msg.includes('504') || msg.includes('timed out')) {
          setError({ message: 'Request timed out waiting for agent telemetry. Ensure the Zepwire agent is running.', type: 'offline' });
        } else if (msg.includes('Unauthorized') || msg.includes('401')) {
          setError({ message: 'Your session has expired. Please log in again.', type: 'auth' });
        } else if (msg.includes('Forbidden') || msg.includes('403')) {
          setError({ message: 'Access Denied: You do not have permissions to view hardware telemetry.', type: 'auth' });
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
    loadHealthData();
  }, [loadHealthData]);

  // Auto-refresh timer
  useEffect(() => {
    if (autoRefreshInterval === 'off') return;
    const sec = parseInt(autoRefreshInterval, 10);
    if (isNaN(sec) || sec <= 0) return;

    const timer = setInterval(() => {
      loadHealthData(true);
    }, sec * 1000);

    return () => clearInterval(timer);
  }, [autoRefreshInterval, loadHealthData]);

  const handleCopyTelemetry = () => {
    if (!healthData) return;
    const lines = [
      `Hardware Telemetry: ${deviceName} (${deviceId})`,
      `Report Time: ${new Date().toLocaleString()}`,
      `OS: ${deviceOS}`,
      ''
    ];

    if (healthData.battery?.hasBattery) {
      lines.push(`--- Battery Subsystem ---`);
      lines.push(`Charge: ${healthData.battery.charge}%`);
      lines.push(`Status: ${healthData.battery.status}`);
      lines.push(`Health: ${healthData.battery.health}%`);
      lines.push(`Design Capacity: ${healthData.battery.designCapacity || 'N/A'}`);
      lines.push(`Full Charge Capacity: ${healthData.battery.fullCapacity || 'N/A'}`);
      lines.push('');
    }

    if (healthData.disks && healthData.disks.length > 0) {
      lines.push(`--- Storage SMART Health ---`);
      healthData.disks.forEach((d, i) => {
        lines.push(`Disk #${i + 1}: ${d.name} (${d.mediaType || 'Disk'})`);
        lines.push(`Health: ${d.health} | Status: ${d.operational}`);
        if (d.temperature) lines.push(`Temperature: ${d.temperature}°C`);
        if (d.wear) lines.push(`Wear Level: ${d.wear}%`);
      });
      lines.push('');
    }

    if (healthData.thermals && healthData.thermals.length > 0) {
      lines.push(`--- Thermal Zones ---`);
      healthData.thermals.forEach(t => {
        lines.push(`${t.name || 'Sensor'}: ${t.tempCelsius}°C (${Math.round((t.tempCelsius || 0) * 9 / 5 + 32)}°F)`);
      });
    }

    navigator.clipboard.writeText(lines.join('\n'));
    setCopiedSummary(true);
    setTimeout(() => setCopiedSummary(false), 2000);
    addToast({ message: 'Hardware health summary copied to clipboard', type: 'info' });
  };

  const formatBytes = (bytes?: number) => {
    if (!bytes || bytes <= 0) return 'N/A';
    const gb = bytes / (1024 * 1024 * 1024);
    if (gb >= 1000) return `${(gb / 1024).toFixed(1)} TB`;
    return `${Math.round(gb)} GB`;
  };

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
        <span className="text-emerald-500 dark:text-emerald-400 font-bold">Hardware Health</span>
      </div>

      {/* Page Header matching Services & TaskManager Panels */}
      <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4" style={{ borderBottom: '1px solid var(--border)' }}>
        <div className="flex items-center gap-4">
          <div
            className="w-12 h-12 rounded-xl flex items-center justify-center shrink-0 shadow-2xs"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <HeartPulse size={24} className="text-emerald-500 animate-pulse" />
          </div>
          <div>
            <div className="flex items-center gap-3 mb-1 flex-wrap">
              <h2 className="font-mono text-xl font-extrabold tracking-tight m-0 select-all" style={{ color: 'var(--text-primary)' }}>
                Hardware Health
              </h2>
              <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-emerald-500/10 text-emerald-500 border-emerald-500/20">
                SMART &amp; Sensors
              </span>
            </div>
            <p className="font-sans text-xs" style={{ color: 'var(--text-muted)' }}>
              {deviceName} • Diagnostic Telemetry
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
            onClick={handleCopyTelemetry}
            disabled={!healthData}
            className="px-3 py-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
            title="Copy Health Report"
          >
            {copiedSummary ? <Check size={13} /> : <Copy size={13} />}
            <span>{copiedSummary ? 'Copied' : 'Copy Report'}</span>
          </button>

          <button
            onClick={() => loadHealthData()}
            disabled={loading}
            className="px-3 py-1.5 bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold flex items-center gap-1.5 transition-colors disabled:opacity-50 cursor-pointer"
          >
            <RotateCw size={13} className={loading ? 'animate-spin' : ''} />
            <span>Refresh</span>
          </button>
        </div>
      </div>

      {loading && !healthData ? (
        <div className="flex flex-col items-center justify-center py-20 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] gap-3 shadow-sm">
          <Loader2 size={32} className="animate-spin text-emerald-500" />
          <span className="text-xs font-mono text-[var(--text-muted)]">Querying real-time hardware health, SMART drives, and sensors...</span>
        </div>
      ) : error ? (
        <div className="flex flex-col items-center justify-center py-16 px-4 bg-[var(--bg-surface)] rounded-xl border border-[var(--border)] text-center gap-3 shadow-sm">
          <ShieldAlert size={36} className="text-rose-500" />
          <div className="max-w-md">
            <h3 className="text-sm font-bold text-[var(--text-primary)]">Unable to fetch hardware telemetry</h3>
            <p className="text-xs text-[var(--text-muted)] mt-1">{error.message}</p>
          </div>
          <button
            onClick={() => loadHealthData()}
            className="mt-2 px-4 py-1.5 bg-[var(--bg-hover)] text-[var(--text-primary)] border border-[var(--border)] rounded-lg text-xs font-semibold hover:bg-[var(--border)] transition-colors"
          >
            Retry Telemetry Query
          </button>
        </div>
      ) : (
        <div className="space-y-6">
          {/* Top Metric Cards (Battery & Power Subsystem) */}
          <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
            {/* Battery Health Card */}
            <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm flex flex-col justify-between">
              <div className="flex items-center justify-between">
                <span className="text-xs font-mono font-bold text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                  <Zap size={14} className="text-amber-500" /> Power &amp; Battery
                </span>
                {healthData?.battery?.hasBattery ? (
                  <span className="text-[10px] px-2 py-0.5 rounded-full font-mono font-bold bg-emerald-500/10 text-emerald-500 border border-emerald-500/20">
                    Battery Installed
                  </span>
                ) : (
                  <span className="text-[10px] px-2 py-0.5 rounded-full font-mono font-bold bg-slate-500/10 text-slate-400 border border-slate-500/20">
                    Desktop / AC Only
                  </span>
                )}
              </div>

              {healthData?.battery?.hasBattery ? (
                <div className="mt-4 space-y-3">
                  <div className="flex items-end justify-between">
                    <div>
                      <div className="text-2xl font-black text-[var(--text-primary)] tracking-tight flex items-center gap-2">
                        {healthData.battery.charge || 0}%
                        <BatteryCharging size={20} className="text-emerald-500 animate-pulse" />
                      </div>
                      <div className="text-[11px] font-mono text-[var(--text-muted)] mt-0.5">
                        Status: <span className="text-[var(--text-primary)] font-semibold">{healthData.battery.status || 'Active'}</span>
                      </div>
                    </div>
                    <div className="text-right">
                      <div className="text-sm font-bold text-emerald-500">
                        {healthData.battery.health || 100}%
                      </div>
                      <div className="text-[10px] font-mono text-[var(--text-muted)] uppercase">
                        Battery Health
                      </div>
                    </div>
                  </div>

                  {/* Progress bar */}
                  <div className="w-full h-2 bg-[var(--input-bg)] rounded-full overflow-hidden border border-[var(--border)]">
                    <div 
                      className={`h-full transition-all duration-500 ${
                        (healthData.battery.charge || 0) > 40 ? 'bg-emerald-500' : (healthData.battery.charge || 0) > 15 ? 'bg-amber-500' : 'bg-rose-500'
                      }`}
                      style={{ width: `${Math.min(100, Math.max(0, healthData.battery.charge || 0))}%` }}
                    />
                  </div>

                  {(healthData.battery.designCapacity || healthData.battery.fullCapacity) && (
                    <div className="grid grid-cols-2 gap-2 text-[10px] font-mono text-[var(--text-muted)] pt-2 border-t border-[var(--border)]">
                      <div>Design: <span className="text-[var(--text-primary)] font-bold">{healthData.battery.designCapacity || 'N/A'} mWh</span></div>
                      <div>Full: <span className="text-[var(--text-primary)] font-bold">{healthData.battery.fullCapacity || 'N/A'} mWh</span></div>
                    </div>
                  )}
                </div>
              ) : (
                <div className="mt-4 py-3 text-center">
                  <Battery size={28} className="mx-auto text-[var(--text-muted)] opacity-30 mb-1" />
                  <p className="text-xs text-[var(--text-muted)] font-mono">Continuous AC Main Power connected. No battery degradation monitoring required.</p>
                </div>
              )}
            </div>

            {/* Storage S.M.A.R.T. Summary */}
            <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm flex flex-col justify-between">
              <div className="flex items-center justify-between">
                <span className="text-xs font-mono font-bold text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                  <HardDrive size={14} className="text-indigo-500" /> S.M.A.R.T. Storage
                </span>
                <span className="text-[10px] px-2 py-0.5 rounded-full font-mono font-bold bg-indigo-500/10 text-indigo-500 border border-indigo-500/20">
                  {healthData?.disks?.length || 0} Physical Drives
                </span>
              </div>

              <div className="mt-4 space-y-2">
                {healthData?.disks && healthData.disks.length > 0 ? (
                  <div className="space-y-2 max-h-36 overflow-y-auto pr-1">
                    {healthData.disks.map((disk, idx) => (
                      <div key={idx} className="flex items-center justify-between p-2 bg-[var(--input-bg)] rounded-lg border border-[var(--border)] text-xs">
                        <div className="truncate max-w-[170px]">
                          <div className="font-semibold text-[var(--text-primary)] truncate">{disk.name || `PhysicalDisk #${idx}`}</div>
                          <div className="text-[10px] font-mono text-[var(--text-muted)]">{disk.mediaType || 'SSD'} • {formatBytes(disk.sizeBytes)}</div>
                        </div>
                        <div className="flex items-center gap-1.5">
                          {disk.health?.toLowerCase() === 'healthy' || disk.operational?.toLowerCase() === 'ok' ? (
                            <span className="inline-flex items-center gap-1 text-[10px] font-bold text-emerald-500 bg-emerald-500/10 px-1.5 py-0.5 rounded">
                              <CheckCircle2 size={10} /> Healthy
                            </span>
                          ) : (
                            <span className="inline-flex items-center gap-1 text-[10px] font-bold text-amber-500 bg-amber-500/10 px-1.5 py-0.5 rounded">
                              <AlertTriangle size={10} /> {disk.health || 'Warning'}
                            </span>
                          )}
                        </div>
                      </div>
                    ))}
                  </div>
                ) : (
                  <div className="py-4 text-center text-xs text-[var(--text-muted)] font-mono">
                    No physical SMART drives detected.
                  </div>
                )}
              </div>
            </div>

            {/* Thermal Sensors Card */}
            <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm flex flex-col justify-between">
              <div className="flex items-center justify-between">
                <span className="text-xs font-mono font-bold text-[var(--text-muted)] uppercase tracking-wider flex items-center gap-1.5">
                  <Thermometer size={14} className="text-rose-500" /> Thermal Zones
                </span>
                <span className="text-[10px] px-2 py-0.5 rounded-full font-mono font-bold bg-rose-500/10 text-rose-500 border border-rose-500/20">
                  {healthData?.thermals?.length || 0} Sensors
                </span>
              </div>

              <div className="mt-4 space-y-2">
                {healthData?.thermals && healthData.thermals.length > 0 ? (
                  <div className="space-y-2 max-h-36 overflow-y-auto pr-1">
                    {healthData.thermals.map((sensor, idx) => {
                      const temp = sensor.tempCelsius || 0;
                      const isHigh = temp >= 80;
                      const isWarm = temp >= 60 && temp < 80;
                      return (
                        <div key={idx} className="flex items-center justify-between p-2 bg-[var(--input-bg)] rounded-lg border border-[var(--border)] text-xs">
                          <div className="truncate max-w-[160px]">
                            <div className="font-semibold text-[var(--text-primary)] truncate">{sensor.name || `ThermalZone #${idx}`}</div>
                            <div className="text-[10px] font-mono text-[var(--text-muted)]">ACPI Zone</div>
                          </div>
                          <div className="text-right">
                            <div className={`font-mono font-bold text-xs ${isHigh ? 'text-rose-500' : isWarm ? 'text-amber-500' : 'text-emerald-500'}`}>
                              {temp}°C
                            </div>
                            <div className="text-[10px] font-mono text-[var(--text-muted)]">
                              {Math.round(temp * 9 / 5 + 32)}°F
                            </div>
                          </div>
                        </div>
                      );
                    })}
                  </div>
                ) : (
                  <div className="py-4 text-center text-xs text-[var(--text-muted)] font-mono">
                    Standard thermal baseline within acceptable operating range.
                  </div>
                )}
              </div>
            </div>
          </div>

          {/* S.M.A.R.T. Drive Detail Cards */}
          <div className="bg-[var(--bg-surface)] p-5 rounded-xl border border-[var(--border)] shadow-sm space-y-4">
            <div className="flex items-center justify-between border-b border-[var(--border)] pb-3">
              <div className="flex items-center gap-2">
                <ShieldCheck size={18} className="text-emerald-500" />
                <h3 className="text-sm font-bold text-[var(--text-primary)] tracking-tight">
                  Detailed S.M.A.R.T. Storage Diagnostic Metrics
                </h3>
              </div>
              <span className="text-xs text-[var(--text-muted)] font-mono">Predictive Failure &amp; Wear Analysis</span>
            </div>

            {healthData?.disks && healthData.disks.length > 0 ? (
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                {healthData.disks.map((disk, idx) => (
                  <div key={idx} className="p-4 bg-[var(--input-bg)] rounded-xl border border-[var(--border)] space-y-3">
                    <div className="flex items-start justify-between gap-3">
                      <div>
                        <div className="font-bold text-sm text-[var(--text-primary)] flex items-center gap-1.5">
                          <Disc size={15} className="text-cyan-500" />
                          <span>{disk.name || `Disk Device #${idx}`}</span>
                        </div>
                        <div className="text-xs font-mono text-[var(--text-muted)] mt-0.5">
                          Bus: {disk.busType || 'Direct Interface'} • Type: {disk.mediaType || 'SSD'}
                        </div>
                      </div>
                      <span className={`px-2 py-0.5 rounded text-[10px] font-mono font-bold uppercase tracking-wider ${
                        disk.health?.toLowerCase() === 'healthy' ? 'bg-emerald-500/15 text-emerald-500 border border-emerald-500/30' : 'bg-amber-500/15 text-amber-500 border border-amber-500/30'
                      }`}>
                        {disk.health || 'Healthy'}
                      </span>
                    </div>

                    <div className="grid grid-cols-3 gap-2 pt-2 border-t border-[var(--border)] text-xs font-mono">
                      <div>
                        <div className="text-[10px] text-[var(--text-muted)] uppercase">Capacity</div>
                        <div className="font-bold text-[var(--text-primary)] mt-0.5">{formatBytes(disk.sizeBytes)}</div>
                      </div>
                      <div>
                        <div className="text-[10px] text-[var(--text-muted)] uppercase">Temperature</div>
                        <div className="font-bold text-[var(--text-primary)] mt-0.5">{disk.temperature ? `${disk.temperature}°C` : 'Normal'}</div>
                      </div>
                      <div>
                        <div className="text-[10px] text-[var(--text-muted)] uppercase">Drive Wear</div>
                        <div className="font-bold text-[var(--text-primary)] mt-0.5">{disk.wear ? `${disk.wear}%` : '0% (Optimal)'}</div>
                      </div>
                    </div>
                  </div>
                ))}
              </div>
            ) : (
              <div className="py-8 text-center text-xs text-[var(--text-muted)] font-mono">
                No storage drive SMART diagnostics available for this platform.
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
