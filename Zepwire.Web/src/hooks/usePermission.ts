import { usePermissionContext } from '../context/PermissionContext';

/**
 * Returns whether the current user has a specific permission.
 *
 * @example
 * const canDelete = usePermission('inventory:delete');
 * <button disabled={!canDelete} title={!canDelete ? "You don't have permission for this action" : undefined}>
 *   Delete
 * </button>
 */
export function usePermission(permissionId: string): boolean {
  const { hasPermission } = usePermissionContext();
  return hasPermission(permissionId);
}

/**
 * Returns { allowed, disabledProps } — spread disabledProps onto any button
 * to automatically disable it and attach the "no permission" tooltip.
 *
 * @example
 * const { disabledProps } = usePermissionProps('inventory:delete');
 * <button {...disabledProps} onClick={handleDelete}>Delete</button>
 */
export function usePermissionProps(permissionId: string): {
  allowed: boolean;
  disabledProps: {
    disabled?: boolean;
    title?: string;
    style?: React.CSSProperties;
    'aria-disabled'?: boolean;
  };
} {
  const allowed = usePermission(permissionId);
  return {
    allowed,
    disabledProps: allowed
      ? {}
      : {
          disabled: true,
          title: "Your role doesn't have permission for this action",
          'aria-disabled': true,
          style: { opacity: 0.4, cursor: 'not-allowed' },
        },
  };
}
