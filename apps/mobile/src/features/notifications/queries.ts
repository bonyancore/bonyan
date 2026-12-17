import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import {
  getNotificationInbox,
  getNotificationUnreadCount,
  markAllNotificationsRead,
  markNotificationRead,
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

export function useMarkNotificationReadMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  return useMutation({
    mutationFn: (id: string) => markNotificationRead(id),
    onSuccess: () => {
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
