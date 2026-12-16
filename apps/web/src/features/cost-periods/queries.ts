import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  closeCostPeriod,
  getCostPeriod,
  getOrCreateCostPeriod,
  listCostPeriods,
  prepareCostPeriod,
  reopenCostPeriod,
  type CostPeriod,
} from "./api";
import { costPeriodKeys } from "./keys";

export function useCostPeriods(projectId: string | undefined, year?: number) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: costPeriodKeys.list(tenantId, projectId ?? "", year),
    queryFn: async ({ signal }) => {
      const res = await listCostPeriods(projectId!, year, signal);
      return ((res as { data?: CostPeriod[] }).data ?? (res as unknown as CostPeriod[])) as CostPeriod[];
    },
    enabled: Boolean(tenantId && projectId),
  });
}

export function useCostPeriod(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: costPeriodKeys.detail(tenantId, id ?? ""),
    queryFn: async ({ signal }) => {
      const res = await getCostPeriod(id!, signal);
      return ((res as { data?: CostPeriod }).data ?? (res as unknown as CostPeriod)) as CostPeriod;
    },
    enabled: Boolean(tenantId && id),
  });
}

function useApplyPeriodUpdate(projectId: string | undefined) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return (res: unknown) => {
    const updated = ((res as { data?: CostPeriod }).data ?? res) as CostPeriod;
    if (updated?.id) {
      qc.setQueryData(costPeriodKeys.detail(tenantId, updated.id), updated);
      qc.invalidateQueries({ queryKey: costPeriodKeys.detail(tenantId, updated.id) });
    }
    qc.invalidateQueries({ queryKey: costPeriodKeys.all(tenantId) });
  };
}

export function useGetOrCreateCostPeriod(projectId: string | undefined) {
  const apply = useApplyPeriodUpdate(projectId);
  return useMutation({
    mutationFn: ({ year, month }: { year: number; month: number }) =>
      getOrCreateCostPeriod(projectId!, year, month),
    onSuccess: apply,
  });
}

export function usePrepareCostPeriod(projectId: string | undefined) {
  const apply = useApplyPeriodUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch?: string }) =>
      prepareCostPeriod(id, ifMatch),
    onSuccess: apply,
  });
}

export function useCloseCostPeriod(projectId: string | undefined) {
  const apply = useApplyPeriodUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) =>
      closeCostPeriod(id, ifMatch),
    onSuccess: apply,
  });
}

export function useReopenCostPeriod(projectId: string | undefined) {
  const apply = useApplyPeriodUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, reason, ifMatch }: { id: string; reason: string; ifMatch: string }) =>
      reopenCostPeriod(id, reason, ifMatch),
    onSuccess: apply,
  });
}