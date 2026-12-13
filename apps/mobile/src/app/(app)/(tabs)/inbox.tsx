import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  EmptyState,
  ErrorState,
  LoadingState,
  PressableScale,
  SolidSurface,
  StatusBadge,
  Text,
} from '@/components/ui';
import { colors, layout } from '@/design/tokens';
import { resolveNotificationDeepLink } from '@/features/notifications/deep-link';
import {
  useNotificationInboxQuery,
  useNotificationMutations,
} from '@/features/notifications/queries';

export default function InboxScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();

  const [unreadOnly, setUnreadOnly] = useState(false);

  const inboxQuery = useNotificationInboxQuery({ unreadOnly });
  const { markRead, archive, markAllRead } = useNotificationMutations();

  const items = inboxQuery.data?.pages.flatMap((p) => p.items) ?? [];

  const handleOpenNotification = (id: string, isRead: boolean, link: string | null) => {
    if (!isRead) {
      markRead.mutate(id);
    }
    const target = resolveNotificationDeepLink(link);
    if (target) {
      router.push(target as never);
    }
  };

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar variant="compact" title={t('inbox.title')} />

      <ScrollView
        contentContainerClassName="gap-4 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={inboxQuery.isRefetching}
            onRefresh={() => {
              void inboxQuery.refetch();
            }}
            tintColor={colors.action}
          />
        }
      >
        <View className="flex-row items-center justify-between gap-2">
          <View className="flex-row items-center gap-2">
            <Button
              label={t('inbox.all')}
              variant={!unreadOnly ? 'primary' : 'secondary'}
              size="compact"
              onPress={() => setUnreadOnly(false)}
            />
            <Button
              label={t('inbox.unread')}
              variant={unreadOnly ? 'primary' : 'secondary'}
              size="compact"
              onPress={() => setUnreadOnly(true)}
            />
          </View>

          {items.some((n) => !n.isRead) ? (
            <Button
              label={t('inbox.markAllRead')}
              variant="secondary"
              size="compact"
              loading={markAllRead.isPending}
              onPress={() => markAllRead.mutate()}
            />
          ) : null}
        </View>

        {inboxQuery.isLoading ? (
          <LoadingState count={3} />
        ) : inboxQuery.isError ? (
          <ErrorState
            title={t('inbox.loadError')}
            subtitle={inboxQuery.error.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void inboxQuery.refetch();
            }}
          />
        ) : items.length === 0 ? (
          <EmptyState
            icon="bell"
            title={t('inbox.emptyTitle')}
            subtitle={t('inbox.emptySubtitle')}
          />
        ) : (
          <View className="gap-2.5">
            {items.map((item) => (
              <SolidSurface
                key={item.id}
                style={{
                  padding: 14,
                  borderColor: !item.isRead ? colors.actionRing : colors.line,
                }}
              >
                <PressableScale
                  onPress={() => handleOpenNotification(item.id, item.isRead, item.link)}
                  className="gap-2"
                >
                  <View className="flex-row items-center justify-between gap-2">
                    <StatusBadge
                      status={item.priority === 'urgent' ? 'atRisk' : 'info'}
                      label={item.category}
                      size="compact"
                    />
                    {!item.isRead ? (
                      <View
                        style={{
                          width: 8,
                          height: 8,
                          borderRadius: 4,
                          backgroundColor: colors.action,
                        }}
                      />
                    ) : null}
                  </View>

                  <Text variant="bodyStrong">{item.title}</Text>
                  <Text variant="footnote" tone="soft" numberOfLines={3}>
                    {item.body}
                  </Text>

                  <View className="flex-row items-center justify-end gap-2 pt-1">
                    {!item.isRead ? (
                      <Button
                        label={t('inbox.markRead')}
                        variant="secondary"
                        size="compact"
                        onPress={() => markRead.mutate(item.id)}
                      />
                    ) : null}
                    <Button
                      label={t('inbox.archive')}
                      variant="secondary"
                      size="compact"
                      onPress={() => archive.mutate(item.id)}
                    />
                  </View>
                </PressableScale>
              </SolidSurface>
            ))}

            {inboxQuery.hasNextPage ? (
              <Button
                label={t('action.loadMore')}
                variant="secondary"
                loading={inboxQuery.isFetchingNextPage}
                onPress={() => {
                  void inboxQuery.fetchNextPage();
                }}
              />
            ) : null}
          </View>
        )}
      </ScrollView>
    </View>
  );
}
