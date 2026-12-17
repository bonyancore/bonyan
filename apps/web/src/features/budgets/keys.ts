export const budgetKeys = {
  all: (tenantId: string | null | undefined) => ["tenant", tenantId ?? "anonymous", "cost", "budgets"] as const,
  list: (tenantId: string | null | undefined, projectId: string) =>
    [...budgetKeys.all(tenantId), "list", projectId] as const,
  detail: (tenantId: string | null | undefined, id: string) =>
    [...budgetKeys.all(tenantId), "detail", id] as const,
};
