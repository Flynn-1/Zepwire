/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */

import React, { useState, useEffect, useMemo, useCallback } from 'react';
import { Activity, Clock, ShieldCheck, RefreshCw, Box, AlertCircle, RefreshCcw, Tag, Search, Filter, User, Trash2 } from 'lucide-react';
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
      setActivities(data || []);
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
      case 'assignment': return <ShieldCheck className="h-5 w-5 text-green-500" />;
      case 'return': return <RefreshCcw className="h-5 w-5 text-blue-500" />;
      case 'maintenance': return <RefreshCw className="h-5 w-5 text-yellow-500" />;
      case 'addition': return <Box className="h-5 w-5 text-sky-500" />;
      case 'error': return <AlertCircle className="h-5 w-5 text-red-500" />;
      default: return <Tag className="h-5 w-5 text-slate-400" />;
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
      <div className="w-full flex flex-col h-full bg-surface border border-border/40 rounded-xl shadow-lg overflow-hidden">

        {/* Header */}
        <div className="flex items-center justify-between p-6 border-b border-border/40 bg-surface">
          <div>
            <h2 className="text-xl font-semibold text-primary flex items-center gap-2">
              <Activity className="h-6 w-6 text-sky-500" />
              Organization Audit Logs
            </h2>
            <p className="text-sm text-secondary mt-1">Review all logged events and activities specific to your organization.</p>
          </div>
          <div className="flex items-center gap-3">
            <div className="flex items-center bg-hover/50 rounded-md border border-border/40 p-1">
              <span className="text-xs text-secondary px-2">Delete older than:</span>
              <input
                type="date"
                value={cleanupDate}
                onChange={(e) => setCleanupDate(e.target.value)}
                className="bg-transparent text-sm text-primary border-none focus:ring-0 cursor-pointer"
                style={{ backgroundColor: 'var(--bg-surface)', color: 'var(--text-primary)', colorScheme: 'dark' }}
                max={new Date().toISOString().split('T')[0]}
              />
              <button
                onClick={handleCleanup}
                disabled={cleaning || !!exportProps.disabled}
                className="flex items-center gap-1 px-3 py-1.5 ml-2 bg-red-500/10 text-red-500 hover:bg-red-500/20 rounded text-sm transition-colors cursor-pointer"
                {...exportProps}
              >
                <Trash2 className="h-4 w-4" />
                {cleaning ? 'Cleaning...' : 'Clean Up'}
              </button>
            </div>

            <button
              onClick={fetchActivities}
              disabled={loading}
              className="flex items-center gap-2 px-4 py-2 bg-hover text-primary rounded-md border border-border/40 hover:bg-hover/80 transition-colors"
            >
              <RefreshCw className={`h-4 w-4 ${loading ? 'animate-spin' : ''}`} />
              Refresh Logs
            </button>
          </div>
        </div>

        {/* Filters Bar */}
        <div className="p-4 border-b border-border/40 flex flex-wrap gap-4 items-center bg-hover/10">
          <div className="relative flex-1 min-w-[250px]">
            <Search className="absolute left-3 top-1/2 -translate-y-1/2 h-4 w-4 text-secondary" />
            <input
              type="text"
              placeholder="Search by activity, entity, or user profile..."
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              className="w-full pl-9 pr-4 py-2 bg-surface border border-border/50 rounded-md text-sm text-primary focus:outline-none focus:border-sky-500/50 focus:ring-1 focus:ring-sky-500/50"
            />
          </div>

          <div className="flex items-center gap-2 min-w-[200px]">
            <Filter className="h-4 w-4 text-secondary shrink-0" />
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
              <table className="w-full text-left border-collapse whitespace-nowrap min-w-[800px]">
                <thead>
                  <tr className="bg-hover/50 text-secondary text-sm border-b border-border/40">
                    <th className="px-6 py-3 font-medium">Type</th>
                    <th className="px-6 py-3 font-medium">Activity</th>
                    <th className="px-6 py-3 font-medium">Actor</th>
                    <th className="px-6 py-3 font-medium">Entity</th>
                    <th className="px-6 py-3 font-medium">Status</th>
                    <th className="px-6 py-3 font-medium">Time</th>
                  </tr>
                </thead>
                <tbody className="text-primary text-sm">
                  {filteredActivities.map((activity) => (
                    <tr key={activity.id} className="border-b border-border/40 last:border-0 hover:bg-hover/30 transition-colors">
                      <td className="px-6 py-4 whitespace-nowrap">
                        <div className="flex items-center gap-2">
                          {getTypeIcon(activity.type)}
                          <span className="capitalize text-secondary">{activity.type}</span>
                        </div>
                      </td>
                      <td className="px-6 py-4 font-medium min-w-[200px]">{activity.text}</td>
                      <td className="px-6 py-4">
                        {(activity.actorName || activity.actorEmail) ? (
                          <div className="flex items-center gap-2">
                            <div className="h-6 w-6 rounded-full bg-sky-500/10 flex items-center justify-center text-sky-500 shrink-0">
                              <User size={12} />
                            </div>
                            <div className="flex flex-col">
                              {activity.actorName && <span className="text-xs font-medium text-primary">{activity.actorName}</span>}
                              {activity.actorEmail && <span className="text-[10px] text-secondary truncate max-w-[150px]">{activity.actorEmail}</span>}
                            </div>
                          </div>
                        ) : (
                          <span className="text-xs text-secondary italic">System</span>
                        )}
                      </td>
                      <td className="px-6 py-4 whitespace-nowrap">
                        {activity.entityName && (
                          <span className="inline-flex items-center px-2 py-1 rounded text-xs font-medium bg-sky-500/10 text-sky-400 border border-sky-500/20">
                            {activity.entityName}
                          </span>
                        )}
                      </td>
                      <td className="px-6 py-4 whitespace-nowrap">
                        {activity.statusLabel && (
                          <span className={`inline-flex items-center px-2 py-1 rounded text-xs font-medium ${activity.type === 'error' ? 'bg-red-500/10 text-red-400 border border-red-500/20' : 'bg-slate-500/10 text-secondary border border-border/40'
                            }`}>
                            {activity.statusLabel}
                          </span>
                        )}
                      </td>
                      <td className="px-6 py-4 text-secondary flex items-center gap-1 whitespace-nowrap">
                        <Clock className="h-4 w-4" />
                        {new Date(activity.createdAt).toLocaleString()}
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



