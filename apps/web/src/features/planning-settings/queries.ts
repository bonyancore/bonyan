import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getPlanningSettings, updatePlanningSettings } from "./api";
import { planningSettingsKeys } from "./keys";

export function usePlanningSettings(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: planningSettingsKeys.detail(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => getPlanningSettings(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useUpdatePlanningSettings(projectId: string | undefined) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({
      body,
      ifMatch,
    }: {
      body: { timeZone: string; dailyReportLockHour: number; progressAllowOver100?: boolean };
      ifMatch?: string;
    }) => updatePlanningSettings(projectId!, body, ifMatch),
    onSuccess: () => {
      void qc.invalidateQueries({
        queryKey: planningSettingsKeys.detail(tenantId, projectId ?? ""),
      });
    },
  });
}
