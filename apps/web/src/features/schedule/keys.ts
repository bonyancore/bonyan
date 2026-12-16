export const scheduleKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "planning", "schedule"] as const,
  project: (tenantId: string | null | undefined, projectId: string) =>
    [...scheduleKeys.all(tenantId), projectId] as const,
  baselines: (tenantId: string | null | undefined, projectId: string) =>
    [...scheduleKeys.all(tenantId), "baselines", projectId] as const,
};
