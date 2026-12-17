import { useQuery } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import {
  fetchCashForecast,
  fetchCostLedgerSummary,
  fetchPayables,
  fetchReceivables,
} from './api';

export function useCashForecastQuery(
  projectId: string | null | undefined,
  weeks = 13,
  enabled = true,
) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.cash.forecast(user?.tenantId, user?.id, projectId, weeks),
    queryFn: ({ signal }) => fetchCashForecast(projectId!, weeks, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 60_000,
  });
}

export function usePayablesQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.cash.payables(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchPayables(projectId, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: 60_000,
  });
}

export function useReceivablesQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.cash.receivables(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchReceivables(projectId, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: 60_000,
  });
}

export function useCostLedgerSummaryQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.cash.costSummary(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchCostLedgerSummary(projectId!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 60_000,
  });
}
