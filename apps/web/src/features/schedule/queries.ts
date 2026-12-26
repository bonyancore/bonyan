import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  approveBaseline,
  calculateSchedule,
  cancelBaseline,
  createActivity,
  createActivityDependency,
  createBaseline,
  createProjectSchedule,
  deleteActivity,
  deleteActivityDependency,
  freezeSchedule,
  getProjectSchedule,
  importSchedule,
  listBaselines,
  refreshBaseline,
  unfreezeSchedule,
  updateActivity,
  updateSchedule,
  type UpdateActivityInput,
} from "./api";
import { scheduleKeys } from "./keys";

export function useProjectSchedule(projectId: string | undefined, enabled = true) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: scheduleKeys.project(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => getProjectSchedule(projectId!, signal),
    enabled: Boolean(tenantId && projectId && enabled),
    retry: false,
  });
}

export function useBaselines(projectId: string | undefined, enabled = true) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: scheduleKeys.baselines(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listBaselines(projectId!, signal),
    enabled: Boolean(tenantId && projectId && enabled),
  });
}

function useInvalidateSchedule(projectId: string | undefined) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return () => {
    qc.invalidateQueries({ queryKey: scheduleKeys.project(tenantId, projectId ?? "") });
    qc.invalidateQueries({ queryKey: scheduleKeys.baselines(tenantId, projectId ?? "") });
  };
}

export function useCreateProjectSchedule(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: (body: { name: string; startDate: string; dataDate: string }) =>
      createProjectSchedule(projectId!, body),
    onSuccess: invalidate,
  });
}

export function useCalculateSchedule(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({ scheduleId, ifMatch }: { scheduleId: string; ifMatch: string }) =>
      calculateSchedule(scheduleId, ifMatch),
    onSuccess: invalidate,
  });
}

export function useCreateActivity(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({
      scheduleId,
      body,
      ifMatch,
    }: {
      scheduleId: string;
      body: Parameters<typeof createActivity>[1];
      ifMatch: string;
    }) => createActivity(scheduleId, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useCreateBaseline(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: (body: { name: string; changeReason?: string | null }) =>
      createBaseline(projectId!, body),
    onSuccess: invalidate,
  });
}

export function useRefreshBaseline(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({ baselineId, ifMatch }: { baselineId: string; ifMatch: string }) =>
      refreshBaseline(baselineId, ifMatch),
    onSuccess: invalidate,
  });
}

export function useApproveBaseline(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({
      baselineId,
      changeReason,
      ifMatch,
    }: {
      baselineId: string;
      changeReason: string | null;
      ifMatch: string;
    }) => approveBaseline(baselineId, changeReason, ifMatch),
    onSuccess: invalidate,
  });
}

export function useCancelBaseline(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({ baselineId, ifMatch }: { baselineId: string; ifMatch: string }) =>
      cancelBaseline(baselineId, ifMatch),
    onSuccess: invalidate,
  });
}

export function useFreezeSchedule(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({ scheduleId, ifMatch }: { scheduleId: string; ifMatch: string }) =>
      freezeSchedule(scheduleId, ifMatch),
    onSuccess: invalidate,
  });
}

export function useUnfreezeSchedule(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({ scheduleId, ifMatch }: { scheduleId: string; ifMatch: string }) =>
      unfreezeSchedule(scheduleId, ifMatch),
    onSuccess: invalidate,
  });
}

export function useImportSchedule(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({
      scheduleId,
      csv,
      ifMatch,
    }: {
      scheduleId: string;
      csv: string;
      ifMatch: string;
    }) => importSchedule(scheduleId, { csv }, ifMatch),
    onSuccess: invalidate,
  });
}

export function useUpdateActivity(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({
      activityId,
      body,
      ifMatch,
    }: {
      activityId: string;
      body: UpdateActivityInput;
      ifMatch: string;
    }) => updateActivity(activityId, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useDeleteActivity(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({ activityId, ifMatch }: { activityId: string; ifMatch: string }) =>
      deleteActivity(activityId, ifMatch),
    onSuccess: invalidate,
  });
}

export function useUpdateSchedule(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({
      scheduleId,
      body,
      ifMatch,
    }: {
      scheduleId: string;
      body: { name: string; startDate: string | null; dataDate: string | null };
      ifMatch: string;
    }) => updateSchedule(scheduleId, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useCreateActivityDependency(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({
      successorActivityId,
      body,
    }: {
      successorActivityId: string;
      body: { predecessorActivityId: string; type: string; lagDays: number };
    }) => createActivityDependency(successorActivityId, body),
    onSuccess: invalidate,
  });
}

export function useDeleteActivityDependency(projectId: string | undefined) {
  const invalidate = useInvalidateSchedule(projectId);
  return useMutation({
    mutationFn: ({
      scheduleId,
      dependencyId,
      ifMatch,
    }: {
      scheduleId: string;
      dependencyId: string;
      ifMatch: string;
    }) => deleteActivityDependency(scheduleId, dependencyId, ifMatch),
    onSuccess: invalidate,
  });
}
