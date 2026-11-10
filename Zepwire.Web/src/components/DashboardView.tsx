/* eslint-disable @typescript-eslint/no-unused-vars */
/* eslint-disable react-hooks/immutability */

/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useEffect, useRef, useMemo } from 'react';
import {
  Plus,
  Download,
  TerminalSquare,
  RefreshCw,
  ChevronRight,
  Monitor,
  Cpu,
  HardDrive,
  ShieldCheck,
  ShieldAlert,
  ArrowUpRight,
  Search,
  Sparkles,
  Server,
  Zap,
  Radio,
} from 'lucide-react';
import { Asset, RecentActivity, AdminUser } from '../types';
import { getOnlineStatus } from '../lib/telemetry';
import { Button, Badge, Input, Card } from './ui';

interface DashboardViewProps {
  assets: Asset[];
  activities: RecentActivity[];
  serverStats: {
    devicesOnline: number;
    devicesOutdated: number;
    devicesTotal: number;
    activeUsers: number;
  } | null;
  onTabChange: (tab: string) => void;
  onSelectAssetAndTab: (assetId: string, tab: string) => void;
  currentUser?: AdminUser | null;
  activeOrgId?: string;
}

// ── Smooth Animated Count-up ─────────────────────────────────────────
function useCountUp(target: number, duration = 800) {
  const [value, setValue] = useState(0);
  const rafRef = useRef<number | null>(null);
  const startRef = useRef<number | null>(null);
  const prevTarget = useRef<number>(0);

  useEffect(() => {
    const from = prevTarget.current;
    prevTarget.current = target;
    if (from === target) return;

    const animate = (ts: number) => {
      if (!startRef.current) startRef.current = ts;
      const elapsed = ts - startRef.current;
      const progress = Math.min(elapsed / duration, 1);
      // ease-out-quart
      const eased = 1 - Math.pow(1 - progress, 4);
      setValue(Math.round(from + (target - from) * eased));
      if (progress < 1) {
        rafRef.current = requestAnimationFrame(animate);
      } else {
        startRef.current = null;
      }
    };
    if (rafRef.current) cancelAnimationFrame(rafRef.current);
    rafRef.current = requestAnimationFrame(animate);
    return () => {
      if (rafRef.current) cancelAnimationFrame(rafRef.current);
    };
  }, [target, duration]);

  return value;
}

// ── Live UTC / Local Clock Widget ────────────────────────────────────
function LiveMissionClock() {
  const [now, setNow] = useState(new Date());

  useEffect(() => {
    const t = setInterval(() => setNow(new Date()), 1000);
    return () => clearInterval(t);
  }, []);

  const time = now.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', second: '2-digit' });
  const date = now.toLocaleDateString([], { weekday: 'short', month: 'short', day: 'numeric' });

  return (
    <div className="flex items-center gap-2.5 px-3 py-1.5 rounded-lg border border-[var(--border)] bg-[var(--bg-surface)] shadow-xs select-none">
      <div className="flex flex-col text-right leading-tight">
        <span className="font-mono text-xs font-semibold tracking-wider text-[var(--text-primary)]">
          {time}
        </span>
        <span className="text-[10px] font-medium text-[var(--text-muted)]">
          {date}
        </span>
      </div>
      <div className="flex items-center gap-1 pl-1 border-l border-[var(--border)]">
        <Badge variant="success" size="sm" dot dotPulse>
          LIVE
        </Badge>
      </div>
    </div>
  );
}

// ── SVG Precision Donut Gauge ────────────────────────────────────────
interface GaugeSegment {
  label: string;
  value: number;
  color: string;
}

function PrecisionGauge({
  segments,
  total,
  size = 150,
  thickness = 16,
}: {
  segments: GaugeSegment[];
  total: number;
  size?: number;
  thickness?: number;
}) {
  const r = (size - thickness) / 2;
  const circumference = 2 * Math.PI * r;
  const validTotal = total > 0 ? total : 1;
  const [animated, setAnimated] = useState(false);

  useEffect(() => {
    const t = setTimeout(() => setAnimated(true), 60);
    return () => clearTimeout(t);
  }, []);

  let accumulated = 0;
  const cx = size / 2;
  const cy = size / 2;

  return (
    <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`} className="rotate-[-90deg]">
      {/* Background track */}
      <circle
        cx={cx}
        cy={cy}
        r={r}
        fill="none"
        stroke="var(--border)"
        strokeWidth={thickness}
        opacity={0.35}
      />
      {segments.map((seg, i) => {
        const strokeLength = (seg.value / validTotal) * circumference;
        const gap = circumference - strokeLength;
        const offset = accumulated;
        accumulated += strokeLength;

        return (
          <circle
            key={i}
            cx={cx}
            cy={cy}
            r={r}
            fill="none"
            stroke={seg.color}
            strokeWidth={thickness}
            strokeDasharray={`${animated ? strokeLength : 0} ${gap + (animated ? 0 : strokeLength)}`}
            strokeDashoffset={-offset}
            strokeLinecap="butt"
            style={{
              transition: 'stroke-dasharray 1.1s cubic-bezier(0.16, 1, 0.3, 1)',
            }}
          />
        );
      })}
    </svg>
  );
}

// ── Metric Hero Tile ──────────────────────────────────────────────────
interface MetricHeroTileProps {
  label: string;
  value: number;
  subtext: string;
  badge?: string;
  badgeType?: 'success' | 'warning' | 'info' | 'neutral';
  accentColor: string;
  icon: React.ElementType;
  onClick?: () => void;
}

function MetricHeroTile({
  label,
  value,
  subtext,
  badge,
  badgeType = 'neutral',
  accentColor,
  icon: Icon,
  onClick,
}: MetricHeroTileProps) {
  const animatedVal = useCountUp(value);

  return (
    <Card
      hoverable={Boolean(onClick)}
      onClick={onClick}
      className="p-5 flex flex-col justify-between"
    >
      <div className="flex items-start justify-between">
        <div className="flex items-center gap-2">
          <div
            className="flex h-8 w-8 items-center justify-center rounded-lg border border-[var(--border)] transition-transform duration-200 group-hover:scale-105"
            style={{ backgroundColor: `${accentColor}12`, color: accentColor }}
          >
            <Icon size={16} />
          </div>
          <span className="text-xs font-semibold tracking-wide uppercase text-[var(--text-muted)]">
            {label}
          </span>
        </div>
        {badge && (
          <Badge variant={badgeType} size="sm" pill>
            {badge}
          </Badge>
        )}
      </div>

      <div className="mt-4 flex items-baseline justify-between">
        <div>
          <span className="font-mono text-3xl font-extrabold tracking-tight text-[var(--text-primary)]">
            {animatedVal.toLocaleString()}
          </span>
          <p className="mt-1 text-xs text-[var(--text-muted)] font-medium">
            {subtext}
          </p>
        </div>

        {onClick && (
          <div className="flex h-7 w-7 items-center justify-center rounded-md border border-[var(--border)] text-[var(--text-muted)] opacity-0 transition-all duration-200 group-hover:opacity-100 group-hover:text-[var(--text-primary)]">
            <ArrowUpRight size={14} />
          </div>
        )}
      </div>
    </Card>
  );
}

// ── Activity Variant Map ─────────────────────────────────────────────
const activityVariantMap: Record<
  string,
  { label: string; variant: 'info' | 'warning' | 'success' | 'accent' | 'danger' }
> = {
  assignment: { label: 'Assigned', variant: 'info' },
  maintenance: { label: 'Audit', variant: 'warning' },
  addition: { label: 'Enrolled', variant: 'success' },
  return: { label: 'Returned', variant: 'accent' },
  error: { label: 'Security', variant: 'danger' },
};

// ── Main Designer-Grade Dashboard ────────────────────────────────────
export default function DashboardView({
  assets,
  activities,
  serverStats,
  onTabChange,
  onSelectAssetAndTab,
  currentUser,
  activeOrgId,
}: DashboardViewProps) {
  const [deviceSearchQuery, setDeviceSearchQuery] = useState('');
  const [fleetFilter, setFleetFilter] = useState<'all' | 'attention' | 'online' | 'offline'>('all');

  // Filter activities strictly to current organization and relevant context
  const filteredActivities = useMemo(() => {
    if (!activities || !Array.isArray(activities)) return [];
    if (!currentUser) return activities.slice(0, 15);

    return activities
      .filter((a) => {
        if (activeOrgId && a.organizationID && a.organizationID !== activeOrgId) {
          return false;
        }
        return true;
      })
      .slice(0, 15);
  }, [activities, currentUser, activeOrgId]);

  // Telemetry computations
  const totalCount = assets.length;
  const onlineCount = useMemo(
    () => assets.filter((a) => getOnlineStatus(a.lastSeen) === 'Online').length,
    [assets]
  );
  const offlineCount = totalCount - onlineCount;
  const assignedCount = useMemo(() => assets.filter((a) => a.status === 'Assigned').length, [assets]);
  const availableCount = useMemo(() => assets.filter((a) => a.status === 'Available').length, [assets]);
  const maintenanceCount = useMemo(() => assets.filter((a) => a.status === 'Maintenance').length, [assets]);
  const retiredCount = useMemo(() => assets.filter((a) => a.status === 'Retired').length, [assets]);

  // Devices needing attention (CPU > 80%, Memory > 85%, or Status == 'Maintenance')
  const attentionDevices = useMemo(() => {
    return assets.filter((a) => {
      const cpuHigh = (a.cpuUtilization ?? 0) >= 80;
      const memUsed = a.usedMemory ?? 0;
      const memTotal = parseFloat(a.ram?.replace(/[^0-9.]/g, '') || '0');
      const memHigh = memTotal > 0 && memUsed / memTotal >= 0.85;
      const isMaint = a.status === 'Maintenance';
      return cpuHigh || memHigh || isMaint;
    });
  }, [assets]);

  // Quick fleet devices list
  const displayDevices = useMemo(() => {
    let list = assets;
    if (fleetFilter === 'attention') {
      list = attentionDevices;
    } else if (fleetFilter === 'online') {
      list = assets.filter((a) => getOnlineStatus(a.lastSeen) === 'Online');
    } else if (fleetFilter === 'offline') {
      list = assets.filter((a) => getOnlineStatus(a.lastSeen) !== 'Online');
    }

    if (deviceSearchQuery.trim()) {
      const q = deviceSearchQuery.toLowerCase();
      list = list.filter(
        (a) =>
          a.hostname?.toLowerCase().includes(q) ||
          a.brandModel?.toLowerCase().includes(q) ||
          a.serial?.toLowerCase().includes(q) ||
          a.assignedTo?.toLowerCase().includes(q) ||
          a.id?.toLowerCase().includes(q)
      );
    }

    return list.slice(0, 8);
  }, [assets, fleetFilter, attentionDevices, deviceSearchQuery]);

  // Category distribution
  const categoryCounts = useMemo(() => {
    const acc: Record<string, number> = {};
    assets.forEach((a) => {
      const cat = a.category ?? 'Other';
      acc[cat] = (acc[cat] ?? 0) + 1;
    });
    return Object.entries(acc)
      .map(([name, count]) => ({ name, count }))
      .sort((a, b) => b.count - a.count);
  }, [assets]);

  // Operating system breakdown
  const osBreakdown = useMemo(() => {
    let win = 0;
    let mac = 0;
    let lin = 0;
    let other = 0;
    assets.forEach((a) => {
      const osStr = (a.os || a.brandModel || '').toLowerCase();
      if (osStr.includes('windows') || osStr.includes('win')) win++;
      else if (osStr.includes('mac') || osStr.includes('darwin') || osStr.includes('apple')) mac++;
      else if (osStr.includes('linux') || osStr.includes('ubuntu') || osStr.includes('debian')) lin++;
      else other++;
    });
    return [
      { label: 'Windows', count: win, color: '#0ea5e9' },
      { label: 'macOS', count: mac, color: '#a855f7' },
      { label: 'Linux', count: lin, color: '#f59e0b' },
      ...(other > 0 ? [{ label: 'Other', count: other, color: '#94a3b8' }] : []),
    ];
  }, [assets]);

  // Report export handler
  const handleGenerateReport = () => {
    const lines = [
      `ZEPWIRE ADVANCED RMM — FLEET MISSION REPORT`,
      `Generated: ${new Date().toISOString()}`,
      `Auditor: ${currentUser?.email || 'Administrator'}`,
      `────────────────────────────────────────────────────────`,
      `FLEET EXECUTIVE TELEMETRY:`,
      `  Total Devices Registered : ${totalCount}`,
      `  Online Endpoints Now     : ${onlineCount} (${totalCount ? Math.round((onlineCount / totalCount) * 100) : 0}%)`,
      `  Offline / Standby        : ${offlineCount}`,
      `  Attention Required       : ${attentionDevices.length}`,
      `  Active Subscriptions     : ${assignedCount}`,
      `  Inventory Pool Available : ${availableCount}`,
      `  In Service / Maintenance : ${maintenanceCount}`,
      ``,
      `HARDWARE CATEGORY PROFILE:`,
      ...categoryCounts.map((c) => `  - ${c.name.padEnd(20)}: ${c.count} units`),
      ``,
      `OPERATING SYSTEM BREAKDOWN:`,
      ...osBreakdown.map((o) => `  - ${o.label.padEnd(20)}: ${o.count} endpoints`),
      ``,
      `ATTENTION REQUIRED ENDPOINTS (${attentionDevices.length}):`,
      ...attentionDevices.map(
        (d) =>
          `  [${d.id}] ${d.hostname || d.brandModel} | CPU: ${d.cpuUtilization ?? 0}% | RAM: ${d.usedMemory ?? 0}GB | Status: ${d.status}`
      ),
    ];
    const blob = new Blob([lines.join('\n')], { type: 'text/plain;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `zepwire-rmm-fleet-report-${new Date().toISOString().split('T')[0]}.txt`;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
  };

  const donutSegments: GaugeSegment[] = [
    { label: 'Assigned', value: assignedCount, color: '#3b82f6' },
    { label: 'Available', value: availableCount, color: '#10b981' },
    { label: 'Maintenance', value: maintenanceCount, color: '#f59e0b' },
    { label: 'Retired', value: retiredCount, color: '#94a3b8' },
  ].filter((s) => s.value > 0);

  const onlinePercentage = totalCount > 0 ? Math.round((onlineCount / totalCount) * 100) : 0;

  return (
    <div className="w-full space-y-6 pb-12">
      {/* ── Top Executive Action Bar ─────────────────────────────── */}
      <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between border-b border-[var(--border)] pb-5">
        <div>
          <div className="flex items-center gap-2">
            <span className="font-mono text-[11px] font-bold uppercase tracking-wider text-[var(--text-muted)]">
              Operations Center
            </span>
            <span className="text-[var(--text-muted)]">/</span>
            <span className="font-mono text-[11px] font-semibold text-[var(--text-primary)]">
              Real-Time Fleet Telemetry
            </span>
          </div>
          <h1 className="mt-1 text-2xl font-extrabold tracking-tight text-[var(--text-primary)]">
            Command Dashboard
          </h1>
          <p className="mt-0.5 text-xs text-[var(--text-muted)]">
            Live telemetry, fleet health score, hardware distribution, and operational audit trail.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2.5">
          <LiveMissionClock />

          <Button
            id="dashboard-btn-report"
            variant="secondary"
            size="md"
            icon={Download}
            onClick={handleGenerateReport}
          >
            Export Report
          </Button>

          <Button
            id="dashboard-btn-add-asset"
            variant="primary"
            size="md"
            icon={Plus}
            onClick={() => onTabChange('deploy')}
          >
            Enroll Endpoint
          </Button>
        </div>
      </div>

      {/* ── 4 Hero Metric Tiles ──────────────────────────────────── */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <MetricHeroTile
          label="Total Fleet"
          value={totalCount}
          subtext={`${categoryCounts[0]?.name || 'Endpoints'} dominant category`}
          badge="Global Assets"
          badgeType="neutral"
          accentColor="#3b82f6"
          icon={Server}
          onClick={() => onTabChange('inventory')}
        />

        <MetricHeroTile
          label="Endpoints Online"
          value={onlineCount}
          subtext={`${onlinePercentage}% fleet availability`}
          badge={`${onlinePercentage}% Health`}
          badgeType="success"
          accentColor="#10b981"
          icon={Radio}
          onClick={() => setFleetFilter('online')}
        />

        <MetricHeroTile
          label="Needs Attention"
          value={attentionDevices.length}
          subtext={attentionDevices.length > 0 ? 'High load or maintenance' : 'All systems operating nominal'}
          badge={attentionDevices.length > 0 ? 'Action Req.' : 'Nominal'}
          badgeType={attentionDevices.length > 0 ? 'warning' : 'success'}
          accentColor={attentionDevices.length > 0 ? '#f59e0b' : '#10b981'}
          icon={attentionDevices.length > 0 ? ShieldAlert : ShieldCheck}
          onClick={() => setFleetFilter('attention')}
        />

        <MetricHeroTile
          label="Active Users & Sessions"
          value={serverStats?.activeUsers || assignedCount}
          subtext={`${availableCount} hardware units available in depot`}
          badge="In Deployment"
          badgeType="info"
          accentColor="#8b5cf6"
          icon={Zap}
          onClick={() => onTabChange('user-management')}
        />
      </div>

      {/* ── Main Operations Grid ─────────────────────────────────── */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
        {/* Left Column: Live Fleet Health & Hardware Distribution (8 Cols) */}
        <div className="lg:col-span-8 space-y-5">
          {/* Hardware Allocation & Status Bar */}
          <Card className="p-5">
            <div className="flex items-center justify-between pb-4 border-b border-[var(--border)]">
              <div>
                <h2 className="text-sm font-bold text-[var(--text-primary)]">
                  Hardware Status & Allocation
                </h2>
                <p className="text-[11px] text-[var(--text-muted)]">
                  Active lifecycle state across assigned, available, and serviced units
                </p>
              </div>
              <Button
                variant="ghost"
                size="sm"
                icon={ChevronRight}
                iconPosition="right"
                onClick={() => onTabChange('inventory')}
                className="text-xs font-semibold text-[var(--accent)] hover:opacity-80"
              >
                Inventory Matrix
              </Button>
            </div>

            <div className="mt-5 grid grid-cols-1 sm:grid-cols-12 gap-6 items-center">
              {/* Circular Gauge */}
              <div className="sm:col-span-5 flex flex-col items-center justify-center">
                <div className="relative flex items-center justify-center">
                  <PrecisionGauge segments={donutSegments} total={totalCount} size={150} thickness={18} />
                  <div className="absolute inset-0 flex flex-col items-center justify-center pointer-events-none">
                    <span className="font-mono text-2xl font-extrabold text-[var(--text-primary)]">
                      {totalCount}
                    </span>
                    <span className="text-[10px] font-bold uppercase tracking-wider text-[var(--text-muted)]">
                      TOTAL
                    </span>
                  </div>
                </div>

                <div className="mt-3 flex items-center gap-1.5 text-xs text-[var(--text-muted)] font-mono">
                  <span className="h-1.5 w-1.5 rounded-full bg-emerald-500" />
                  <span>{onlinePercentage}% Connected</span>
                </div>
              </div>

              {/* Progress Breakdown */}
              <div className="sm:col-span-7 space-y-3.5">
                {[
                  { label: 'Assigned Endpoints', value: assignedCount, color: '#3b82f6', desc: 'In production deployment' },
                  { label: 'Depot Pool (Available)', value: availableCount, color: '#10b981', desc: 'Ready for quick issue' },
                  { label: 'In Maintenance / RMA', value: maintenanceCount, color: '#f59e0b', desc: 'Diagnostics in progress' },
                  { label: 'Decommissioned / Retired', value: retiredCount, color: '#94a3b8', desc: 'Archived records' },
                ].map(({ label, value, color, desc }) => {
                  const pct = totalCount > 0 ? Math.round((value / totalCount) * 100) : 0;
                  return (
                    <div key={label} className="space-y-1">
                      <div className="flex items-center justify-between text-xs">
                        <div className="flex items-center gap-2">
                          <span className="h-2 w-2 rounded-full" style={{ backgroundColor: color }} />
                          <span className="font-medium text-[var(--text-primary)]">{label}</span>
                        </div>
                        <div className="flex items-center gap-2 font-mono">
                          <span className="font-bold text-[var(--text-primary)]">{value}</span>
                          <span className="text-[10px] text-[var(--text-muted)]">({pct}%)</span>
                        </div>
                      </div>
                      <div className="h-1.5 w-full rounded-full bg-[var(--border)] overflow-hidden">
                        <div
                          className="h-full rounded-full transition-all duration-700"
                          style={{ width: `${pct}%`, backgroundColor: color }}
                        />
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>
          </Card>

          {/* Quick Fleet Endpoints Filterable Table */}
          <Card className="p-5">
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3 pb-4 border-b border-[var(--border)]">
              <div>
                <h2 className="text-sm font-bold text-[var(--text-primary)]">
                  Live Fleet Endpoints
                </h2>
                <p className="text-[11px] text-[var(--text-muted)]">
                  Instant telemetry, resource consumption, and direct device access
                </p>
              </div>

              {/* Filter Tabs */}
              <div className="flex items-center gap-1 rounded-lg border border-[var(--border)] bg-[var(--bg-app)] p-0.5 text-xs font-semibold">
                <button
                  onClick={() => setFleetFilter('all')}
                  className={`px-2.5 py-1 rounded-md transition-all cursor-pointer ${
                    fleetFilter === 'all'
                      ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-xs'
                      : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                  }`}
                  type="button"
                >
                  All ({totalCount})
                </button>
                <button
                  onClick={() => setFleetFilter('attention')}
                  className={`flex items-center gap-1.5 px-2.5 py-1 rounded-md transition-all cursor-pointer ${
                    fleetFilter === 'attention'
                      ? 'bg-[var(--bg-surface)] text-amber-600 dark:text-amber-400 shadow-xs'
                      : 'text-[var(--text-muted)] hover:text-amber-600 dark:hover:text-amber-400'
                  }`}
                  type="button"
                >
                  <span>Attention</span>
                  {attentionDevices.length > 0 && (
                    <Badge variant="warning" size="sm" pill>
                      {attentionDevices.length}
                    </Badge>
                  )}
                </button>
                <button
                  onClick={() => setFleetFilter('online')}
                  className={`px-2.5 py-1 rounded-md transition-all cursor-pointer ${
                    fleetFilter === 'online'
                      ? 'bg-[var(--bg-surface)] text-emerald-600 dark:text-emerald-400 shadow-xs'
                      : 'text-[var(--text-muted)] hover:text-emerald-600 dark:hover:text-emerald-400'
                  }`}
                  type="button"
                >
                  Online ({onlineCount})
                </button>
                <button
                  onClick={() => setFleetFilter('offline')}
                  className={`px-2.5 py-1 rounded-md transition-all cursor-pointer ${
                    fleetFilter === 'offline'
                      ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-xs'
                      : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                  }`}
                  type="button"
                >
                  Offline ({offlineCount})
                </button>
              </div>
            </div>

            {/* Quick Search */}
            <div className="mt-3">
              <Input
                leftIcon={Search}
                placeholder="Quick filter endpoints by hostname, serial, model, or assignee..."
                value={deviceSearchQuery}
                onChange={(e) => setDeviceSearchQuery(e.target.value)}
                onClear={() => setDeviceSearchQuery('')}
              />
            </div>

            {/* Endpoints List */}
            <div className="mt-3 divide-y divide-[var(--border)]">
              {displayDevices.length === 0 ? (
                <div className="py-8 text-center text-xs text-[var(--text-muted)]">
                  No endpoints matched current filter criteria.
                </div>
              ) : (
                displayDevices.map((device) => {
                  const isOnline = getOnlineStatus(device.lastSeen) === 'Online';
                  const cpu = device.cpuUtilization ?? 0;
                  const isHighCpu = cpu >= 80;

                  return (
                    <div
                      key={device.id}
                      onClick={() => onSelectAssetAndTab(device.id, 'hardware')}
                      className="group flex items-center justify-between py-2.5 px-1 hover:bg-[var(--surface-hover)] rounded-lg transition-colors cursor-pointer"
                    >
                      <div className="flex items-center gap-3 min-w-0">
                        <div
                          className="flex h-8 w-8 items-center justify-center rounded-lg border border-[var(--border)] shrink-0"
                          style={{
                            backgroundColor: isOnline ? 'rgba(16,185,129,0.08)' : 'rgba(148,163,184,0.08)',
                            color: isOnline ? '#10b981' : '#94a3b8',
                          }}
                        >
                          <Monitor size={15} />
                        </div>
                        <div className="min-w-0">
                          <div className="flex items-center gap-2">
                            <span className="font-semibold text-xs text-[var(--text-primary)] truncate group-hover:text-[var(--accent)] transition-colors">
                              {device.hostname || device.brandModel}
                            </span>
                            <span
                              className={`h-1.5 w-1.5 rounded-full ${
                                isOnline ? 'bg-emerald-500' : 'bg-zinc-400'
                              }`}
                            />
                          </div>
                          <p className="text-[10px] text-[var(--text-muted)] font-mono truncate">
                            {device.serial || device.id} • {device.assignedTo || 'Unassigned'}
                          </p>
                        </div>
                      </div>

                      <div className="flex items-center gap-4 shrink-0">
                        {/* Telemetry pill */}
                        <div className="hidden sm:flex items-center gap-3 font-mono text-[11px]">
                          <div className="flex items-center gap-1">
                            <Cpu size={12} className={isHighCpu ? 'text-amber-500' : 'text-[var(--text-muted)]'} />
                            <span className={isHighCpu ? 'font-bold text-amber-500' : 'text-[var(--text-muted)]'}>
                              {cpu}%
                            </span>
                          </div>
                          {device.usedMemory !== undefined && (
                            <div className="flex items-center gap-1 text-[var(--text-muted)]">
                              <HardDrive size={12} />
                              <span>{device.usedMemory} GB</span>
                            </div>
                          )}
                        </div>

                        <Badge
                          variant={
                            device.status === 'Assigned'
                              ? 'info'
                              : device.status === 'Available'
                              ? 'success'
                              : device.status === 'Maintenance'
                              ? 'warning'
                              : 'neutral'
                          }
                          size="sm"
                        >
                          {device.status}
                        </Badge>

                        <ChevronRight size={14} className="text-[var(--text-muted)] group-hover:text-[var(--text-primary)] group-hover:translate-x-0.5 transition-all" />
                      </div>
                    </div>
                  );
                })
              )}
            </div>

            <div className="mt-3 pt-3 border-t border-[var(--border)] flex items-center justify-between">
              <span className="text-[11px] text-[var(--text-muted)] font-mono">
                Showing {displayDevices.length} of {totalCount} endpoints
              </span>
              <Button
                variant="ghost"
                size="sm"
                icon={ChevronRight}
                iconPosition="right"
                onClick={() => onTabChange('inventory')}
                className="text-xs font-semibold text-[var(--accent)] hover:opacity-80"
              >
                Full Fleet Directory
              </Button>
            </div>
          </Card>
        </div>

        {/* Right Column: Platform OS Distribution, Activity Stream & Quick Commands (4 Cols) */}
        <div className="lg:col-span-4 space-y-5">
          {/* OS & Ecosystem Breakdown */}
          <Card className="p-5">
            <h2 className="text-sm font-bold text-[var(--text-primary)]">
              Ecosystem Platform Profile
            </h2>
            <p className="text-[11px] text-[var(--text-muted)]">
              Client operating system architecture across active fleet
            </p>

            <div className="mt-4 space-y-3">
              {osBreakdown.map((item) => {
                const pct = totalCount > 0 ? Math.round((item.count / totalCount) * 100) : 0;
                return (
                  <div key={item.label} className="space-y-1">
                    <div className="flex items-center justify-between text-xs">
                      <span className="font-medium text-[var(--text-primary)]">{item.label}</span>
                      <span className="font-mono text-xs font-bold text-[var(--text-primary)]">
                        {item.count} <span className="text-[10px] font-normal text-[var(--text-muted)]">({pct}%)</span>
                      </span>
                    </div>
                    <div className="h-1.5 w-full rounded-full bg-[var(--border)] overflow-hidden">
                      <div
                        className="h-full rounded-full"
                        style={{ width: `${pct}%`, backgroundColor: item.color }}
                      />
                    </div>
                  </div>
                );
              })}
            </div>
          </Card>

          {/* Quick RMM Command Hub */}
          <Card className="p-5">
            <div className="flex items-center justify-between mb-3">
              <h2 className="text-sm font-bold text-[var(--text-primary)]">
                Mission Command Hub
              </h2>
              <Sparkles size={14} className="text-[var(--accent)]" />
            </div>

            <div className="grid grid-cols-2 gap-2">
              {[
                { id: 'dashboard-quick-scripts', label: 'Run Scripts', icon: TerminalSquare, tab: 'scripts', color: '#6366f1' },
                { id: 'dashboard-quick-deploy', label: 'Agent Deploy', icon: RefreshCw, tab: 'deploy', color: '#3b82f6' },
                { id: 'dashboard-quick-downloads', label: 'Installers', icon: Download, tab: 'downloads', color: '#10b981' },
                { id: 'dashboard-quick-inventory', label: 'Fleet Inventory', icon: Monitor, tab: 'inventory', color: '#f59e0b' },
              ].map(({ id, label, icon: Icon, tab, color }) => (
                <button
                  key={tab}
                  id={id}
                  onClick={() => onTabChange(tab)}
                  className="flex flex-col items-start gap-1.5 p-3 rounded-lg border border-[var(--border)] bg-[var(--bg-app)] hover:border-[var(--accent-border)] hover:bg-[var(--surface-hover)] transition-all text-left cursor-pointer"
                  type="button"
                >
                  <div
                    className="flex h-7 w-7 items-center justify-center rounded-md"
                    style={{ backgroundColor: `${color}15`, color }}
                  >
                    <Icon size={14} />
                  </div>
                  <span className="text-xs font-semibold text-[var(--text-primary)]">{label}</span>
                </button>
              ))}
            </div>
          </Card>

          {/* Live Activity Audit Trail */}
          <Card className="p-5">
            <div className="flex items-center justify-between pb-3 border-b border-[var(--border)]">
              <div>
                <h2 className="text-sm font-bold text-[var(--text-primary)]">
                  Operational Audit Feed
                </h2>
                <p className="text-[11px] text-[var(--text-muted)]">
                  Live administrative actions & telemetry events
                </p>
              </div>
              <Button
                variant="ghost"
                size="sm"
                onClick={() => onTabChange('audit-logs')}
                className="text-[11px] font-bold text-[var(--accent)] hover:opacity-80 uppercase tracking-wider font-mono p-0 h-auto"
              >
                Log Archive
              </Button>
            </div>

            <div className="mt-3 space-y-2.5 max-h-[360px] overflow-y-auto pr-1">
              {filteredActivities.length === 0 ? (
                <div className="py-8 text-center text-xs text-[var(--text-muted)]">
                  No recent audit events logged.
                </div>
              ) : (
                filteredActivities.map((act) => {
                  const pill = activityVariantMap[act.type] || activityVariantMap['assignment'];

                  return (
                    <div
                      key={act.id}
                      className="p-2.5 rounded-lg border border-[var(--border)] bg-[var(--bg-app)] text-xs space-y-1 transition-colors hover:border-[var(--accent-border)]"
                    >
                      <div className="flex items-center justify-between">
                        <Badge variant={pill.variant} size="sm">
                          {pill.label}
                        </Badge>
                        <span className="font-mono text-[10px] text-[var(--text-muted)]">
                          {act.timeAgo || 'Just now'}
                        </span>
                      </div>
                      <p className="text-[11px] text-[var(--text-primary)] font-medium leading-relaxed">
                        {act.text}{' '}
                        {act.entityName && (
                          <span className="font-semibold text-[var(--accent)] font-mono">
                            {act.entityName}
                          </span>
                        )}
                      </p>
                      {act.actorEmail && (
                        <p className="text-[9px] text-[var(--text-muted)] font-mono">
                          by {act.actorEmail}
                        </p>
                      )}
                    </div>
                  );
                })
              )}
            </div>
          </Card>
        </div>
      </div>
    </div>
  );
}
