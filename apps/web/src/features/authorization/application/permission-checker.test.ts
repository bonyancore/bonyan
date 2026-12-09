import { describe, expect, it } from "vitest";
import { hasAnyPermission, hasPermission } from "./permission-checker";

describe("permission-checker", () => {
  it("grants access when permission is present or wildcarded", () => {
    expect(hasPermission(["platform.roles.read"], "platform.roles.read")).toBe(true);
    expect(hasPermission(["*"], "platform.roles.write")).toBe(true);
  });

  it("denies access when missing or empty", () => {
    expect(hasPermission([], "platform.roles.read")).toBe(false);
    expect(hasPermission(null, "platform.roles.read")).toBe(false);
    expect(hasPermission(["core.projects.read"], "platform.roles.read")).toBe(false);
  });

  it("checks any-of permissions", () => {
    expect(hasAnyPermission(["a"], ["b", "a"])).toBe(true);
    expect(hasAnyPermission(["a"], ["b", "c"])).toBe(false);
  });
});
