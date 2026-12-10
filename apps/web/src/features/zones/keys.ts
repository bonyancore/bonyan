export const zoneKeys = {
  all: (tenantId: string | null | undefined, projectId: string) =>
    ["tenant", tenantId ?? "anonymous", "core", "projects", projectId, "zones"] as const,
  list: (tenantId: string | null | undefined, projectId: string) =>
    [...zoneKeys.all(tenantId, projectId), "list"] as const,
  detail: (tenantId: string | null | undefined, projectId: string, zoneId: string) =>
    [...zoneKeys.all(tenantId, projectId), "detail", zoneId] as const,
};
