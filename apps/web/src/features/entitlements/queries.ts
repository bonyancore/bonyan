"use client";

import { useQuery } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import { fetchMyEntitlements } from "./api";
import type { ModuleEntitlementDto } from "./types";

export function useEntitlements() {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const status = useAuthStore((s) => s.status);

  return useQuery({
    queryKey: tenantQueryKey(tenantId, "entitlements", "me"),
    queryFn: ({ signal }) => fetchMyEntitlements(signal),
    enabled: status === "authenticated" && Boolean(tenantId),
    staleTime: 5 * 60 * 1000,
    refetchOnWindowFocus: true,
  });
}

export function useModuleEntitlement(
  moduleCode: string,
): ModuleEntitlementDto | undefined {
  const { data } = useEntitlements();
  return data?.modules.find((m) => m.moduleCode === moduleCode);
}
