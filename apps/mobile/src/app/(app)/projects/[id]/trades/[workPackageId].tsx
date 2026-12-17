import { useLocalSearchParams, useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ElevatedCard,
  Icon,
  ListRow,
  LoadingState,
  OfflineState,
  ProgressBar,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
  TimelineItem,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { getStatusBadgeSpec, pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { useProjectScheduleQuery, useWorkPackageStagesQuery } from '@/features/planning/queries';
import { useProgressEntriesQuery } from '@/features/progress/queries';
import { toNum } from '@/features/reporting/api';
import { useTradeScorecardRowQuery } from '@/features/reporting/queries';

export default function TradeDetailScreen() {
  const { id, workPackageId } = useLocalSearchParams<{
    id: string;
    workPackageId: string;
  }>();
  const projectId = typeof id === 'string' ? id : undefined;
  const wpId = typeof workPackageId === 'string' ? workPackageId : undefined;

  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const ctx = useValidatedFieldContext(projectId);
  const perms = ctx.effectivePermissions;

  const canViewDashboard = canAnyPermission(perms, ['reporting.dashboard.view'], false);
  const canViewSchedule = canAnyPermission(perms, ['planning.schedule.view'], false);
  const canViewProgress = canAnyPermission(
    perms,
    ['planning.progress.view', 'planning.progress.create'],
    false,
  );

  const tradeRowQuery = useTradeScorecardRowQuery(projectId, wpId, canViewDashboard);
  const scheduleQuery = useProjectScheduleQuery(projectId, canViewSchedule);
  const stagesQuery = useWorkPackageStagesQuery(projectId, wpId, canViewProgress);
  const progressQuery = useProgressEntriesQuery(projectId, canViewProgress);

  const wp = ctx.workPackages.find((item) => item.id === wpId);
  const zone = wp?.zoneId ? ctx.zones.find((z) => z.id === wp.zoneId) : null;
  const projectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : '';

  const tradeTitle = wp
    ? pickLocalizedName(wp.nameAr, wp.nameEn, language)
    : tradeRowQuery.data?.nameAr || tradeRowQuery.data?.code || t('trades.detailTitle');

  const actualPct = Math.round(toNum(tradeRowQuery.data?.actualPct) ?? 0);
  const plannedPct = Math.round(toNum(tradeRowQuery.data?.plannedPct) ?? 0);
  const statusSpec = getStatusBadgeSpec(tradeRowQuery.data?.status ?? wp?.status ?? 'active');

  const activities = (scheduleQuery.data?.activities ?? []).filter(
    (act) => act.workPackageId === wpId,
  );
  const entries = (progressQuery.data ?? []).filter((e) => e.workPackageId === wpId);
  const stages = stagesQuery.data ?? [];

  const handleRefresh = () => {
    if (canViewDashboard) void tradeRowQuery.refetch();
    if (canViewSchedule) void scheduleQuery.refetch();
    if (canViewProgress) {
      void stagesQuery.refetch();
      void progressQuery.refetch();
    }
  };

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={tradeTitle}
        subtitle={projectName}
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
            refreshing={tradeRowQuery.isRefetching || progressQuery.isRefetching}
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

        {tradeRowQuery.isLoading && !wp ? (
          <LoadingState count={3} />
        ) : (
          <>
            {/* Frame 12: Trade Hero Summary Card */}
            <ElevatedCard style={{ padding: 16 }}>
              <View className="gap-3">
                <View className="flex-row items-center justify-between">
                  <StatusBadge
                    status={statusSpec.badge}
                    label={t(statusSpec.labelKey)}
                    size="compact"
                  />
                  <Text variant="caption" tone="muted">
                    {wp?.code ?? tradeRowQuery.data?.code ?? ''}
                  </Text>
                </View>

                {zone ? (
                  <Text variant="footnote" tone="soft">
                    {`${zone.code} · ${pickLocalizedName(zone.nameAr, zone.nameEn, language)}`}
                  </Text>
                ) : null}

                <View className="flex-row items-baseline justify-between pt-1">
                  <Text variant="kpi">{`${actualPct}%`}</Text>
                  <Text variant="caption" tone="muted">
                    {t('trades.progressVsPlan', { actual: actualPct, planned: plannedPct })}
                  </Text>
                </View>

                <ProgressBar
                  value={actualPct}
                  plan={plannedPct}
                  tone={actualPct < plannedPct ? 'warning' : 'info'}
                  label={tradeTitle}
                />

                {wpId ? (
                  <View className="pt-1">
                    <Button
                      label={t('trades.openInspection')}
                      variant="primary"
                      onPress={() => router.push(`/(app)/inspections/${wpId}` as never)}
                    />
                  </View>
                ) : null}
              </View>
            </ElevatedCard>

            {/* Frame 12: Next Steps (Schedule Activities) */}
            <SectionContainer title={t('trades.nextSteps')} solidBody>
              {activities.length === 0 ? (
                <View className="p-4">
                  <Text variant="caption" tone="muted">
                    {t('trades.noActivities')}
                  </Text>
                </View>
              ) : (
                activities.map((act, idx) => (
                  <View key={act.id}>
                    {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                    <ListRow
                      leading={
                        <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                          <Icon
                            name={act.isCritical ? 'warning' : 'tasks'}
                            size={18}
                            color={act.isCritical ? colors.warning : colors.info}
                          />
                        </View>
                      }
                      title={pickLocalizedName(
                        act.nameAr ?? act.activityCode,
                        act.nameEn ?? act.activityCode,
                        language,
                      )}
                      subtitle={
                        act.plannedFinish
                          ? `${act.activityCode} · ${t('tasks.dueDate', { date: act.plannedFinish })}`
                          : act.activityCode
                      }
                      onPress={() =>
                        router.push(`/(app)/progress?activityId=${act.id}` as never)
                      }
                    />
                  </View>
                ))
              )}
            </SectionContainer>

            {/* Stage Weights if Configured */}
            {stages.length > 0 ? (
              <SectionContainer title={t('trades.stagesChecklist')} solidBody>
                {stages.map((stage, idx) => (
                  <View key={stage.id}>
                    {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                    <ListRow
                      leading={
                        <View className="h-8 w-8 items-center justify-center rounded-full bg-raised">
                          <Text variant="caption" tone="action" style={{ fontWeight: '700' }}>
                            {String(stage.stageNo)}
                          </Text>
                        </View>
                      }
                      title={stage.name}
                      trailing={<Text variant="footnote" tone="soft">{`${stage.weightPct}%`}</Text>}
                      onPress={
                        wpId ? () => router.push(`/(app)/inspections/${wpId}` as never) : undefined
                      }
                    />
                  </View>
                ))}
              </SectionContainer>
            ) : null}

            {/* Frame 12: Timeline Section */}
            <SectionContainer title={t('trades.timeline')}>
              <SolidSurface style={{ padding: 16 }}>
                {entries.length === 0 ? (
                  <Text variant="caption" tone="muted">
                    {t('trades.noTimeline')}
                  </Text>
                ) : (
                  entries.slice(0, 8).map((entry, idx, arr) => {
                    const isVerified = entry.verifiedPct !== null;
                    return (
                      <TimelineItem
                        key={entry.id}
                        title={`${entry.entryNo} · ${Math.round(entry.verifiedPct ?? entry.reportedPct)}%`}
                        subtitle={
                          entry.quantityDone !== null
                            ? `${entry.entryDate} · ${entry.quantityDone} ${entry.unitCode ?? ''}`.trim()
                            : entry.entryDate
                        }
                        state={isVerified ? 'completed' : idx === 0 ? 'active' : 'pending'}
                        isLast={idx === arr.length - 1}
                      />
                    );
                  })
                )}
              </SolidSurface>
            </SectionContainer>
          </>
        )}
      </ScrollView>
    </View>
  );
}
