export const purchaseRequestKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "procurement", "purchase-requests"] as const,
  lists: (tenantId: string | null | undefined) => [...purchaseRequestKeys.all(tenantId), "list"] as const,
  list: (tenantId: string | null | undefined, projectId: string, filters?: { status?: string; priority?: string }) =>
    [...purchaseRequestKeys.lists(tenantId), projectId, filters?.status ?? "all", filters?.priority ?? "all"] as const,
  details: (tenantId: string | null | undefined) =>
    [...purchaseRequestKeys.all(tenantId), "detail"] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    [...purchaseRequestKeys.details(tenantId), id] as const,
  approvalBacklog: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "approval-backlog"] as const,
};
