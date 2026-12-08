import { describe, expect, it } from "vitest";
import { tenantQueryKey } from "./tenant-context";

describe("tenantQueryKey", () => {
  it("isolates keys by tenantId", () => {
    expect(tenantQueryKey("t1", "roles", "list")).toEqual(["tenant", "t1", "roles", "list"]);
    expect(tenantQueryKey("t2", "roles", "list")).toEqual(["tenant", "t2", "roles", "list"]);
    expect(tenantQueryKey(null, "roles")).toEqual(["tenant", "anonymous", "roles"]);
  });
});
