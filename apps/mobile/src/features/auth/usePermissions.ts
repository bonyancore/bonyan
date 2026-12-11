import { useMemo } from 'react';

import { useAuthStore } from '@/core/auth/session-store';
import { useFieldContextStore } from '@/features/context/store';

import { isModuleEnabled, isModuleReadOnly } from '@/features/shell/visibility';

import { hasPermission, useMyEntitlementsQuery, useMyPermissionsQuery } from './queries';

export function usePermissions() {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);
  const selectedProjectId = useFieldContextStore((s) => s.selectedProjectId);

  const permissionsQuery = useMyPermissionsQuery(selectedProjectId);

  const permissions = useMemo(
    () => permissionsQuery.data?.permissions ?? user?.permissions ?? [],
    [permissionsQuery.data?.permissions, user?.permissions],
  );

  return useMemo(
    () => ({
      permissions,
      isLoading: status === 'authenticated' && permissionsQuery.isLoading,
      has: (code: string) => hasPermission(permissions, code),
      hasAny: (...codes: string[]) => codes.some((code) => hasPermission(permissions, code)),
    }),
    [permissions, permissionsQuery.isLoading, status],
  );
}

export function useEntitlement(moduleCode: string) {
  const status = useAuthStore((s) => s.status);
  const entitlementsQuery = useMyEntitlementsQuery();

  const module = entitlementsQuery.data?.modules.find((item) => item.moduleCode === moduleCode);

  return useMemo(
    () => ({
      isLoading: status === 'authenticated' && entitlementsQuery.isLoading,
      isEnabled: isModuleEnabled(module ? String(module.effectiveStatus) : null),
      isReadOnly: isModuleReadOnly(module ? String(module.effectiveStatus) : null),
    }),
    [entitlementsQuery.isLoading, module, status],
  );
}
