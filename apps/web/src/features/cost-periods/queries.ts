import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getCostPeriod, listCostPeriods } from "./api";
import { costPeriodKeys } from "./keys";
import type { CostPeriod } from "./api";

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