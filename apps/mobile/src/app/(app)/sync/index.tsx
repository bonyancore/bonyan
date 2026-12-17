import { useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ElevatedCard,
  EmptyState,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  type StatusName,
  Text,
} from '@/components/ui';
import { useAuthStore } from '@/core/auth/session-store';
import {
  type OutboxSyncStatus,
  scopeOutboxRecords,
  useOfflineOutboxStore,
} from '@/core/offline/outbox';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';

const OUTBOX_STATUS_BADGE: Record<OutboxSyncStatus, StatusName> = {
  pending: 'atRisk',
  syncing: 'inProgress',
  synced: 'onTrack',
  retry_scheduled: 'atRisk',
  conflict: 'blocked',
  failed: 'blocked',
};

export default function SyncStatusScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const isOnline = useOnlineStatus();
  const user = useAuthStore((s) => s.user);

  const allRecords = useOfflineOutboxStore((s) => s.records);
  const isFlushing = useOfflineOutboxStore((s) => s.isFlushing);
  const flushForOwner = useOfflineOutboxStore((s) => s.flushForOwner);
  const removeRecord = useOfflineOutboxStore((s) => s.removeRecord);
  const clearSyncedForOwner = useOfflineOutboxStore((s) => s.clearSyncedForOwner);

  const scoped = scopeOutboxRecords(allRecords, user?.tenantId, user?.id);
  const hasPending = scoped.some((r) => r.syncStatus !== 'synced');
  const hasSynced = scoped.some((r) => r.syncStatus === 'synced');

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('syncCenter.title')}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        showsVerticalScrollIndicator={false}
      >
        <ElevatedCard style={{ padding: 16 }}>
          <View className="gap-3">
            <View className="flex-row items-center justify-between">
              <Text variant="headline">{t('syncCenter.networkStatus')}</Text>
              <StatusBadge
                status={isOnline ? 'onTrack' : 'atRisk'}
                label={isOnline ? t('sync.synced') : t('sync.offline')}
                size="compact"
              />
            </View>
            <Text variant="caption" tone="muted">
              {t('syncCenter.isolationNote')}
            </Text>

            {hasPending || hasSynced ? (
              <View className="flex-row gap-3 pt-1">
                {hasPending && isOnline ? (
                  <View className="flex-1">
                    <Button
                      label={t('syncCenter.syncNow')}
                      variant="primary"
                      loading={isFlushing}
                      onPress={() => {
                        void flushForOwner(user?.tenantId, user?.id);
                      }}
                    />
                  </View>
                ) : null}
                {hasSynced && user?.tenantId && user?.id ? (
                  <View className="flex-1">
                    <Button
                      label={t('syncCenter.clearSynced')}
                      variant="secondary"
                      onPress={() => clearSyncedForOwner(user.tenantId, user.id)}
                    />
                  </View>
                ) : null}
              </View>
            ) : null}
          </View>
        </ElevatedCard>

        {scoped.length === 0 ? (
          <EmptyState
            icon="checkCircle"
            title={t('syncCenter.emptyTitle')}
            subtitle={t('syncCenter.emptySubtitle')}
          />
        ) : (
          <SectionContainer
            title={t('syncCenter.pendingItems', { count: scoped.length })}
            solidBody
          >
            {scoped.map((rec, idx) => (
              <View key={rec.localRecordId}>
                {idx > 0 ? <View className="h-px bg-line ms-4" /> : null}
                <View className="gap-2 p-4">
                  <View className="flex-row items-center justify-between">
                    <Text variant="bodyStrong" className="flex-1 pe-2">
                      {rec.title}
                    </Text>
                    <StatusBadge
                      status={OUTBOX_STATUS_BADGE[rec.syncStatus]}
                      label={
                        rec.syncStatus === 'conflict'
                          ? t('syncCenter.conflictBadge')
                          : rec.retryCount > 0
                            ? t('syncCenter.retryBadge', { count: rec.retryCount })
                            : rec.syncStatus
                      }
                      size="compact"
                    />
                  </View>

                  <Text variant="caption" tone="muted">
                    {`${rec.entityType} · ${rec.operationType} · ${rec.createdAt.slice(0, 16).replace('T', ' ')}`}
                  </Text>

                  {rec.lastErrorMessage ? (
                    <Text variant="caption" tone="danger">
                      {rec.lastErrorMessage}
                    </Text>
                  ) : null}

                  <View className="flex-row justify-end pt-1">
                    <Button
                      label={t('syncCenter.removeItem')}
                      variant="secondary"
                      size="compact"
                      onPress={() => removeRecord(rec.localRecordId)}
                    />
                  </View>
                </View>
              </View>
            ))}
          </SectionContainer>
        )}

        <SolidSurface style={{ padding: 14 }}>
          <Text variant="caption" tone="muted">
            {t('syncCenter.isolationNote')}
          </Text>
        </SolidSurface>
      </ScrollView>
    </View>
  );
}
