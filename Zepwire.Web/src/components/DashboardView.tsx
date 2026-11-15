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
  ChevronRight,
  ArrowUpRight,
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
        <span className="font-mono tabular-nums text-xs font-medium text-[var(--text-primary)]">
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
  accentDot?: string;
  onClick?: () => void;
}

function MetricHeroTile({
  label,
  value,
  subtext,
  accentDot,
  onClick,
}: MetricHeroTileProps) {
  const animatedVal = useCountUp(value);

  return (
    <Card
      hoverable={Boolean(onClick)}
      onClick={onClick}
      className="group p-5 flex flex-col justify-between"
    >
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-2 min-w-0">
          {accentDot && (
            <span
              className="h-1.5 w-1.5 rounded-full shrink-0"
              style={{ backgroundColor: accentDot }}
            />
          )}
          <span className="text-[13px] font-normal text-[var(--text-muted)] truncate">
            {label}
          </span>
        </div>

        {onClick && (
          <ArrowUpRight
            size={14}
            strokeWidth={1.5}
            className="text-[var(--text-muted)] opacity-0 transition-opacity duration-150 group-hover:opacity-100 group-hover:text-[var(--text-primary)] shrink-0"
          />
        )}
      </div>

      <div className="mt-4">
        <div className="font-mono tabular-nums text-[28px] leading-none font-semibold tracking-tight text-[var(--text-primary)]">
          {animatedVal.toLocaleString()}
        </div>
        <p className="mt-2 text-xs text-[var(--text-muted)]">
          {subtext}
        </p>
      </div>
    </Card>
  );
}

// ── Main Designer-Grade Dashboard ────────────────────────────────────
export default function DashboardView({
  assets,
  serverStats,
  onTabChange,
  currentUser,
}: DashboardViewProps) {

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
      const osStr = `${a.os || ''} ${a.specSummary || ''} ${a.brandModel || ''}`.toLowerCase();
      if (osStr.includes('mac') || osStr.includes('darwin') || osStr.includes('apple') || osStr.includes('osx')) {
        mac++;
      } else if (
        osStr.includes('linux') ||
        osStr.includes('ubuntu') ||
        osStr.includes('debian') ||
        osStr.includes('fedora') ||
        osStr.includes('centos') ||
        osStr.includes('rhel') ||
        osStr.includes('alpine') ||
        osStr.includes('arch')
      ) {
        lin++;
      } else if (osStr.includes('windows') || /\bwin(32|64|10|11|server)?\b/.test(osStr)) {
        win++;
      } else {
        other++;
      }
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
            <span className="font-mono text-[11px] font-medium text-[var(--text-muted)]">
              Operations Center
            </span>
            <span className="text-[var(--text-muted)]">/</span>
            <span className="font-mono text-[11px] font-medium text-[var(--text-primary)]">
              Real-Time Fleet Telemetry
            </span>
          </div>
          <h1 className="mt-1 text-2xl leading-tight font-semibold tracking-[-0.02em] text-[var(--text-primary)]">
            Command Dashboard
          </h1>
          <p className="mt-1 text-[13px] text-[var(--text-muted)]">
            Fleet health, hardware allocation, and platform distribution.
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
          onClick={() => onTabChange('inventory')}
        />

        <MetricHeroTile
          label="Endpoints Online"
          value={onlineCount}
          subtext={`${onlinePercentage}% of ${totalCount} endpoints`}
          accentDot="#16a34a"
          onClick={() => onTabChange('inventory')}
        />

        <MetricHeroTile
          label="Needs Attention"
          value={attentionDevices.length}
          subtext={attentionDevices.length > 0 ? 'High load or maintenance' : 'All systems nominal'}
          accentDot={attentionDevices.length > 0 ? '#f59e0b' : '#16a34a'}
          onClick={() => onTabChange('inventory')}
        />

        <MetricHeroTile
          label="Active Users & Sessions"
          value={serverStats?.activeUsers || assignedCount}
          subtext={`${availableCount} available in depot`}
          accentDot="#3470E4"
          onClick={() => onTabChange('user-management')}
        />
      </div>

      {/* ── Main Operations Grid ─────────────────────────────────── */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
        {/* Left Column: Live Fleet Health & Hardware Distribution (7 Cols) */}
        <div className="lg:col-span-7 space-y-4">
          {/* Hardware Allocation & Status Bar */}
          <Card className="p-5">
            <div className="flex items-center justify-between pb-4 border-b border-[var(--border)]">
              <div>
                <h2 className="text-sm font-semibold text-[var(--text-primary)]">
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

            <div className="mt-5 space-y-5">
              {/* Summary Strip + Segmented Allocation Bar */}
              <div className="space-y-2.5">
                <div className="flex items-baseline justify-between">
                  <div className="flex items-baseline gap-2">
                    <span className="font-mono tabular-nums text-2xl font-semibold text-[var(--text-primary)]">
                      {totalCount}
                    </span>
                    <span className="text-xs text-[var(--text-muted)]">total tracked endpoints</span>
                  </div>
                  <div className="flex items-center gap-1.5 text-xs font-mono tabular-nums text-[var(--text-muted)]">
                    <span className="h-1.5 w-1.5 rounded-full bg-teal-500" />
                    <span>{onlinePercentage}% connected</span>
                  </div>
                </div>

                <div className="h-2.5 w-full rounded-full bg-[var(--border)] overflow-hidden flex gap-0.5">
                  {[
                    { label: 'Assigned', value: assignedCount, color: '#14b8a6' },
                    { label: 'Available', value: availableCount, color: '#3b82f6' },
                    { label: 'Maintenance', value: maintenanceCount, color: '#f59e0b' },
                    { label: 'Retired', value: retiredCount, color: '#64748b' },
                  ].map((seg) => {
                    const pct = totalCount > 0 ? (seg.value / totalCount) * 100 : 0;
                    if (pct <= 0) return null;
                    return (
                      <div
                        key={seg.label}
                        className="h-full first:rounded-l-full last:rounded-r-full transition-[width] duration-500"
                        style={{ width: `${pct}%`, backgroundColor: seg.color }}
                        title={`${seg.label}: ${seg.value}`}
                      />
                    );
                  })}
                </div>
              </div>

              {/* 2x2 Lifecycle Grid */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                {[
                  { label: 'Assigned Endpoints', value: assignedCount, color: '#14b8a6', desc: 'In production deployment' },
                  { label: 'Depot Pool (Available)', value: availableCount, color: '#3b82f6', desc: 'Ready for issue' },
                  { label: 'In Maintenance / RMA', value: maintenanceCount, color: '#f59e0b', desc: 'Diagnostics in progress' },
                  { label: 'Decommissioned', value: retiredCount, color: '#64748b', desc: 'Archived records' },
                ].map(({ label, value, color, desc }) => {
                  const pct = totalCount > 0 ? Math.round((value / totalCount) * 100) : 0;
                  return (
                    <div
                      key={label}
                      className="rounded-lg border border-[var(--border)] bg-[var(--bg-app)]/50 p-3 flex items-center justify-between gap-3"
                    >
                      <div className="min-w-0">
                        <div className="flex items-center gap-2">
                          <span className="h-2 w-2 rounded-full shrink-0" style={{ backgroundColor: color }} />
                          <span className="text-xs font-medium text-[var(--text-primary)] truncate">{label}</span>
                        </div>
                        <p className="text-[11px] text-[var(--text-muted)] mt-0.5 pl-4 truncate">{desc}</p>
                      </div>
                      <div className="text-right font-mono tabular-nums shrink-0">
                        <div className="text-sm font-semibold text-[var(--text-primary)]">{value}</div>
                        <div className="text-[11px] text-[var(--text-muted)]">{pct}%</div>
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>
          </Card>
        </div>

        {/* Right Column: Platform OS Distribution (5 Cols) */}
        <div className="lg:col-span-5 space-y-4">
          {/* OS & Ecosystem Breakdown */}
          <Card className="p-5 h-full">
            <div className="flex items-center justify-between pb-4 border-b border-[var(--border)]">
              <div>
                <h2 className="text-sm font-semibold text-[var(--text-primary)]">
                  Platform Distribution
                </h2>
                <p className="text-[11px] text-[var(--text-muted)]">
                  Operating system architecture across active fleet
                </p>
              </div>
              <span className="font-mono tabular-nums text-xs text-[var(--text-muted)]">
                {(() => {
                  const activePlatforms = osBreakdown.filter((o) => o.count > 0).length;
                  return `${activePlatforms} ${activePlatforms === 1 ? 'platform' : 'platforms'}`;
                })()}
              </span>
            </div>

            <div className="mt-4 space-y-3.5">
              {osBreakdown.map((item) => {
                const pct = totalCount > 0 ? Math.round((item.count / totalCount) * 100) : 0;
                return (
                  <div key={item.label} className="space-y-1.5">
                    <div className="flex items-center justify-between text-xs">
                      <span className="font-medium text-[var(--text-primary)]">{item.label}</span>
                      <span className="font-mono tabular-nums text-xs font-semibold text-[var(--text-primary)]">
                        {item.count} <span className="text-[11px] font-normal text-[var(--text-muted)]">({pct}%)</span>
                      </span>
                    </div>
                    <div className="h-1.5 w-full rounded-full bg-[var(--border)] overflow-hidden">
                      <div
                        className="h-full rounded-full transition-[width] duration-500"
                        style={{ width: `${pct}%`, backgroundColor: item.color }}
                      />
                    </div>
                  </div>
                );
              })}
            </div>
          </Card>
        </div>
      </div>
    </div>
  );
}
