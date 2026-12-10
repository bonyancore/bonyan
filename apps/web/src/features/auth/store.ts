"use client";

import { create } from "zustand";
import { configureApiAuth } from "@/lib/api/client";
import { refreshSessionWithBff } from "./api";
import type { CurrentUser } from "./types";

interface AuthStoreState {
  accessToken: string | null;
  user: CurrentUser | null;
  status: "idle" | "loading" | "authenticated" | "unauthenticated";
  setSession: (accessToken: string, user: CurrentUser) => void;
  setAccessToken: (accessToken: string | null) => void;
  setUser: (user: CurrentUser | null) => void;
  setStatus: (status: AuthStoreState["status"]) => void;
  clearSession: () => void;
}

export const useAuthStore = create<AuthStoreState>((set) => ({
  accessToken: null,
  user: null,
  status: "idle",
  setSession: (accessToken, user) =>
    set({ accessToken, user, status: "authenticated" }),
  setAccessToken: (accessToken) => set({ accessToken }),
  setUser: (user) => set({ user }),
  setStatus: (status) => set({ status }),
  clearSession: () =>
    set({ accessToken: null, user: null, status: "unauthenticated" }),
}));

let authConfigured = false;

export function ensureApiAuthConfigured() {
  if (authConfigured) {
    return;
  }
  authConfigured = true;
  configureApiAuth(
    () => useAuthStore.getState().accessToken,
    async () => {
      const refreshed = await refreshSessionWithBff();
      if (!refreshed?.accessToken) {
        useAuthStore.getState().clearSession();
        return null;
      }
      useAuthStore.getState().setAccessToken(refreshed.accessToken);
      return refreshed.accessToken;
    },
  );
}

export function hasPermission(
  user: CurrentUser | null,
  permission: string,
): boolean {
  if (!user) {
    return false;
  }
  if (user.permissions.includes("*") || user.permissions.includes(permission)) {
    return true;
  }
  return false;
}
