export const projectMemberKeys = {
  all: (tenantId: string | null | undefined, projectId: string) =>
    ["tenant", tenantId ?? "anonymous", "platform", "projects", projectId, "members"] as const,
  list: (tenantId: string | null | undefined, projectId: string) =>
    [...projectMemberKeys.all(tenantId, projectId), "list"] as const,
  myPermissions: (tenantId: string | null | undefined, projectId?: string) =>
    ["tenant", tenantId ?? "anonymous", "platform", "me", "permissions", projectId ?? "all"] as const,
};
