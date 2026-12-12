import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import type { ApiResponse } from '@/core/api/client';
import { queryKeys } from '@/core/query/keys';
import { hasPermission, useMyPermissionsQuery } from '@/features/auth/queries';

import { cancelSiteRequest, getSiteRequest, listSiteRequests } from './api';
import type { SiteRequestDto } from './model';

export function useSiteRequestsQuery(projectId: string | null | undefined) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);
  const permissionsQuery = useMyPermissionsQuery(projectId);
  const permissions = permissionsQuery.data?.permissions ?? user?.permissions ?? [];
  const canView = hasPermission(permissions, 'planning.site_request.view');

  return useQuery({
    queryKey: queryKeys.siteRequests.list(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => listSiteRequests(projectId!, signal).then((response) => response.data),
    enabled:
      status === 'authenticated' &&
      Boolean(user?.tenantId && user?.id && projectId) &&
      canView,
    staleTime: 30 * 1000,
  });
}

export function useSiteRequestQuery(id: string | null | undefined) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.siteRequests.detail(user?.tenantId, user?.id, id),
    queryFn: ({ signal }) => getSiteRequest(id!, signal),
    enabled: status === 'authenticated' && Boolean(user?.tenantId && user?.id && id),
    staleTime: 15 * 1000,
  });
}

export function useCancelSiteRequestMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  return useMutation({
    mutationFn: (input: { id: string; etag: string; reason: string }) =>
      cancelSiteRequest(input.id, input.etag, input.reason),
    onSuccess: (response) => {
      const detailKey = queryKeys.siteRequests.detail(
        user?.tenantId,
        user?.id,
        response.data.id,
      );
      queryClient.setQueryData<ApiResponse<SiteRequestDto>>(detailKey, response);
      void queryClient.invalidateQueries({
        queryKey: queryKeys.siteRequests.all(user?.tenantId, user?.id, response.data.projectId),
      });
    },
  });
}

export function useInvalidateSiteRequests() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  return (projectId: string) =>
    queryClient.invalidateQueries({
      queryKey: queryKeys.siteRequests.all(user?.tenantId, user?.id, projectId),
    });
}
