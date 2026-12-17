import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import {
  acknowledgeReportingException,
  fetchApprovalBacklog,
  fetchProjectDashboard,
  fetchReportingExceptions,
  fetchTradeScorecard,
  fetchTradeScorecardRow,
} from './api';

export function useProjectDashboardQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.reporting.dashboard(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchProjectDashboard(projectId!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 45_000,
  });
}

export function useTradeScorecardQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.reporting.tradeScorecard(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchTradeScorecard(projectId!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 45_000,
  });
}

export function useTradeScorecardRowQuery(
  projectId: string | null | undefined,
  workPackageId: string | null | undefined,
  enabled = true,
) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.reporting.tradeRow(user?.tenantId, user?.id, projectId, workPackageId),
    queryFn: ({ signal }) => fetchTradeScorecardRow(projectId!, workPackageId!, signal),
    enabled:
      enabled &&
      status === 'authenticated' &&
      Boolean(user?.tenantId && projectId && workPackageId),
    staleTime: 45_000,
  });
}

export function useReportingExceptionsQuery(projectId?: string | null, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.reporting.exceptions(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) =>
      fetchReportingExceptions({ projectId, state: 'open', limit: 25 }, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: 30_000,
  });
}

export function useAcknowledgeExceptionMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  return useMutation({
    mutationFn: (params: { id: string; rowVersion: number | string }) =>
      acknowledgeReportingException(params.id, params.rowVersion),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.reporting.all(user?.tenantId, user?.id),
      });
    },
  });
}

export function useApprovalBacklogQuery(projectId?: string | null, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.reporting.approvalBacklog(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchApprovalBacklog({ projectId }, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: 30_000,
  });
}
