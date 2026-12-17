export const cashKeys = {
  all: (tenantId: string | null | undefined) => ["tenant", tenantId ?? "anonymous", "cash"] as const,
  receivables: (tenantId: string | null | undefined, params?: unknown) => [...cashKeys.all(tenantId), "receivables", params ?? {}] as const,
  payables: (tenantId: string | null | undefined, params?: unknown) => [...cashKeys.all(tenantId), "payables", params ?? {}] as const,
  forecast: (tenantId: string | null | undefined, projectId: string, weeks?: number) =>
    [...cashKeys.all(tenantId), "forecast", projectId, weeks ?? 13] as const,
};