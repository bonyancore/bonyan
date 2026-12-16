import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getBudget, listBudgets } from "./api";
import { budgetKeys } from "./keys";

export function useBudgets(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: budgetKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listBudgets(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useBudget(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: budgetKeys.detail(tenantId, id ?? ""),
    queryFn: ({ signal }) => getBudget(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}
