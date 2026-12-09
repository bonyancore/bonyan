"use client";

import { useEffect, type ReactNode } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "@/i18n/navigation";
import {
  fetchCurrentUser,
  logoutWithBff,
  refreshSessionWithBff,
} from "./api";
import { ensureApiAuthConfigured, hasPermission, useAuthStore } from "./store";

export function AuthProvider({ children }: { children: ReactNode }) {
  const status = useAuthStore((s) => s.status);
  const setSession = useAuthStore((s) => s.setSession);
  const setAccessToken = useAuthStore((s) => s.setAccessToken);
  const setStatus = useAuthStore((s) => s.setStatus);
  const clearSession = useAuthStore((s) => s.clearSession);

  useEffect(() => {
    ensureApiAuthConfigured();
    if (status !== "idle") {
      return;
    }

    setStatus("loading");

    (async () => {
      try {
        const refreshed = await refreshSessionWithBff();
        if (!refreshed?.accessToken) {
          clearSession();
          return;
        }
        setAccessToken(refreshed.accessToken);
        const user = await fetchCurrentUser();
        setSession(refreshed.accessToken, user);
      } catch {
        clearSession();
      }
    })();
  }, [status, setSession, setAccessToken, setStatus, clearSession]);

  return <>{children}</>;
}

export function useAuth() {
  const user = useAuthStore((s) => s.user);
  const status = useAuthStore((s) => s.status);
  const accessToken = useAuthStore((s) => s.accessToken);
  const clearSession = useAuthStore((s) => s.clearSession);
  const queryClient = useQueryClient();
  const router = useRouter();

  const logout = async () => {
    try {
      await logoutWithBff(accessToken);
    } finally {
      clearSession();
      queryClient.clear();
      router.replace("/login");
    }
  };

  return {
    user,
    status,
    isAuthenticated: status === "authenticated" && user !== null,
    isLoading: status === "idle" || status === "loading",
    can: (permission: string) => hasPermission(user, permission),
    logout,
  };
}
