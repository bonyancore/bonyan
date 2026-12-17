export const costPeriodKeys = {
  all: (tenantId: string | null | undefined) => ["tenant", tenantId ?? "anonymous", "cost", "periods"] as const,
  list: (tenantId: string | null | undefined, projectId: string, year?: number) =>
    [...costPeriodKeys.all(tenantId), "list", projectId, year ?? ""] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    [...costPeriodKeys.all(tenantId), "detail", id] as const,
};