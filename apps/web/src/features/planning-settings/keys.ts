export const planningSettingsKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "planning", "settings"] as const,
  detail: (tenantId: string | null | undefined, projectId: string) =>
    [...planningSettingsKeys.all(tenantId), projectId] as const,
};
