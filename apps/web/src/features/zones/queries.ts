import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  archiveZone,
  createProjectZone,
  generateFloors,
  listProjectZones,
  moveZone,
  renameZone,
  type CreateZoneBody,
  type GenerateFloorsBody,
  type MoveZoneBody,
  type UpdateZoneBody,
} from "./api";
import { zoneKeys } from "./keys";

export function useProjectZones(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: zoneKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listProjectZones(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useCreateZone(projectId: string, setupInvalidate?: () => void) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: (body: CreateZoneBody) => createProjectZone(projectId, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: zoneKeys.list(tenantId, projectId) });
      setupInvalidate?.();
    },
  });
}

export function useRenameZone(projectId: string, setupInvalidate?: () => void) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: ({
      zoneId,
      body,
      ifMatch,
    }: {
      zoneId: string;
      body: UpdateZoneBody;
      ifMatch: string;
    }) => renameZone(zoneId, body, ifMatch),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: zoneKeys.list(tenantId, projectId) });
      setupInvalidate?.();
    },
  });
}

export function useMoveZone(projectId: string, setupInvalidate?: () => void) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: ({
      zoneId,
      body,
      ifMatch,
    }: {
      zoneId: string;
      body: MoveZoneBody;
      ifMatch?: string;
    }) => moveZone(zoneId, body, ifMatch),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: zoneKeys.list(tenantId, projectId) });
      setupInvalidate?.();
    },
  });
}

export function useArchiveZone(projectId: string, setupInvalidate?: () => void) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: ({ zoneId, ifMatch }: { zoneId: string; ifMatch?: string }) =>
      archiveZone(zoneId, ifMatch),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: zoneKeys.list(tenantId, projectId) });
      setupInvalidate?.();
    },
  });
}

export function useGenerateFloors(projectId: string, setupInvalidate?: () => void) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: (body: GenerateFloorsBody) => generateFloors(projectId, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: zoneKeys.list(tenantId, projectId) });
      setupInvalidate?.();
    },
  });
}