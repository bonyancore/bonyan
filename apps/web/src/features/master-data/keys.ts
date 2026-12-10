export const masterDataKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "core", "master-data"] as const,
  costCodes: (tenantId: string | null | undefined) =>
    [...masterDataKeys.all(tenantId), "cost-codes"] as const,
  units: (tenantId: string | null | undefined) =>
    [...masterDataKeys.all(tenantId), "units"] as const,
  materials: (tenantId: string | null | undefined) =>
    [...masterDataKeys.all(tenantId), "materials"] as const,
  parties: (tenantId: string | null | undefined) =>
    [...masterDataKeys.all(tenantId), "parties"] as const,
};
