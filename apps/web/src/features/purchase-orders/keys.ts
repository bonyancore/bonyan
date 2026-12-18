export const purchaseOrderKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "procurement", "purchase-orders"] as const,
  lists: (tenantId: string | null | undefined) => [...purchaseOrderKeys.all(tenantId), "list"] as const,
  list: (tenantId: string | null | undefined, projectId: string, status?: string, page?: number, pageSize?: number) =>
    [...purchaseOrderKeys.lists(tenantId), projectId, status ?? "all", page ?? 1, pageSize ?? 25] as const,
  details: (tenantId: string | null | undefined) => [...purchaseOrderKeys.all(tenantId), "detail"] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    [...purchaseOrderKeys.details(tenantId), id] as const,
};

export const supplierKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "procurement", "suppliers"] as const,
  list: (tenantId: string | null | undefined, status?: string, q?: string) =>
    [...supplierKeys.all(tenantId), "list", status ?? "all", q ?? ""] as const,
};
