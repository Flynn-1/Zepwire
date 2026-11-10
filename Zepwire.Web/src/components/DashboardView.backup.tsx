/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
 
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
  TrendingUp,
  TrendingDown,
  UserCheck,
  Package,
  Wrench,
  ArrowLeftRight,
  PlusCircle,
  RotateCcw,
  Wifi,
  WifiOff,
  TerminalSquare,
  RefreshCw,
  Activity,
  ChevronRight,
  Clock,
  AlertTriangle,
  CheckCircle2,
  Circle,
} from 'lucide-react';
import { Asset, RecentActivity, AdminUser } from '../types';
import { getOnlineStatus } from '../lib/telemetry';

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

// ── Animated count-up hook ─────────────────────────────────────────
function useCountUp(target: number, duration = 900) {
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
      // ease-out-quad
      const eased = 1 - (1 - progress) * (1 - progress);
      setValue(Math.round(from + (target - from) * eased));
      if (progress < 1) rafRef.current = requestAnimationFrame(animate);
      else startRef.current = null;
    };
    if (rafRef.current) cancelAnimationFrame(rafRef.current);
    rafRef.current = requestAnimationFrame(animate);
    return () => { if (rafRef.current) cancelAnimationFrame(rafRef.current); };
  }, [target, duration]);

  return value;
}

// ── SVG Donut Ring ─────────────────────────────────────────────────
interface DonutSegment {
  value: number;
  color: string;
  label: string;
}

function DonutRing({ segments, size = 160, thickness = 22 }: {
  segments: DonutSegment[];
  size?: number;
  thickness?: number;
}) {
  const r = (size - thickness) / 2;
  const circumference = 2 * Math.PI * r;
  const total = segments.reduce((s, d) => s + d.value, 0) || 1;
  const [animated, setAnimated] = useState(false);

  useEffect(() => {
    const t = setTimeout(() => setAnimated(true), 80);
    return () => clearTimeout(t);
  }, []);

  let offset = 0;
  const cx = size / 2;
  const cy = size / 2;

  return (
    <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`} className="rotate-[-90deg]">
      {/* Track */}
      <circle
        cx={cx} cy={cy} r={r}
        fill="none"
        stroke="var(--border)"
        strokeWidth={thickness}
        opacity={0.5}
      />
      {segments.map((seg, i) => {
        const dash = (seg.value / total) * circumference;
        const gap = circumference - dash;
        const el = (
          <circle
            key={i}
            cx={cx} cy={cy} r={r}
            fill="none"
            stroke={seg.color}
            strokeWidth={thickness - 3}
            strokeDasharray={`${animated ? dash : 0} ${gap + (animated ? 0 : dash)}`}
            strokeDashoffset={-offset}
            strokeLinecap="round"
            style={{ transition: 'stroke-dasharray 0.9s cubic-bezier(0.4,0,0.2,1)' }}
          />
        );
        offset += dash;
        return el;
      })}
    </svg>
  );
}

// ── Live Clock ─────────────────────────────────────────────────────
function LiveClock() {
  const [now, setNow] = useState(new Date());
  useEffect(() => {
    const t = setInterval(() => setNow(new Date()), 1000);
    return () => clearInterval(t);
  }, []);
  const time = now.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', second: '2-digit' });
  const date = now.toLocaleDateString([], { weekday: 'short', month: 'short', day: 'numeric' });
  return (
    <div className="text-right">
      <p className="font-mono text-sm font-bold" style={{ color: 'var(--text-primary)' }}>{time}</p>
      <p className="font-mono text-[10px]" style={{ color: 'var(--text-muted)' }}>{date}</p>
    </div>
  );
}

// ── Stat Card ──────────────────────────────────────────────────────
interface StatCardProps {
  label: string;
  value: number;
  icon: React.ElementType;
  iconBg: string;
  iconColor: string;
  trend?: { value: number; label: string; positive: boolean };
  pulse?: boolean;
  badge?: string;
  badgeColor?: string;
}

function StatCard({ label, value, icon: Icon, iconBg, iconColor, trend, pulse, badge, badgeColor }: StatCardProps) {
  const displayed = useCountUp(value);
  return (
    <div
      className="dash-stat-card p-5 rounded-xl flex flex-col gap-3 relative overflow-hidden"
      style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
    >
      {/* Icon */}
      <div className="flex items-center justify-between">
        <div
          className="w-9 h-9 rounded-lg flex items-center justify-center"
          style={{ backgroundColor: iconBg, color: iconColor }}
        >
          <Icon size={18} />
        </div>
        {badge && (
          <span
            className="text-[10px] font-bold px-2 py-0.5 rounded-full font-mono"
            style={{ backgroundColor: badgeColor ? `${badgeColor}22` : iconBg, color: badgeColor ?? iconColor }}
          >
            {badge}
          </span>
        )}
      </div>

      {/* Value */}
      <div>
        <div className="flex items-center gap-2">
          <span
            className="font-mono text-3xl font-extrabold tracking-tight"
            style={{ color: 'var(--text-primary)' }}
          >
            {displayed.toLocaleString()}
          </span>
          {pulse && value > 0 && (
            <span className="relative flex h-2.5 w-2.5">
              <span className="animate-ping absolute inline-flex h-full w-full rounded-full opacity-75" style={{ backgroundColor: iconColor }} />
              <span className="relative inline-flex h-2.5 w-2.5 rounded-full" style={{ backgroundColor: iconColor }} />
            </span>
          )}
        </div>
        <p className="text-xs font-semibold mt-0.5" style={{ color: 'var(--text-muted)' }}>{label}</p>
      </div>

      {/* Trend */}
      {trend && (
        <div className="flex items-center gap-1.5 text-[11px] font-medium" style={{ color: 'var(--text-muted)' }}>
          {trend.positive
            ? <TrendingUp size={13} style={{ color: '#10b981' }} />
            : <TrendingDown size={13} style={{ color: '#f43f5e' }} />
          }
          <span style={{ color: trend.positive ? '#10b981' : '#f43f5e' }} className="font-bold">
            {trend.positive ? '+' : ''}{trend.value}
          </span>
          <span>{trend.label}</span>
        </div>
      )}

      {/* Subtle bottom accent line */}
      <div
        className="absolute bottom-0 left-0 right-0 h-[2px] rounded-b-xl"
        style={{ backgroundColor: iconColor, opacity: 0.35 }}
      />
    </div>
  );
}

// ── Activity type config ───────────────────────────────────────────
const activityConfig = {
  assignment: { icon: ArrowLeftRight, bg: 'rgba(59,130,246,0.12)', color: '#3b82f6', label: 'Assigned' },
  maintenance: { icon: Wrench,        bg: 'rgba(244,63,94,0.12)',  color: '#f43f5e', label: 'Maintenance' },
  addition:    { icon: PlusCircle,     bg: 'rgba(99,102,241,0.12)', color: '#6366f1', label: 'Added' },
  return:      { icon: RotateCcw,      bg: 'rgba(20,184,166,0.12)', color: '#14b8a6', label: 'Returned' },
};

// ── Main Component ─────────────────────────────────────────────────
export default function DashboardView({
  assets,
  activities,
  serverStats,
  onTabChange,
  onSelectAssetAndTab: _onSelectAssetAndTab,
  currentUser,
  activeOrgId,
}: DashboardViewProps) {
  const [hoveredCat, setHoveredCat] = useState<string | null>(null);

  // ── Filter activities strictly to the current user and active organization ──
  const userActivities = useMemo(() => {
    if (!activities || !Array.isArray(activities)) return [];
    if (!currentUser) return activities;
    const email = (currentUser.email || '').toLowerCase().trim();
    const name = (currentUser.name || '').toLowerCase().trim();

    return activities.filter(a => {
      // Must match current organization if specified
      if (activeOrgId && a.organizationID && a.organizationID !== activeOrgId) {
        return false;
      }
      const actorEmail = (a.actorEmail || '').toLowerCase().trim();
      const actorName = (a.actorName || '').toLowerCase().trim();
      const entityName = (a.entityName || '').toLowerCase().trim();
      const text = (a.text || '').toLowerCase().trim();

      return (
        (actorEmail && actorEmail === email) ||
        (actorName && (actorName === name || actorName === email)) ||
        (entityName && (entityName === email || entityName === name)) ||
        (text && (text.includes(email) || (name && text.includes(name))))
      );
    });
  }, [activities, currentUser, activeOrgId]);

  // ── Metrics ────────────────────────────────────────────────────
  // ── Local computed counts (always run — React Rules of Hooks) ──────────
  const localOnlineCount  = useMemo(() => assets.filter(a => getOnlineStatus(a.lastSeen) === 'Online').length, [assets]);
  const assignedCount     = useMemo(() => assets.filter(a => a.status === 'Assigned').length, [assets]);
  const availableCount    = useMemo(() => assets.filter(a => a.status === 'Available').length, [assets]);
  const maintenanceCount  = useMemo(() => assets.filter(a => a.status === 'Maintenance').length, [assets]);
  const retiredCount      = useMemo(() => assets.filter(a => a.status === 'Retired').length, [assets]);

  // Always compute from local assets — serverStats may be unavailable or scoped differently
  const totalCount    = assets.length;
  const onlineCount   = localOnlineCount;
  const offlineCount  = totalCount - onlineCount;
  const updatingCount = serverStats?.devicesOutdated ?? 0;

  // Category distribution
  const categoryCounts = useMemo(() => {
    const acc: Record<string, number> = {};
    assets.forEach(a => {
      const cat = a.category ?? 'Other';
      acc[cat] = (acc[cat] ?? 0) + 1;
    });
    return Object.entries(acc).map(([name, count]) => ({ name, count })).sort((a, b) => b.count - a.count);
  }, [assets]);

  const maxCatVal = Math.max(...categoryCounts.map(c => c.count), 1);

  // Donut segments
  const donutSegments: DonutSegment[] = [
    { value: assignedCount,    color: '#3b82f6', label: 'Assigned' },
    { value: availableCount,   color: '#10b981', label: 'Available' },
    { value: maintenanceCount, color: '#f59e0b', label: 'Maintenance' },
    { value: retiredCount,     color: '#94a3b8', label: 'Retired' },
  ].filter(s => s.value > 0);

  // Category bar color map
  const catColors: Record<string, string> = {
    Laptops:     '#3b82f6',
    Monitors:    '#10b981',
    Peripherals: '#f59e0b',
    Desktops:    '#6366f1',
  };
  const fallbackColors = ['#8b5cf6', '#14b8a6', '#f43f5e', '#fb923c'];
  const getCatColor = (name: string, i: number) => catColors[name] ?? fallbackColors[i % fallbackColors.length];

  // Greeting
  const hour = new Date().getHours();
  const greeting = hour < 12 ? 'Good morning' : hour < 18 ? 'Good afternoon' : 'Good evening';

  // Report download
  const handleGenerateReport = () => {
    const lines = [
      `Zepwire RMM — Dashboard Report`,
      `Generated: ${new Date().toLocaleString()}`,
      `─────────────────────────────────`,
      `Total Devices  : ${totalCount}`,
      `Online Now     : ${onlineCount}`,
      `Offline        : ${offlineCount}`,
      `Assigned       : ${assignedCount}`,
      `Available      : ${availableCount}`,
      `Maintenance    : ${maintenanceCount}`,
      `Retired        : ${retiredCount}`,
      ``,
      `Category Breakdown:`,
      ...categoryCounts.map(c => `  ${c.name.padEnd(14)}: ${c.count}`),
    ];
    const blob = new Blob([lines.join('\n')], { type: 'text/plain' });
    const url  = URL.createObjectURL(blob);
    const a    = document.createElement('a');
    a.href = url; a.download = `zepwire_report_${new Date().toISOString().split('T')[0]}.txt`;
    document.body.appendChild(a); a.click(); document.body.removeChild(a);
  };

  return (
    <div className="w-full space-y-6">

      {/* ── Header ──────────────────────────────────────────────── */}
      <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-4 pb-2">
        <div>
          <p className="text-xs font-semibold mb-1" style={{ color: 'var(--text-muted)' }}>{greeting}</p>
          <h2
            className="text-2xl font-extrabold tracking-tight leading-none"
            style={{ color: 'var(--text-primary)' }}
          >
            Command Center
          </h2>
          <div className="flex items-center gap-2 mt-1.5">
            <span className="relative flex h-2 w-2">
              {onlineCount > 0 && <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-emerald-400 opacity-75" />}
              <span className="relative inline-flex h-2 w-2 rounded-full" style={{ backgroundColor: onlineCount > 0 ? '#10b981' : '#94a3b8' }} />
            </span>
            <span className="text-xs font-medium" style={{ color: 'var(--text-muted)' }}>
              {onlineCount} device{onlineCount !== 1 ? 's' : ''} online
            </span>
          </div>
        </div>

        <div className="flex items-center gap-3">
          <LiveClock />
          <div className="flex items-center gap-2 ml-3">
            <button
              id="dashboard-btn-add-asset"
              onClick={() => onTabChange('add-asset')}
              className="h-9 px-4 flex items-center gap-2 text-xs font-semibold rounded-lg transition-all shadow-sm"
              style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
              onMouseEnter={e => { (e.currentTarget as HTMLElement).style.opacity = '0.85'; }}
              onMouseLeave={e => { (e.currentTarget as HTMLElement).style.opacity = '1'; }}
              type="button"
            >
              <Plus size={14} />
              <span>Add Device</span>
            </button>
            <button
              id="dashboard-btn-report"
              onClick={handleGenerateReport}
              className="h-9 px-4 flex items-center gap-2 text-xs font-semibold rounded-lg transition-all"
              style={{
                backgroundColor: 'var(--bg-surface)',
                border: '1px solid var(--border)',
                color: 'var(--text-primary)',
              }}
              onMouseEnter={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--bg-hover)'; }}
              onMouseLeave={e => { (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--bg-surface)'; }}
              type="button"
            >
              <Download size={14} />
              <span>Report</span>
            </button>
          </div>
        </div>
      </div>

      {/* ── Main Bento Grid ─────────────────────────────────────── */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-5">

        {/* Left column (2/3) */}
        <div className="lg:col-span-2 space-y-5">

          {/* Device Status Donut + Category Bars */}
          <div
            className="rounded-xl p-6"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <div className="flex items-center justify-between mb-5">
              <h3 className="text-sm font-bold" style={{ color: 'var(--text-primary)' }}>
                Device Health Overview
              </h3>
              <button
                onClick={() => onTabChange('inventory')}
                className="flex items-center gap-1 text-[11px] font-bold transition-colors"
                style={{ color: '#3b82f6' }}
                type="button"
              >
                View All <ChevronRight size={13} />
              </button>
            </div>

            <div className="flex flex-col sm:flex-row items-center gap-8">
              {/* Donut */}
              <div className="relative shrink-0">
                <DonutRing segments={donutSegments} size={170} thickness={24} />
                {/* Centre label */}
                <div className="absolute inset-0 flex flex-col items-center justify-center pointer-events-none">
                  <span className="font-mono text-2xl font-extrabold" style={{ color: 'var(--text-primary)' }}>
                    {totalCount}
                  </span>
                  <span className="text-[10px] font-semibold" style={{ color: 'var(--text-muted)' }}>
                    total
                  </span>
                </div>
              </div>

              {/* Legend + Status rows */}
              <div className="flex-1 w-full space-y-3">
                {[
                  { label: 'Assigned',    value: assignedCount,    color: '#3b82f6' },
                  { label: 'Available',   value: availableCount,   color: '#10b981' },
                  { label: 'Maintenance', value: maintenanceCount, color: '#f59e0b' },
                  { label: 'Retired',     value: retiredCount,     color: '#94a3b8' },
                ].map(({ label, value, color }) => {
                  const pct = totalCount > 0 ? Math.round((value / totalCount) * 100) : 0;
                  return (
                    <div key={label}>
                      <div className="flex items-center justify-between mb-1">
                        <div className="flex items-center gap-2">
                          <div className="w-2.5 h-2.5 rounded-full" style={{ backgroundColor: color }} />
                          <span className="text-xs font-medium" style={{ color: 'var(--text-muted)' }}>{label}</span>
                        </div>
                        <div className="flex items-center gap-2">
                          <span className="font-mono text-xs font-bold" style={{ color: 'var(--text-primary)' }}>{value}</span>
                          <span className="font-mono text-[10px]" style={{ color: 'var(--text-muted)' }}>{pct}%</span>
                        </div>
                      </div>
                      <div className="h-1.5 rounded-full overflow-hidden" style={{ backgroundColor: 'var(--border)' }}>
                        <div
                          className="h-full rounded-full dash-bar-fill"
                          style={{ width: `${pct}%`, backgroundColor: color }}
                        />
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>
          </div>

          {/* Category Distribution */}
          <div
            className="rounded-xl p-6"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <h3 className="text-sm font-bold mb-5" style={{ color: 'var(--text-primary)' }}>
              Asset Distribution by Category
            </h3>

            {categoryCounts.length === 0 ? (
              <p className="text-center text-xs py-8" style={{ color: 'var(--text-muted)' }}>
                No categories to display yet.
              </p>
            ) : (
              <div className="space-y-3">
                {categoryCounts.map(({ name, count }, i) => {
                  const color = getCatColor(name, i);
                  const pct = Math.round((count / maxCatVal) * 100);
                  return (
                    <div
                      key={name}
                      className="group cursor-pointer"
                      onClick={() => onTabChange('inventory')}
                      onMouseEnter={() => setHoveredCat(name)}
                      onMouseLeave={() => setHoveredCat(null)}
                    >
                      <div className="flex items-center justify-between mb-1.5">
                        <span className="text-xs font-semibold" style={{ color: 'var(--text-primary)' }}>{name}</span>
                        <div className="flex items-center gap-2">
                          <span className="font-mono text-xs font-bold" style={{ color }}>
                            {count} unit{count !== 1 ? 's' : ''}
                          </span>
                        </div>
                      </div>
                      <div
                        className="h-2 rounded-full overflow-hidden relative"
                        style={{ backgroundColor: 'var(--border)' }}
                      >
                        <div
                          className="h-full rounded-full dash-bar-fill absolute top-0 left-0"
                          style={{
                            width: `${pct}%`,
                            backgroundColor: color,
                            opacity: hoveredCat === name ? 1 : 0.75,
                            transition: 'width 0.7s cubic-bezier(0.4,0,0.2,1), opacity 0.2s',
                          }}
                        />
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        </div>

        {/* Right column (1/3) */}
        <div className="space-y-5">

          {/* Agent Status Summary */}
          <div
            className="rounded-xl p-5"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <div className="flex items-center justify-between mb-4">
              <h3 className="text-sm font-bold" style={{ color: 'var(--text-primary)' }}>
                Agent Status
              </h3>
              <Activity size={15} style={{ color: 'var(--text-muted)' }} />
            </div>

            <div className="space-y-2">
              {[
                { icon: CheckCircle2, label: 'Online',      value: onlineCount,      color: '#10b981' },
                { icon: Circle,       label: 'Offline',     value: offlineCount,     color: '#94a3b8' },
                { icon: RefreshCw,    label: 'Updating',    value: updatingCount,    color: '#3b82f6' },
                { icon: AlertTriangle,label: 'Needs Attn.', value: maintenanceCount, color: '#f59e0b' },
              ].map(({ icon: Icon, label, value, color }) => (
                <div
                  key={label}
                  className="flex items-center justify-between px-3 py-2.5 rounded-lg"
                  style={{ backgroundColor: 'var(--bg-app)' }}
                >
                  <div className="flex items-center gap-2.5">
                    <Icon size={14} style={{ color }} />
                    <span className="text-xs font-medium" style={{ color: 'var(--text-muted)' }}>{label}</span>
                  </div>
                  <span className="font-mono text-xs font-bold" style={{ color: 'var(--text-primary)' }}>
                    {value}
                  </span>
                </div>
              ))}
            </div>
          </div>

          {/* Recent Activity Feed */}
          <div
            className="rounded-xl p-5 flex flex-col"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)', maxHeight: '360px' }}
          >
            <div className="flex items-center justify-between mb-4 shrink-0">
              <h3 className="text-sm font-bold" style={{ color: 'var(--text-primary)' }}>
                Activity Feed
              </h3>
              <button
                onClick={() => onTabChange('audit-logs')}
                className="text-[10px] font-bold uppercase tracking-wider transition-opacity"
                style={{ color: '#3b82f6' }}
                onMouseEnter={e => { (e.currentTarget as HTMLElement).style.opacity = '0.7'; }}
                onMouseLeave={e => { (e.currentTarget as HTMLElement).style.opacity = '1'; }}
                type="button"
              >
                View All
              </button>
            </div>

            <div className="flex-1 overflow-y-auto space-y-2 custom-scrollbar pr-1">
              {userActivities.length === 0 ? (
                <div className="flex flex-col items-center justify-center py-10 gap-2">
                  <Clock size={24} style={{ color: 'var(--text-muted)', opacity: 0.4 }} />
                  <p className="text-xs text-center" style={{ color: 'var(--text-muted)' }}>
                    No recent activity for your account
                  </p>
                </div>
              ) : (
                userActivities.map((activity) => {
                  const cfg = activityConfig[activity.type] || activityConfig['addition'];
                  const Icon = cfg.icon;
                  return (
                    <div
                      key={activity.id}
                      className="flex items-start gap-3 px-3 py-2.5 rounded-lg"
                      style={{ backgroundColor: 'var(--bg-app)' }}
                    >
                      <div
                        className="w-7 h-7 rounded-lg flex items-center justify-center shrink-0 mt-0.5"
                        style={{ backgroundColor: cfg.bg, color: cfg.color }}
                      >
                        <Icon size={12} />
                      </div>
                      <div className="flex-1 min-w-0">
                        <p className="text-[11px] leading-snug" style={{ color: 'var(--text-primary)' }}>
                          {activity.text}{' '}
                          <span className="font-semibold" style={{ color: cfg.color }}>
                            {activity.entityName}
                          </span>
                        </p>
                        <div className="flex items-center gap-1.5 mt-1">
                          <span
                            className="text-[9px] font-bold uppercase px-1.5 py-0.5 rounded"
                            style={{ backgroundColor: cfg.bg, color: cfg.color }}
                          >
                            {cfg.label}
                          </span>
                          <span className="font-mono text-[10px]" style={{ color: 'var(--text-muted)' }}>
                            {activity.timeAgo}
                          </span>
                        </div>
                      </div>
                    </div>
                  );
                })
              )}
            </div>
          </div>
        </div>
      </div>

      {/* ── Quick Action Strip ───────────────────────────────────── */}
      <div
        className="rounded-xl p-4 flex flex-wrap items-center gap-3"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
      >
        <span className="text-xs font-bold uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
          Quick Actions
        </span>
        <div className="flex-1 h-px" style={{ backgroundColor: 'var(--border)' }} />

        {[
          { label: 'Run Script',     icon: TerminalSquare, tab: 'scripts',         color: '#6366f1' },
          { label: 'Deploy Agent',   icon: RefreshCw,      tab: 'deploy',          color: '#3b82f6' },
          { label: 'Downloads',      icon: Download,       tab: 'downloads',       color: '#10b981' },
          { label: 'Add Device',     icon: Plus,           tab: 'add-asset',       color: '#f59e0b' },
        ].map(({ label, icon: Icon, tab, color }) => (
          <button
            key={tab}
            id={`dashboard-quick-${tab}`}
            onClick={() => onTabChange(tab)}
            className="flex items-center gap-2 px-3 py-2 rounded-lg text-xs font-semibold transition-all"
            style={{
              backgroundColor: `${color}14`,
              color,
              border: `1px solid ${color}30`,
            }}
            onMouseEnter={e => {
              (e.currentTarget as HTMLElement).style.backgroundColor = `${color}25`;
            }}
            onMouseLeave={e => {
              (e.currentTarget as HTMLElement).style.backgroundColor = `${color}14`;
            }}
            type="button"
          >
            <Icon size={13} />
            {label}
          </button>
        ))}
      </div>

    </div>
  );
}



