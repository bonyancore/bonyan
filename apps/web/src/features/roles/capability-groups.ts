export type CapabilityGroupKey = "approvals" | "costs" | "procurement" | "site";

export interface CapabilityPermissionMeta {
  code: string;
  module: string;
  resource: string;
}

export interface CapabilitySummary {
  granted: boolean;
  count: number;
}

export type RoleCapabilities = Record<CapabilityGroupKey, CapabilitySummary>;

export function classifyPermissionGroup(
  perm: CapabilityPermissionMeta,
): CapabilityGroupKey | null {
  const mod = perm.module.toLowerCase();
  const res = perm.resource.toLowerCase();
  const code = perm.code.toLowerCase();

  if (
    res === "approval" ||
    res === "approval_policy" ||
    code.startsWith("platform.approval")
  ) {
    return "approvals";
  }

  if (
    mod === "cost" ||
    mod === "finance" ||
    mod === "money" ||
    res === "cost" ||
    res === "budget" ||
    res === "payment_certificate"
  ) {
    return "costs";
  }

  if (
    mod === "procurement" ||
    res === "purchase_order" ||
    res === "purchase_request" ||
    res === "rfq" ||
    res === "vendor"
  ) {
    return "procurement";
  }

  if (
    mod === "site" ||
    mod === "quality" ||
    mod === "core" ||
    res === "task" ||
    res === "project" ||
    res === "project_member"
  ) {
    return "site";
  }

  return null;
}

export function computeRoleCapabilities(
  grantedCodes: readonly string[],
  catalogue: readonly CapabilityPermissionMeta[],
): RoleCapabilities {
  const result: RoleCapabilities = {
    approvals: { granted: false, count: 0 },
    costs: { granted: false, count: 0 },
    procurement: { granted: false, count: 0 },
    site: { granted: false, count: 0 },
  };

  const catalogueMap = new Map<string, CapabilityPermissionMeta>();
  for (const item of catalogue) {
    catalogueMap.set(item.code, item);
  }

  for (const code of grantedCodes) {
    const meta = catalogueMap.get(code) ?? {
      code,
      module: code.split(".")[0] ?? "",
      resource: code.split(".")[1] ?? "",
    };
    const group = classifyPermissionGroup(meta);
    if (group) {
      result[group].count += 1;
      result[group].granted = true;
    }
  }

  return result;
}
