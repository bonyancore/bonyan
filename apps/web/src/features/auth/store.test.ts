import { beforeEach, describe, expect, it } from "vitest";
import { hasPermission, useAuthStore } from "./store";

describe("useAuthStore", () => {
  beforeEach(() => {
    useAuthStore.getState().clearSession();
  });

  it("sets and clears session state cleanly", () => {
    useAuthStore.getState().setSession("tok-123", {
      id: "u1",
      email: "admin@example.com",
      roles: ["tenant_admin"],
      permissions: ["platform.roles.read"],
    });

    const state = useAuthStore.getState();
    expect(state.status).toBe("authenticated");
    expect(state.accessToken).toBe("tok-123");
    expect(state.user?.email).toBe("admin@example.com");

    useAuthStore.getState().clearSession();
    const cleared = useAuthStore.getState();
    expect(cleared.status).toBe("unauthenticated");
    expect(cleared.accessToken).toBeNull();
    expect(cleared.user).toBeNull();
  });

  it("evaluates permissions on user", () => {
    const user = {
      id: "u1",
      email: "admin@example.com",
      roles: ["tenant_admin"],
      permissions: ["platform.roles.read"],
    };
    expect(hasPermission(user, "platform.roles.read")).toBe(true);
    expect(hasPermission(user, "platform.roles.manage")).toBe(false);
    expect(hasPermission(null, "platform.roles.read")).toBe(false);
  });
});
