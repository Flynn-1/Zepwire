import React, { createContext, useContext, useMemo } from 'react';
import { AdminUser } from '../types';
import { resolvePermissions } from '../lib/permissions';

interface PermissionsConfig {
  roles: string[];
  permissions: Record<string, string[]>;
}

interface PermissionContextValue {
  hasPermission: (id: string) => boolean;
  isServerAdmin: boolean;
}

const PermissionContext = createContext<PermissionContextValue>({
  hasPermission: () => false,
  isServerAdmin: false,
});

interface PermissionProviderProps {
  children: React.ReactNode;
  user: AdminUser | null;
  permissionsConfig: PermissionsConfig | null;
}

export function PermissionProvider({ children, user, permissionsConfig }: PermissionProviderProps) {
  const value = useMemo<PermissionContextValue>(() => {
    if (!user) {
      // Not logged in — deny everything
      return { hasPermission: () => false, isServerAdmin: false };
    }

    const userRole = (user.role || '').trim().toLowerCase();
    const isServerAdmin = !!user.isServerAdmin ||
      userRole === 'server administrator' ||
      userRole === 'system administrator' ||
      userRole === 'msp administrator';
    const allowed = resolvePermissions(user.role, isServerAdmin, permissionsConfig);

    return {
      hasPermission: (id: string) => allowed.has(id),
      isServerAdmin,
    };
  }, [user, permissionsConfig]);

  return (
    <PermissionContext.Provider value={value}>
      {children}
    </PermissionContext.Provider>
  );
}

// eslint-disable-next-line react-refresh/only-export-components
export function usePermissionContext() {
  return useContext(PermissionContext);
}
