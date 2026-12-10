import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  createWorkPackage,
  listTrades,
  listWorkPackages,
  type CreateWorkPackageBody,
} from "./api";
import { workPackageKeys } from "./keys";

export function useProjectWorkPackages(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: workPackageKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listWorkPackages({ projectId: projectId! }, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useTrades(enabled = true) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: workPackageKeys.trades(tenantId),
    queryFn: ({ signal }) => listTrades(signal),
    enabled: Boolean(tenantId && enabled),
  });
}

export function useCreateWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: (body: CreateWorkPackageBody) => createWorkPackage(body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) });
    },
  });
}
