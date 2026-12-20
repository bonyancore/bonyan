"use client";

import { useQuery } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import { getApprovalInstance, listApprovalDecisions, listApprovalPolicies } from "./api";

export function useApprovalPolicies() {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const status = useAuthStore((s) => s.status);

  return useQuery({
    queryKey: tenantQueryKey(tenantId, "approvals", "policies"),
    queryFn: ({ signal }) => listApprovalPolicies(signal),
    enabled: status === "authenticated" && Boolean(tenantId),
    staleTime: 60 * 1000,
  });
}

export function useApprovalInstance(id: string | null) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const status = useAuthStore((s) => s.status);

  return useQuery({
    queryKey: tenantQueryKey(tenantId, "approvals", "instance", id ?? "none"),
    queryFn: ({ signal }) => getApprovalInstance(id!, signal),
    enabled: status === "authenticated" && Boolean(tenantId) && Boolean(id),
  });
}

export function useApprovalDecisions(id: string | null) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const status = useAuthStore((s) => s.status);

  return useQuery({
    queryKey: tenantQueryKey(tenantId, "approvals", "decisions", id ?? "none"),
    queryFn: ({ signal }) => listApprovalDecisions(id!, signal),
    enabled: status === "authenticated" && Boolean(tenantId) && Boolean(id),
  });
}
