import type { OperatorSessionMeta } from "@/lib/security/operator-cookies";

export const OPERATOR_PERMISSIONS = {
  tenantRead: "operator.tenant.read",
  tenantCreate: "operator.tenant.create",
  entitlementGrant: "operator.entitlement.grant",
  catalogManage: "operator.catalog.manage",
} as const;

export type OperatorPermission = (typeof OPERATOR_PERMISSIONS)[keyof typeof OPERATOR_PERMISSIONS];

export function canOperate(
  session: Pick<OperatorSessionMeta, "permissions"> | null | undefined,
  permission: OperatorPermission,
): boolean {
  return session?.permissions.includes(permission) ?? false;
}
