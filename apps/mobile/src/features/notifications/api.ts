import type {
  NotificationInboxPage,
  NotificationPreferenceDto,
  UnreadCountResponse,
  UpdateNotificationPreferenceRequest,
} from '@/core/api/contracts';
import { openapiRequest } from '@/core/api/openapi';

export interface NotificationInboxParams {
  unreadOnly?: boolean;
  includeArchived?: boolean;
  cursorCreatedAt?: string;
  cursorId?: string;
  pageSize?: number;
}

export async function fetchNotificationInbox(
  params: NotificationInboxParams = {},
  signal?: AbortSignal,
): Promise<NotificationInboxPage> {
  const { data } = await openapiRequest<
    '/api/v1/platform/notifications/inbox',
    'get',
    NotificationInboxPage
  >('/api/v1/platform/notifications/inbox', 'get', {
    query: {
      unreadOnly: params.unreadOnly,
      includeArchived: params.includeArchived,
      cursorCreatedAt: params.cursorCreatedAt,
      cursorId: params.cursorId,
      pageSize: params.pageSize ?? 30,
    },
    signal,
  });
  return data;
}

export async function fetchNotificationUnreadCount(
  signal?: AbortSignal,
): Promise<UnreadCountResponse> {
  const { data } = await openapiRequest<
    '/api/v1/platform/notifications/inbox/unread-count',
    'get',
    UnreadCountResponse
  >('/api/v1/platform/notifications/inbox/unread-count', 'get', { signal });
  return data;
}

export async function markNotificationRead(id: string): Promise<void> {
  await openapiRequest('/api/v1/platform/notifications/inbox/{id}/read', 'post', {
    pathParams: { id },
  });
}

export async function archiveNotification(id: string): Promise<void> {
  await openapiRequest('/api/v1/platform/notifications/inbox/{id}/archive', 'post', {
    pathParams: { id },
  });
}

export async function markAllNotificationsRead(): Promise<void> {
  await openapiRequest('/api/v1/platform/notifications/inbox/read-all', 'post');
}

export async function fetchNotificationPreferences(
  signal?: AbortSignal,
): Promise<NotificationPreferenceDto[]> {
  const { data } = await openapiRequest<
    '/api/v1/platform/notifications/preferences',
    'get',
    NotificationPreferenceDto[]
  >('/api/v1/platform/notifications/preferences', 'get', { signal });
  return data;
}

export async function updateNotificationPreference(
  body: UpdateNotificationPreferenceRequest,
): Promise<NotificationPreferenceDto> {
  const { data } = await openapiRequest<
    '/api/v1/platform/notifications/preferences',
    'put',
    NotificationPreferenceDto
  >('/api/v1/platform/notifications/preferences', 'put', { body });
  return data;
}
