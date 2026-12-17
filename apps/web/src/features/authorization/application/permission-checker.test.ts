import { describe, expect, it } from "vitest";
import { canPermission, hasAnyPermission, hasPermission } from "./permission-checker";

describe("permission-checker", () => {
  it("grants access only when exact permission is present", () => {
    expect(hasPermission(["platform.role.view"], "platform.role.view")).toBe(true);
    expect(hasPermission(["*"], "platform.role.manage")).toBe(false);
  });

  it("denies access when missing or empty", () => {
    expect(hasPermission([], "platform.role.view")).toBe(false);
    expect(hasPermission(null, "platform.role.view")).toBe(false);
    expect(hasPermission(["platform.user.view"], "platform.role.view")).toBe(false);
  });

  it("checks any-of permissions without wildcard", () => {
    expect(hasAnyPermission(["platform.role.view"], ["platform.role.manage", "platform.role.view"])).toBe(true);
    expect(hasAnyPermission(["*"], ["platform.role.view"])).toBe(false);
  });

  it("uses tenant-wide permissions for tenant-level checks even when project permissions narrow the set", () => {
    const tenant = ["platform.user.manage", "procurement.purchase_order.view"];
    const effective = ["procurement.purchase_order.view"];
    expect(canPermission("platform.user.manage", tenant, effective)).toBe(true);
    expect(canPermission("platform.user.manage", ["procurement.purchase_order.view"], effective)).toBe(false);
  });

  it("uses the effective project set for project-scoped checks", () => {
    expect(canPermission("procurement.purchase_order.view", ["procurement.purchase_order.view"], [])).toBe(false);
    expect(canPermission("procurement.purchase_order.view", [], ["procurement.purchase_order.view"])).toBe(true);
    expect(canPermission("procurement.purchase_order.view", ["procurement.purchase_order.view"], undefined)).toBe(true);
  });
});
