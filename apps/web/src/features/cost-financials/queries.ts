"use client";

import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getCostFinancials } from "./api";
import { costFinancialsKeys } from "./keys";

export function useCostFinancials(
  projectId: string | undefined,
  groupBy: "work_package" | "cost_code",
  asOf?: string,
) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: costFinancialsKeys.view(tenantId, projectId ?? "", groupBy, asOf),
    queryFn: ({ signal }) => getCostFinancials({ projectId: projectId!, groupBy, asOf }, signal),
    enabled: Boolean(tenantId && projectId),
  });
}
