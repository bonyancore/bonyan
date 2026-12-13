export const siteRequestKeys = {
  all: (tenantId: string | null | undefined, projectId: string) =>
    ["tenant", tenantId ?? "anonymous", "planning", "projects", projectId, "site-requests"] as const,
  lists: (tenantId: string | null | undefined, projectId: string) =>
    [...siteRequestKeys.all(tenantId, projectId), "list"] as const,
  list: (tenantId: string | null | undefined, projectId: string) =>
    [...siteRequestKeys.lists(tenantId, projectId), "all"] as const,
  queue: (tenantId: string | null | undefined, projectId: string) =>
    [...siteRequestKeys.lists(tenantId, projectId), "queue"] as const,
  details: (tenantId: string | null | undefined, projectId: string) =>
    [...siteRequestKeys.all(tenantId, projectId), "detail"] as const,
  detail: (tenantId: string | null | undefined, projectId: string, id: string) =>
    [...siteRequestKeys.details(tenantId, projectId), id] as const,
};
