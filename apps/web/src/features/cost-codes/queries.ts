import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  createCostCode,
  deactivateCostCode,
  getCostCodeTree,
  getCostCodeUsage,
  moveCostCode,
  reactivateCostCode,
  updateCostCode,
  type CreateCostCodeBody,
  type MoveCostCodeBody,
  type UpdateCostCodeBody,
} from "./api";
import { costCodeKeys } from "./keys";

export function useCostCodeTree() {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: costCodeKeys.tree(tenantId),
    queryFn: ({ signal }) => getCostCodeTree(signal),
    enabled: Boolean(tenantId),
  });
}

export function useCostCodeUsage(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: costCodeKeys.usage(tenantId, id ?? ""),
    queryFn: ({ signal }) => getCostCodeUsage(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

function invalidateAll(qc: ReturnType<typeof useQueryClient>, tenantId: string | null | undefined) {
  qc.invalidateQueries({ queryKey: costCodeKeys.all(tenantId) });
}

export function useCreateCostCode() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: (body: CreateCostCodeBody) => createCostCode(body),
    onSuccess: () => invalidateAll(qc, tenantId),
  });
}

export function useUpdateCostCode() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, body, ifMatch }: { id: string; body: UpdateCostCodeBody; ifMatch: string }) =>
      updateCostCode(id, body, ifMatch),
    onSuccess: () => invalidateAll(qc, tenantId),
  });
}

export function useMoveCostCode() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, body, ifMatch }: { id: string; body: MoveCostCodeBody; ifMatch: string }) =>
      moveCostCode(id, body, ifMatch),
    onSuccess: () => invalidateAll(qc, tenantId),
  });
}

export function useDeactivateCostCode() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch?: string }) => deactivateCostCode(id, ifMatch),
    onSuccess: () => invalidateAll(qc, tenantId),
  });
}

export function useReactivateCostCode() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch?: string }) => reactivateCostCode(id, ifMatch),
    onSuccess: () => invalidateAll(qc, tenantId),
  });
}