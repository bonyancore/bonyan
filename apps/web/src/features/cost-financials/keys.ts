export const costFinancialsKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "cost", "financials"] as const,
  view: (
    tenantId: string | null | undefined,
    projectId: string,
    groupBy: "work_package" | "cost_code",
    asOf?: string,
  ) => [...costFinancialsKeys.all(tenantId), projectId, groupBy, asOf ?? "today"] as const,
};
