import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  ChartContainer,
  EmptyState,
  ErrorState,
  Icon,
  KpiCard,
  ListRow,
  LoadingState,
  OfflineState,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import {
  useCashForecastQuery,
  useCostLedgerSummaryQuery,
  usePayablesQuery,
  useReceivablesQuery,
} from '@/features/cash/queries';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { toNum } from '@/features/reporting/api';
import { useProjectDashboardQuery } from '@/features/reporting/queries';

function toMillions(val: number): number {
  return Number((val / 1_000_000).toFixed(2));
}

function formatAmount(val: number, currency: string): string {
  const abs = Math.abs(val);
  const sign = val < 0 ? '-' : '';
  if (abs >= 1_000_000) {
    return `${sign}${(abs / 1_000_000).toFixed(2)}M ${currency}`;
  }
  return `${val.toLocaleString('en-US')} ${currency}`;
}

export default function FinanceCashScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const [range, setRange] = useState<'4W' | '13W' | '26W'>('13W');
  const weeks = range === '4W' ? 4 : range === '26W' ? 26 : 13;

  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;
  const perms = ctx.effectivePermissions;

  const canViewForecast = canAnyPermission(perms, ['cash.forecast.view'], false);
  const canViewCost = canAnyPermission(perms, ['cost.ledger.view'], false);
  const canViewPayables = canAnyPermission(perms, ['cash.payable.view'], false);
  const canViewReceivables = canAnyPermission(perms, ['cash.receivable.view'], false);
  const canViewDashboard = canAnyPermission(perms, ['reporting.dashboard.view'], false);

  const hasAnyFinancePerm =
    canViewForecast || canViewCost || canViewPayables || canViewReceivables;

  const forecastQuery = useCashForecastQuery(activeProjectId, weeks, canViewForecast);
  const costSummaryQuery = useCostLedgerSummaryQuery(activeProjectId, canViewCost);
  const payablesQuery = usePayablesQuery(activeProjectId, canViewPayables);
  const receivablesQuery = useReceivablesQuery(activeProjectId, canViewReceivables);
  const dashboardQuery = useProjectDashboardQuery(activeProjectId, canViewDashboard);

  const projectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;
  const currency =
    costSummaryQuery.data?.currency ?? ctx.selectedProject?.contractCurrency ?? 'EGP';

  const handleRefresh = () => {
    if (canViewForecast) void forecastQuery.refetch();
    if (canViewCost) void costSummaryQuery.refetch();
    if (canViewPayables) void payablesQuery.refetch();
    if (canViewReceivables) void receivablesQuery.refetch();
    if (canViewDashboard) void dashboardQuery.refetch();
  };

  const positions = forecastQuery.data?.positions ?? [];
  const closingCash =
    positions.length > 0
      ? positions[positions.length - 1]!.closingBalance
      : forecastQuery.data?.openingBalance ?? null;
  const cashTrend = positions.map((p) => p.closingBalance);

  const byMeasure = costSummaryQuery.data?.byMeasure ?? [];
  const findMeasure = (m: string) =>
    byMeasure.find((r) => r.measure.toLowerCase() === m)?.amountBase ?? 0;
  const committed = findMeasure('committed');
  const accrued = findMeasure('accrued');
  const invoiced = findMeasure('invoiced');
  const paid = findMeasure('paid');

  const budgetTotal = toNum(dashboardQuery.data?.cost?.budget);
  const budgetPct =
    budgetTotal && budgetTotal > 0 ? Math.round((committed / budgetTotal) * 100) : null;

  const chartCategories =
    positions.length > 0 ? positions.map((p) => `W${p.weekNumber}`) : ['W1', 'W2'];
  const chartInSeries =
    positions.length > 0 ? positions.map((p) => toMillions(p.expectedInflows)) : [0, 0];
  const chartOutSeries =
    positions.length > 0 ? positions.map((p) => toMillions(p.expectedOutflows)) : [0, 0];

  const payables = payablesQuery.data?.items ?? [];
  const receivables = receivablesQuery.data?.items ?? [];

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('finance.title')}
        subtitle={projectName ?? t('context.noProjectSelected')}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={forecastQuery.isRefetching || costSummaryQuery.isRefetching}
            onRefresh={handleRefresh}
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
        ) : !hasAnyFinancePerm ? (
          <EmptyState
            icon="finance"
            title={t('finance.restrictedTitle')}
            subtitle={t('finance.restrictedSub')}
          />
        ) : forecastQuery.isLoading && costSummaryQuery.isLoading ? (
          <LoadingState count={3} />
        ) : forecastQuery.isError && costSummaryQuery.isError ? (
          <ErrorState
            title={t('finance.loadError')}
            subtitle={forecastQuery.error?.message}
            retryLabel={t('action.retry')}
            onRetry={handleRefresh}
          />
        ) : (
          <>
            {/* Frame 17: 2-Up KPI Cards (Cash position | Budget used) */}
            <View className="flex-row gap-3">
              {canViewForecast ? (
                <View className="flex-1">
                  <KpiCard
                    label={t('finance.cashPosition')}
                    value={closingCash !== null ? formatAmount(closingCash, currency) : '—'}
                    delta={
                      forecastQuery.data
                        ? {
                            label:
                              forecastQuery.data.deficitWeeks > 0
                                ? `${forecastQuery.data.deficitWeeks}W`
                                : t('status.onTrack'),
                            status:
                              forecastQuery.data.deficitWeeks > 0 ? 'atRisk' : 'onTrack',
                          }
                        : undefined
                    }
                    trendData={cashTrend.length > 1 ? cashTrend : undefined}
                    skeleton={forecastQuery.isLoading}
                  />
                </View>
              ) : null}

              {canViewCost ? (
                <View className="flex-1">
                  <KpiCard
                    label={t('finance.budgetUsed')}
                    value={
                      budgetPct !== null ? `${budgetPct}%` : formatAmount(committed, currency)
                    }
                    delta={{
                      label: formatAmount(paid, currency),
                      status: budgetPct && budgetPct > 100 ? 'blocked' : 'info',
                    }}
                    skeleton={costSummaryQuery.isLoading}
                  />
                </View>
              ) : null}
            </View>

            {/* Frame 17: 13-Week Cash In and Out Chart */}
            {canViewForecast && positions.length > 0 ? (
              <ChartContainer
                title={t('finance.chartTitle')}
                subtitle={t('finance.chartSubtitle', { weeks, currency })}
                ranges={['4W', '13W', '26W']}
                activeRange={range}
                onRangeChange={(r) => setRange(r as '4W' | '13W' | '26W')}
                categories={chartCategories}
                series={[
                  {
                    name: t('finance.seriesIn'),
                    color: colors.chartMint,
                    data: chartInSeries,
                  },
                  {
                    name: t('finance.seriesOut'),
                    color: colors.chartGlacier,
                    data: chartOutSeries,
                  },
                ]}
                sourceNote={forecastQuery.data?.generatedAt}
              />
            ) : null}

            {/* Distinct 4-Measure Cost Ledger (Never Summed) */}
            {canViewCost && costSummaryQuery.data ? (
              <SectionContainer title={t('finance.costStatesTitle')} solidBody>
                {[
                  { key: 'committed', label: t('finance.committed'), val: committed },
                  { key: 'accrued', label: t('finance.accrued'), val: accrued },
                  { key: 'invoiced', label: t('finance.invoiced'), val: invoiced },
                  { key: 'paid', label: t('finance.paid'), val: paid },
                ].map((row, idx) => (
                  <View key={row.key}>
                    {idx > 0 ? <View className="h-px bg-line ms-4" /> : null}
                    <View className="flex-row items-center justify-between p-4">
                      <Text variant="body" tone="soft">
                        {row.label}
                      </Text>
                      <Text variant="figure">{formatAmount(row.val, currency)}</Text>
                    </View>
                  </View>
                ))}
              </SectionContainer>
            ) : null}

            {/* Payables Schedule */}
            {canViewPayables ? (
              <SectionContainer title={t('finance.payablesTitle')} solidBody>
                {payables.length === 0 ? (
                  <View className="p-4">
                    <Text variant="caption" tone="muted">
                      {t('finance.noPayables')}
                    </Text>
                  </View>
                ) : (
                  payables.slice(0, 6).map((p, idx) => (
                    <View key={p.id}>
                      {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                      <ListRow
                        leading={
                          <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                            <Icon name="finance" size={18} color={colors.warning} />
                          </View>
                        }
                        title={formatAmount(p.amountBase, p.currency)}
                        subtitle={`${p.sourceType} · ${p.dueDate}`}
                        trailing={
                          <StatusBadge status="info" label={p.status} size="compact" />
                        }
                      />
                    </View>
                  ))
                )}
              </SectionContainer>
            ) : null}

            {/* Receivables Schedule */}
            {canViewReceivables ? (
              <SectionContainer title={t('finance.receivablesTitle')} solidBody>
                {receivables.length === 0 ? (
                  <View className="p-4">
                    <Text variant="caption" tone="muted">
                      {t('finance.noReceivables')}
                    </Text>
                  </View>
                ) : (
                  receivables.slice(0, 6).map((r, idx) => (
                    <View key={r.id}>
                      {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                      <ListRow
                        leading={
                          <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                            <Icon name="trendingUp" size={18} color={colors.success} />
                          </View>
                        }
                        title={formatAmount(r.amountBase, r.currency)}
                        subtitle={`${r.sourceType} · ${r.expectedDate} · ${r.probabilityPct}%`}
                        trailing={
                          <StatusBadge status="onTrack" label={r.confidence} size="compact" />
                        }
                      />
                    </View>
                  ))
                )}
              </SectionContainer>
            ) : null}

            {/* Frame 17: Payment Certificates & Retention (Honest Backend Gap on Contracts/Subcontracts) */}
            <SectionContainer title={t('finance.certificatesTitle')}>
              <SolidSurface style={{ padding: 16 }}>
                <View className="gap-2">
                  <View className="flex-row items-center gap-2">
                    <Icon name="fileText" size={18} color={colors.action} />
                    <Text variant="bodyStrong">{t('finance.certificatesPendingTitle')}</Text>
                  </View>
                  <Text variant="caption" tone="muted">
                    {t('finance.certificatesPendingSub')}
                  </Text>
                </View>
              </SolidSurface>
            </SectionContainer>
          </>
        )}
      </ScrollView>
    </View>
  );
}
