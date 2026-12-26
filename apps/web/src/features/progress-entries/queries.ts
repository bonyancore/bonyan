import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  bulkVerifyProgressEntries,
  correctProgressEntry,
  createProgressEntry,
  listProgressEntries,
  listVerificationQueue,
  rejectProgressEntry,
  verifyProgressEntry,
} from "./api";
import { progressEntryKeys } from "./keys";

export function useProgressEntries(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: progressEntryKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listProgressEntries(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useProgressVerificationQueue(
  projectId: string | undefined,
  enabled = true,
) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: progressEntryKeys.queue(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listVerificationQueue(projectId!, signal),
    enabled: Boolean(tenantId && projectId && enabled),
  });
}

function useInvalidateProgress(projectId: string | undefined) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return () => {
    qc.invalidateQueries({ queryKey: progressEntryKeys.list(tenantId, projectId ?? "") });
    qc.invalidateQueries({ queryKey: progressEntryKeys.queue(tenantId, projectId ?? "") });
  };
}

export function useCreateProgressEntry(projectId: string | undefined) {
  const invalidate = useInvalidateProgress(projectId);
  return useMutation({
    mutationFn: createProgressEntry,
    onSuccess: invalidate,
  });
}

export function useVerifyProgressEntry(projectId: string | undefined) {
  const invalidate = useInvalidateProgress(projectId);
  return useMutation({
    mutationFn: ({
      id,
      verifiedQty,
      ifMatch,
    }: {
      id: string;
      verifiedQty: number | null;
      ifMatch: string;
    }) => verifyProgressEntry(id, verifiedQty, ifMatch),
    onSuccess: invalidate,
  });
}

export function useRejectProgressEntry(projectId: string | undefined) {
  const invalidate = useInvalidateProgress(projectId);
  return useMutation({
    mutationFn: ({
      id,
      reason,
      ifMatch,
    }: {
      id: string;
      reason: string;
      ifMatch: string;
    }) => rejectProgressEntry(id, reason, ifMatch),
    onSuccess: invalidate,
  });
}

export function useBulkVerifyProgressEntries(projectId: string | undefined) {
  const invalidate = useInvalidateProgress(projectId);
  return useMutation({
    mutationFn: (ids: string[]) => bulkVerifyProgressEntries(ids),
    onSuccess: invalidate,
  });
}

export function useCorrectProgressEntry(projectId: string | undefined) {
  const invalidate = useInvalidateProgress(projectId);
  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: {
        entryDate: string | null;
        quantityDone: number | null;
        unitCode: string | null;
        milestoneDone?: boolean | null;
        reason: string;
      };
      ifMatch: string;
    }) => correctProgressEntry(id, body, ifMatch),
    onSuccess: invalidate,
  });
}
