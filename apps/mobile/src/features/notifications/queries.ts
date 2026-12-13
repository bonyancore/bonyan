import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import {
  archiveNotification,
  fetchNotificationInbox,
  fetchNotificationUnreadCount,
  markAllNotificationsRead,
  markNotificationRead,
} from './api';

export function useNotificationInboxQuery(
  filters: { unreadOnly?: boolean; includeArchived?: boolean } = {},
) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useInfiniteQuery({
    queryKey: queryKeys.notifications.inbox(user?.tenantId, user?.id, filters),
    initialPageParam: undefined as { cursorCreatedAt: string; cursorId: string } | undefined,
    queryFn: ({ pageParam, signal }) =>
      fetchNotificationInbox(
        {
          ...filters,
          cursorCreatedAt: pageParam?.cursorCreatedAt,
          cursorId: pageParam?.cursorId,
          pageSize: 30,
        },
        signal,
      ),
    getNextPageParam: (lastPage) =>
      lastPage.hasMore && lastPage.nextCursorCreatedAt && lastPage.nextCursorId
        ? {
            cursorCreatedAt: lastPage.nextCursorCreatedAt,
            cursorId: lastPage.nextCursorId,
          }
        : undefined,
    enabled: status === 'authenticated' && Boolean(user?.tenantId && user?.id),
    staleTime: 30 * 1000,
    refetchInterval: 60 * 1000,
  });
}

export function useNotificationUnreadCountQuery() {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.notifications.unreadCount(user?.tenantId, user?.id),
    queryFn: ({ signal }) => fetchNotificationUnreadCount(signal),
    enabled: status === 'authenticated' && Boolean(user?.tenantId && user?.id),
    staleTime: 30 * 1000,
    refetchInterval: 60 * 1000,
  });
}

export function useNotificationMutations() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  const invalidateAll = () =>
    queryClient.invalidateQueries({
      queryKey: queryKeys.notifications.all(user?.tenantId, user?.id),
    });

  const markRead = useMutation({
    mutationFn: (id: string) => markNotificationRead(id),
    onSuccess: invalidateAll,
  });

  const archive = useMutation({
    mutationFn: (id: string) => archiveNotification(id),
    onSuccess: invalidateAll,
  });

  const markAllRead = useMutation({
    mutationFn: () => markAllNotificationsRead(),
    onSuccess: invalidateAll,
  });

  return { markRead, archive, markAllRead };
}
