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
  ) =>
    [
      ...contractKeys.all(tenantId),
      "payment-applications",
      projectId ?? "all",
      contractId ?? "all",
      status ?? "all",
    ] as const,
  paymentApplication: (tenantId: string | null | undefined, id: string) =>
    [...contractKeys.all(tenantId), "payment-application", id] as const,
};