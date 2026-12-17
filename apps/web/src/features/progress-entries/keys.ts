export const progressEntryKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "planning", "progress-entries"] as const,
  list: (tenantId: string | null | undefined, projectId: string) =>
    [...progressEntryKeys.all(tenantId), "list", projectId] as const,
  queue: (tenantId: string | null | undefined, projectId: string) =>
    [...progressEntryKeys.all(tenantId), "queue", projectId] as const,
};
