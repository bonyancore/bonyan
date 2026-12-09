import { useQuery } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import { fetchCurrentUser, fetchMyEntitlements, fetchMyPermissions } from './api';

export function useCurrentUserQuery() {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.auth.me(user?.tenantId, user?.id),
    queryFn: ({ signal }) => fetchCurrentUser(signal),
    enabled: status === 'authenticated' && Boolean(user?.tenantId && user?.id),
    initialData: user ?? undefined,
  });
}

export function useMyPermissionsQuery(projectId?: string | null) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.auth.permissions(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchMyPermissions(projectId ?? undefined, signal),
    enabled: status === 'authenticated' && Boolean(user?.tenantId && user?.id),
    staleTime: 2 * 60 * 1000,
  });
}

export function useMyEntitlementsQuery() {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.auth.entitlements(user?.tenantId),
    queryFn: ({ signal }) => fetchMyEntitlements(signal),
    enabled: status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: 5 * 60 * 1000,
  });
}

export function hasPermission(
  permissions: readonly string[] | null | undefined,
  permissionCode: string,
): boolean {
  if (!permissions) return false;
  return permissions.includes(permissionCode);
}
