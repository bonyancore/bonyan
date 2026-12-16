"use client";

import type { ReactNode } from "react";
import { useAuthStore } from "@/features/auth/store";
import { hasAnyPermission, hasPermission } from "../application/permission-checker";

/**
 * Permissions granted only by tenant-wide roles (for example tenant_admin or
 * owner_executive) and never by project membership. They must keep working even
 * when the active project narrows the effective role set (BR-PLT-10).
 *
 * Derived from MasterRoleTemplates: permissions whose grant list does not
 * include project_manager, plus reporting approval backlog view.
 */
export const TENANT_LEVEL_PERMISSIONS = new Set<string>([
  "platform.tenant.manage",
  "platform.tenant.delete",
  "platform.export.request",
  "platform.export.approve",
  "platform.user.manage",
  "platform.role.view",
  "platform.role.manage",
  "platform.project.view_all",
  "platform.visibility.manage",
  "platform.approval_policy.manage",
  "platform.approval_policy.manage_custom",
  "platform.approval.view_all",
  "platform.approval.cancel_any",
  "platform.approval.reassign",
  "platform.approval.manage",
  "platform.outbox.view",
  "platform.outbox.manage",
  "platform.audit.view",
  "platform.audit.verify",
  "platform.file.manage",
  "platform.notification.manage_templates",
  "platform.number_series.view",
  "platform.number_series.manage",
  "platform.import.view",
  "platform.search.manage",
  "platform.job.view",
  "platform.job.run",
  "platform.job.manage",
  "platform.localization.view",
  "platform.localization.manage",
  "platform.plan.view",
  "platform.entitlement.read",
]);

export function useEffectivePermissions(): readonly string[] | undefined {
  const effective = useAuthStore((s) => s.effectivePermissions);
  const userPermissions = useAuthStore((s) => s.user?.permissions);
  return effective ?? userPermissions;
}

export function canPermission(
  permission: string,
  userPermissions: readonly string[] | null | undefined,
  effectivePermissions: readonly string[] | null | undefined,
): boolean {
  if (TENANT_LEVEL_PERMISSIONS.has(permission)) {
    return hasPermission(userPermissions, permission);
  }
  return hasPermission(effectivePermissions ?? userPermissions, permission);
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
  const permissions = useEffectivePermissions();
  return hasAnyPermission(permissions, required);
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
