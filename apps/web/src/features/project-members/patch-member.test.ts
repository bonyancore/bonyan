import { describe, expect, it } from "vitest";
import { buildUpdateProjectMemberPayload } from "./patch-member";

describe("buildUpdateProjectMemberPayload", () => {
  it("omits endedOn when undefined so server preserves existing value", () => {
    const payload = buildUpdateProjectMemberPayload({
      roleCodes: ["site_engineer"],
      canSeeCosts: false,
    });
    const json = JSON.stringify(payload);
    expect(json).not.toContain("endedOn");
    expect(payload).toEqual({
      roleCodes: ["site_engineer"],
      canSeeCosts: false,
    });
  });

  it("includes explicit null endedOn to reactivate an ended membership", () => {
    const payload = buildUpdateProjectMemberPayload({
      endedOn: null,
    });
    const json = JSON.stringify(payload);
    expect(json).toBe('{"endedOn":null}');
  });

  it("includes date string endedOn when ending a membership", () => {
    const payload = buildUpdateProjectMemberPayload({
      endedOn: "2026-12-31",
    });
    expect(payload).toEqual({ endedOn: "2026-12-31" });
  });
});
