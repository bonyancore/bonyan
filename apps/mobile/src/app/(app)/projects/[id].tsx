import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ElevatedCard,
  ErrorState,
  Icon,
  ListRow,
  LoadingState,
  OfflineState,
  PressableScale,
  ProgressBar,
  SectionContainer,
  StatusBadge,
  Text,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { CostCodesSheet, UnitsSheet } from '@/features/context/components/ReferenceCatalogSheets';
import { WorkPackagePickerSheet } from '@/features/context/components/WorkPackagePickerSheet';
import { ZonePickerSheet } from '@/features/context/components/ZonePickerSheet';
import { getStatusBadgeSpec, pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { useProjectScheduleQuery } from '@/features/planning/queries';
import { toNum } from '@/features/reporting/api';
import {
  useApprovalBacklogQuery,
  useProjectDashboardQuery,
  useTradeScorecardQuery,
} from '@/features/reporting/queries';

export default function ProjectDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const projectId = typeof id === 'string' ? id : undefined;

  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const storedProjectId = useFieldContextStore((s) => s.selectedProjectId);
  const selectedZoneId = useFieldContextStore((s) => s.selectedZoneId);
  const selectedWorkPackageId = useFieldContextStore((s) => s.selectedWorkPackageId);
  const recentZoneIdsByProject = useFieldContextStore((s) => s.recentZoneIdsByProject);
  const selectProject = useFieldContextStore((s) => s.selectProject);
  const selectZone = useFieldContextStore((s) => s.selectZone);
  const selectWorkPackage = useFieldContextStore((s) => s.selectWorkPackage);

  const [zoneSheetOpen, setZoneSheetOpen] = useState(false);
  const [wpSheetOpen, setWpSheetOpen] = useState(false);
  const [unitsSheetOpen, setUnitsSheetOpen] = useState(false);
  const [costCodesSheetOpen, setCostCodesSheetOpen] = useState(false);

  const ctx = useValidatedFieldContext(projectId);
  const perms = ctx.effectivePermissions;
  const detail = ctx.projectDetailQuery.data;

  const canViewDashboard = canAnyPermission(perms, ['reporting.dashboard.view'], false);
  const canViewSchedule = canAnyPermission(perms, ['planning.schedule.view'], false);
  const canViewApprovals = canAnyPermission(
    perms,
    ['reporting.approval_backlog.view', 'platform.approval.view_all'],
    false,
  );
  const canViewFinance = canAnyPermission(
    perms,
    ['cash.forecast.view', 'cost.ledger.view', 'cash.payable.view'],
    false,
  );

  const dashboardQuery = useProjectDashboardQuery(projectId, canViewDashboard);
  const tradesQuery = useTradeScorecardQuery(projectId, canViewDashboard);
  const scheduleQuery = useProjectScheduleQuery(projectId, canViewSchedule);
  const approvalsQuery = useApprovalBacklogQuery(projectId, canViewApprovals);

  const isActiveProject = Boolean(projectId && projectId === storedProjectId);
  const recentZoneIds = projectId ? recentZoneIdsByProject[projectId] ?? [] : [];

  const handleRefresh = () => {
    void ctx.projectDetailQuery.refetch();
    void ctx.zonesQuery.refetch();
    void ctx.workPackagesQuery.refetch();
    if (canViewDashboard) {
      void dashboardQuery.refetch();
      void tradesQuery.refetch();
    }
    if (canViewSchedule) void scheduleQuery.refetch();
    if (canViewApprovals) void approvalsQuery.refetch();
  };

  if (ctx.projectDetailQuery.isLoading) {
    return (
      <View className="flex-1" style={{ backgroundColor: colors.background }}>
        <AppBar
          variant="compact"
          title={t('project.summary')}
          onBackPress={() => router.back()}
        />
        <View className="px-5 pt-4">
          <LoadingState count={4} />
        </View>
      </View>
    );
  }

  if (ctx.projectDetailQuery.isError || !detail) {
    return (
      <View className="flex-1" style={{ backgroundColor: colors.background }}>
        <AppBar
          variant="compact"
          title={t('project.summary')}
          onBackPress={() => router.back()}
        />
        <View className="flex-1 justify-center px-5">
          <ErrorState
            title={t('context.projectDetailError')}
            subtitle={ctx.projectDetailQuery.error?.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void ctx.projectDetailQuery.refetch();
            }}
          />
        </View>
      </View>
    );
  }

  const badge = getStatusBadgeSpec(detail.status);
  const projectName = pickLocalizedName(detail.nameAr, detail.nameEn, language);
  const locationText = [detail.city, detail.governorate].filter(Boolean).join(' · ') || detail.code;

  const actualPct = Math.round(toNum(dashboardQuery.data?.actualPct) ?? 0);
  const plannedPct = Math.round(toNum(dashboardQuery.data?.plannedPct) ?? 0);
  const behindPts = Math.max(0, plannedPct - actualPct);

  const budgetAmt = toNum(dashboardQuery.data?.cost?.budget);
  const committedAmt = toNum(dashboardQuery.data?.cost?.committed);
  const budgetUsedPct =
    budgetAmt && budgetAmt > 0 && committedAmt !== null
      ? Math.min(999, Math.round((committedAmt / budgetAmt) * 100))
      : null;

  const activitiesCount = scheduleQuery.data?.activities?.length ?? ctx.workPackages.length;
  const approvalsCount = approvalsQuery.data?.length ?? 0;
  const tradeRows = tradesQuery.data ?? [];

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={projectName}
        subtitle={locationText}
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
            refreshing={ctx.projectDetailQuery.isRefetching || dashboardQuery.isRefetching}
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

        {!isActiveProject && projectId ? (
          <Button
            label={t('context.selectProject')}
            variant="primary"
            onPress={() => selectProject(projectId)}
          />
        ) : null}

        {/* Frame 11: Hero Summary Card */}
        <ElevatedCard style={{ padding: 16 }}>
          <View className="gap-3">
            <View className="flex-row items-center justify-between">
              <StatusBadge
                status={badge.badge}
                label={t(badge.labelKey)}
                size="compact"
              />
              {detail.plannedEndDate ? (
                <Text variant="caption" tone="muted">
                  {t('project.handover', { date: detail.plannedEndDate })}
                </Text>
              ) : (
                <Text variant="caption" tone="muted">
                  {detail.contractCurrency}
                </Text>
              )}
            </View>

            <View className="flex-row items-baseline justify-between pt-1">
              <Text variant="kpi">{`${actualPct}%`}</Text>
              <Text
                variant="footnote"
                tone={behindPts > 0 ? 'warning' : 'success'}
              >
                {behindPts > 0
                  ? t('dashboard.behindPlan', { pts: behindPts })
                  : t('dashboard.onOrAheadPlan')}
              </Text>
            </View>

            <ProgressBar
              value={actualPct}
              plan={plannedPct}
              tone={behindPts > 0 ? 'warning' : actualPct >= 100 ? 'success' : 'info'}
              label={projectName}
            />

            <View className="flex-row items-center justify-between border-t border-line pt-2.5">
              <Text variant="caption" tone="muted">
                {`${detail.code} · ${detail.projectType}`}
              </Text>
              <Text variant="caption" tone="soft">
                {detail.contractValueAmount === null
                  ? t('project.contractValueHidden')
                  : `${detail.contractValueAmount.toLocaleString('en-US')} ${detail.contractCurrency}`}
              </Text>
            </View>
          </View>
        </ElevatedCard>

        {/* Frame 11: 3-Stat Operational Strip (Budget used | Open tasks | Approvals) */}
        <View className="flex-row gap-2.5">
          {canViewFinance ? (
            <PressableScale
              onPress={() => {
                if (projectId) selectProject(projectId);
                router.push('/(app)/cash');
              }}
              className="flex-1"
            >
              <ElevatedCard style={{ padding: 12 }}>
                <Text variant="caption" tone="muted" numberOfLines={1}>
                  {t('project.budgetUsed')}
                </Text>
                <Text variant="figure" className="mt-1">
                  {budgetUsedPct !== null ? `${budgetUsedPct}%` : '—'}
                </Text>
              </ElevatedCard>
            </PressableScale>
          ) : null}

          <PressableScale
            onPress={() => {
              if (projectId) selectProject(projectId);
              router.push('/(app)/(tabs)/tasks');
            }}
            className="flex-1"
          >
            <ElevatedCard style={{ padding: 12 }}>
              <Text variant="caption" tone="muted" numberOfLines={1}>
                {t('project.openTasks')}
              </Text>
              <Text variant="figure" className="mt-1">
                {String(activitiesCount)}
              </Text>
            </ElevatedCard>
          </PressableScale>

          <PressableScale
            onPress={() => {
              if (projectId) selectProject(projectId);
              router.push('/(app)/(tabs)/approvals');
            }}
            className="flex-1"
          >
            <ElevatedCard style={{ padding: 12 }}>
              <Text variant="caption" tone="muted" numberOfLines={1}>
                {t('project.approvals')}
              </Text>
              <Text
                variant="figure"
                tone={approvalsCount > 0 ? 'action' : 'default'}
                className="mt-1"
              >
                {String(approvalsCount)}
              </Text>
            </ElevatedCard>
          </PressableScale>
        </View>

        {/* Frame 11: Trades / Work Packages Scorecard List -> Drills into Frame 12 Trade Detail */}
        <SectionContainer title={t('project.trades')} solidBody>
          {tradeRows.length > 0 ? (
            tradeRows.map((row, idx) => {
              const rowActual = Math.round(toNum(row.actualPct) ?? 0);
              const rowPlan = Math.round(toNum(row.plannedPct) ?? 0);
              const rowSpec = getStatusBadgeSpec(row.status);
              return (
                <View key={row.workPackageId}>
                  {idx > 0 ? <View className="h-px bg-line ms-4" /> : null}
                  <PressableScale
                    onPress={() =>
                      router.push(
                        `/(app)/projects/${detail.id}/trades/${row.workPackageId}` as never,
                      )
                    }
                    className="gap-2 p-4"
                  >
                    <View className="flex-row items-center justify-between">
                      <View className="flex-1 pe-2">
                        <Text variant="bodyStrong" numberOfLines={1}>
                          {row.nameAr || row.code || row.workPackageId.slice(0, 8)}
                        </Text>
                        <Text variant="caption" tone="muted">
                          {t('trades.progressVsPlan', { actual: rowActual, planned: rowPlan })}
                        </Text>
                      </View>
                      <StatusBadge
                        status={rowSpec.badge}
                        label={t(rowSpec.labelKey)}
                        size="compact"
                      />
                    </View>
                    <ProgressBar
                      value={rowActual}
                      plan={rowPlan}
                      tone={rowActual < rowPlan ? 'warning' : 'info'}
                      label={row.code ?? row.workPackageId}
                    />
                  </PressableScale>
                </View>
              );
            })
          ) : ctx.workPackages.length > 0 ? (
            ctx.workPackages.slice(0, 6).map((wp, idx) => {
              const wpSpec = getStatusBadgeSpec(wp.status);
              return (
                <View key={wp.id}>
                  {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                  <ListRow
                    leading={
                      <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                        <Icon name="tasks" size={18} color={colors.info} />
                      </View>
                    }
                    title={pickLocalizedName(wp.nameAr, wp.nameEn, language)}
                    subtitle={wp.code}
                    trailing={
                      <StatusBadge
                        status={wpSpec.badge}
                        label={t(wpSpec.labelKey)}
                        size="compact"
                      />
                    }
                    onPress={() =>
                      router.push(`/(app)/projects/${detail.id}/trades/${wp.id}` as never)
                    }
                  />
                </View>
              );
            })
          ) : (
            <View className="p-4">
              <Text variant="caption" tone="muted">
                {t('project.noTrades')}
              </Text>
            </View>
          )}
        </SectionContainer>

        {/* Field Operations Module Shortcuts */}
        <SectionContainer title={t('project.operations')} solidBody>
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="procurement" size={18} color={colors.action} />
              </View>
            }
            title={t('procurement.requestsListTitle')}
            onPress={() => {
              if (projectId) selectProject(projectId);
              router.push('/(app)/requests');
            }}
          />
          <View className="h-px bg-line ms-14" />
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="truck" size={18} color={colors.info} />
              </View>
            }
            title={t('nav.purchaseOrders')}
            onPress={() => {
              if (projectId) selectProject(projectId);
              router.push('/(app)/purchase-orders');
            }}
          />
          <View className="h-px bg-line ms-14" />
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="fileText" size={18} color={colors.success} />
              </View>
            }
            title={t('nav.dailyReports')}
            onPress={() => {
              if (projectId) selectProject(projectId);
              router.push('/(app)/site-reports');
            }}
          />
          <View className="h-px bg-line ms-14" />
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="trendingUp" size={18} color={colors.warning} />
              </View>
            }
            title={t('nav.progress')}
            onPress={() => {
              if (projectId) selectProject(projectId);
              router.push('/(app)/progress');
            }}
          />
        </SectionContainer>

        {/* Active Context Pickers */}
        <SectionContainer title={t('context.title')} solidBody>
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="target" size={18} color={colors.info} />
              </View>
            }
            title={t('context.zone')}
            subtitle={
              isActiveProject && ctx.selectedZone
                ? `${ctx.selectedZone.code} · ${pickLocalizedName(ctx.selectedZone.nameAr, ctx.selectedZone.nameEn, language)}`
                : ctx.canViewZones
                  ? `${ctx.zones.length}`
                  : t('project.permissionRestricted')
            }
            onPress={
              ctx.canViewZones
                ? () => {
                    if (!isActiveProject && projectId) selectProject(projectId);
                    setZoneSheetOpen(true);
                  }
                : undefined
            }
          />
          <View className="h-px bg-line ms-14" />
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="tasks" size={18} color={colors.success} />
              </View>
            }
            title={t('context.workPackage')}
            subtitle={
              isActiveProject && ctx.selectedWorkPackage
                ? `${ctx.selectedWorkPackage.code} · ${pickLocalizedName(ctx.selectedWorkPackage.nameAr, ctx.selectedWorkPackage.nameEn, language)}`
                : ctx.canViewWorkPackages
                  ? `${ctx.workPackages.length}`
                  : t('project.permissionRestricted')
            }
            onPress={
              ctx.canViewWorkPackages
                ? () => {
                    if (!isActiveProject && projectId) selectProject(projectId);
                    setWpSheetOpen(true);
                  }
                : undefined
            }
          />
          <View className="h-px bg-line ms-14" />
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="cube" size={18} color={colors.action} />
              </View>
            }
            title={t('project.units')}
            onPress={ctx.canViewUnits ? () => setUnitsSheetOpen(true) : undefined}
          />
          <View className="h-px bg-line ms-14" />
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="finance" size={18} color={colors.chartMint} />
              </View>
            }
            title={t('project.costCodes')}
            onPress={ctx.canViewCostCodes ? () => setCostCodesSheetOpen(true) : undefined}
          />
        </SectionContainer>
      </ScrollView>

      <ZonePickerSheet
        visible={zoneSheetOpen}
        onClose={() => setZoneSheetOpen(false)}
        zones={ctx.zones}
        selectedZoneId={isActiveProject ? selectedZoneId : null}
        recentZoneIds={recentZoneIds}
        isLoading={ctx.zonesQuery.isLoading}
        onSelectZone={selectZone}
      />

      <WorkPackagePickerSheet
        visible={wpSheetOpen}
        onClose={() => setWpSheetOpen(false)}
        workPackages={ctx.workPackages}
        zones={ctx.zones}
        selectedWorkPackageId={isActiveProject ? selectedWorkPackageId : null}
        selectedZoneId={isActiveProject ? selectedZoneId : null}
        isLoading={ctx.workPackagesQuery.isLoading}
        hasMore={Boolean(ctx.workPackagesQuery.hasNextPage)}
        isLoadingMore={ctx.workPackagesQuery.isFetchingNextPage}
        onLoadMore={() => {
          void ctx.workPackagesQuery.fetchNextPage();
        }}
        onSelectWorkPackage={selectWorkPackage}
      />

      <UnitsSheet
        visible={unitsSheetOpen}
        onClose={() => setUnitsSheetOpen(false)}
        units={ctx.unitsQuery.data ?? []}
        isLoading={ctx.unitsQuery.isLoading}
        permitted={ctx.canViewUnits}
      />

      <CostCodesSheet
        visible={costCodesSheetOpen}
        onClose={() => setCostCodesSheetOpen(false)}
        costCodes={ctx.costCodesQuery.data ?? []}
        isLoading={ctx.costCodesQuery.isLoading}
        permitted={ctx.canViewCostCodes}
      />
    </View>
  );
}
