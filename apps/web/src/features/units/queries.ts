import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { createUnit, deactivateUnit, listUnits, reactivateUnit, updateUnit, type CreateUnitBody, type UpdateUnitBody } from "./api";
import { unitKeys } from "./keys";

export function useUnits(query?: { dimension?: string; isActive?: boolean }) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: unitKeys.list(tenantId, query),
    queryFn: ({ signal }) => listUnits(query, signal),
    enabled: Boolean(tenantId),
  });
}

export function useCreateUnit() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: (body: CreateUnitBody) => createUnit(body),
    onSuccess: () => qc.invalidateQueries({ queryKey: unitKeys.all(tenantId) }),
  });
}

export function useUpdateUnit() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, body, ifMatch }: { id: string; body: UpdateUnitBody; ifMatch: string }) =>
      updateUnit(id, body, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: unitKeys.all(tenantId) }),
  });
}

export function useDeactivateUnit() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch?: string }) => deactivateUnit(id, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: unitKeys.all(tenantId) }),
  });
}

export function useReactivateUnit() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch?: string }) => reactivateUnit(id, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: unitKeys.all(tenantId) }),
  });
}