export const documentKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "docs", "documents"] as const,
  list: (tenantId: string | null | undefined, projectId: string, status?: string) =>
    [...documentKeys.all(tenantId), "list", projectId, status ?? "all"] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    [...documentKeys.all(tenantId), "detail", id] as const,
};
