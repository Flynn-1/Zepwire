import React from 'react';

export function getSavedSubTab(tab: string): string | undefined {
  try {
    return sessionStorage.getItem(`zepwire_subtab_${tab}`) || undefined;
  } catch {
    return undefined;
  }
}

export function saveSubTab(tab: string, subTab: string): void {
  try {
    sessionStorage.setItem(`zepwire_subtab_${tab}`, subTab);
  } catch {
    return;
  }
}

const DEVICE_TABS = new Set([
  'hardware-details',
  'device-services',
  'device-files',
  'device-software',
  'device-processes',
  'device-registry',
  'device-events',
  'device-tasks',
  'device-health',
  'device-security',
  'device-network',
  'device-logs',
]);

function UnderlineTabsBar({ widths, rightButtonWidth = 'w-28' }: { widths: string[]; rightButtonWidth?: string }) {
  return (
    <div className="border-b border-[var(--border)] flex items-center justify-between gap-4">
      <div className="flex items-center gap-6 overflow-x-auto">
        {widths.map((w, i) => (
          <div key={i} className="pb-2.5 flex items-center gap-2 border-b-2 border-transparent -mb-px shrink-0">
            <div className="w-3.5 h-3.5 rounded-[4px] skeleton-block" />
            <div className={`h-3.5 ${w} rounded-[6px] skeleton-block`} />
          </div>
        ))}
      </div>
      {rightButtonWidth && (
        <div className="pb-2 shrink-0">
          <div className={`h-8 ${rightButtonWidth} rounded-[8px] skeleton-block`} />
        </div>
      )}
    </div>
  );
}

function PillTabsBar({ widths }: { widths: string[] }) {
  return (
    <div className="flex flex-wrap items-center gap-2">
      {widths.map((w, i) => (
        <div key={i} className={`h-8 ${w} rounded-xl skeleton-block shrink-0`} />
      ))}
    </div>
  );
}

function KpiRow({ count = 4 }: { count?: number }) {
  const cols =
    count === 3
      ? 'grid-cols-1 sm:grid-cols-3'
      : count === 2
        ? 'grid-cols-1 sm:grid-cols-2'
        : 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-4';
  return (
    <div className={`grid ${cols} gap-4`}>
      {Array.from({ length: count }).map((_, i) => (
        <div
          key={i}
          className="rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-4 space-y-3"
        >
          <div className="flex items-center justify-between">
            <div className="h-3 w-24 rounded-[6px] skeleton-block" />
            <div className="w-2 h-2 rounded-full skeleton-block" />
          </div>
          <div className="h-7 w-16 rounded-[8px] skeleton-block" />
          <div className="h-3 w-36 rounded-[6px] skeleton-block" />
        </div>
      ))}
    </div>
  );
}

function IntegratedTableCard({
  rows = 6,
  withCheckbox = false,
  withAvatar = false,
  filters = 2,
  columns = 4,
  mono = false,
  showCount = true,
}: {
  rows?: number;
  withCheckbox?: boolean;
  withAvatar?: boolean;
  filters?: number;
  columns?: number;
  mono?: boolean;
  showCount?: boolean;
}) {
  return (
    <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden shadow-xs">
      <div className="px-4 py-3 border-b border-[var(--border)] flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
        <div className="h-9 w-full max-w-md rounded-lg skeleton-block" />
        <div className="flex flex-wrap items-center gap-2.5 shrink-0">
          {Array.from({ length: filters }).map((_, i) => (
            <div key={i} className={`h-9 ${i === 0 ? 'w-44' : 'w-36'} rounded-lg skeleton-block`} />
          ))}
          {showCount && <div className="h-3.5 w-14 rounded-[6px] skeleton-block" />}
        </div>
      </div>

      <div className="px-4 py-2.5 border-b border-[var(--border)] flex items-center gap-4">
        {withCheckbox && <div className="w-4 h-4 rounded-[4px] skeleton-block shrink-0" />}
        <div className="h-3 w-28 rounded-[6px] skeleton-block" />
        {columns >= 3 && <div className="h-3 w-20 rounded-[6px] skeleton-block hidden sm:block ml-auto" />}
        {columns >= 4 && <div className="h-3 w-16 rounded-[6px] skeleton-block hidden md:block" />}
        {columns >= 5 && <div className="h-3 w-20 rounded-[6px] skeleton-block hidden lg:block" />}
        <div className="h-3 w-14 rounded-[6px] skeleton-block ml-auto sm:ml-0" />
      </div>

      <div className="divide-y divide-[var(--border)]">
        {Array.from({ length: rows }).map((_, row) => (
          <div key={row} className="px-4 py-3 flex items-center justify-between gap-4">
            <div className="flex items-center gap-3 flex-1 min-w-0">
              {withCheckbox && <div className="w-4 h-4 rounded-[4px] skeleton-block shrink-0" />}
              {withAvatar ? (
                <div className="w-8 h-8 rounded-full skeleton-block shrink-0" />
              ) : (
                <div className="w-2.5 h-2.5 rounded-full skeleton-block shrink-0" />
              )}
              <div className="space-y-1.5 min-w-0">
                <div className={`h-3.5 ${mono ? 'w-72 max-w-[65vw]' : 'w-40 max-w-full'} rounded-[6px] skeleton-block`} />
                {withAvatar && <div className="h-2.5 w-48 max-w-full rounded-[6px] skeleton-block" />}
              </div>
            </div>
            {columns >= 3 && <div className="h-5 w-24 rounded-full skeleton-block hidden sm:block shrink-0" />}
            {columns >= 4 && <div className="h-5 w-20 rounded-full skeleton-block hidden md:block shrink-0" />}
            {columns >= 5 && <div className="h-3.5 w-24 rounded-[6px] skeleton-block hidden lg:block shrink-0" />}
            <div className="h-7 w-16 rounded-lg skeleton-block shrink-0" />
          </div>
        ))}
      </div>
    </div>
  );
}

function CardGridSkeleton({ count = 6, cols = 'sm:grid-cols-2 lg:grid-cols-3' }: { count?: number; cols?: string }) {
  return (
    <div className={`grid grid-cols-1 ${cols} gap-4`}>
      {Array.from({ length: count }).map((_, i) => (
        <div
          key={i}
          className="rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-5 space-y-3"
        >
          <div className="flex items-center gap-3">
            <div className="w-9 h-9 rounded-[10px] skeleton-block shrink-0" />
            <div className="space-y-1.5 flex-1">
              <div className="h-4 w-32 rounded-[6px] skeleton-block" />
              <div className="h-3 w-20 rounded-[6px] skeleton-block" />
            </div>
          </div>
          <div className="h-3 w-full rounded-[6px] skeleton-block" />
          <div className="h-8 w-28 rounded-[8px] skeleton-block" />
        </div>
      ))}
    </div>
  );
}

function FormCardSkeleton({ fields = 4 }: { fields?: number }) {
  return (
    <div className="rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-6 space-y-5">
      <div className="space-y-1.5">
        <div className="h-5 w-44 rounded-[8px] skeleton-block" />
        <div className="h-3 w-72 max-w-full rounded-[6px] skeleton-block" />
      </div>
      <div className="space-y-4">
        {Array.from({ length: fields }).map((_, i) => (
          <div key={i} className="space-y-1.5">
            <div className="h-3 w-24 rounded-[6px] skeleton-block" />
            <div className="h-9 w-full max-w-md rounded-lg skeleton-block" />
          </div>
        ))}
      </div>
      <div className="h-9 w-32 rounded-lg skeleton-block" />
    </div>
  );
}

function UserManagementSkeleton({ subTab }: { subTab?: string }) {
  const active = subTab || 'members';
  return (
    <div className="space-y-6 pb-8">
      <UnderlineTabsBar
        widths={['w-14', 'w-28', 'w-14', 'w-12']}
        rightButtonWidth={active === 'members' ? 'w-24' : active === 'policies' ? 'w-28' : 'w-24'}
      />
      {active === 'rbac' ? (
        <div className="grid grid-cols-1 lg:grid-cols-[240px_1fr] gap-4">
          <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] p-3 space-y-2">
            {Array.from({ length: 6 }).map((_, i) => (
              <div key={i} className="h-9 w-full rounded-lg skeleton-block" />
            ))}
          </div>
          <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden">
            <div className="px-4 py-3 border-b border-[var(--border)] flex items-center justify-between">
              <div className="h-4 w-44 rounded-[6px] skeleton-block" />
              <div className="h-8 w-28 rounded-lg skeleton-block" />
            </div>
            <div className="divide-y divide-[var(--border)]">
              {Array.from({ length: 8 }).map((_, i) => (
                <div key={i} className="px-4 py-3 flex items-center justify-between gap-4">
                  <div className="h-3.5 w-36 rounded-[6px] skeleton-block" />
                  <div className="flex items-center gap-3">
                    {Array.from({ length: 4 }).map((__, c) => (
                      <div key={c} className="h-5 w-12 rounded-md skeleton-block" />
                    ))}
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>
      ) : active === 'policies' ? (
        <CardGridSkeleton count={3} cols="sm:grid-cols-2 lg:grid-cols-3" />
      ) : active === 'events' ? (
        <IntegratedTableCard rows={7} filters={1} columns={4} mono />
      ) : (
        <div className="border border-[var(--border)] rounded-xl bg-[var(--bg-surface)] overflow-hidden shadow-xs">
          <div className="px-4 py-3 border-b border-[var(--border)] flex flex-col md:flex-row items-stretch md:items-center justify-between gap-3">
            <div className="h-9 w-full max-w-md rounded-lg skeleton-block" />
            <div className="flex flex-wrap items-center gap-2.5 shrink-0">
              <div className="h-9 w-44 rounded-lg skeleton-block" />
              <div className="h-9 w-36 rounded-lg skeleton-block" />
              <div className="h-3.5 w-14 rounded-[6px] skeleton-block" />
            </div>
          </div>
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="border-b border-[var(--border)] bg-[var(--bg-app)]/60">
                  <th className="py-2.5 px-4"><div className="h-3 w-12 rounded-[6px] skeleton-block" /></th>
                  <th className="py-2.5 px-3"><div className="h-3 w-12 rounded-[6px] skeleton-block" /></th>
                  <th className="py-2.5 px-3"><div className="h-3 w-10 rounded-[6px] skeleton-block" /></th>
                  <th className="py-2.5 px-3"><div className="h-3 w-8 rounded-[6px] skeleton-block" /></th>
                  <th className="py-2.5 px-3 hidden sm:table-cell"><div className="h-3 w-14 rounded-[6px] skeleton-block" /></th>
                  <th className="py-2.5 px-4"><div className="h-3 w-14 rounded-[6px] skeleton-block ml-auto" /></th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border)]">
                {Array.from({ length: 6 }).map((_, row) => (
                  <tr key={row}>
                    <td className="py-3 px-4"><div className="h-3.5 w-28 rounded-[6px] skeleton-block" /></td>
                    <td className="py-3 px-3"><div className="h-3.5 w-44 rounded-[6px] skeleton-block" /></td>
                    <td className="py-3 px-3"><div className="h-5 w-28 rounded-full skeleton-block" /></td>
                    <td className="py-3 px-3"><div className="h-5 w-16 rounded-full skeleton-block" /></td>
                    <td className="py-3 px-3 hidden sm:table-cell"><div className="h-3.5 w-8 rounded-[6px] skeleton-block" /></td>
                    <td className="py-3 px-4"><div className="h-7 w-16 rounded-lg skeleton-block ml-auto" /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  );
}

function AccountSkeleton({ subTab }: { subTab?: string }) {
  const active = subTab || 'profile';
  const renderPanel = () => {
    if (active === 'appearance') {
      return (
        <div className="space-y-6">
          <div className="space-y-1.5">
            <div className="h-5 w-44 rounded-[8px] skeleton-block" />
            <div className="h-3 w-64 rounded-[6px] skeleton-block" />
          </div>
          <div className="flex flex-wrap gap-6">
            {[2, 3, 1, 2, 2, 2].map((swatches, g) => (
              <div key={g} className="space-y-2.5">
                <div className="h-3 w-20 rounded-[6px] skeleton-block" />
                <div className="flex gap-3">
                  {Array.from({ length: swatches }).map((_, s) => (
                    <div key={s} className="space-y-1.5">
                      <div className="w-24 h-16 rounded-xl skeleton-block" />
                      <div className="h-3 w-12 mx-auto rounded-[6px] skeleton-block" />
                    </div>
                  ))}
                </div>
              </div>
            ))}
          </div>
        </div>
      );
    }
    if (active === '2fa') {
      return (
        <div className="space-y-4">
          <div className="space-y-1.5">
            <div className="h-5 w-52 rounded-[8px] skeleton-block" />
            <div className="h-3 w-80 max-w-full rounded-[6px] skeleton-block" />
          </div>
          {[0, 1, 2].map((row) => (
            <div key={row} className="rounded-xl border border-[var(--border)] p-4 flex items-center justify-between gap-4">
              <div className="flex items-center gap-3">
                <div className="w-9 h-9 rounded-[10px] skeleton-block shrink-0" />
                <div className="space-y-1.5">
                  <div className="h-4 w-36 rounded-[6px] skeleton-block" />
                  <div className="h-3 w-52 max-w-[45vw] rounded-[6px] skeleton-block" />
                </div>
              </div>
              <div className="h-8 w-24 rounded-lg skeleton-block shrink-0" />
            </div>
          ))}
        </div>
      );
    }
    return (
      <div className="space-y-5">
        <div className="space-y-1.5">
          <div className="h-5 w-40 rounded-[8px] skeleton-block" />
          <div className="h-3 w-64 max-w-full rounded-[6px] skeleton-block" />
        </div>
        <div className="space-y-4">
          {Array.from({ length: active === 'personal-data' ? 2 : 3 }).map((_, i) => (
            <div key={i} className="space-y-1.5">
              <div className="h-3 w-24 rounded-[6px] skeleton-block" />
              <div className="h-9 w-full max-w-md rounded-lg skeleton-block" />
            </div>
          ))}
        </div>
        <div className="h-9 w-32 rounded-lg skeleton-block" />
      </div>
    );
  };

  return (
    <div className="grid grid-cols-1 md:grid-cols-4 gap-8">
      <div className="flex flex-col gap-1.5 md:col-span-1">
        {[0, 1, 2, 3, 4, 5].map((i) => (
          <div key={i} className="h-9 w-full rounded skeleton-block" />
        ))}
      </div>
      <div className="md:col-span-3 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-6 shadow-sm min-h-[380px]">
        {renderPanel()}
      </div>
    </div>
  );
}

function DashboardSkeleton() {
  return (
    <div className="w-full space-y-6 pb-12">
      <div className="flex flex-wrap items-center justify-end gap-2.5">
        <div className="h-9 w-32 rounded-lg skeleton-block" />
        <div className="h-9 w-36 rounded-lg skeleton-block" />
      </div>
      <KpiRow count={4} />
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
        <div className="lg:col-span-7 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-5 space-y-5">
          <div className="flex items-center justify-between pb-4 border-b border-[var(--border)]">
            <div className="h-4 w-48 rounded-[6px] skeleton-block" />
            <div className="h-4 w-28 rounded-[6px] skeleton-block" />
          </div>
          <div className="h-2.5 w-full rounded-full skeleton-block" />
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            {[0, 1, 2, 3].map((i) => (
              <div key={i} className="rounded-lg border border-[var(--border)] p-3 flex items-center justify-between">
                <div className="space-y-1.5">
                  <div className="h-3.5 w-32 rounded-[6px] skeleton-block" />
                  <div className="h-2.5 w-24 rounded-[6px] skeleton-block" />
                </div>
                <div className="h-5 w-10 rounded-[6px] skeleton-block" />
              </div>
            ))}
          </div>
        </div>
        <div className="lg:col-span-5 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-5 space-y-3">
          <div className="h-4 w-36 rounded-[6px] skeleton-block" />
          {[0, 1, 2, 3, 4].map((i) => (
            <div key={i} className="h-9 w-full rounded-lg skeleton-block" />
          ))}
        </div>
      </div>
    </div>
  );
}

function DeviceViewSkeleton({ tab }: { tab: string }) {
  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div className="flex items-center gap-3">
          <div className="h-8 w-8 rounded-lg skeleton-block" />
          <div className="space-y-1.5">
            <div className="h-5 w-48 rounded-[8px] skeleton-block" />
            <div className="h-3 w-64 rounded-[6px] skeleton-block" />
          </div>
        </div>
        <div className="flex items-center gap-2">
          <div className="h-8 w-24 rounded-lg skeleton-block" />
          <div className="h-8 w-28 rounded-lg skeleton-block" />
        </div>
      </div>
      <UnderlineTabsBar widths={['w-16', 'w-16', 'w-14', 'w-16', 'w-16', 'w-14', 'w-16']} rightButtonWidth="" />
      {tab === 'hardware-details' ? (
        <>
          <KpiRow count={4} />
          <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
            <FormCardSkeleton fields={4} />
            <FormCardSkeleton fields={4} />
          </div>
        </>
      ) : tab === 'device-health' || tab === 'device-security' ? (
        <>
          <KpiRow count={4} />
          <CardGridSkeleton count={4} cols="sm:grid-cols-2" />
        </>
      ) : tab === 'device-registry' ? (
        <div className="grid grid-cols-1 lg:grid-cols-[260px_1fr] gap-4">
          <div className="rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-4 space-y-2.5">
            {Array.from({ length: 8 }).map((_, i) => (
              <div key={i} className="h-4 w-full rounded-[6px] skeleton-block" />
            ))}
          </div>
          <IntegratedTableCard rows={6} filters={1} columns={3} showCount={false} />
        </div>
      ) : tab === 'device-network' ? (
        <div className="rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-4 space-y-2.5">
          {Array.from({ length: 10 }).map((_, i) => (
            <div key={i} className={`h-3.5 ${i % 3 === 0 ? 'w-5/6' : 'w-2/3'} rounded-[6px] skeleton-block`} />
          ))}
        </div>
      ) : (
        <IntegratedTableCard
          rows={7}
          withCheckbox={tab === 'device-files'}
          filters={2}
          columns={4}
          mono={tab === 'device-logs' || tab === 'device-events'}
        />
      )}
    </div>
  );
}

export function PageSkeleton({ tab, subTab }: { tab: string; subTab?: string }) {
  const renderBody = () => {
    if (tab === 'account') {
      return <AccountSkeleton subTab={subTab} />;
    }

    if (tab === 'user-management') {
      return <UserManagementSkeleton subTab={subTab} />;
    }

    if (tab === 'dashboard') {
      return <DashboardSkeleton />;
    }

    if (DEVICE_TABS.has(tab)) {
      return <DeviceViewSkeleton tab={tab} />;
    }

    switch (tab) {
      case 'inventory':
        return <IntegratedTableCard rows={8} withCheckbox filters={3} columns={5} />;

      case 'groups':
        return (
          <div className="space-y-5">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="h-9 w-full max-w-sm rounded-lg skeleton-block" />
              <div className="h-9 w-32 rounded-lg skeleton-block" />
            </div>
            <CardGridSkeleton count={6} />
          </div>
        );

      case 'organization':
        return (
          <div className="space-y-5">
            <PillTabsBar widths={['w-36', 'w-40', 'w-24', 'w-24']} />
            {subTab === 'api-keys' || subTab === 'members' ? (
              <IntegratedTableCard rows={5} withAvatar={subTab === 'members'} filters={1} columns={4} />
            ) : (
              <FormCardSkeleton fields={4} />
            )}
          </div>
        );

      case 'server-config':
        return (
          <div className="space-y-5">
            <PillTabsBar widths={['w-24', 'w-40', 'w-36', 'w-32', 'w-28']} />
            <FormCardSkeleton fields={5} />
          </div>
        );

      case 'scripts':
        return (
          <div className="grid grid-cols-1 lg:grid-cols-[280px_1fr] gap-4">
            <div className="rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-4 space-y-2.5">
              <div className="h-9 w-full rounded-lg skeleton-block" />
              {Array.from({ length: 6 }).map((_, i) => (
                <div key={i} className="h-11 w-full rounded-lg skeleton-block" />
              ))}
            </div>
            <div className="rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-5 space-y-4">
              <div className="flex items-center justify-between">
                <div className="h-6 w-56 rounded-[8px] skeleton-block" />
                <div className="h-8 w-24 rounded-lg skeleton-block" />
              </div>
              <div className="h-72 w-full rounded-lg skeleton-block" />
            </div>
          </div>
        );

      case 'remote-control':
        return (
          <div className="space-y-6">
            <div className="max-w-xl rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-6 space-y-4">
              <div className="h-5 w-48 rounded-[8px] skeleton-block" />
              <div className="h-10 w-full rounded-lg skeleton-block" />
              <div className="h-10 w-36 rounded-lg skeleton-block" />
            </div>
            <IntegratedTableCard rows={4} filters={1} columns={3} />
          </div>
        );

      case 'downloads':
      case 'deploy':
        return <CardGridSkeleton count={3} cols="sm:grid-cols-2 lg:grid-cols-3" />;

      case 'audit-logs':
      case 'server-logs':
        return <IntegratedTableCard rows={9} filters={2} columns={4} mono={tab === 'server-logs'} />;

      case 'server-tenants':
        return (
          <div className="space-y-5">
            <KpiRow count={3} />
            <IntegratedTableCard rows={6} filters={1} columns={4} />
          </div>
        );

      case 'self-service-apps':
        return (
          <div className="space-y-5">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="h-9 w-full max-w-sm rounded-lg skeleton-block" />
              <div className="h-9 w-32 rounded-lg skeleton-block" />
            </div>
            <CardGridSkeleton count={6} />
          </div>
        );

      case 'software-management':
      case 'mdm':
      case 'patching':
      case 'remediation':
      case 'webhooks':
        return (
          <div className="space-y-5">
            <KpiRow count={3} />
            <IntegratedTableCard rows={6} filters={2} columns={4} />
          </div>
        );

      case 'about':
        return (
          <div className="max-w-2xl">
            <FormCardSkeleton fields={4} />
          </div>
        );

      default:
        return (
          <div className="space-y-6">
            <KpiRow count={4} />
            <IntegratedTableCard rows={5} filters={2} columns={4} />
          </div>
        );
    }
  };

  return (
    <div
      className="space-y-6"
      role="status"
      aria-live="polite"
      aria-label="Loading page content"
    >
      {renderBody()}
    </div>
  );
}
