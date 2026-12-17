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
  CriticalAlertCard,
  EmptyState,
  ErrorState,
  LoadingState,
  OfflineState,
  PressableScale,
  SolidSurface,
  Text,
} from '@/components/ui';
import { isRTL } from '@/core/i18n/direction';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout, radius } from '@/design/tokens';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { canAnyPermission } from '@/features/navigation/shell-store';
import {
  useMarkAllNotificationsReadMutation,
  useMarkNotificationReadMutation,
  useNotificationInboxQuery,
} from '@/features/notifications/queries';
import { toNum } from '@/features/reporting/api';
import {
  useAcknowledgeExceptionMutation,
  useApprovalBacklogQuery,
  useReportingExceptionsQuery,
} from '@/features/reporting/queries';

type InboxTab = 'approvals' | 'alerts' | 'notifications';

export function ApprovalsInboxView({ showBack = false }: { showBack?: boolean }) {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();
  const rtl = isRTL();

  const [tab, setTab] = useState<InboxTab>('approvals');

  const ctx = useValidatedFieldContext();
  const perms = ctx.effectivePermissions;
  const activeProjectId = ctx.activeProjectId;

  const canViewApprovals = canAnyPermission(
    perms,
    ['reporting.approval_backlog.view', 'platform.approval.view_all', 'platform.approval.decide'],
    false,
  );
  const canDecide = canAnyPermission(perms, ['platform.approval.decide'], false);
  const canViewAlerts = canAnyPermission(perms, ['reporting.exception.view'], false);
  const canManageAlerts = canAnyPermission(perms, ['reporting.exception.manage'], false);
  const canViewNotifications = canAnyPermission(perms, ['platform.notification.view']);

  const backlogQuery = useApprovalBacklogQuery(activeProjectId, canViewApprovals);
  const alertsQuery = useReportingExceptionsQuery(activeProjectId, canViewAlerts);
  const inboxQuery = useNotificationInboxQuery(canViewNotifications);

  const ackMutation = useAcknowledgeExceptionMutation();
  const markRead = useMarkNotificationReadMutation();
  const markAllRead = useMarkAllNotificationsReadMutation();

  const approvals = backlogQuery.data ?? [];
  const alerts = alertsQuery.data ?? [];
  const notifications = inboxQuery.data?.items ?? [];

  const handleRefresh = () => {
    if (canViewApprovals) void backlogQuery.refetch();
    if (canViewAlerts) void alertsQuery.refetch();
    if (canViewNotifications) void inboxQuery.refetch();
  };

  const segments: { key: InboxTab; label: string; count: number }[] = [
    { key: 'approvals', label: t('approvals.tabApprovals'), count: approvals.length },
    { key: 'alerts', label: t('approvals.tabAlerts'), count: alerts.length },
    {
      key: 'notifications',
      label: t('approvals.tabDone'),
      count: notifications.filter((n) => !n.isRead).length,
    },
  ];

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('approvals.title')}
        subtitle={t('approvals.waitingSubtitle', { count: approvals.length })}
        onBackPress={showBack ? () => router.back() : undefined}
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
            refreshing={
              backlogQuery.isRefetching || alertsQuery.isRefetching || inboxQuery.isRefetching
            }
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

        {/* Frame 15: 3-Tab Segmented Control (Approvals | Alerts | Notifications) */}
        <View
          accessibilityRole="tablist"
          style={{
            height: 44,
            backgroundColor: colors.surface,
            borderRadius: radius.control,
            borderWidth: 1,
            borderColor: 'rgba(255, 255, 255, 0.07)',
            flexDirection: rtl ? 'row-reverse' : 'row',
            alignItems: 'center',
            padding: 3,
          }}
        >
          {segments.map((seg) => {
            const active = seg.key === tab;
            return (
              <PressableScale
                key={seg.key}
                haptic
                onPress={() => setTab(seg.key)}
                accessibilityRole="tab"
                accessibilityState={{ selected: active }}
                style={{
                  flex: 1,
                  height: '100%',
                  alignItems: 'center',
                  justifyContent: 'center',
                  borderRadius: radius.control - 3,
                  backgroundColor: active ? colors.raised : 'transparent',
                  borderWidth: active ? 1 : 0,
                  borderColor: 'rgba(255, 255, 255, 0.12)',
                }}
              >
                <Text
                  variant="footnote"
                  tone={active ? 'default' : 'muted'}
                  style={{ fontWeight: active ? '600' : '500' }}
                >
                  {seg.count > 0 ? `${seg.label} · ${seg.count}` : seg.label}
                </Text>
              </PressableScale>
            );
          })}
        </View>

        {tab === 'approvals' ? (
          !canViewApprovals ? (
            <EmptyState
              icon="approvals"
              title={t('approvals.emptyTitle')}
              subtitle={t('project.permissionRestricted')}
            />
          ) : backlogQuery.isLoading ? (
            <LoadingState count={3} />
          ) : backlogQuery.isError ? (
            <ErrorState
              title={t('approvals.loadError')}
              subtitle={backlogQuery.error.message}
              retryLabel={t('action.retry')}
              onRetry={() => {
                void backlogQuery.refetch();
              }}
            />
          ) : approvals.length === 0 ? (
            <EmptyState
              icon="approvals"
              title={t('approvals.emptyTitle')}
              subtitle={t('approvals.emptySubtitle')}
            />
          ) : (
            <View className="gap-3">
              {approvals.map((row) => {
                const amt = toNum(row.amount);
                const hrs = Math.round(toNum(row.waitingHours) ?? 0);
                return (
                  <PressableScale
                    key={row.instanceId}
                    onPress={() => router.push(`/(app)/approvals/${row.instanceId}`)}
                  >
                    <ApprovalCard
                      code={`${row.recordType.toUpperCase()} · ${row.recordId.slice(0, 8)}`}
                      urgencyStatus={row.isOverdue ? 'blocked' : undefined}
                      urgencyLabel={row.isOverdue ? t('status.overdue') : undefined}
                      waitingTime={t('approvals.waitingHours', { hours: hrs })}
                      title={row.recordType.replace(/_/g, ' ')}
                      amountLabel={t('approvals.amountLabel')}
                      amount={
                        amt !== null
                          ? `${amt.toLocaleString('en-US')} ${row.currency ?? ''}`.trim()
                          : '—'
                      }
                      canAct={canDecide}
                      approveLabel={t('action.approve')}
                      rejectLabel={t('action.reject')}
                      onApprove={() => router.push(`/(app)/approvals/${row.instanceId}`)}
                      onReject={() => router.push(`/(app)/approvals/${row.instanceId}`)}
                    />
                  </PressableScale>
                );
              })}
            </View>
          )
        ) : tab === 'alerts' ? (
          !canViewAlerts ? (
            <EmptyState
              icon="warning"
              title={t('dashboard.noAlerts')}
              subtitle={t('project.permissionRestricted')}
            />
          ) : alertsQuery.isLoading ? (
            <LoadingState count={3} />
          ) : alerts.length === 0 ? (
            <EmptyState icon="checkCircle" title={t('dashboard.noAlerts')} />
          ) : (
            <View className="gap-3">
              {alerts.map((alert) => (
                <View key={alert.id} className="gap-2">
                  <CriticalAlertCard
                    title={pickLocalizedName(alert.titleAr, alert.titleEn, language)}
                    subtitle={`${alert.category} · ${alert.severity} · ${alert.ruleCode}`}
                  />
                  {canManageAlerts && isOnline ? (
                    <View className="flex-row justify-end">
                      <Button
                        label={t('approvals.acknowledgeAlert')}
                        variant="secondary"
                        size="compact"
                        loading={ackMutation.isPending}
                        onPress={() =>
                          ackMutation.mutate({ id: alert.id, rowVersion: alert.rowVersion })
                        }
                      />
                    </View>
                  ) : null}
                </View>
              ))}
            </View>
          )
        ) : inboxQuery.isLoading ? (
          <LoadingState count={3} />
        ) : notifications.length === 0 ? (
          <EmptyState
            icon="bell"
            title={t('notifications.emptyTitle')}
            subtitle={t('notifications.emptySubtitle')}
          />
        ) : (
          <View className="gap-3">
            {notifications.some((n) => !n.isRead) ? (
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
            <SolidSurface style={{ paddingHorizontal: 16, paddingVertical: 6 }}>
              {notifications.map((n, idx) => (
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
                    statusTone={!n.isRead ? 'warning' : 'info'}
                    title={`${n.title} — ${n.body}`}
                    time={n.createdAt.slice(0, 10)}
                    onPress={() => {
                      if (!n.isRead) markRead.mutate(n.id);
                    }}
                  />
                </View>
              ))}
            </SolidSurface>
          </View>
        )}
      </ScrollView>
    </View>
  );
}

export default function ApprovalsTabScreen() {
  return <ApprovalsInboxView showBack={false} />;
}
