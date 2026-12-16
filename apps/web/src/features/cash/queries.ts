import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  listPayables,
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
    mutationFn: ({ id, receivedDate, receivedAmountBase }: { id: string; receivedDate: string; receivedAmountBase: number }) =>
      markReceivableReceived(id, receivedDate, receivedAmountBase),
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