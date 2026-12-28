"use client";

import { useEffect, useRef } from "react";
import { getApiBaseUrl } from "@/lib/api/config";
 import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
  type InfiniteData,
} from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import {
  archiveNotification,
  fetchNotificationInbox,
  fetchNotificationPreferences,
  fetchNotificationTemplates,
  updateNotificationTemplate,
  fetchUnreadNotificationCount,
  markAllNotificationsRead,
  markNotificationRead,
  updateNotificationPreference,
  updateQuietHours,
  type NotificationDto,
  type NotificationInboxCursor,
  type NotificationInboxPage,
  type NotificationPreferenceDto,
  type UpdateNotificationPreferenceRequest,
  type UpdateQuietHoursRequest,
} from "./api";

export function useNotificationKeys() {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  return {
    all: tenantQueryKey(tenantId, "notifications"),
    inbox: (unreadOnly = false, includeArchived = false) =>
      tenantQueryKey(tenantId, "notifications", "inbox", {
        unreadOnly,
        includeArchived,
      }),
    unreadCount: () => tenantQueryKey(tenantId, "notifications", "unread-count"),
    preferences: () => tenantQueryKey(tenantId, "notifications", "preferences"),
    templates: () => tenantQueryKey(tenantId, "notifications", "templates"),
  };
}

export function useUnreadNotificationCount(enabled = true) {
  const keys = useNotificationKeys();
  return useQuery({
    queryKey: keys.unreadCount(),
    queryFn: fetchUnreadNotificationCount,
    enabled,
    refetchInterval: 60_000,
    refetchIntervalInBackground: false,
    refetchOnWindowFocus: true,
  });
}

export function useNotificationInbox(
  unreadOnly = false,
  includeArchived = false,
) {
  const keys = useNotificationKeys();
  return useInfiniteQuery({
    queryKey: keys.inbox(unreadOnly, includeArchived),
    queryFn: ({ pageParam }) =>
      fetchNotificationInbox({
        cursor: pageParam,
        pageSize: 25,
        unreadOnly,
        includeArchived,
      }),
    initialPageParam: undefined as NotificationInboxCursor | undefined,
    getNextPageParam: (lastPage) =>
      lastPage.hasMore && lastPage.nextCursorCreatedAt && lastPage.nextCursorId
        ? {
            cursorCreatedAt: lastPage.nextCursorCreatedAt,
            cursorId: lastPage.nextCursorId,
          }
        : undefined,
  });
}

type InboxData = InfiniteData<NotificationInboxPage, NotificationInboxCursor | undefined>;

function isInboxQueryKey(queryKey: readonly unknown[]): boolean {
  return queryKey.includes("notifications") && queryKey.includes("inbox");
}

/** Optimistically mark one item read in every cached inbox page and lower the unread counter. */
export function applyOptimisticMarkRead(
  qc: ReturnType<typeof useQueryClient>,
  unreadKey: readonly unknown[],
  id: string,
): { inbox: Array<[readonly unknown[], InboxData | undefined]>; unreadCount: number | undefined } {
  const inbox = qc.getQueriesData<InboxData>({
    predicate: (q) => {
      const key = q.queryKey as readonly unknown[];
      return key.includes("notifications") && isInboxQueryKey(key);
    },
  });
  const unreadCount = qc.getQueryData<number>(unreadKey);

  const alreadyReadInCache = inbox.some(([, data]) =>
    data?.pages.some((page) =>
      page.items.some((item: NotificationDto) => item.id === id && item.isRead),
    ),
  );

  for (const [key, data] of inbox) {
    if (!data) continue;
    qc.setQueryData<InboxData>(key, {
      ...data,
      pages: data.pages.map((page) => ({
        ...page,
        items: page.items.map((item) =>
          item.id === id ? { ...item, isRead: true } : item,
        ),
      })),
    });
  }

  if (typeof unreadCount === "number" && !alreadyReadInCache && unreadCount > 0) {
    qc.setQueryData<number>(unreadKey, unreadCount - 1);
  }

  return { inbox, unreadCount };
}

export function useMarkNotificationRead() {
  const qc = useQueryClient();
  const keys = useNotificationKeys();
  return useMutation({
    mutationFn: markNotificationRead,
    onMutate: async (id: string) => {
      await qc.cancelQueries({ queryKey: keys.all });
      return applyOptimisticMarkRead(qc, keys.unreadCount(), id);
    },
    onError: (_err, _id, context) => {
      if (!context) return;
      for (const [key, data] of context.inbox) {
        qc.setQueryData(key, data);
      }
      if (typeof context.unreadCount === "number") {
        qc.setQueryData(keys.unreadCount(), context.unreadCount);
      }
    },
    onSettled: () => {
      void qc.invalidateQueries({ queryKey: keys.all });
    },
  });
}

export function useArchiveNotification() {
  const qc = useQueryClient();
  const keys = useNotificationKeys();
  return useMutation({
    mutationFn: archiveNotification,
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.all });
    },
  });
}

function generateIdempotencyKey(): string {
  return typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
}

export function useMarkAllNotificationsRead() {
  const qc = useQueryClient();
  const keys = useNotificationKeys();
  const keyRef = useRef<string | null>(null);

  return useMutation({
    mutationFn: () => {
      if (!keyRef.current) {
        keyRef.current = generateIdempotencyKey();
      }
      return markAllNotificationsRead(keyRef.current);
    },
    onSuccess: () => {
      keyRef.current = null;
      void qc.invalidateQueries({ queryKey: keys.all });
    },
  });
}

export function useNotificationPreferences() {
  const keys = useNotificationKeys();
  return useQuery({
    queryKey: keys.preferences(),
    queryFn: fetchNotificationPreferences,
  });
}

export function useUpdateNotificationPreference() {
  const qc = useQueryClient();
  const keys = useNotificationKeys();

  return useMutation({
    mutationFn: (body: UpdateNotificationPreferenceRequest) =>
      updateNotificationPreference(body),
    onMutate: async (nextPref) => {
      const prefKey = keys.preferences();
      await qc.cancelQueries({ queryKey: prefKey });
      const previous = qc.getQueryData<NotificationPreferenceDto[]>(prefKey);

      qc.setQueryData<NotificationPreferenceDto[]>(prefKey, (old = []) => {
        const idx = old.findIndex(
          (p) => p.category === nextPref.category && p.channel === nextPref.channel,
        );
        const updatedItem: NotificationPreferenceDto = {
          category: nextPref.category,
          channel: nextPref.channel,
          enabled: nextPref.enabled,
          digestMode: nextPref.digestMode,
          quietHoursFrom: nextPref.quietHoursFrom,
          quietHoursTo: nextPref.quietHoursTo,
        };
        if (idx >= 0) {
          const copy = [...old];
          copy[idx] = updatedItem;
          return copy;
        }
        return [...old, updatedItem];
      });

      return { previous };
    },
    onError: (_err, _vars, context) => {
      if (context?.previous) {
        qc.setQueryData(keys.preferences(), context.previous);
      }
    },
    onSettled: () => {
      void qc.invalidateQueries({ queryKey: keys.preferences() });
    },
  });
}

export function useUpdateQuietHours() {
  const qc = useQueryClient();
  const keys = useNotificationKeys();

  return useMutation({
    mutationFn: (body: UpdateQuietHoursRequest) => updateQuietHours(body),
    onSuccess: (items) => {
      qc.setQueryData<NotificationPreferenceDto[]>(keys.preferences(), items);
      void qc.invalidateQueries({ queryKey: keys.preferences() });
    },
  });
}

export function useNotificationTemplates(enabled: boolean) {
  const keys = useNotificationKeys();
  return useQuery({
    queryKey: keys.templates(),
    queryFn: fetchNotificationTemplates,
    enabled,
  });
}

export function useUpdateNotificationTemplate() {
  const qc = useQueryClient();
  const keys = useNotificationKeys();
  return useMutation({
    mutationFn: ({
      id,
      body,
    }: {
      id: string;
      body: import("./api").UpdateNotificationTemplateRequest;
    }) => updateNotificationTemplate(id, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.templates() });
    },
  });
}

/**
 * Opens a server-sent events stream and invalidates unread count + all active inbox variants
 * when the server pushes a notification ping. Coalesces bursts, uses bounded exponential
 * backoff with jitter, and falls back to periodic polling while SSE is disconnected.
 */
export function useNotificationStream(enabled = true) {
  const qc = useQueryClient();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const token = useAuthStore((s) => s.accessToken);

  useEffect(() => {
    if (!enabled || !token) return;
    let cancelled = false;
    let connected = false;
    let coalesceTimer: ReturnType<typeof setTimeout> | null = null;
    let retryTimer: ReturnType<typeof setTimeout> | null = null;
    let fallbackTimer: ReturnType<typeof setInterval> | null = null;
    const controller = new AbortController();

    const unreadKey = tenantQueryKey(tenantId, "notifications", "unread-count");
    const invalidateAllNotificationLists = () => {
      void qc.invalidateQueries({ queryKey: unreadKey });
      void qc.invalidateQueries({
        predicate: (q) => isInboxQueryKey(q.queryKey as readonly unknown[]),
      });
    };

    const scheduleCoalescedRefresh = () => {
      if (coalesceTimer !== null) return;
      coalesceTimer = setTimeout(() => {
        coalesceTimer = null;
        if (!cancelled) {
          invalidateAllNotificationLists();
        }
      }, 250);
    };

    const startFallbackPolling = () => {
      if (fallbackTimer !== null) return;
      fallbackTimer = setInterval(() => {
        if (cancelled || connected) return;
        if (typeof document !== "undefined" && document.hidden) return;
        invalidateAllNotificationLists();
      }, 30_000);
    };

    const stopFallbackPolling = () => {
      if (fallbackTimer !== null) {
        clearInterval(fallbackTimer);
        fallbackTimer = null;
      }
    };

    const handleVisibilityChange = () => {
      if (typeof document !== "undefined" && !document.hidden && !cancelled) {
        invalidateAllNotificationLists();
      }
    };

    if (typeof document !== "undefined") {
      document.addEventListener("visibilitychange", handleVisibilityChange);
    }

    const waitWithBackoff = (attempt: number) =>
      new Promise<void>((resolve) => {
        const base = Math.min(1000 * 2 ** attempt, 30_000);
        const jitter = Math.floor(Math.random() * 500);
        retryTimer = setTimeout(() => {
          retryTimer = null;
          resolve();
        }, base + jitter);
      });

    const run = async () => {
      let retry = 0;
      while (!cancelled) {
        try {
          const res = await fetch(
            `${getApiBaseUrl()}/api/v1/platform/notifications/inbox/stream`,
            {
              headers: {
                Authorization: `Bearer ${token}`,
                Accept: "text/event-stream",
              },
              signal: controller.signal,
            },
          );
          if (!res.ok || !res.body) throw new Error("stream failed");
          connected = true;
          stopFallbackPolling();
          retry = 0;

          const reader = res.body.getReader();
          const decoder = new TextDecoder();
          let buffer = "";
          while (!cancelled) {
            const { done, value } = await reader.read();
            if (done) break;
            buffer += decoder.decode(value, { stream: true });
            const parts = buffer.split("\n\n");
            buffer = parts.pop() ?? "";
            for (const part of parts) {
              if (part.startsWith(":")) continue;
              let event = "message";
              for (const line of part.split("\n")) {
                if (line.startsWith("event:")) event = line.slice(6).trim();
              }
              if (event === "notification") {
                scheduleCoalescedRefresh();
              }
            }
          }
        } catch {
          if (cancelled) return;
        } finally {
          connected = false;
        }
        if (cancelled) return;
        startFallbackPolling();
        retry = Math.min(retry + 1, 6);
        await waitWithBackoff(retry);
      }
    };
    void run();

    return () => {
      cancelled = true;
      controller.abort();
      stopFallbackPolling();
      if (coalesceTimer !== null) clearTimeout(coalesceTimer);
      if (retryTimer !== null) clearTimeout(retryTimer);
      if (typeof document !== "undefined") {
        document.removeEventListener("visibilitychange", handleVisibilityChange);
      }
    };
  }, [enabled, tenantId, token, qc]);
}
