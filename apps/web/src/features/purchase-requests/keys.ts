export const purchaseRequestKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "procurement", "purchase-requests"] as const,
  details: (tenantId: string | null | undefined) =>
    [...purchaseRequestKeys.all(tenantId), "detail"] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    [...purchaseRequestKeys.details(tenantId), id] as const,
  approvalBacklog: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "approval-backlog"] as const,
};
