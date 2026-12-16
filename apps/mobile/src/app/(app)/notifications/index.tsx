import { useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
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
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import {
  useMarkAllNotificationsReadMutation,
  useMarkNotificationReadMutation,
  useNotificationInboxQuery,
} from '@/features/notifications/queries';

export default function NotificationsScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const isOnline = useOnlineStatus();

  const query = useNotificationInboxQuery();
  const markRead = useMarkNotificationReadMutation();
  const markAllRead = useMarkAllNotificationsReadMutation();

  const items = query.data?.items ?? [];
  const hasUnread = items.some((n) => !n.isRead);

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
                    if (!item.isRead) {
                      markRead.mutate(item.id);
                    }
                    if (item.category === 'approval') {
                      router.push('/(app)/(tabs)/approvals');
                    }
                  }}
                />
              </View>
            ))}
          </SolidSurface>
        )}
      </ScrollView>
    </View>
  );
}
