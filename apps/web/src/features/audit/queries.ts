"use client";

import { useInfiniteQuery, useMutation } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import {
  fetchRecordAuditHistory,
  searchAuditLog,
  verifyAuditChain,
  type AuditCursor,
  type AuditSearchFilters,
  type AuditVerifyChainRequest,
} from "./api";

export function useAuditLog(filters: AuditSearchFilters) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const status = useAuthStore((s) => s.status);

  return useInfiniteQuery({
    queryKey: tenantQueryKey(tenantId, "audit", "search", filters),
    queryFn: ({ pageParam, signal }) =>
      searchAuditLog(filters, pageParam, signal),
    initialPageParam: undefined as AuditCursor | undefined,
    getNextPageParam: (last) =>
      last.hasMore && last.nextCursorAt && last.nextCursorId
        ? { cursorAt: last.nextCursorAt, cursorId: last.nextCursorId }
        : undefined,
    enabled: status === "authenticated" && Boolean(tenantId),
  });
}

export function useRecordAuditHistory(
  entityType: string,
  entityId: string,
  enabled: boolean,
) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);

  return useInfiniteQuery({
    queryKey: tenantQueryKey(tenantId, "audit", "record", entityType, entityId),
    queryFn: ({ pageParam, signal }) =>
      fetchRecordAuditHistory(entityType, entityId, pageParam, signal),
    initialPageParam: undefined as AuditCursor | undefined,
    getNextPageParam: (last) =>
      last.hasMore && last.nextCursorAt && last.nextCursorId
        ? { cursorAt: last.nextCursorAt, cursorId: last.nextCursorId }
        : undefined,
    enabled: enabled && Boolean(tenantId) && Boolean(entityType) && Boolean(entityId),
  });
}

export function useVerifyAuditChain() {
  return useMutation({
    mutationFn: (body: AuditVerifyChainRequest) => verifyAuditChain(body),
  });
}
