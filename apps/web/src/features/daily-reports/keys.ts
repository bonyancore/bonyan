export const dailyReportKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "planning", "daily-reports"] as const,
  list: (tenantId: string | null | undefined, projectId: string) =>
    [...dailyReportKeys.all(tenantId), "list", projectId] as const,
};
