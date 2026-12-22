import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  getCashForecast,
  getPayableHistory,
  listPayables,
  listReceivableHistory,
  listReceivables,
  markPayablePaid,
  markReceivableReceived,
  type Payable,
  type Receivable,
} from "./api";
import { cashKeys } from "./keys";

export function useReceivables(params: { projectId?: string; receivedOnly?: boolean; pageSize?: number }) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: cashKeys.receivables(tenantId, params),
    queryFn: async ({ signal }) => {
      const res = await listReceivables(params, signal);
      const data = (res as { data?: { items?: Receivable[]; hasMore?: boolean } }).data ?? (res as unknown as { items?: Receivable[]; hasMore?: boolean });
      return (data?.items ?? []) as Receivable[];
    },
    enabled: Boolean(tenantId && params.projectId),
  });
}

export function usePayables(params: { projectId?: string; paidOnly?: boolean; pageSize?: number }) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: cashKeys.payables(tenantId, params),
    queryFn: async ({ signal }) => {
      const res = await listPayables(params, signal);
      const data = (res as { data?: { items?: Payable[]; hasMore?: boolean } }).data ?? (res as unknown as { items?: Payable[]; hasMore?: boolean });
      return (data?.items ?? []) as Payable[];
    },
    enabled: Boolean(tenantId && params.projectId),
  });
}

export function useMarkReceivableReceived() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, receivedDate, receivedAmountBase, notes }: { id: string; receivedDate: string; receivedAmountBase: number; notes?: string }) =>
      markReceivableReceived(id, receivedDate, receivedAmountBase, notes),
    onSuccess: () => qc.invalidateQueries({ queryKey: cashKeys.all(tenantId) }),
  });
}

export function useMarkPayablePaid() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, paidDate, paidAmountBase }: { id: string; paidDate: string; paidAmountBase: number }) =>
      markPayablePaid(id, paidDate, paidAmountBase),
    onSuccess: () => qc.invalidateQueries({ queryKey: cashKeys.all(tenantId) }),
  });
}

export function useReceivableHistory(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: [...cashKeys.all(tenantId), "receivable-history", id ?? ""] as const,
    queryFn: ({ signal }) => listReceivableHistory(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function usePayableHistory(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: [...cashKeys.all(tenantId), "payable-history", id ?? ""] as const,
    queryFn: ({ signal }) => getPayableHistory(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function useCashForecast(params: {
  projectId: string | undefined;
  weeks?: number;
  floorAmount?: number;
  startWeek?: string;
}) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: cashKeys.forecast(tenantId, params.projectId ?? "", params.weeks),
    queryFn: ({ signal }) =>
      getCashForecast(
        {
          projectId: params.projectId!,
          weeks: params.weeks,
          floorAmount: params.floorAmount,
          startWeek: params.startWeek,
        },
        signal,
      ),
    enabled: Boolean(tenantId && params.projectId),
  });
}