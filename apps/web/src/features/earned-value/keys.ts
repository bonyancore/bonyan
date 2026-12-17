export const earnedValueKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "cost", "earned-value"] as const,
  view: (
    tenantId: string | null | undefined,
    projectId: string,
    statusDate?: string,
    workPackageId?: string,
  ) => [...earnedValueKeys.all(tenantId), "view", projectId, statusDate ?? "", workPackageId ?? ""] as const,
  sCurve: (
    tenantId: string | null | undefined,
    projectId: string,
    workPackageId?: string,
  ) => [...earnedValueKeys.all(tenantId), "s-curve", projectId, workPackageId ?? ""] as const,
  snapshots: (
    tenantId: string | null | undefined,
    projectId: string,
    workPackageId?: string,
  ) => [...earnedValueKeys.all(tenantId), "snapshots", projectId, workPackageId ?? ""] as const,
};
