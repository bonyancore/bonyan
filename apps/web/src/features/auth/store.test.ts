import { beforeEach, describe, expect, it } from "vitest";
import { hasPermission } from "@/features/authorization";
import { getUserDisplayName, useAuthStore } from "./store";
import type { CurrentUser } from "./types";

const SAMPLE_USER: CurrentUser = {
  id: "u1",
  tenantId: "t1",
  email: "admin@example.com",
  fullNameAr: "أحمد علي",
  fullNameEn: "Ahmed Ali",
  phone: null,
  jobTitle: null,
  status: "active",
  locale: "ar",
  numerals: "western",
  calendarPref: "gregorian",
  timeZone: "Africa/Cairo",
  mfaEnabled: false,
  lastLoginAt: null,
  roles: ["tenant_admin"],
  permissions: ["platform.role.view"],
};

describe("useAuthStore", () => {
  beforeEach(() => {
    useAuthStore.getState().clearSession();
  });

  it("sets and clears session state cleanly", () => {
    useAuthStore.getState().setSession("tok-123", SAMPLE_USER);

    const state = useAuthStore.getState();
    expect(state.status).toBe("authenticated");
    expect(state.accessToken).toBe("tok-123");
    expect(state.user?.email).toBe("admin@example.com");
    expect(state.lastUserId).toBe("u1");

    useAuthStore.getState().clearSession();
    const cleared = useAuthStore.getState();
    expect(cleared.status).toBe("unauthenticated");
    expect(cleared.accessToken).toBeNull();
    expect(cleared.user).toBeNull();
  });

  it("resolves user display name by locale", () => {
    expect(getUserDisplayName(SAMPLE_USER, "ar")).toBe("أحمد علي");
    expect(getUserDisplayName(SAMPLE_USER, "en")).toBe("Ahmed Ali");
    expect(getUserDisplayName(null, "ar")).toBe("");
  });

  it("evaluates permissions via authorization checker without wildcard", () => {
    expect(hasPermission(SAMPLE_USER.permissions, "platform.role.view")).toBe(true);
    expect(hasPermission(SAMPLE_USER.permissions, "platform.role.manage")).toBe(false);
    expect(hasPermission(["*"], "platform.role.view")).toBe(false);
  });
});
