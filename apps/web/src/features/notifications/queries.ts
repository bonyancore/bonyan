"use client";

import { useRef } from "react";
import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import {
  archiveNotification,
  fetchNotificationInbox,
  fetchNotificationPreferences,
  fetchNotificationTemplates,
  fetchUnreadNotificationCount,
  markAllNotificationsRead,
  markNotificationRead,
  updateNotificationPreference,
  type NotificationInboxCursor,
  type NotificationPreferenceDto,
  type UpdateNotificationPreferenceRequest,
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

export function useMarkNotificationRead() {
  const qc = useQueryClient();
  const keys = useNotificationKeys();
  return useMutation({
    mutationFn: markNotificationRead,
    onSuccess: () => {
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

export function useNotificationTemplates(enabled: boolean) {
  const keys = useNotificationKeys();
  return useQuery({
    queryKey: keys.templates(),
    queryFn: fetchNotificationTemplates,
    enabled,
  });
}
