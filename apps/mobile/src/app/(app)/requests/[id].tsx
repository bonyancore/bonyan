import { useLocalSearchParams, useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  ErrorState,
  LoadingState,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
} from '@/components/ui';
import { colors } from '@/design/tokens';
import { getStatusBadgeSpec } from '@/features/context/model';
import { usePurchaseRequestDetailQuery } from '@/features/procurement/queries';

export default function PurchaseRequestDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const prId = typeof id === 'string' ? id : undefined;
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();

  const query = usePurchaseRequestDetailQuery(prId);
  const pr = query.data;
  const badge = pr ? getStatusBadgeSpec(pr.status) : null;

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={pr?.prNumber ?? t('procurement.requestDetail')}
        subtitle={t('procurement.requestDetail')}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + 36,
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
        {query.isLoading ? (
          <LoadingState count={3} />
        ) : query.isError ? (
          <ErrorState
            title={t('procurement.requestDetail')}
            subtitle={query.error.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void query.refetch();
            }}
          />
        ) : pr ? (
          <>
            <SolidSurface style={{ padding: 16 }}>
              <View className="gap-3">
                <View className="flex-row items-center justify-between gap-2">
                  <Text variant="overline" tone="muted">
                    {pr.prNumber ?? pr.id}
                  </Text>
                  {badge ? (
                    <StatusBadge
                      status={badge.badge}
                      label={t(badge.labelKey)}
                      size="compact"
                    />
                  ) : null}
                </View>

                {pr.priority ? (
                  <Text variant="footnote" tone="soft">
                    {`${t('procurement.priorityLabel')}: ${pr.priority}`}
                  </Text>
                ) : null}

                {pr.budgetStatus ? (
                  <Text variant="footnote" tone="soft">
                    {`${t('procurement.budgetStatus')}: ${pr.budgetStatus}`}
                  </Text>
                ) : null}

                {pr.estimatedAmount !== null && pr.currency ? (
                  <Text variant="bodyStrong">
                    {`${pr.currency} ${pr.estimatedAmount.toLocaleString('en-US')}`}
                  </Text>
                ) : null}

                {pr.rejectionReason ? (
                  <Text variant="footnote" tone="danger">
                    {pr.rejectionReason}
                  </Text>
                ) : null}

                {pr.notes ? (
                  <Text variant="caption" tone="muted">
                    {pr.notes}
                  </Text>
                ) : null}
              </View>
            </SolidSurface>

            <SectionContainer title={t('procurement.lines')} solidBody>
              <View className="gap-3 p-4">
                {pr.lines.map((line, index) => (
                  <View
                    key={line.id}
                    className={index > 0 ? 'border-t border-line pt-3 gap-1' : 'gap-1'}
                  >
                    <Text variant="bodyStrong">{line.itemDescription}</Text>
                    <Text variant="footnote" tone="soft">
                      {`${line.quantity} ${line.unitCode}${line.neededByDate ? ` · ${line.neededByDate}` : ''}`}
                    </Text>
                  </View>
                ))}
              </View>
            </SectionContainer>
          </>
        ) : null}
      </ScrollView>
    </View>
  );
}
