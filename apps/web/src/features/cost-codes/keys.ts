export const costCodeKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "core", "cost-codes"] as const,
  tree: (tenantId: string | null | undefined) => [...costCodeKeys.all(tenantId), "tree"] as const,
  list: (tenantId: string | null | undefined, query?: unknown) =>
    [...costCodeKeys.all(tenantId), "list", query ?? {}] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    [...costCodeKeys.all(tenantId), "detail", id] as const,
  usage: (tenantId: string | null | undefined, id: string) =>
    [...costCodeKeys.all(tenantId), "usage", id] as const,
};