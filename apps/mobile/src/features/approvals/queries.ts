import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import type { ApprovalInstanceDto } from '@/core/api/contracts';
import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import {
  approveApprovalInstance,
  fetchApprovalInstance,
  rejectApprovalInstance,
} from './api';

export function useApprovalInstanceQuery(id: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.approvals.instance(user?.tenantId, user?.id, id),
    queryFn: ({ signal }) => fetchApprovalInstance(id!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && user?.id && id),
    staleTime: 15 * 1000,
  });
}

export function useApprovalDecisionMutation(id: string) {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  const onDecisionSuccess = (updated: ApprovalInstanceDto) => {
    queryClient.setQueryData(
      queryKeys.approvals.instance(user?.tenantId, user?.id, id),
      updated,
    );
    void queryClient.invalidateQueries({
      queryKey: queryKeys.purchaseRequests.all(user?.tenantId, user?.id),
    });
    void queryClient.invalidateQueries({
      queryKey: queryKeys.notifications.all(user?.tenantId, user?.id),
    });
  };

  const approve = useMutation({
    mutationFn: (input: { rowVersion: number; comment?: string | null }) =>
      approveApprovalInstance(id, input.rowVersion, input.comment),
    onSuccess: onDecisionSuccess,
  });

  const reject = useMutation({
    mutationFn: (input: { rowVersion: number; comment: string }) =>
      rejectApprovalInstance(id, input.rowVersion, input.comment),
    onSuccess: onDecisionSuccess,
  });

  return { approve, reject };
}
