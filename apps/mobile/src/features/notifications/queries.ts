import { useEffect, useRef } from 'react';
import { AppState, type AppStateStatus } from 'react-native';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import {
  getNotificationInbox,
  getNotificationUnreadCount,
  markAllNotificationsRead,
  markNotificationRead,
  type NotificationInboxEnvelope,
  type NotificationUnreadCountDto,
} from './api';

export function useNotificationInboxQuery(enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.notifications.inbox(user?.tenantId, user?.id),
    queryFn: ({ signal }) => getNotificationInbox({}, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: 30_000,
  });
}

export function useNotificationUnreadCountQuery(enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.notifications.unreadCount(user?.tenantId, user?.id),
    queryFn: ({ signal }) => getNotificationUnreadCount(signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: 30_000,
  });
}

/**
 * Refreshes notifications when the mobile application returns to the foreground.
 */
export function useNotificationForegroundRefresh(enabled = true) {
  const queryClient = useQueryClient();
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);
  const appStateRef = useRef<AppStateStatus>(AppState.currentState);

  useEffect(() => {
    if (!enabled || status !== 'authenticated' || !user?.tenantId) return;
    const subscription = AppState.addEventListener('change', (nextState) => {
      const wasBackground = appStateRef.current === 'background' || appStateRef.current === 'inactive';
      appStateRef.current = nextState;
      if (wasBackground && nextState === 'active') {
        void queryClient.invalidateQueries({
          queryKey: queryKeys.notifications.all(user.tenantId, user.id),
        });
      }
    });
    return () => subscription.remove();
  }, [enabled, status, user?.tenantId, user?.id, queryClient]);
}

type MarkReadContext = {
  inboxKey: readonly unknown[];
  unreadKey: readonly unknown[];
  previousInbox: NotificationInboxEnvelope | undefined;
  previousUnread: NotificationUnreadCountDto | undefined;
};

export function useMarkNotificationReadMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);
  const inboxKey = queryKeys.notifications.inbox(user?.tenantId, user?.id);
  const unreadKey = queryKeys.notifications.unreadCount(user?.tenantId, user?.id);

  return useMutation({
    mutationFn: (id: string) => markNotificationRead(id),
    onMutate: async (id: string): Promise<MarkReadContext> => {
      await queryClient.cancelQueries({ queryKey: inboxKey });
      const previousInbox = queryClient.getQueryData<NotificationInboxEnvelope>(inboxKey);
      const previousUnread = queryClient.getQueryData<NotificationUnreadCountDto>(unreadKey);

      const wasUnread = previousInbox?.items.some((item) => item.id === id && !item.isRead);
      if (previousInbox) {
        queryClient.setQueryData<NotificationInboxEnvelope>(inboxKey, {
          ...previousInbox,
          items: previousInbox.items.map((item) =>
            item.id === id ? { ...item, isRead: true } : item,
          ),
        });
      }
      if (previousUnread && wasUnread) {
        queryClient.setQueryData<NotificationUnreadCountDto>(unreadKey, {
          ...previousUnread,
          unreadCount: Math.max(0, previousUnread.unreadCount - 1),
        });
      }

      return { inboxKey, unreadKey, previousInbox, previousUnread };
    },
    onError: (_error, _id, context) => {
      if (!context) return;
      if (context.previousInbox) {
        queryClient.setQueryData(context.inboxKey, context.previousInbox);
      }
      if (context.previousUnread) {
        queryClient.setQueryData(context.unreadKey, context.previousUnread);
      }
    },
    onSettled: () => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.notifications.all(user?.tenantId, user?.id),
      });
    },
  });
}

export function useMarkAllNotificationsReadMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  return useMutation({
    mutationFn: () => markAllNotificationsRead(),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.notifications.all(user?.tenantId, user?.id),
      });
    },
  });
}
