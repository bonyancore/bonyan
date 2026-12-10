"use client";

import { useEffect, useRef, useState, type ReactNode } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "@/i18n/navigation";
import { hasPermission } from "@/features/authorization";
import {
  fetchCurrentUser,
  fetchMyPermissions,
  logoutWithBff,
  refreshSessionWithBff,
} from "./api";
import {
  scheduleProactiveRefresh,
  subscribeAuthEvents,
} from "./session-coordinator";
import { ensureApiAuthConfigured, useAuthStore } from "./store";

export function AuthProvider({ children }: { children: ReactNode }) {
  const status = useAuthStore((s) => s.status);
  const accessToken = useAuthStore((s) => s.accessToken);
  const userId = useAuthStore((s) => s.user?.id ?? null);
  const setSession = useAuthStore((s) => s.setSession);
  const setAccessToken = useAuthStore((s) => s.setAccessToken);
  const setStatus = useAuthStore((s) => s.setStatus);
  const setProjectPermissions = useAuthStore((s) => s.setProjectPermissions);
  const clearSession = useAuthStore((s) => s.clearSession);
  const queryClient = useQueryClient();
  const router = useRouter();
  const previousUserIdRef = useRef<string | null>(null);
  const [expiresInSeconds, setExpiresInSeconds] = useState(900);

  useEffect(() => {
    if (previousUserIdRef.current && userId && previousUserIdRef.current !== userId) {
      queryClient.clear();
    }
    if (userId) {
      previousUserIdRef.current = userId;
    }
  }, [userId, queryClient]);

  useEffect(() => {
    return subscribeAuthEvents({
      onToken: (nextToken, expiresAt) => {
        const remaining = Math.max(60, Math.floor((expiresAt - Date.now()) / 1000));
        setAccessToken(nextToken, remaining);
        setExpiresInSeconds(remaining);
      },
      onLogout: () => {
        clearSession();
        queryClient.clear();
        router.replace("/login");
      },
    });
  }, [setAccessToken, clearSession, queryClient, router]);

  useEffect(() => {
    if (status !== "authenticated" || !accessToken) {
      return;
    }
    return scheduleProactiveRefresh(expiresInSeconds, async () => {
      const refreshed = await refreshSessionWithBff();
      if (!refreshed?.accessToken) {
        clearSession();
        queryClient.clear();
        router.replace("/login?reason=expired");
        return;
      }
      const nextExpiresIn = refreshed.expiresIn ?? 900;
      setAccessToken(refreshed.accessToken, nextExpiresIn);
      setExpiresInSeconds(nextExpiresIn);
    });
  }, [status, accessToken, expiresInSeconds, setAccessToken, clearSession, queryClient, router]);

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
        const nextExpiresIn = refreshed.expiresIn ?? 900;
        setExpiresInSeconds(nextExpiresIn);
        setAccessToken(refreshed.accessToken, nextExpiresIn);
        const user = refreshed.user ?? (await fetchCurrentUser());
        setSession(refreshed.accessToken, user, nextExpiresIn);
        try {
          const perms = await fetchMyPermissions();
          setProjectPermissions(perms);
        } catch {
          return;
        }
      } catch {
        clearSession();
      }
    })();
  }, [status, setSession, setAccessToken, setStatus, setProjectPermissions, clearSession]);

  return <>{children}</>;
}

export function useAuth() {
  const user = useAuthStore((s) => s.user);
  const effectivePermissions = useAuthStore((s) => s.effectivePermissions);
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
    can: (permission: string) => hasPermission(effectivePermissions ?? user?.permissions, permission),
    logout,
  };
}
