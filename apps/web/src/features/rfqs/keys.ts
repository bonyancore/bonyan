export const rfqKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "procurement", "rfqs"] as const,
  lists: (tenantId: string | null | undefined, projectId: string) =>
    [...rfqKeys.all(tenantId), "list", projectId] as const,
  list: (
    tenantId: string | null | undefined,
    projectId: string,
    status?: string,
    page?: number,
    pageSize?: number,
  ) =>
    [
      ...rfqKeys.lists(tenantId, projectId),
      status ?? "all",
      page ?? 1,
      pageSize ?? 20,
    ] as const,
  details: (tenantId: string | null | undefined) =>
    [...rfqKeys.all(tenantId), "detail"] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    [...rfqKeys.details(tenantId), id] as const,
  comparison: (tenantId: string | null | undefined, id: string) =>
    [...rfqKeys.detail(tenantId, id), "comparison"] as const,
};
