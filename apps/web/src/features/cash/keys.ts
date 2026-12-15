export const cashKeys = {
  all: (tenantId: string | null | undefined) => ["tenant", tenantId ?? "anonymous", "cash"] as const,
  receivables: (tenantId: string | null | undefined, params?: unknown) => [...cashKeys.all(tenantId), "receivables", params ?? {}] as const,
  payables: (tenantId: string | null | undefined, params?: unknown) => [...cashKeys.all(tenantId), "payables", params ?? {}] as const,
};