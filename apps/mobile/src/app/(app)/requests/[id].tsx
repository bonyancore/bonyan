import { useLocalSearchParams, useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ElevatedCard,
  ErrorState,
  LoadingState,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
  TimelineItem,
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
  const st = pr?.status?.toLowerCase() ?? 'draft';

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
            <ElevatedCard style={{ padding: 16 }}>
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

                {pr.estimatedAmount !== null && pr.currency ? (
                  <Text variant="kpi">
                    {`${pr.estimatedAmount.toLocaleString('en-US')} ${pr.currency}`}
                  </Text>
                ) : null}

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

                {pr.approvalInstanceId ? (
                  <View className="pt-1">
                    <Button
                      label={t('procurement.openApproval')}
                      variant="primary"
                      onPress={() =>
                        router.push(`/(app)/approvals/${pr.approvalInstanceId}`)
                      }
                    />
                  </View>
                ) : null}
              </View>
            </ElevatedCard>

            <SectionContainer title={t('procurement.lines')} solidBody>
              <View className="gap-3 p-4">
                {pr.lines.map((line, index) => (
                  <View
                    key={line.id}
                    className={index > 0 ? 'border-t border-line pt-3 gap-1' : 'gap-1'}
                  >
                    <Text variant="bodyStrong">{line.itemDescription}</Text>
                    <View className="flex-row items-center justify-between">
                      <Text variant="caption" tone="muted">
                        {line.neededByDate ?? '—'}
                      </Text>
                      <Text variant="figure" tone="action">
                        {`${line.quantity} ${line.unitCode}`}
                      </Text>
                    </View>
                  </View>
                ))}
              </View>
            </SectionContainer>

            <SolidSurface style={{ padding: 16 }}>
              <TimelineItem
                title={t('status.draft')}
                state="completed"
              />
              <TimelineItem
                title={t('status.submitted')}
                state={st === 'draft' ? 'active' : 'completed'}
              />
              <TimelineItem
                title={t('status.approved')}
                subtitle={pr.rejectionReason ?? undefined}
                state={
                  st === 'approved'
                    ? 'completed'
                    : st === 'submitted' || st === 'pending_approval'
                      ? 'active'
                      : 'pending'
                }
                isLast
              />
            </SolidSurface>
          </>
        ) : null}
      </ScrollView>
    </View>
  );
}
