export const contractKeys = {
  all: (tenantId: string | null | undefined) => ["tenant", tenantId ?? "anonymous", "contracts"] as const,
  lists: (tenantId: string | null | undefined) => [...contractKeys.all(tenantId), "list"] as const,
  list: (tenantId: string | null | undefined, projectId: string | undefined, status?: string) =>
    [...contractKeys.lists(tenantId), projectId ?? "all", status ?? "all"] as const,
  details: (tenantId: string | null | undefined) => [...contractKeys.all(tenantId), "detail"] as const,
  detail: (tenantId: string | null | undefined, id: string) => [...contractKeys.details(tenantId), id] as const,
  versions: (tenantId: string | null | undefined, id: string) => [...contractKeys.detail(tenantId, id), "versions"] as const,
  paymentApplications: (
    tenantId: string | null | undefined,
    projectId?: string,
    contractId?: string,
    status?: string,
    search?: string,
    page = 1,
    pageSize = 25,
  ) =>
    [
      ...contractKeys.all(tenantId),
      "payment-applications",
      projectId ?? "all",
      contractId ?? "all",
      status ?? "all",
      search ?? "",
      page,
      pageSize,
    ] as const,
  boqPage: (
    tenantId: string | null | undefined,
    contractId: string,
    page: number,
    pageSize: number,
    search?: string,
  ) => [...contractKeys.detail(tenantId, contractId), "boq", "page", page, pageSize, search ?? ""] as const,
  variations: (tenantId: string | null | undefined, contractId: string, status?: string) =>
    [...contractKeys.detail(tenantId, contractId), "variations", status ?? "all"] as const,
  variation: (tenantId: string | null | undefined, id: string) =>
    [...contractKeys.all(tenantId), "variation", id] as const,
  paymentApplication: (tenantId: string | null | undefined, id: string) =>
    [...contractKeys.all(tenantId), "payment-application", id] as const,
  guarantee: (tenantId: string | null | undefined, id: string) =>
    [...contractKeys.all(tenantId), "guarantee", id] as const,
};