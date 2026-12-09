"use client";

import { useAuthStore } from "@/features/auth/store";
import type { TenantContext } from "../application/tenant-context";

export function useCurrentTenant(): TenantContext {
  const user = useAuthStore((s) => s.user);
  return {
    tenantId: user?.tenantId ?? null,
    tenantName: user?.tenantName ?? null,
  };
}
