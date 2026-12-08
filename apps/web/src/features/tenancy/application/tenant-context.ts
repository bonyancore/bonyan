export interface TenantContext {
  tenantId: string | null;
  tenantName: string | null;
}

/**
 * Prefixes a TanStack Query key with the active tenantId so cached server
 * data from one tenant is never served to another tenant.
 */
export function tenantQueryKey(
  tenantId: string | null | undefined,
  ...parts: readonly unknown[]
): readonly unknown[] {
  return ["tenant", tenantId ?? "anonymous", ...parts];
}
