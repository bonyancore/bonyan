import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import { approveInstance, getApprovalInstance, rejectInstance } from './api';

export function useApprovalInstanceQuery(id: string | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.approvals.detail(user?.tenantId, user?.id, id),
    queryFn: ({ signal }) => getApprovalInstance(id!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && id),
  });
}

export function useApproveInstanceMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  return useMutation({
    mutationFn: (params: { id: string; ifMatchToken: string; comment?: string | null }) =>
      approveInstance(params.id, params.ifMatchToken, params.comment),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.approvals.detail(user?.tenantId, user?.id, variables.id),
      });
      void queryClient.invalidateQueries({
        queryKey: queryKeys.reporting.all(user?.tenantId, user?.id),
      });
    },
  });
}

export function useRejectInstanceMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  return useMutation({
    mutationFn: (params: { id: string; ifMatchToken: string; comment: string }) =>
      rejectInstance(params.id, params.ifMatchToken, params.comment),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.approvals.detail(user?.tenantId, user?.id, variables.id),
      });
      void queryClient.invalidateQueries({
        queryKey: queryKeys.reporting.all(user?.tenantId, user?.id),
      });
    },
  });
}
