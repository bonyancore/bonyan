export const workPackageKeys = {
  all: (tenantId: string | null | undefined, projectId: string) =>
    ["tenant", tenantId ?? "anonymous", "core", "projects", projectId, "work-packages"] as const,
  list: (tenantId: string | null | undefined, projectId: string) =>
    [...workPackageKeys.all(tenantId, projectId), "list"] as const,
  trades: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "core", "trades"] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    ["tenant", tenantId ?? "anonymous", "core", "work-package", id] as const,
};
