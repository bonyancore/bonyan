import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  createProjectZone,
  generateFloors,
  listProjectZones,
  updateZone,
  type CreateZoneBody,
  type GenerateFloorsBody,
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

export function useCreateZone(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: (body: CreateZoneBody) => createProjectZone(projectId, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: zoneKeys.list(tenantId, projectId) });
    },
  });
}

export function useUpdateZone(projectId: string) {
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
    }) => updateZone(zoneId, body, ifMatch),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: zoneKeys.list(tenantId, projectId) });
    },
  });
}

export function useGenerateFloors(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: (body: GenerateFloorsBody) => generateFloors(projectId, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: zoneKeys.list(tenantId, projectId) });
    },
  });
}
