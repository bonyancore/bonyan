export const closeoutKeys = {
  all: (tenantId: string | null | undefined) => ["tenant", tenantId ?? "anonymous", "closeout"] as const,
  punchItem: (tenantId: string | null | undefined, id: string) =>
    [...closeoutKeys.all(tenantId), "punch-item", id] as const,
};
