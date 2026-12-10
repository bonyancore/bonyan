import { describe, expect, it } from "vitest";
import { computeRoleCapabilities } from "./capability-groups";

describe("capability-groups", () => {
  const catalogue = [
    { code: "platform.approval.decide", module: "platform", resource: "approval" },
    { code: "platform.approval_policy.view", module: "platform", resource: "approval_policy" },
    { code: "cost.budget.view", module: "cost", resource: "budget" },
    { code: "procurement.po.create", module: "procurement", resource: "purchase_order" },
    { code: "site.daily_log.create", module: "site", resource: "daily_log" },
  ];

  it("maps role permissions to the four capability columns with counts", () => {
    const caps = computeRoleCapabilities(
      ["platform.approval.decide", "platform.approval_policy.view", "cost.budget.view"],
      catalogue,
    );

    expect(caps.approvals).toEqual({ granted: true, count: 2 });
    expect(caps.costs).toEqual({ granted: true, count: 1 });
    expect(caps.procurement).toEqual({ granted: false, count: 0 });
    expect(caps.site).toEqual({ granted: false, count: 0 });
  });

  it("falls back to code segments when permission is not in catalogue", () => {
    const caps = computeRoleCapabilities(["site.rfi.view"], []);
    expect(caps.site).toEqual({ granted: true, count: 1 });
  });
});
