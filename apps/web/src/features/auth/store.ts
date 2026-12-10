"use client";

import { create } from "zustand";
import { configureApiAuth } from "@/lib/api/client";
import { refreshSessionWithBff } from "./api";
import {
  clearCoordinatorState,
  setCoordinatorToken,
} from "./session-coordinator";
import type { CurrentUser, MePermissionsResponse, ProjectScopeDto } from "./types";

interface AuthStoreState {
  accessToken: string | null;
  user: CurrentUser | null;
  lastUserId: string | null;
  status: "idle" | "loading" | "authenticated" | "unauthenticated";
  reconnecting: boolean;
  effectivePermissions: string[] | null;
  hasProjectViewAll: boolean;
  visibleProjectIds: string[];
  projectScope: ProjectScopeDto | null;
  setSession: (accessToken: string, user: CurrentUser, expiresIn?: number) => void;
  setAccessToken: (accessToken: string | null, expiresIn?: number) => void;
  setUser: (user: CurrentUser | null) => void;
  setStatus: (status: AuthStoreState["status"]) => void;
  setReconnecting: (reconnecting: boolean) => void;
  setProjectPermissions: (payload: MePermissionsResponse) => void;
  clearProjectPermissions: () => void;
  clearSession: () => void;
}

export const useAuthStore = create<AuthStoreState>((set) => ({
  accessToken: null,
  user: null,
  lastUserId: null,
  status: "idle",
  reconnecting: false,
  effectivePermissions: null,
  hasProjectViewAll: false,
  visibleProjectIds: [],
  projectScope: null,
  setSession: (accessToken, user, expiresIn = 900) => {
    setCoordinatorToken(accessToken, expiresIn);
    set({
      accessToken,
      user,
      lastUserId: user.id,
      status: "authenticated",
      reconnecting: false,
    });
  },
  setAccessToken: (accessToken, expiresIn = 900) => {
    setCoordinatorToken(accessToken, expiresIn);
    set({ accessToken, reconnecting: false });
  },
  setUser: (user) => set({ user }),
  setStatus: (status) => set({ status }),
  setReconnecting: (reconnecting) => set({ reconnecting }),
  setProjectPermissions: (payload) =>
    set({
      effectivePermissions: payload.permissions,
      hasProjectViewAll: payload.hasProjectViewAll,
      visibleProjectIds: payload.visibleProjectIds,
      projectScope: payload.projectScope,
    }),
  clearProjectPermissions: () =>
    set({
      effectivePermissions: null,
      hasProjectViewAll: false,
      visibleProjectIds: [],
      projectScope: null,
    }),
  clearSession: () => {
    clearCoordinatorState();
    set({
      accessToken: null,
      user: null,
      status: "unauthenticated",
      reconnecting: false,
      effectivePermissions: null,
      hasProjectViewAll: false,
      visibleProjectIds: [],
      projectScope: null,
    });
  },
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
      try {
        const refreshed = await refreshSessionWithBff();
        if (!refreshed?.accessToken) {
          useAuthStore.getState().clearSession();
          return null;
        }
        useAuthStore.getState().setAccessToken(refreshed.accessToken, refreshed.expiresIn);
        return refreshed.accessToken;
      } catch {
        useAuthStore.getState().setReconnecting(true);
        return null;
      }
    },
  );
}

export function getUserDisplayName(user: CurrentUser | null, locale: string): string {
  if (!user) {
    return "";
  }
  if (locale === "ar") {
    return user.fullNameAr ?? user.fullNameEn ?? user.email;
  }
  return user.fullNameEn ?? user.fullNameAr ?? user.email;
}
