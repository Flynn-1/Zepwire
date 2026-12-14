/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */

import React, { useState, useEffect, useMemo, useCallback } from 'react';
import { Activity, Clock, ShieldCheck, RefreshCw, Box, AlertCircle, RefreshCcw, Tag, Search, Filter, User, Trash2, KeyRound, Terminal, PackagePlus, PackageMinus, ArrowUpCircle, Monitor, MonitorOff, Cpu, Play } from 'lucide-react';
import { api } from '../lib/api';
import { RecentActivity } from '../types';
import CustomSelect from './CustomSelect';
import { PERMISSIONS } from '../lib/permissions';
import { usePermissionProps } from '../hooks/usePermission';

export default function AuditLogsView() {
  const { disabledProps: exportProps } = usePermissionProps(PERMISSIONS.AUDIT_LOGS_EXPORT);
  const [activities, setActivities] = useState<RecentActivity[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  // Filters
  const [searchQuery, setSearchQuery] = useState('');
  const [typeFilter, setTypeFilter] = useState('all');

  // Cleanup
  const [cleanupDate, setCleanupDate] = useState(() => {
    const d = new Date();
    d.setDate(d.getDate() - 90);
    return d.toISOString().split('T')[0];
  });
  const [cleaning, setCleaning] = useState(false);

  const fetchActivities = useCallback(async () => {
    try {
      setLoading(true);
      setError('');
      const data = await api.getActivities();
      setActivities((data || []).filter((a: RecentActivity) => (a.type || '').toLowerCase() !== 'authentication'));
    } catch (err: any) {
      setError(err.message || 'Failed to fetch audit logs.');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    fetchActivities();
  }, [fetchActivities]);

  useEffect(() => {
    const handleOrgSwitch = () => {
      fetchActivities();
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [fetchActivities]);

  const handleCleanup = async () => {
    try {
      setCleaning(true);
      setError('');
      if (!cleanupDate) throw new Error("Please select a valid date.");
      
      // Use the very end of the selected day (in UTC) so today's logs are also cleared if today is selected
      const endOfDay = new Date(`${cleanupDate}T23:59:59.999Z`);
      const isoDate = endOfDay.toISOString();
      
      await api.deleteLogsBefore(isoDate);
      
      // Also log this cleanup action itself
      await api.addActivity({
        type: 'maintenance',
        text: `Deleted audit logs older than ${cleanupDate}`,
        entityName: 'Audit Logs',
        statusLabel: 'Completed'
      });

      await fetchActivities();
    } catch (err: any) {
      setError(err.message || 'Failed to clean up logs.');
    } finally {
      setCleaning(false);
    }
  };

  const getTypeIcon = (type: string) => {
    switch (type.toLowerCase()) {
      case 'authentication': return <KeyRound className="h-4 w-4 text-indigo-400" />;
      case 'commandexecution': return <Terminal className="h-4 w-4 text-cyan-400" />;
      case 'app added': return <PackagePlus className="h-4 w-4 text-emerald-400" />;
      case 'app removed': return <PackageMinus className="h-4 w-4 text-rose-400" />;
      case 'app update': return <ArrowUpCircle className="h-4 w-4 text-amber-400" />;
      case 'os update': return <ArrowUpCircle className="h-4 w-4 text-violet-400" />;
      case 'session active': return <Monitor className="h-4 w-4 text-emerald-400" />;
      case 'session deactive': return <MonitorOff className="h-4 w-4 text-slate-400" />;
      case 'provisioned': return <Cpu className="h-4 w-4 text-sky-400" />;
      case 'script dispatched': return <Play className="h-4 w-4 text-teal-400" />;
      case 'assignment': return <ShieldCheck className="h-4 w-4 text-green-500" />;
      case 'return': return <RefreshCcw className="h-4 w-4 text-blue-500" />;
      case 'maintenance': return <RefreshCw className="h-4 w-4 text-yellow-500" />;
      case 'addition': return <Box className="h-4 w-4 text-sky-500" />;
      case 'error': return <AlertCircle className="h-4 w-4 text-red-500" />;
      default: return <Tag className="h-4 w-4 text-[var(--text-muted)]" />;
    }
  };

  const filteredActivities = useMemo(() => {
    return activities.filter(activity => {
      const matchesType = typeFilter === 'all' || activity.type.toLowerCase() === typeFilter.toLowerCase();

      if (!matchesType) return false;
      if (!searchQuery) return true;

      const query = searchQuery.toLowerCase();
      return (
        activity.text.toLowerCase().includes(query) ||
        (activity.entityName && activity.entityName.toLowerCase().includes(query)) ||
        (activity.actorName && activity.actorName.toLowerCase().includes(query)) ||
        (activity.actorEmail && activity.actorEmail.toLowerCase().includes(query))
      );
    });
  }, [activities, searchQuery, typeFilter]);

  const uniqueTypes = useMemo(() => {
    const types = new Set(activities.map(a => a.type.toLowerCase()));
    return Array.from(types);
  }, [activities]);

  return (
 <div className="flex flex-col h-[calc(100vh-50px)] -mb-8 bg-surface/50 overflow-hidden">
 <div className="w-full flex flex-col h-full bg-surface border border-[var(--border)] rounded-[var(--radius-card)] shadow-xs overflow-hidden">

        {/* Unified Toolbar: Search + Filter + Cleanup + Refresh */}
        <div className="px-4 py-3 border-b border-[var(--border)] flex flex-wrap items-center justify-between gap-3 bg-[var(--bg-surface)]">
          <div className="flex items-center gap-2.5 flex-1 min-w-[260px]">
            <div className="relative flex-1 min-w-[200px]">
              <Search className="absolute left-3 top-1/2 -translate-y-1/2 h-4 w-4 text-[var(--text-muted)] pointer-events-none" />
              <input
                type="search"
                autoComplete="off"
                placeholder="Search by activity, entity, or user profile..."
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                className="w-full h-9 pl-9 pr-3 bg-[var(--input-bg)] border border-[var(--border)] rounded-[var(--radius-control)] text-xs text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:outline-none focus:border-[var(--input-focus-border)] focus:ring-2 focus:ring-[var(--input-focus-ring)]"
              />
            </div>

            <div className="flex items-center gap-2 w-44 shrink-0">
              <CustomSelect
                value={typeFilter}
                options={[
                  { value: 'all', label: 'All Event Types' },
                  ...uniqueTypes.map(t => ({ value: t, label: t.charAt(0).toUpperCase() + t.slice(1) }))
                ]}
                onChange={val => setTypeFilter(val)}
              />
            </div>
          </div>

          <div className="flex items-center gap-2.5 flex-wrap shrink-0">
            <div className="h-9 flex items-center bg-[var(--input-bg)] rounded-[var(--radius-control)] border border-[var(--border)] p-1 gap-1.5">
              <span className="text-[11px] text-[var(--text-muted)] pl-2 whitespace-nowrap">Delete older than:</span>
              <input
                type="date"
                value={cleanupDate}
                onChange={(e) => setCleanupDate(e.target.value)}
                className="bg-transparent text-xs text-[var(--text-primary)] border-none focus:ring-0 focus:outline-none cursor-pointer h-7 px-1 rounded-[8px]"
                style={{ colorScheme: 'dark' }}
                max={new Date().toISOString().split('T')[0]}
              />
              <button
                onClick={handleCleanup}
                disabled={cleaning || !!exportProps.disabled}
                className="h-7 inline-flex items-center gap-1.5 px-2.5 bg-rose-500/10 text-rose-500 hover:bg-rose-500/20 rounded-[8px] text-xs font-medium transition-colors cursor-pointer disabled:opacity-50 whitespace-nowrap"
                {...exportProps}
              >
                <Trash2 className="h-3.5 w-3.5" />
                <span>{cleaning ? 'Cleaning...' : 'Clean Up'}</span>
              </button>
            </div>

            <button
              onClick={fetchActivities}
              disabled={loading}
              className="h-9 inline-flex items-center gap-1.5 px-3 bg-[var(--input-bg)] text-[var(--text-primary)] rounded-[var(--radius-control)] border border-[var(--border)] hover:bg-[var(--bg-hover)] text-xs font-medium transition-colors cursor-pointer disabled:opacity-50 whitespace-nowrap"
            >
              <RefreshCw className={`h-3.5 w-3.5 ${loading ? 'animate-spin' : ''}`} />
              <span>Refresh</span>
            </button>
          </div>
        </div>

        {/* Content Area */}
 <div className="flex-1 overflow-auto custom-scrollbar p-6 bg-surface">
          {error && (
 <div className="mb-6 p-4 bg-red-500/10 border border-red-500/20 rounded-md text-red-400 flex items-center gap-2">
 <AlertCircle className="h-5 w-5" />
              {error}
            </div>
          )}

          {loading && activities.length === 0 ? (
 <div className="flex items-center justify-center h-48 text-secondary">Loading audit logs...</div>
          ) : activities.length === 0 ? (
 <div className="flex flex-col items-center justify-center h-48 text-secondary border border-dashed border-border/40 rounded-lg">
 <Activity className="h-8 w-8 mb-2 opacity-50" />
              <p>No activities recorded for this organization yet.</p>
            </div>
          ) : filteredActivities.length === 0 ? (
 <div className="flex flex-col items-center justify-center h-48 text-secondary border border-dashed border-border/40 rounded-lg">
 <Search className="h-8 w-8 mb-2 opacity-50" />
              <p>No logs match your search filters.</p>
            </div>
          ) : (
 <div className="border border-border/40 rounded-lg shadow-sm overflow-x-auto overflow-y-hidden">
 <table className="w-full text-left border-collapse">
                <thead>
 <tr className="bg-hover/50 text-secondary text-xs border-b border-border/40">
 <th className="px-4 py-2.5 font-medium whitespace-nowrap">Type</th>
 <th className="px-4 py-2.5 font-medium">Activity</th>
 <th className="px-4 py-2.5 font-medium whitespace-nowrap">Actor</th>
 <th className="px-4 py-2.5 font-medium whitespace-nowrap">Entity</th>
 <th className="px-4 py-2.5 font-medium whitespace-nowrap">Status</th>
 <th className="px-4 py-2.5 font-medium whitespace-nowrap">Time</th>
                  </tr>
                </thead>
 <tbody className="text-primary text-xs">
                  {filteredActivities.map((activity) => (
 <tr key={activity.id} className="border-b border-border/40 last:border-0 hover:bg-hover/30 transition-colors">
 <td className="px-4 py-2 whitespace-nowrap">
 <div className="flex items-center gap-2">
                          {getTypeIcon(activity.type)}
 <span className="capitalize text-secondary">{activity.type}</span>
                        </div>
                      </td>
 <td className="px-4 py-2 font-medium whitespace-normal break-words max-w-md">{activity.text}</td>
 <td className="px-4 py-2 whitespace-nowrap">
                        {(activity.actorName || activity.actorEmail) ? (
 <div className="flex items-center gap-2">
 <div className="h-5 w-5 rounded-full bg-sky-500/10 flex items-center justify-center text-sky-500 shrink-0">
                              <User size={11} />
                            </div>
 <div className="flex flex-col leading-tight">
 {activity.actorName && <span className="text-xs font-medium text-primary">{activity.actorName}</span>}
 {activity.actorEmail && <span className="text-[11px] text-secondary truncate max-w-[150px]">{activity.actorEmail}</span>}
                            </div>
                          </div>
                        ) : (
 <span className="text-xs text-secondary italic">System</span>
                        )}
                      </td>
 <td className="px-4 py-2 whitespace-nowrap">
                        {activity.entityName && (
 <span title={activity.entityName} className="inline-flex items-center px-2 py-0.5 rounded text-[11px] font-medium bg-sky-500/10 text-sky-400 border border-sky-500/20 max-w-[160px] truncate">
                            {activity.entityName}
                          </span>
                        )}
                      </td>
 <td className="px-4 py-2 whitespace-nowrap">
                        {activity.statusLabel && (
 <span className={`inline-flex items-center px-2 py-0.5 rounded text-[11px] font-medium ${activity.type === 'error' ? 'bg-red-500/10 text-red-400 border border-red-500/20' : 'bg-slate-500/10 text-secondary border border-border/40'
                            }`}>
                            {activity.statusLabel}
                          </span>
                        )}
                      </td>
 <td className="px-4 py-2 text-secondary whitespace-nowrap">
 <div className="flex items-center gap-1 tabular-nums">
 <Clock className="h-3.5 w-3.5 shrink-0" />
                          <span>{new Date(activity.createdAt).toLocaleString()}</span>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}



