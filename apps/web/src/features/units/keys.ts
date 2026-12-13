export const unitKeys = {
  all: (tenantId: string | null | undefined) => ["tenant", tenantId ?? "anonymous", "core", "units"] as const,
  list: (tenantId: string | null | undefined, query?: unknown) => [...unitKeys.all(tenantId), "list", query ?? {}] as const,
};