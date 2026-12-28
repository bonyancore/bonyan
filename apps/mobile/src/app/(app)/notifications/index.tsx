import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from 'expo-router';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  EmptyState,
  ErrorState,
  Icon,
  ListRow,
  LoadingState,
  OfflineState,
  SolidSurface,
  StatusBadge,
} from '@/components/ui';
import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { fetchMyPermissions } from '@/features/auth/api';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';
import type { NotificationDto } from '@/features/notifications/api';
import {
  NotificationDetailSheet,
} from '@/features/notifications/notification-detail-sheet';
import { resolveMobileNotificationAction } from '@/features/notifications/notification-action-resolver';
import {
  handleMobileNotificationPress,
  handleMobileRelatedAction,
  switchNotificationProject,
  type MobilePressLock,
} from '@/features/notifications/notification-interaction';
import {
  useMarkAllNotificationsReadMutation,
  useMarkNotificationReadMutation,
  useNotificationForegroundRefresh,
  useNotificationInboxQuery,
} from '@/features/notifications/queries';

export default function NotificationsScreen() {
  const { t, i18n } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const isOnline = useOnlineStatus();
  useNotificationForegroundRefresh(isOnline);
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);
  const selectProject = useFieldContextStore((s) => s.selectProject);
  const { activeProjectId, projects } = useValidatedFieldContext();

  const query = useNotificationInboxQuery();
  const markRead = useMarkNotificationReadMutation();
  const markAllRead = useMarkAllNotificationsReadMutation();

  const [detailNotification, setDetailNotification] = useState<NotificationDto | null>(null);
  const [sheetVisible, setSheetVisible] = useState(false);
  const pressLockRef = useRef<MobilePressLock>({ current: null });

  const items = query.data?.items ?? [];
  const hasUnread = items.some((n) => !n.isRead);

  const detailAction = resolveMobileNotificationAction(detailNotification);
  const detailProject = detailNotification?.projectId
    ? projects.find((p) => p.id === detailNotification.projectId) ?? null
    : null;
  const detailProjectName = detailProject
    ? (i18n.language === 'ar'
        ? detailProject.nameAr || detailProject.nameEn || detailProject.code
        : detailProject.nameEn || detailProject.nameAr || detailProject.code) || null
    : null;

  /**
   * Switch to the notification's project (only when the user can access it) and wait for the
   * project permission context to refresh before any project-scoped request is initiated.
   */
  const reportProjectUnavailable = () => {
    Alert.alert(
      t('notifications.projectUnavailableTitle'),
      t('notifications.projectUnavailableBody'),
    );
  };

  /**
   * Switch to the notification's project (only when the user can access it) and wait for the
   * project permission context to refresh before any project-scoped request is initiated.
   */
  const switchProjectIfNeeded = (item: NotificationDto): Promise<boolean> =>
    switchNotificationProject(item, {
      activeProjectId,
      projects,
      refreshPermissions: async (projectId) => {
        await queryClient.fetchQuery({
          queryKey: queryKeys.auth.permissions(user?.tenantId, user?.id, projectId),
          queryFn: ({ signal }) => fetchMyPermissions(projectId, signal),
          staleTime: 0,
        });
      },
      selectProject,
      onUnavailable: reportProjectUnavailable,
    });

  const interactionDeps = {
    markRead: (id: string) => {
      markRead.mutate(id);
    },
    switchProject: switchProjectIfNeeded,
    navigate: (route: string) => {
      router.push(route as never);
    },
    openDetails: (detail: NotificationDto) => {
      setDetailNotification(detail);
      setSheetVisible(true);
    },
  };

  const handlePress = async (item: NotificationDto) => {
    await handleMobileNotificationPress(item, interactionDeps, pressLockRef.current);
  };

  const handleOpenRelatedAction = async () => {
    if (!detailNotification) return;
    const action = resolveMobileNotificationAction(detailNotification);
    const opened = await handleMobileRelatedAction(detailNotification, action, interactionDeps);
    if (opened) {
      setSheetVisible(false);
    }
  };

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('notifications.title')}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-4 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={query.isRefetching}
            onRefresh={() => {
              void query.refetch();
            }}
            tintColor={colors.action}
          />
        }
      >
        {!isOnline ? (
          <OfflineState
            message={t('sync.offline')}
            subMessage={t('sync.offlineBanner')}
          />
        ) : null}

        {hasUnread && isOnline ? (
          <View className="flex-row justify-end">
            <Button
              label={t('notifications.markAllRead')}
              variant="secondary"
              size="compact"
              loading={markAllRead.isPending}
              onPress={() => markAllRead.mutate()}
            />
          </View>
        ) : null}

        {query.isLoading ? (
          <LoadingState count={3} />
        ) : query.isError ? (
          <ErrorState
            title={t('notifications.loadError')}
            subtitle={query.error.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void query.refetch();
            }}
          />
        ) : items.length === 0 ? (
          <EmptyState
            icon="bell"
            title={t('notifications.emptyTitle')}
            subtitle={t('notifications.emptySubtitle')}
          />
        ) : (
          <SolidSurface style={{ overflow: 'hidden' }}>
            {items.map((item, idx) => (
              <View key={item.id}>
                {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                <ListRow
                  leading={
                    <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                      <Icon
                        name={
                          item.category === 'approval'
                            ? 'approvals'
                            : item.category === 'procurement'
                              ? 'procurement'
                              : 'bell'
                        }
                        size={18}
                        color={!item.isRead ? colors.action : colors.foregroundSoft}
                      />
                    </View>
                  }
                  title={item.title}
                  subtitle={item.body}
                  trailing={
                    !item.isRead ? (
                      <StatusBadge
                        status="info"
                        label={t('notifications.newBadge')}
                        size="compact"
                      />
                    ) : undefined
                  }
                  onPress={() => {
                    void handlePress(item);
                  }}
                />
              </View>
            ))}
          </SolidSurface>
        )}
      </ScrollView>

      <NotificationDetailSheet
        notification={detailNotification}
        visible={sheetVisible}
        onClose={() => setSheetVisible(false)}
        action={detailAction}
        projectName={detailProjectName}
        onOpenRelatedAction={() => {
          void handleOpenRelatedAction();
        }}
      />
    </View>
  );
}
