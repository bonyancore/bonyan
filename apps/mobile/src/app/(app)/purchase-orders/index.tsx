import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  ElevatedCard,
  EmptyState,
  ErrorState,
  LoadingState,
  OfflineState,
  PressableScale,
  SearchField,
  StatusBadge,
  Text,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { getStatusBadgeSpec, pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { getActivePoVersion } from '@/features/purchase-orders/api';
import { usePurchaseOrdersQuery } from '@/features/purchase-orders/queries';

export default function PurchaseOrdersScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const [searchText, setSearchText] = useState('');
  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;

  const query = usePurchaseOrdersQuery(activeProjectId);
  const allPos = query.data?.items ?? [];
  const q = searchText.trim().toLowerCase();
  const filteredPos = q
    ? allPos.filter(
        (po) =>
          po.poNumber.toLowerCase().includes(q) || po.status.toLowerCase().includes(q),
      )
    : allPos;

  const projectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('purchaseOrders.title')}
        subtitle={projectName ?? t('context.noProjectSelected')}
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

        {!activeProjectId ? (
          <EmptyState
            icon="projects"
            title={t('context.noProjectSelected')}
            subtitle={t('context.selectProjectPrompt')}
          />
        ) : (
          <>
            <SearchField
              value={searchText}
              onChangeText={setSearchText}
              placeholder={t('purchaseOrders.searchPlaceholder')}
            />

            {query.isLoading ? (
              <LoadingState count={3} />
            ) : query.isError ? (
              <ErrorState
                title={t('purchaseOrders.loadError')}
                subtitle={query.error.message}
                retryLabel={t('action.retry')}
                onRetry={() => {
                  void query.refetch();
                }}
              />
            ) : filteredPos.length === 0 ? (
              <EmptyState
                icon="truck"
                title={t('purchaseOrders.emptyTitle')}
                subtitle={t('purchaseOrders.emptySubtitle')}
              />
            ) : (
              <View className="gap-3">
                {filteredPos.map((po) => {
                  const badge = getStatusBadgeSpec(po.status);
                  const activeVer = getActivePoVersion(po);
                  return (
                    <PressableScale
                      key={po.id}
                      onPress={() => router.push(`/(app)/purchase-orders/${po.id}`)}
                    >
                      <ElevatedCard style={{ padding: 16 }}>
                        <View className="gap-2.5">
                          <View className="flex-row items-center justify-between">
                            <Text variant="headline">{po.poNumber}</Text>
                            <StatusBadge
                              status={badge.badge}
                              label={t(badge.labelKey)}
                              size="compact"
                            />
                          </View>

                          <View className="flex-row items-center justify-between">
                            <Text variant="caption" tone="muted">
                              {activeVer
                                ? `${t('purchaseOrders.versionLabel', { version: activeVer.versionNo })} · ${activeVer.orderDate}`
                                : t('purchaseOrders.versionLabel', {
                                    version: po.currentVersionNo,
                                  })}
                            </Text>
                            {activeVer ? (
                              <Text variant="figure" tone="action">
                                {`${activeVer.totalAmount.toLocaleString('en-US')} ${activeVer.currency}`}
                              </Text>
                            ) : null}
                          </View>
                        </View>
                      </ElevatedCard>
                    </PressableScale>
                  );
                })}
              </View>
            )}
          </>
        )}
      </ScrollView>
    </View>
  );
}
