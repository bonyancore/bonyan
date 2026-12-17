export const costLedgerKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "cost", "ledger"] as const,
  list: (tenantId: string | null | undefined, params?: unknown) =>
    [...costLedgerKeys.all(tenantId), "list", params ?? {}] as const,
  summary: (tenantId: string | null | undefined, projectId: string, periodId?: string) =>
    [...costLedgerKeys.all(tenantId), "summary", projectId, periodId ?? ""] as const,
  unallocated: (tenantId: string | null | undefined, projectId: string, periodId?: string) =>
    [...costLedgerKeys.all(tenantId), "unallocated", projectId, periodId ?? ""] as const,
};