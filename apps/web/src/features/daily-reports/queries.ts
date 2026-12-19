import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  createDailyReport,
  editDailyReport,
  listDailyReports,
  reopenDailyReport,
  returnDailyReport,
  reviewDailyReport,
  submitDailyReport,
} from "./api";
import { dailyReportKeys } from "./keys";

export function useDailyReports(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: dailyReportKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listDailyReports(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

function useInvalidateDailyReports(projectId: string | undefined) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return () =>
    qc.invalidateQueries({ queryKey: dailyReportKeys.list(tenantId, projectId ?? "") });
}

export function useCreateDailyReport(projectId: string | undefined) {
  const invalidate = useInvalidateDailyReports(projectId);
  return useMutation({
    mutationFn: (reportDate: string) => createDailyReport(projectId!, reportDate),
    onSuccess: invalidate,
  });
}

export function useEditDailyReport(projectId: string | undefined) {
  const invalidate = useInvalidateDailyReports(projectId);
  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: { weather: string | null; manpowerTotal: number; workStopped: boolean; summaryNote: string | null };
      ifMatch: string;
    }) => editDailyReport(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useSubmitDailyReport(projectId: string | undefined) {
  const invalidate = useInvalidateDailyReports(projectId);
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) =>
      submitDailyReport(id, ifMatch),
    onSuccess: invalidate,
  });
}

export function useReviewDailyReport(projectId: string | undefined) {
  const invalidate = useInvalidateDailyReports(projectId);
  return useMutation({
    mutationFn: ({ id, note, ifMatch }: { id: string; note: string | null; ifMatch: string }) =>
      reviewDailyReport(id, note, ifMatch),
    onSuccess: invalidate,
  });
}

export function useReopenDailyReport(projectId: string | undefined) {
  const invalidate = useInvalidateDailyReports(projectId);
  return useMutation({
    mutationFn: ({ id, note, ifMatch }: { id: string; note: string | null; ifMatch: string }) =>
      reopenDailyReport(id, note, ifMatch),
    onSuccess: invalidate,
  });
}

export function useReturnDailyReport(projectId: string | undefined) {
  const invalidate = useInvalidateDailyReports(projectId);
  return useMutation({
    mutationFn: ({ id, note, ifMatch }: { id: string; note: string | null; ifMatch: string }) =>
      returnDailyReport(id, note, ifMatch),
    onSuccess: invalidate,
  });
}
