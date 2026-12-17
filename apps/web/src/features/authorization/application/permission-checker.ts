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

export function hasPermission(
  permissions: readonly string[] | null | undefined,
  required: string,
): boolean {
  if (!permissions || permissions.length === 0) {
    return false;
  }
  return permissions.includes(required);
}

export function hasAnyPermission(
  permissions: readonly string[] | null | undefined,
  required: readonly string[],
): boolean {
  if (!permissions || permissions.length === 0) {
    return false;
  }
  return required.some((perm) => permissions.includes(perm));
}

/**
 * Resolves a permission against the backend semantics:
 * - Tenant-level permissions come from the tenant-wide role set only.
 * - Project-scoped permissions come from the active project's effective set,
 *   falling back to the tenant-wide set when no project narrowing applies.
 */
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
