import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  ActivityItem,
  AppBar,
  ApprovalCard,
  Button,
  ContextSwitcher,
  CriticalAlertCard,
  ElevatedCard,
  EmptyState,
  ErrorState,
  Icon,
  KpiCard,
  ListRow,
  LoadingState,
  OfflineState,
  PressableScale,
  ProgressBar,
  QuickActionTile,
  type ScopeOption,
  ScopeSelector,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
} from '@/components/ui';
import { scopeOutboxRecords, useOfflineOutboxStore } from '@/core/offline/outbox';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { useCashForecastQuery } from '@/features/cash/queries';
import { CostCodesSheet, UnitsSheet } from '@/features/context/components/ReferenceCatalogSheets';
import { WorkPackagePickerSheet } from '@/features/context/components/WorkPackagePickerSheet';
import { ZonePickerSheet } from '@/features/context/components/ZonePickerSheet';
import {
  getInitials,
  getStatusBadgeSpec,
  getStatusDotColor,
  getUserDisplayName,
  pickLocalizedName,
} from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';
import { canAnyPermission, useNavShellStore } from '@/features/navigation/shell-store';
import {
  useNotificationInboxQuery,
  useNotificationUnreadCountQuery,
} from '@/features/notifications/queries';
import { toNum } from '@/features/reporting/api';
import {
  useApprovalBacklogQuery,
  useProjectDashboardQuery,
  useReportingExceptionsQuery,
} from '@/features/reporting/queries';

function formatCompactMoney(amount: number, currency?: string | null): string {
  const abs = Math.abs(amount);
  const sign = amount < 0 ? '-' : '';
  const cur = currency ? ` ${currency}` : '';
  if (abs >= 1_000_000) {
    return `${sign}${(abs / 1_000_000).toFixed(1)}M${cur}`;
  }
  if (abs >= 1_000) {
    return `${sign}${(abs / 1_000).toFixed(0)}K${cur}`;
  }
  return `${sign}${abs.toFixed(0)}${cur}`;
}

function formatRelativeTime(iso: string, language: 'ar' | 'en'): string {
  const diffMs = Date.now() - Date.parse(iso);
  if (!Number.isFinite(diffMs) || diffMs < 0) return '';
  const mins = Math.floor(diffMs / 60_000);
  if (mins < 60) return language === 'ar' ? `${Math.max(1, mins)} د` : `${Math.max(1, mins)}m`;
  const hrs = Math.floor(mins / 60);
  if (hrs < 24) return language === 'ar' ? `${hrs} س` : `${hrs}h`;
  const days = Math.floor(hrs / 24);
  return language === 'ar' ? `${days} ي` : `${days}d`;
}

export default function FieldHomeScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();
  const setDrawerOpen = useNavShellStore((s) => s.setDrawerOpen);

  const selectedProjectId = useFieldContextStore((s) => s.selectedProjectId);
  const selectedZoneId = useFieldContextStore((s) => s.selectedZoneId);
  const selectedWorkPackageId = useFieldContextStore((s) => s.selectedWorkPackageId);
  const recentZoneIdsByProject = useFieldContextStore((s) => s.recentZoneIdsByProject);
  const accessNotice = useFieldContextStore((s) => s.accessNotice);
  const selectProject = useFieldContextStore((s) => s.selectProject);
  const selectZone = useFieldContextStore((s) => s.selectZone);
  const selectWorkPackage = useFieldContextStore((s) => s.selectWorkPackage);
  const clearAccessNotice = useFieldContextStore((s) => s.clearAccessNotice);

  const [scope, setScope] = useState<ScopeOption>('project');
  const [contextOpen, setContextOpen] = useState(false);
  const [zoneSheetOpen, setZoneSheetOpen] = useState(false);
  const [wpSheetOpen, setWpSheetOpen] = useState(false);
  const [unitsSheetOpen, setUnitsSheetOpen] = useState(false);
  const [costCodesSheetOpen, setCostCodesSheetOpen] = useState(false);

  const ctx = useValidatedFieldContext();
  const perms = ctx.effectivePermissions;
  const userName = getUserDisplayName(ctx.user, language);
  const firstName = userName.split(' ')[0] || t('app.name');
  const companyName = ctx.user?.jobTitle?.trim() || t('context.companyWorkspace');
  const companyInitials = getInitials(userName || companyName);

  const outboxRecords = useOfflineOutboxStore((s) => s.records);
  const pendingOutboxCount = scopeOutboxRecords(
    outboxRecords,
    ctx.user?.tenantId,
    ctx.user?.id,
  ).filter((r) => r.syncStatus !== 'synced').length;

  const canViewDashboard = canAnyPermission(perms, ['reporting.dashboard.view'], false);
  const canViewAlerts = canAnyPermission(perms, ['reporting.exception.view'], false);
  const canViewApprovals = canAnyPermission(
    perms,
    ['reporting.approval_backlog.view', 'platform.approval.view_all', 'platform.approval.decide'],
    false,
  );
  const canDecideApproval = canAnyPermission(perms, ['platform.approval.decide'], false);
  const canViewCash = canAnyPermission(perms, ['cash.forecast.view'], false);
  const canViewNotifications = canAnyPermission(perms, ['platform.notification.view']);

  const scopedProjectId = scope === 'company' ? null : selectedProjectId;

  const dashboardQuery = useProjectDashboardQuery(selectedProjectId, canViewDashboard);
  const cashQuery = useCashForecastQuery(selectedProjectId, 13, canViewCash);
  const alertsQuery = useReportingExceptionsQuery(scopedProjectId, canViewAlerts);
  const approvalsQuery = useApprovalBacklogQuery(scopedProjectId, canViewApprovals);
  const unreadQuery = useNotificationUnreadCountQuery(canViewNotifications);
  const inboxQuery = useNotificationInboxQuery(canViewNotifications);

  const hour = new Date().getHours();
  const greeting =
    hour < 12
      ? t('dashboard.goodMorning', { name: firstName })
      : hour < 18
        ? t('dashboard.goodAfternoon', { name: firstName })
        : t('dashboard.goodEvening', { name: firstName });

  const todayLabel = new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG' : 'en-US', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
  }).format(new Date());

  const activeProjectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;

  const recentZoneIds = selectedProjectId
    ? recentZoneIdsByProject[selectedProjectId] ?? []
    : [];

  const handleRefresh = () => {
    void ctx.projectsQuery.refetch();
    void ctx.permissionsQuery.refetch();
    if (selectedProjectId) {
      void ctx.projectDetailQuery.refetch();
      void ctx.zonesQuery.refetch();
      void ctx.workPackagesQuery.refetch();
      if (canViewDashboard) void dashboardQuery.refetch();
      if (canViewCash) void cashQuery.refetch();
    }
    if (canViewAlerts) void alertsQuery.refetch();
    if (canViewApprovals) void approvalsQuery.refetch();
    if (canViewNotifications) {
      void unreadQuery.refetch();
      void inboxQuery.refetch();
    }
    void ctx.unitsQuery.refetch();
    void ctx.costCodesQuery.refetch();
  };

  const isRefreshing =
    ctx.projectsQuery.isRefetching ||
    ctx.projectDetailQuery.isRefetching ||
    dashboardQuery.isRefetching ||
    approvalsQuery.isRefetching;

  const activeProjectBadge = ctx.selectedProject
    ? getStatusBadgeSpec(ctx.selectedProject.status)
    : null;

  const unreadCount = unreadQuery.data?.unreadCount ?? 0;
  const actualPct = Math.round(toNum(dashboardQuery.data?.actualPct) ?? 0);
  const plannedPct = Math.round(toNum(dashboardQuery.data?.plannedPct) ?? 0);
  const tradesAtRisk = toNum(dashboardQuery.data?.tradesAtRisk) ?? 0;
  const tradesLate = toNum(dashboardQuery.data?.tradesLate) ?? 0;

  const cashPositions = cashQuery.data?.positions ?? [];
  const latestClosingCash =
    cashPositions.length > 0
      ? cashPositions[cashPositions.length - 1]!.closingBalance
      : cashQuery.data?.openingBalance ?? null;
  const cashTrend = cashPositions.map((p) => p.closingBalance);

  const alerts = alertsQuery.data ?? [];
  const waitingItems = (approvalsQuery.data ?? []).filter((row) =>
    scope === 'mine' && ctx.user?.id ? row.approverIds.includes(ctx.user.id) : true,
  );
  const recentNotifications = (inboxQuery.data?.items ?? []).slice(0, 4);

  const canCreateReport = canAnyPermission(perms, [
    'planning.daily_report.create',
    'planning.daily_report.edit',
  ]);
  const canCreateRequest = canAnyPermission(perms, [
    'planning.site_request.create',
    'procurement.pr.create',
  ]);
  const canCreateGrn = canAnyPermission(perms, ['procurement.grn.create']);

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="large"
        title={greeting}
        subtitle={todayLabel}
        companyName={companyName}
        companyAvatar={companyInitials}
        projectName={activeProjectName ?? t('context.noProjectSelected')}
        onMenuPress={() => setDrawerOpen(true)}
        onCompanyPress={() => setContextOpen(true)}
        onNotificationPress={() => router.push('/(app)/notifications')}
        hasUnreadNotifications={unreadCount > 0 ? unreadCount : false}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 8,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={isRefreshing}
            onRefresh={handleRefresh}
            tintColor={colors.action}
          />
        }
      >
        {!isOnline ? (
          <OfflineState
            message={
              pendingOutboxCount > 0
                ? t('sync.offlineQueued', { count: pendingOutboxCount })
                : t('sync.offline')
            }
            subMessage={t('sync.offlineBanner')}
          />
        ) : pendingOutboxCount > 0 ? (
          <PressableScale onPress={() => router.push('/(app)/sync')}>
            <SolidSurface style={{ padding: 12 }}>
              <View className="flex-row items-center justify-between">
                <View className="flex-row items-center gap-2.5">
                  <Icon name="refresh" size={16} color={colors.action} />
                  <Text variant="footnote" tone="action">
                    {t('syncCenter.pendingItems', { count: pendingOutboxCount })}
                  </Text>
                </View>
                <Icon name="chevronRight" size={16} color={colors.foregroundSoft} />
              </View>
            </SolidSurface>
          </PressableScale>
        ) : null}

        {accessNotice === 'project_access_revoked' ? (
          <SolidSurface
            style={{
              padding: 14,
              borderColor: colors.warning,
              backgroundColor: colors.warningTint,
            }}
          >
            <View className="flex-row items-center justify-between gap-3">
              <View className="flex-row items-center gap-2.5 flex-1">
                <Icon name="alertCircle" size={18} color={colors.warning} />
                <Text variant="footnote" tone="warning" className="flex-1">
                  {t('context.projectAccessRevoked')}
                </Text>
              </View>
              <Button
                label={t('action.dismiss')}
                variant="secondary"
                size="compact"
                onPress={clearAccessNotice}
              />
            </View>
          </SolidSurface>
        ) : null}

        {/* Frame 5 & 7: ScopeSelector (Company | Project | Mine) */}
        <ScopeSelector
          options={[
            { key: 'company', label: t('scope.company') },
            { key: 'project', label: t('scope.project') },
            { key: 'mine', label: t('scope.mine') },
          ]}
          activeScope={scope}
          onSelectScope={setScope}
        />

        {/* Frame 5 & 7: 2-Up KPI Row + Project Progress Card */}
        {selectedProjectId && (canViewCash || canViewDashboard) ? (
          <View className="gap-3">
            <View className="flex-row gap-3">
              {canViewCash ? (
                <View className="flex-1">
                  <PressableScale onPress={() => router.push('/(app)/cash')}>
                    <KpiCard
                      label={t('dashboard.cashPosition')}
                      value={
                        latestClosingCash !== null
                          ? formatCompactMoney(
                              latestClosingCash,
                              ctx.selectedProject?.contractCurrency,
                            )
                          : '—'
                      }
                      delta={
                        cashQuery.data
                          ? {
                              label:
                                cashQuery.data.deficitWeeks > 0
                                  ? `${cashQuery.data.deficitWeeks}W`
                                  : t('status.onTrack'),
                              status:
                                cashQuery.data.deficitWeeks > 0 ? 'atRisk' : 'onTrack',
                            }
                          : undefined
                      }
                      trendData={cashTrend.length > 1 ? cashTrend : undefined}
                      skeleton={cashQuery.isLoading}
                    />
                  </PressableScale>
                </View>
              ) : null}

              {canViewDashboard ? (
                <View className="flex-1">
                  <PressableScale
                    onPress={() => router.push(`/(app)/projects/${selectedProjectId}`)}
                  >
                    <KpiCard
                      label={t('dashboard.openOverruns')}
                      value={String(tradesAtRisk)}
                      delta={{
                        label:
                          tradesLate > 0
                            ? t('dashboard.lateTradesSub', { count: tradesLate })
                            : t('dashboard.onScheduleSub'),
                        status: tradesLate > 0 ? 'atRisk' : 'onTrack',
                      }}
                      skeleton={dashboardQuery.isLoading}
                    />
                  </PressableScale>
                </View>
              ) : null}
            </View>

            {canViewDashboard && dashboardQuery.data ? (
              <PressableScale
                onPress={() => router.push(`/(app)/projects/${selectedProjectId}`)}
              >
                <ElevatedCard style={{ padding: 16 }}>
                  <View className="gap-2">
                    <View className="flex-row items-center justify-between">
                      <Text variant="footnote" tone="soft">
                        {t('dashboard.projectProgress')}
                      </Text>
                      <View className="flex-row items-center gap-2">
                        <Text variant="caption" tone="muted">
                          {t('dashboard.plannedPct', { pct: plannedPct })}
                        </Text>
                        <Text variant="figure" tone="default">
                          {`${actualPct}%`}
                        </Text>
                      </View>
                    </View>
                    <ProgressBar
                      value={actualPct}
                      plan={plannedPct}
                      tone={
                        actualPct < plannedPct
                          ? 'warning'
                          : actualPct >= 100
                            ? 'success'
                            : 'info'
                      }
                      label={t('dashboard.projectProgress')}
                    />
                  </View>
                </ElevatedCard>
              </PressableScale>
            ) : null}
          </View>
        ) : null}

        {/* Active Site Context */}
        <SectionContainer
          title={t('context.activeContext')}
          actionLabel={ctx.projects.length > 0 ? t('action.change') : undefined}
          onAction={ctx.projects.length > 0 ? () => setContextOpen(true) : undefined}
        >
          {ctx.projectsQuery.isLoading ? (
            <LoadingState count={2} />
          ) : ctx.projectsQuery.isError ? (
            <ErrorState
              title={t('context.projectLoadError')}
              subtitle={ctx.projectsQuery.error.message}
              retryLabel={t('action.retry')}
              onRetry={() => {
                void ctx.projectsQuery.refetch();
              }}
            />
          ) : ctx.projects.length === 0 ? (
            <EmptyState
              icon="projects"
              title={t('context.noProjectsTitle')}
              subtitle={t('context.noProjectsSubtitle')}
            />
          ) : !selectedProjectId || !ctx.selectedProject ? (
            <SolidSurface style={{ padding: 16 }}>
              <View className="gap-3">
                <Text variant="headline">{t('context.noProjectSelected')}</Text>
                <Text variant="footnote" tone="soft">
                  {t('context.selectProjectPrompt')}
                </Text>
                <View className="flex-row gap-3 pt-1">
                  <View className="flex-1">
                    <Button
                      label={t('context.selectProject')}
                      variant="primary"
                      onPress={() => setContextOpen(true)}
                    />
                  </View>
                  <View className="flex-1">
                    <Button
                      label={t('nav.projects')}
                      variant="secondary"
                      onPress={() => router.push('/(app)/(tabs)/projects')}
                    />
                  </View>
                </View>
              </View>
            </SolidSurface>
          ) : (
            <SolidSurface style={{ overflow: 'hidden' }}>
              <ListRow
                leading={
                  <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                    <Icon name="projects" size={18} color={colors.action} />
                  </View>
                }
                title={activeProjectName ?? ctx.selectedProject.code}
                subtitle={`${ctx.selectedProject.code} · ${ctx.selectedProject.projectType} · ${ctx.selectedProject.contractCurrency}`}
                trailing={
                  activeProjectBadge ? (
                    <StatusBadge
                      status={activeProjectBadge.badge}
                      label={t(activeProjectBadge.labelKey)}
                      size="compact"
                    />
                  ) : undefined
                }
                onPress={() => router.push(`/(app)/projects/${ctx.selectedProject!.id}`)}
              />

              <View className="h-px bg-line ms-14" />

              <ListRow
                leading={
                  <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                    <Icon name="target" size={18} color={colors.info} />
                  </View>
                }
                title={t('context.zone')}
                subtitle={
                  ctx.selectedZone
                    ? `${ctx.selectedZone.code} · ${pickLocalizedName(ctx.selectedZone.nameAr, ctx.selectedZone.nameEn, language)}`
                    : ctx.canViewZones
                      ? t('context.allZones')
                      : t('project.permissionRestricted')
                }
                onPress={ctx.canViewZones ? () => setZoneSheetOpen(true) : undefined}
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
                  ctx.selectedWorkPackage
                    ? `${ctx.selectedWorkPackage.code} · ${pickLocalizedName(ctx.selectedWorkPackage.nameAr, ctx.selectedWorkPackage.nameEn, language)}`
                    : ctx.canViewWorkPackages
                      ? t('context.noWorkPackageSelected')
                      : t('project.permissionRestricted')
                }
                onPress={ctx.canViewWorkPackages ? () => setWpSheetOpen(true) : undefined}
              />
            </SolidSurface>
          )}
        </SectionContainer>

        {/* Frame 5 & 7: Critical Alerts */}
        {canViewAlerts && alerts.length > 0 ? (
          <View className="gap-2.5">
            <View className="flex-row items-center justify-between">
              <View className="flex-row items-center gap-2">
                <Text variant="headline">{t('dashboard.criticalAlerts')}</Text>
                <StatusBadge status="danger" variant="count" count={alerts.length} />
              </View>
              <PressableScale onPress={() => router.push('/(app)/(tabs)/approvals')}>
                <Text variant="footnote" tone="action">
                  {t('action.seeAll')}
                </Text>
              </PressableScale>
            </View>
            <View className="gap-2.5">
              {alerts.slice(0, 2).map((alert) => (
                <CriticalAlertCard
                  key={alert.id}
                  title={pickLocalizedName(alert.titleAr, alert.titleEn, language)}
                  subtitle={`${alert.category} · ${alert.severity}`}
                  onPress={() => router.push('/(app)/(tabs)/approvals')}
                />
              ))}
            </View>
          </View>
        ) : null}

        {/* Frame 5 & 7: Waiting On You (Approvals Preview) */}
        {canViewApprovals && waitingItems.length > 0 ? (
          <SectionContainer
            title={t('dashboard.waitingOnYou')}
            actionLabel={t('action.seeAll')}
            onAction={() => router.push('/(app)/(tabs)/approvals')}
          >
            <View className="gap-3">
              {waitingItems.slice(0, 2).map((item) => {
                const amtNum = toNum(item.amount);
                const hrs = Math.round(toNum(item.waitingHours) ?? 0);
                return (
                  <ApprovalCard
                    key={item.instanceId}
                    code={`${item.recordType.toUpperCase()} · ${item.recordId.slice(0, 8)}`}
                    urgencyStatus={item.isOverdue ? 'blocked' : undefined}
                    urgencyLabel={item.isOverdue ? t('status.overdue') : undefined}
                    waitingTime={t('approvals.waitingHours', { hours: hrs })}
                    title={item.recordType.replace(/_/g, ' ')}
                    amountLabel={t('approvals.amountLabel')}
                    amount={
                      amtNum !== null
                        ? `${amtNum.toLocaleString('en-US')} ${item.currency ?? ''}`.trim()
                        : '—'
                    }
                    canAct={canDecideApproval}
                    approveLabel={t('action.open')}
                    rejectLabel={t('action.open')}
                    onApprove={() => router.push(`/(app)/approvals/${item.instanceId}`)}
                    onReject={() => router.push(`/(app)/approvals/${item.instanceId}`)}
                  />
                );
              })}
            </View>
          </SectionContainer>
        ) : null}

        {/* Frame 6: Quick Actions (3 Role-Filtered Tiles) */}
        {ctx.selectedProject ? (
          <SectionContainer title={t('dashboard.quickActions')}>
            <View className="flex-row gap-3">
              {canCreateReport ? (
                <QuickActionTile
                  icon="fileText"
                  label={t('action.report')}
                  iconColor={colors.action}
                  onPress={() => router.push('/(app)/site-reports/new')}
                />
              ) : null}
              {canCreateRequest ? (
                <QuickActionTile
                  icon="procurement"
                  label={t('action.request')}
                  iconColor={colors.info}
                  onPress={() => router.push('/(app)/requests/new')}
                />
              ) : null}
              {canViewApprovals ? (
                <QuickActionTile
                  icon="approvals"
                  label={t('action.approve')}
                  iconColor={colors.success}
                  onPress={() => router.push('/(app)/(tabs)/approvals')}
                />
              ) : canCreateGrn ? (
                <QuickActionTile
                  icon="truck"
                  label={t('nav.deliveries')}
                  iconColor={colors.chartIris}
                  onPress={() => router.push('/(app)/deliveries/receive')}
                />
              ) : null}
            </View>
          </SectionContainer>
        ) : null}

        {/* Frame 6: Project Performance (Below the Fold) */}
        {ctx.projects.length > 0 ? (
          <SectionContainer
            title={t('dashboard.projectPerformance')}
            actionLabel={t('action.seeAll')}
            onAction={() => router.push('/(app)/(tabs)/projects')}
            solidBody
          >
            {ctx.projects.slice(0, 3).map((proj, index) => {
              const isSelected = proj.id === selectedProjectId;
              const pActual = isSelected && dashboardQuery.data ? actualPct : undefined;
              const pPlan = isSelected && dashboardQuery.data ? plannedPct : undefined;
              const badge = getStatusBadgeSpec(proj.status);
              return (
                <View key={proj.id}>
                  {index > 0 ? <View className="h-px bg-line ms-4" /> : null}
                  <PressableScale
                    onPress={() => {
                      selectProject(proj.id);
                      router.push(`/(app)/projects/${proj.id}`);
                    }}
                    className="gap-2 p-4"
                  >
                    <View className="flex-row items-center justify-between">
                      <Text variant="bodyStrong" numberOfLines={1} className="flex-1 pe-2">
                        {pickLocalizedName(proj.nameAr, proj.nameEn, language)}
                      </Text>
                      {pActual !== undefined ? (
                        <Text variant="figure">{`${pActual}%`}</Text>
                      ) : (
                        <StatusBadge
                          status={badge.badge}
                          label={t(badge.labelKey)}
                          size="compact"
                        />
                      )}
                    </View>
                    {pActual !== undefined ? (
                      <ProgressBar
                        value={pActual}
                        plan={pPlan}
                        tone={pPlan && pActual < pPlan ? 'warning' : 'info'}
                        label={proj.code}
                      />
                    ) : (
                      <Text variant="caption" tone="muted">
                        {`${proj.code} · ${proj.projectType} · ${proj.contractCurrency}`}
                      </Text>
                    )}
                  </PressableScale>
                </View>
              );
            })}
          </SectionContainer>
        ) : null}

        {/* Frame 6: Recent Activity (Below the Fold) */}
        {canViewNotifications ? (
          <SectionContainer
            title={t('dashboard.recentActivity')}
            actionLabel={recentNotifications.length > 0 ? t('action.seeAll') : undefined}
            onAction={
              recentNotifications.length > 0
                ? () => router.push('/(app)/notifications')
                : undefined
            }
            solidBody
          >
            {recentNotifications.length === 0 ? (
              <View className="p-4">
                <Text variant="caption" tone="muted">
                  {t('dashboard.noRecentActivity')}
                </Text>
              </View>
            ) : (
              <View className="px-4 py-1">
                {recentNotifications.map((n, idx) => (
                  <View key={n.id}>
                    {idx > 0 ? <View className="h-px bg-line" /> : null}
                    <ActivityItem
                      icon={
                        n.category === 'approval'
                          ? 'approvals'
                          : n.category === 'procurement'
                            ? 'procurement'
                            : 'bell'
                      }
                      statusTone={n.priority === 'high' ? 'warning' : 'info'}
                      title={n.title}
                      time={formatRelativeTime(n.createdAt, language)}
                      onPress={() => router.push('/(app)/notifications')}
                    />
                  </View>
                ))}
              </View>
            )}
          </SectionContainer>
        ) : null}

        {/* Reference Catalogs */}
        {ctx.selectedProject ? (
          <SectionContainer title={t('project.referenceData')} solidBody>
            <ListRow
              leading={
                <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                  <Icon name="cube" size={18} color={colors.action} />
                </View>
              }
              title={t('project.units')}
              subtitle={
                !ctx.canViewUnits
                  ? t('project.permissionRestricted')
                  : ctx.unitsQuery.isLoading
                    ? '...'
                    : t('project.unitsCount', { count: ctx.unitsQuery.data?.length ?? 0 })
              }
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
              subtitle={
                !ctx.canViewCostCodes
                  ? t('project.permissionRestricted')
                  : ctx.costCodesQuery.isLoading
                    ? '...'
                    : t('project.costCodesCount', {
                        count: ctx.costCodesQuery.data?.length ?? 0,
                      })
              }
              onPress={ctx.canViewCostCodes ? () => setCostCodesSheetOpen(true) : undefined}
            />
          </SectionContainer>
        ) : null}
      </ScrollView>

      <ContextSwitcher
        visible={contextOpen}
        onClose={() => setContextOpen(false)}
        companies={[
          {
            id: ctx.user?.tenantId ?? 'workspace',
            name: companyName,
            role: ctx.user?.email ?? '',
            initials: companyInitials,
          },
        ]}
        selectedCompanyId={ctx.user?.tenantId ?? 'workspace'}
        projects={ctx.projects.map((p) => ({
          id: p.id,
          name: pickLocalizedName(p.nameAr, p.nameEn, language),
          code: p.code,
          progress: p.id === selectedProjectId && dashboardQuery.data ? actualPct : undefined,
          statusDotColor: getStatusDotColor(p.status, colors),
        }))}
        selectedProjectId={selectedProjectId}
        onSelectCompany={() => setContextOpen(false)}
        onSelectProject={(projectId) => {
          selectProject(projectId);
          setContextOpen(false);
        }}
      />

      <ZonePickerSheet
        visible={zoneSheetOpen}
        onClose={() => setZoneSheetOpen(false)}
        zones={ctx.zones}
        selectedZoneId={selectedZoneId}
        recentZoneIds={recentZoneIds}
        isLoading={ctx.zonesQuery.isLoading}
        onSelectZone={selectZone}
      />

      <WorkPackagePickerSheet
        visible={wpSheetOpen}
        onClose={() => setWpSheetOpen(false)}
        workPackages={ctx.workPackages}
        zones={ctx.zones}
        selectedWorkPackageId={selectedWorkPackageId}
        selectedZoneId={selectedZoneId}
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
