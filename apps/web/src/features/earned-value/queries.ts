import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  createEarnedValueSnapshot,
  getEarnedValue,
  getEarnedValueSCurve,
  listEarnedValueSnapshots,
} from "./api";
import { earnedValueKeys } from "./keys";

export function useEarnedValue(
  projectId: string | undefined,
  statusDate?: string,
  workPackageId?: string,
) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: earnedValueKeys.view(tenantId, projectId ?? "", statusDate, workPackageId),
    queryFn: ({ signal }) =>
      getEarnedValue({ projectId: projectId!, statusDate, workPackageId }, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useEarnedValueSCurve(
  projectId: string | undefined,
  workPackageId?: string,
) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: earnedValueKeys.sCurve(tenantId, projectId ?? "", workPackageId),
    queryFn: ({ signal }) =>
      getEarnedValueSCurve({ projectId: projectId!, workPackageId }, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useEarnedValueSnapshots(
  projectId: string | undefined,
  workPackageId?: string,
) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: earnedValueKeys.snapshots(tenantId, projectId ?? "", workPackageId),
    queryFn: ({ signal }) =>
      listEarnedValueSnapshots({ projectId: projectId!, workPackageId }, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useCreateEarnedValueSnapshot(
  projectId: string | undefined,
  workPackageId?: string,
) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: (statusDate: string) =>
      createEarnedValueSnapshot({
        projectId: projectId!,
        statusDate,
        workPackageId: workPackageId || null,
      }),
    onSuccess: () => {
      qc.invalidateQueries({
        queryKey: earnedValueKeys.snapshots(tenantId, projectId ?? "", workPackageId),
      });
    },
  });
}
