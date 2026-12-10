import { describe, expect, it } from "vitest";
import { hasAnyPermission, hasPermission } from "./permission-checker";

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
});
