/* eslint-disable @typescript-eslint/no-explicit-any */
import { useState, useEffect, useCallback } from 'react';
import { api } from '../lib/api';
import { AdminUser } from '../types';
import { 
  Building2, 
  ShieldCheck, 
  Monitor, 
  Search, 
  ChevronDown, 
  ChevronRight, 
  Layers, 
  CheckCircle2, 
  RefreshCw, 
  Sparkles
} from 'lucide-react';

export default function ServerTenantsView({ adminUser }: { adminUser: AdminUser }) {
  const [data, setData] = useState<{
    totalOrganizations: number;
    totalRootOrganizations: number;
    totalMspProviders: number;
    totalSingleTenants: number;
    totalChildOrganizations: number;
    totalDevices: number;
    totalUsers: number;
    tenants: {
      id: string;
      name: string;
      isDefault: boolean;
      isMspAccount: boolean;
      subscriptionLicense: string;
      deviceCount: number;
      userCount: number;
      primaryAdminEmail: string;
      childWorkspaces: {
        id: string;
        name: string;
        deviceCount: number;
        userCount: number;
      }[];
    }[];
  } | null>(null);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [filterType, setFilterType] = useState<'all' | 'msp' | 'single'>('all');
  const [expandedTenants, setExpandedTenants] = useState<Record<string, boolean>>({});

  const loadData = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await api.getServerTenantsDirectory();
      setData(res);
      // Auto-expand MSPs that have children
      const initialExpanded: Record<string, boolean> = {};
      res.tenants.forEach(t => {
        if (t.isMspAccount && t.childWorkspaces.length > 0) {
          initialExpanded[t.id] = true;
        }
      });
      setExpandedTenants(initialExpanded);
    } catch (err: any) {
      setError(err.message || 'Failed to load server tenants directory');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const toggleExpand = (tenantId: string) => {
    setExpandedTenants(prev => ({
      ...prev,
      [tenantId]: !prev[tenantId]
    }));
  };

  const filteredTenants = (data?.tenants || []).filter(tenant => {
    const matchesSearch = 
      tenant.name.toLowerCase().includes(searchQuery.toLowerCase()) ||
      tenant.primaryAdminEmail.toLowerCase().includes(searchQuery.toLowerCase()) ||
      tenant.id.toLowerCase().includes(searchQuery.toLowerCase()) ||
      tenant.childWorkspaces.some(c => c.name.toLowerCase().includes(searchQuery.toLowerCase()));

    if (!matchesSearch) return false;

    if (filterType === 'msp') return tenant.isMspAccount;
    if (filterType === 'single') return !tenant.isMspAccount;
    return true;
  });

  if (!adminUser.isServerAdmin) {
    return (
      <div className="p-8 text-center text-slate-400 font-sans">
        You do not have global server administrator privileges to view this directory.
      </div>
    );
  }

  return (
    <div className="w-full space-y-6 pb-12 font-sans">
      {/* Top Header */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <div className="flex items-center gap-2.5">
            <div className="p-2 rounded-xl bg-sky-500/10 border border-sky-500/20 text-sky-400">
              <Building2 size={22} />
            </div>
            <div>
              <h2 className="text-2xl font-bold tracking-tight" style={{ color: 'var(--text-primary)' }}>
                Registered Organizations Directory
              </h2>
              <p className="text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>
                Server-wide tenant registry, license allocation, and hierarchical MSP workspace visibility.
              </p>
            </div>
          </div>
        </div>

        <button
          type="button"
          onClick={loadData}
          disabled={loading}
          className="px-4 py-2 bg-slate-800 hover:bg-slate-700 text-slate-200 rounded-xl font-bold text-xs transition-colors flex items-center gap-1.5 cursor-pointer shadow-xs border border-slate-700 disabled:opacity-50 self-start sm:self-auto"
        >
          <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
          <span>Refresh Directory</span>
        </button>
      </div>

      {error && (
        <div className="p-4 rounded-xl text-xs bg-rose-500/10 text-rose-400 border border-rose-500/20">
          {error}
        </div>
      )}

      {/* KPI Overview Cards */}
      {data && (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
          <div
            className="p-5 rounded-2xl border shadow-xs space-y-2"
            style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
          >
            <div className="flex items-center justify-between">
              <span className="text-[10px] font-bold uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                TOTAL ORGANIZATIONS
              </span>
              <div className="p-1.5 rounded-lg bg-sky-500/10 text-sky-400">
                <Building2 size={16} />
              </div>
            </div>
            <div className="text-2xl font-bold font-mono" style={{ color: 'var(--text-primary)' }}>
              {data.totalOrganizations}
            </div>
            <div className="text-[11px] flex items-center gap-1.5" style={{ color: 'var(--text-muted)' }}>
              <span className="font-semibold text-sky-400">{data.totalRootOrganizations} Root</span>
              <span>•</span>
              <span>{data.totalChildOrganizations} Sub-Workspaces</span>
            </div>
          </div>

          <div
            className="p-5 rounded-2xl border shadow-xs space-y-2"
            style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
          >
            <div className="flex items-center justify-between">
              <span className="text-[10px] font-bold uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                MSP PROVIDERS
              </span>
              <div className="p-1.5 rounded-lg bg-indigo-500/10 text-indigo-400">
                <Layers size={16} />
              </div>
            </div>
            <div className="text-2xl font-bold font-mono text-indigo-400">
              {data.totalMspProviders}
            </div>
            <div className="text-[11px]" style={{ color: 'var(--text-muted)' }}>
              Multi-tenant partner accounts
            </div>
          </div>

          <div
            className="p-5 rounded-2xl border shadow-xs space-y-2"
            style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
          >
            <div className="flex items-center justify-between">
              <span className="text-[10px] font-bold uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                SINGLE-TENANT ACCOUNTS
              </span>
              <div className="p-1.5 rounded-lg bg-emerald-500/10 text-emerald-400">
                <ShieldCheck size={16} />
              </div>
            </div>
            <div className="text-2xl font-bold font-mono text-emerald-400">
              {data.totalSingleTenants}
            </div>
            <div className="text-[11px]" style={{ color: 'var(--text-muted)' }}>
              Standard business licenses
            </div>
          </div>

          <div
            className="p-5 rounded-2xl border shadow-xs space-y-2"
            style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
          >
            <div className="flex items-center justify-between">
              <span className="text-[10px] font-bold uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                MANAGED FLEET
              </span>
              <div className="p-1.5 rounded-lg bg-amber-500/10 text-amber-400">
                <Monitor size={16} />
              </div>
            </div>
            <div className="text-2xl font-bold font-mono text-amber-400">
              {data.totalDevices} PCs
            </div>
            <div className="text-[11px]" style={{ color: 'var(--text-muted)' }}>
              {data.totalUsers} registered staff &amp; technicians
            </div>
          </div>
        </div>
      )}

      {/* Filter and Search Bar */}
      <div
        className="p-4 rounded-2xl border shadow-xs flex flex-col sm:flex-row items-center justify-between gap-3"
        style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
      >
        <div className="relative w-full sm:w-96">
          <Search size={15} className="absolute left-3.5 top-1/2 -translate-y-1/2 text-slate-400" />
          <input
            type="text"
            value={searchQuery}
            onChange={e => setSearchQuery(e.target.value)}
            placeholder="Search organizations by name, admin email, or ID..."
            className="w-full pl-9 pr-4 py-2 rounded-xl text-xs focus:outline-none focus:ring-2 focus:ring-sky-500 transition-all font-sans"
            style={{
              backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))',
              border: '1px solid var(--border)',
              color: 'var(--text-primary)'
            }}
          />
        </div>

        <div className="flex items-center gap-1.5 w-full sm:w-auto overflow-x-auto">
          <button
            type="button"
            onClick={() => setFilterType('all')}
            className={`px-3 py-1.5 rounded-lg text-xs font-semibold transition-colors cursor-pointer shrink-0 ${
              filterType === 'all'
                ? 'bg-sky-600 text-white'
                : 'hover:bg-slate-500/10 text-slate-400'
            }`}
          >
            All Accounts ({data?.tenants.length || 0})
          </button>
          <button
            type="button"
            onClick={() => setFilterType('msp')}
            className={`px-3 py-1.5 rounded-lg text-xs font-semibold transition-colors cursor-pointer shrink-0 ${
              filterType === 'msp'
                ? 'bg-indigo-600 text-white'
                : 'hover:bg-slate-500/10 text-slate-400'
            }`}
          >
            MSP Providers ({data?.totalMspProviders || 0})
          </button>
          <button
            type="button"
            onClick={() => setFilterType('single')}
            className={`px-3 py-1.5 rounded-lg text-xs font-semibold transition-colors cursor-pointer shrink-0 ${
              filterType === 'single'
                ? 'bg-emerald-600 text-white'
                : 'hover:bg-slate-500/10 text-slate-400'
            }`}
          >
            Single Tenants ({data?.totalSingleTenants || 0})
          </button>
        </div>
      </div>

      {/* Tenants Table / Cards List */}
      <div className="space-y-4">
        {loading ? (
          <div className="p-12 text-center text-xs" style={{ color: 'var(--text-muted)' }}>
            <RefreshCw size={20} className="animate-spin mx-auto mb-2 text-sky-400" />
            Loading registered organizations directory...
          </div>
        ) : filteredTenants.length === 0 ? (
          <div
            className="p-12 text-center rounded-2xl border text-xs"
            style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)', color: 'var(--text-muted)' }}
          >
            No organizations match your current search or filter criteria.
          </div>
        ) : (
          filteredTenants.map(tenant => {
            const isExpanded = expandedTenants[tenant.id];
            const hasChildren = tenant.childWorkspaces.length > 0;

            return (
              <div
                key={tenant.id}
                className="rounded-2xl border shadow-xs overflow-hidden transition-all"
                style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
              >
                {/* Main Tenant Row */}
                <div className="p-5 flex flex-col lg:flex-row lg:items-center justify-between gap-4">
                  <div className="flex items-start gap-3.5 min-w-0">
                    <div className={`p-2.5 rounded-xl shrink-0 mt-0.5 ${
                      tenant.isMspAccount 
                        ? 'bg-indigo-500/10 text-indigo-400 border border-indigo-500/20' 
                        : 'bg-emerald-500/10 text-emerald-400 border border-emerald-500/20'
                    }`}>
                      {tenant.isMspAccount ? <Layers size={20} /> : <Building2 size={20} />}
                    </div>

                    <div className="space-y-1 min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <h3 className="font-bold text-sm sm:text-base truncate" style={{ color: 'var(--text-primary)' }}>
                          {tenant.name}
                        </h3>

                        {tenant.isDefault && (
                          <span className="text-[9px] px-2 py-0.5 bg-slate-500/20 text-slate-300 rounded font-mono font-bold uppercase">
                            Server Primary
                          </span>
                        )}

                        {tenant.isMspAccount ? (
                          <span className="text-[10px] px-2.5 py-0.5 bg-indigo-500/15 text-indigo-400 border border-indigo-500/30 rounded-md font-mono font-bold flex items-center gap-1">
                            <Sparkles size={11} />
                            MSP Multi-Tenant Provider
                          </span>
                        ) : (
                          <span className="text-[10px] px-2.5 py-0.5 bg-emerald-500/15 text-emerald-400 border border-emerald-500/30 rounded-md font-mono font-bold flex items-center gap-1">
                            <CheckCircle2 size={11} />
                            Single-Tenant Business
                          </span>
                        )}
                      </div>

                      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs" style={{ color: 'var(--text-muted)' }}>
                        <span className="font-mono text-[11px] opacity-75">ID: {tenant.id}</span>
                        <span>•</span>
                        <span>Admin: <strong style={{ color: 'var(--text-primary)' }}>{tenant.primaryAdminEmail}</strong></span>
                      </div>
                    </div>
                  </div>

                  {/* Right Metrics & Expand Action */}
                  <div className="flex items-center justify-between lg:justify-end gap-6 pt-3 lg:pt-0 border-t lg:border-t-0" style={{ borderColor: 'var(--border)' }}>
                    <div className="flex items-center gap-5 text-right">
                      <div>
                        <div className="text-[10px] font-bold uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                          DEVICES
                        </div>
                        <div className="text-sm font-bold font-mono text-sky-400">
                          {tenant.deviceCount} PCs
                        </div>
                      </div>

                      <div>
                        <div className="text-[10px] font-bold uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>
                          USERS
                        </div>
                        <div className="text-sm font-bold font-mono" style={{ color: 'var(--text-primary)' }}>
                          {tenant.userCount}
                        </div>
                      </div>

                      {tenant.isMspAccount && (
                        <div>
                          <div className="text-[10px] font-bold uppercase tracking-wider text-indigo-400">
                            SUB-ORGS
                          </div>
                          <div className="text-sm font-bold font-mono text-indigo-400">
                            {tenant.childWorkspaces.length}
                          </div>
                        </div>
                      )}
                    </div>

                    {tenant.isMspAccount && hasChildren && (
                      <button
                        type="button"
                        onClick={() => toggleExpand(tenant.id)}
                        className={`p-2 rounded-xl border transition-colors cursor-pointer flex items-center gap-1.5 text-xs font-semibold ${
                          isExpanded 
                            ? 'bg-indigo-500/15 border-indigo-500/30 text-indigo-300' 
                            : 'hover:bg-slate-500/10 text-slate-400 border-slate-700/60'
                        }`}
                      >
                        <span className="hidden sm:inline">Sub-Workspaces</span>
                        {isExpanded ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
                      </button>
                    )}
                  </div>
                </div>

                {/* MSP Sub-Organizations Child Tree */}
                {tenant.isMspAccount && isExpanded && (
                  <div 
                    className="p-4 bg-slate-950/40 border-t space-y-2.5 animate-in fade-in duration-150"
                    style={{ borderColor: 'var(--border)' }}
                  >
                    <div className="flex items-center justify-between text-[11px] font-bold uppercase tracking-wider text-indigo-400 pb-1">
                      <span>Sub-Organizations in this MSP Account ({tenant.childWorkspaces.length})</span>
                    </div>

                    {tenant.childWorkspaces.length === 0 ? (
                      <div className="p-4 text-center rounded-xl bg-slate-900/40 border border-slate-800/80 text-xs text-slate-500">
                        No client workspaces created yet under this MSP provider.
                      </div>
                    ) : (
                      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
                        {tenant.childWorkspaces.map(child => (
                          <div
                            key={child.id}
                            className="p-3 rounded-xl bg-slate-900/60 border border-slate-800/90 flex flex-col justify-between gap-2 shadow-2xs"
                          >
                            <div>
                              <div className="flex items-center gap-2">
                                <Building2 size={13} className="text-sky-400 shrink-0" />
                                <span className="font-bold text-xs text-slate-200 truncate">{child.name}</span>
                              </div>
                              <div className="text-[10px] font-mono text-slate-500 mt-1 truncate">
                                ID: {child.id}
                              </div>
                            </div>

                            <div className="flex items-center justify-between text-[11px] pt-1.5 border-t border-slate-800 text-slate-400">
                              <span>Managed Devices:</span>
                              <strong className="text-sky-400 font-mono">{child.deviceCount} PCs</strong>
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                )}
              </div>
            );
          })
        )}
      </div>
    </div>
  );
}
