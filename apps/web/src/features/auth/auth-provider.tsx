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
  cleanupLegacyAuthStorage,
  scheduleProactiveRefresh,
  subscribeAuthEvents,
} from "./session-coordinator";
import { ensureApiAuthConfigured, useAuthStore } from "./store";
import type { CurrentUser, MePermissionsResponse } from "./types";

const RETRY_BACKOFF_MS = [2_000, 4_000, 8_000, 16_000, 30_000];

interface BootstrapDeps {
  setSession: (accessToken: string, user: CurrentUser, expiresIn?: number) => void;
  setAccessToken: (accessToken: string | null, expiresIn?: number) => void;
  setReconnecting: (reconnecting: boolean) => void;
  setProjectPermissions: (payload: MePermissionsResponse) => void;
  clearSession: () => void;
  setExpiresInSeconds: (seconds: number) => void;
}

let bootstrapInFlight: Promise<void> | null = null;

/**
 * Restores the session from the refresh cookie exactly once per page load.
 *
 * Deliberately module-level and idempotent: React StrictMode invokes effects twice in
 * development, and a per-effect cancellation flag meant the first pass was cancelled by
 * its own cleanup while the second pass found status already "loading" and returned.
 * The session never resolved and the app sat on "Loading session..." forever.
 */
function runSessionBootstrap(deps: BootstrapDeps): Promise<void> {
  if (bootstrapInFlight) {
    return bootstrapInFlight;
  }

  const attempt = async (attemptNo: number): Promise<void> => {
    try {
      const refreshed = await refreshSessionWithBff();
      if (!refreshed?.accessToken) {
        deps.clearSession();
        return;
      }
      const nextExpiresIn = refreshed.expiresIn ?? 900;
      deps.setExpiresInSeconds(nextExpiresIn);
      deps.setAccessToken(refreshed.accessToken, nextExpiresIn);
      const user = refreshed.user ?? (await fetchCurrentUser());
      deps.setSession(refreshed.accessToken, user, nextExpiresIn);
      // Permissions are an enhancement, not a precondition for rendering. A failure here
      // must not strand the app on "Loading session..." — setSession already moved the
      // store out of loading, so let per-project permissions fill in later.
      try {
        deps.setProjectPermissions(await fetchMyPermissions());
      } catch {
        void 0;
      }
    } catch {
      deps.setReconnecting(true);
      const delay = RETRY_BACKOFF_MS[Math.min(attemptNo, RETRY_BACKOFF_MS.length - 1)];
      await new Promise((resolve) => setTimeout(resolve, delay));
      return attempt(attemptNo + 1);
    }
  };

  bootstrapInFlight = attempt(0).finally(() => {
    bootstrapInFlight = null;
  });

  return bootstrapInFlight;
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const status = useAuthStore((s) => s.status);
  const accessToken = useAuthStore((s) => s.accessToken);
  const userId = useAuthStore((s) => s.user?.id ?? null);
  const setSession = useAuthStore((s) => s.setSession);
  const setAccessToken = useAuthStore((s) => s.setAccessToken);
  const setStatus = useAuthStore((s) => s.setStatus);
  const setReconnecting = useAuthStore((s) => s.setReconnecting);
  const setProjectPermissions = useAuthStore((s) => s.setProjectPermissions);
  const clearSession = useAuthStore((s) => s.clearSession);
  const queryClient = useQueryClient();
  const router = useRouter();
  const previousUserIdRef = useRef<string | null>(null);
  const [expiresInSeconds, setExpiresInSeconds] = useState(900);

  useEffect(() => {
    cleanupLegacyAuthStorage();
  }, []);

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
      onRefreshed: () => {
        if (useAuthStore.getState().status !== "authenticated") {
          return;
        }
        void (async () => {
          try {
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
          } catch {
            setReconnecting(true);
          }
        })();
      },
      onLogout: () => {
        clearSession();
        queryClient.clear();
        router.replace("/login");
      },
    });
  }, [setAccessToken, setReconnecting, clearSession, queryClient, router]);

  useEffect(() => {
    if (status !== "authenticated" || !accessToken) {
      return;
    }
    let cancelled = false;
    let retryTimer: ReturnType<typeof setTimeout> | null = null;

    const attemptRefresh = async (attempt: number) => {
      try {
        const refreshed = await refreshSessionWithBff();
        if (cancelled) {
          return;
        }
        if (!refreshed?.accessToken) {
          clearSession();
          queryClient.clear();
          router.replace("/login?reason=expired");
          return;
        }
        const nextExpiresIn = refreshed.expiresIn ?? 900;
        setAccessToken(refreshed.accessToken, nextExpiresIn);
        setExpiresInSeconds(nextExpiresIn);
      } catch {
        if (cancelled) {
          return;
        }
        setReconnecting(true);
        const delay = RETRY_BACKOFF_MS[Math.min(attempt, RETRY_BACKOFF_MS.length - 1)];
        retryTimer = setTimeout(() => {
          void attemptRefresh(attempt + 1);
        }, delay);
      }
    };

    const stopProactive = scheduleProactiveRefresh(expiresInSeconds, async () => {
      await attemptRefresh(0);
    });

    return () => {
      cancelled = true;
      if (retryTimer) {
        clearTimeout(retryTimer);
      }
      stopProactive();
    };
  }, [
    status,
    accessToken,
    expiresInSeconds,
    setAccessToken,
    setReconnecting,
    clearSession,
    queryClient,
    router,
  ]);

  // Session bootstrap runs once per page load, outside the component's lifecycle.
  // It has to be a module-level singleton rather than effect-local state: React
  // StrictMode double-invokes effects in development, so an effect-scoped `cancelled`
  // flag let the cleanup kill the first pass while a status guard blocked the second,
  // leaving every hard reload of an authenticated page stuck on "Loading session...".
  useEffect(() => {
    ensureApiAuthConfigured();

    if (useAuthStore.getState().status !== "idle") {
      return;
    }

    setStatus("loading");
    void runSessionBootstrap({
      setSession,
      setAccessToken,
      setReconnecting,
      setProjectPermissions,
      clearSession,
      setExpiresInSeconds,
    });
  }, [
    setSession,
    setAccessToken,
    setStatus,
    setReconnecting,
    setProjectPermissions,
    clearSession,
  ]);

  return <>{children}</>;
}

export function useAuth() {
  const user = useAuthStore((s) => s.user);
  const effectivePermissions = useAuthStore((s) => s.effectivePermissions);
  const status = useAuthStore((s) => s.status);
  const reconnecting = useAuthStore((s) => s.reconnecting);
  const accessToken = useAuthStore((s) => s.accessToken);
  const clearSession = useAuthStore((s) => s.clearSession);
  const queryClient = useQueryClient();
  const router = useRouter();

  const logout = async () => {
    let revoked = false;
    try {
      const result = await logoutWithBff(accessToken);
      revoked = result.revoked;
    } finally {
      clearSession();
      queryClient.clear();
      router.replace(revoked ? "/login" : "/login?reason=logout_unconfirmed");
    }
  };

  return {
    user,
    status,
    reconnecting,
    isAuthenticated: status === "authenticated" && user !== null,
    isLoading: status === "idle" || status === "loading",
    can: (permission: string) =>
      hasPermission(effectivePermissions ?? user?.permissions, permission),
    logout,
  };
}
