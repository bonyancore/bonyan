import { apiRequest } from '@/core/api/client';

export interface NotificationDto {
  id: string;
  templateCode: string;
  category: string;
  title: string;
  body: string;
  link: string | null;
  entityType?: string | null;
  entityId?: string | null;
  projectId?: string | null;
  moduleCode?: string | null;
  priority: string;
  isRead: boolean;
  isArchived: boolean;
  createdAt: string;
}

export interface NotificationInboxEnvelope {
  items: NotificationDto[];
  hasMore: boolean;
  nextCursorCreatedAt: string | null;
  nextCursorId: string | null;
}

export interface NotificationUnreadCountDto {
  unreadCount: number;
}

export async function getNotificationInbox(
  params: { unreadOnly?: boolean; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<NotificationInboxEnvelope> {
  const res = await apiRequest<NotificationInboxEnvelope>('/api/v1/platform/notifications/inbox', {
    method: 'GET',
    query: {
      unreadOnly: params.unreadOnly,
      pageSize: params.pageSize ?? 50,
    },
    signal,
  });
  return res.data;
}

export async function getNotificationUnreadCount(
  signal?: AbortSignal,
): Promise<NotificationUnreadCountDto> {
  const res = await apiRequest<NotificationUnreadCountDto>(
    '/api/v1/platform/notifications/inbox/unread-count',
    { method: 'GET', signal },
  );
  return res.data;
}

export async function markNotificationRead(id: string): Promise<void> {
  await apiRequest<void>(
    `/api/v1/platform/notifications/inbox/${encodeURIComponent(id)}/read`,
    { method: 'POST' },
  );
}

export async function markAllNotificationsRead(): Promise<void> {
  await apiRequest<void>('/api/v1/platform/notifications/inbox/read-all', {
    method: 'POST',
  });
}
