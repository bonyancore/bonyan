"use client";

import type { ReactNode } from "react";
import { useAuthStore } from "@/features/auth/store";
import { canPermission, hasPermission } from "../application/permission-checker";

export { TENANT_LEVEL_PERMISSIONS, canPermission } from "../application/permission-checker";

export function useEffectivePermissions(): readonly string[] | undefined {
  const effective = useAuthStore((s) => s.effectivePermissions);
  const userPermissions = useAuthStore((s) => s.user?.permissions);
  return effective ?? userPermissions;
}

export function useCan(permission: string): boolean {
  const userPermissions = useAuthStore((s) => s.user?.permissions);
  const effectivePermissions = useAuthStore((s) => s.effectivePermissions);
  return canPermission(permission, userPermissions, effectivePermissions);
}

/**
 * Tenant-wide permissions from the user profile, without the project-membership
 * narrowing in `effectivePermissions`. Use it for tenant-level data such as the
 * cost code tree, whose API calls carry no project scope.
 */
export function useCanTenant(permission: string): boolean {
  const permissions = useAuthStore((s) => s.user?.permissions);
  return hasPermission(permissions, permission);
}

export function useCanAny(required: readonly string[]): boolean {
  const userPermissions = useAuthStore((s) => s.user?.permissions);
  const effectivePermissions = useAuthStore((s) => s.effectivePermissions);
  return required.some((permission) =>
    canPermission(permission, userPermissions, effectivePermissions),
  );
}

export function Can({
  permission,
  fallback = null,
  children,
}: {
  permission: string;
  fallback?: ReactNode;
  children: ReactNode;
}) {
  const allowed = useCan(permission);
  return allowed ? <>{children}</> : <>{fallback}</>;
}
