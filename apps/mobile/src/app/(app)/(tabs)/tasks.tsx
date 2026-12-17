import { useRouter } from 'expo-router';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  EmptyState,
  ErrorState,
  LoadingState,
  OfflineState,
  PressableScale,
  SearchField,
  type StatusName,
  TaskCard,
  Text,
} from '@/components/ui';
import { isRTL } from '@/core/i18n/direction';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout, radius } from '@/design/tokens';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { useProjectScheduleQuery, useSiteRequestsQuery } from '@/features/planning/queries';
import { useProgressEntriesQuery } from '@/features/progress/queries';

type TaskBucket = 'todo' | 'doing' | 'done';

type BoardTask = {
  id: string;
  bucket: TaskBucket;
  code: string;
  title: string;
  trade: string;
  progressText: string;
  status: StatusName;
  statusLabel: string;
  actionItemLabel: string;
  targetRoute: string;
};

export default function TasksBoardScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();
  const rtl = isRTL();

  const [activeBucket, setActiveBucket] = useState<TaskBucket>('todo');
  const [searchOpen, setSearchOpen] = useState(false);
  const [searchText, setSearchText] = useState('');

  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;
  const perms = ctx.effectivePermissions;

  const canViewSchedule = canAnyPermission(perms, ['planning.schedule.view'], false);
  const canViewProgress = canAnyPermission(
    perms,
    ['planning.progress.view', 'planning.progress.create'],
    false,
  );
  const canViewSiteRequests = canAnyPermission(perms, ['planning.site_request.view'], false);

  const scheduleQuery = useProjectScheduleQuery(activeProjectId, canViewSchedule);
  const progressQuery = useProgressEntriesQuery(activeProjectId, canViewProgress);
  const siteRequestsQuery = useSiteRequestsQuery(activeProjectId, canViewSiteRequests);

  const activeProjectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;

  const allTasks = useMemo<BoardTask[]>(() => {
    const items: BoardTask[] = [];
    const entries = progressQuery.data ?? [];

    for (const act of scheduleQuery.data?.activities ?? []) {
      const actEntries = entries.filter((e) => e.activityId === act.id);
      const maxPct = actEntries.reduce(
        (acc, e) => Math.max(acc, Number(e.verifiedPct ?? e.reportedPct ?? 0)),
        0,
      );
      const bucket: TaskBucket = maxPct >= 100 ? 'done' : maxPct > 0 ? 'doing' : 'todo';
      const wp = act.workPackageId
        ? ctx.workPackages.find((w) => w.id === act.workPackageId)
        : undefined;
      const tradeName = wp
        ? pickLocalizedName(wp.nameAr, wp.nameEn, language)
        : act.wbsCode;

      items.push({
        id: `act-${act.id}`,
        bucket,
        code: act.activityCode,
        title: pickLocalizedName(
          act.nameAr ?? act.activityCode,
          act.nameEn ?? act.activityCode,
          language,
        ),
        trade: tradeName,
        progressText: `${Math.round(maxPct)}%`,
        status:
          bucket === 'done'
            ? 'onTrack'
            : act.isCritical
              ? 'atRisk'
              : bucket === 'doing'
                ? 'inProgress'
                : 'neutral',
        statusLabel:
          bucket === 'done'
            ? t('status.done')
            : act.isCritical
              ? t('tasks.criticalBadge')
              : act.plannedFinish
                ? t('tasks.dueDate', { date: act.plannedFinish })
                : t('status.planned'),
        actionItemLabel: wp ? t('trades.openInspection') : t('tasks.logProgressAction'),
        targetRoute: wp
          ? `/(app)/inspections/${wp.id}`
          : `/(app)/progress?activityId=${act.id}`,
      });
    }

    for (const req of siteRequestsQuery.data ?? []) {
      const st = req.status.toLowerCase();
      const bucket: TaskBucket =
        st === 'confirmed' || st === 'closed'
          ? 'done'
          : st === 'submitted'
            ? 'doing'
            : 'todo';
      const firstLine = req.lines[0];
      const wp = ctx.workPackages.find((w) => w.id === req.workPackageId);
      items.push({
        id: `sr-${req.id}`,
        bucket,
        code: req.requestNo,
        title: firstLine?.itemDescription || req.notes || req.requestNo,
        trade: wp ? pickLocalizedName(wp.nameAr, wp.nameEn, language) : req.requestType,
        progressText: firstLine ? `${firstLine.quantity} ${firstLine.unitCode}` : req.priority,
        status: req.priority === 'urgent' ? 'atRisk' : bucket === 'done' ? 'onTrack' : 'info',
        statusLabel: req.neededByDate,
        actionItemLabel: t('procurement.requestsListTitle'),
        targetRoute: '/(app)/requests',
      });
    }

    return items;
  }, [
    scheduleQuery.data,
    progressQuery.data,
    siteRequestsQuery.data,
    ctx.workPackages,
    language,
    t,
  ]);

  const queryText = searchText.trim().toLowerCase();
  const filteredBySearch = queryText
    ? allTasks.filter(
        (item) =>
          item.title.toLowerCase().includes(queryText) ||
          item.code.toLowerCase().includes(queryText) ||
          item.trade.toLowerCase().includes(queryText),
      )
    : allTasks;

  const counts = {
    todo: filteredBySearch.filter((i) => i.bucket === 'todo').length,
    doing: filteredBySearch.filter((i) => i.bucket === 'doing').length,
    done: filteredBySearch.filter((i) => i.bucket === 'done').length,
  };

  const visibleTasks = filteredBySearch.filter((i) => i.bucket === activeBucket);

  const handleRefresh = () => {
    if (canViewSchedule) void scheduleQuery.refetch();
    if (canViewProgress) void progressQuery.refetch();
    if (canViewSiteRequests) void siteRequestsQuery.refetch();
  };

  const isLoading =
    scheduleQuery.isLoading || progressQuery.isLoading || siteRequestsQuery.isLoading;

  const buckets: { key: TaskBucket; label: string; count: number }[] = [
    { key: 'todo', label: t('tasks.todo'), count: counts.todo },
    { key: 'doing', label: t('tasks.doing'), count: counts.doing },
    { key: 'done', label: t('tasks.done'), count: counts.done },
  ];

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('tasks.title')}
        subtitle={activeProjectName ?? t('context.noProjectSelected')}
        onSearchPress={() => setSearchOpen((prev) => !prev)}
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
            refreshing={scheduleQuery.isRefetching || siteRequestsQuery.isRefetching}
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
        ) : (
          <>
            {searchOpen ? (
              <SearchField
                value={searchText}
                onChangeText={setSearchText}
                placeholder={t('tasks.searchPlaceholder')}
              />
            ) : null}

            {/* Frame 13: 3-Segment Status Filter (To do | Doing | Done) */}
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
              {buckets.map((b) => {
                const active = b.key === activeBucket;
                return (
                  <PressableScale
                    key={b.key}
                    haptic
                    onPress={() => setActiveBucket(b.key)}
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
                      {`${b.label} · ${b.count}`}
                    </Text>
                  </PressableScale>
                );
              })}
            </View>

            {isLoading ? (
              <LoadingState count={3} />
            ) : scheduleQuery.isError ? (
              <ErrorState
                title={t('tasks.loadError')}
                subtitle={scheduleQuery.error.message}
                retryLabel={t('action.retry')}
                onRetry={handleRefresh}
              />
            ) : visibleTasks.length === 0 ? (
              <EmptyState
                icon="tasks"
                title={t('tasks.emptyTitle')}
                subtitle={t('tasks.emptySubtitle')}
              />
            ) : (
              <View className="gap-3">
                {visibleTasks.map((task) => (
                  <TaskCard
                    key={task.id}
                    code={task.code}
                    title={task.title}
                    trade={task.trade}
                    progressText={task.progressText}
                    status={task.status}
                    statusLabel={task.statusLabel}
                    actionItemLabel={task.actionItemLabel}
                    onPress={() => router.push(task.targetRoute as never)}
                    onCompleteAction={() => router.push(task.targetRoute as never)}
                  />
                ))}
              </View>
            )}
          </>
        )}
      </ScrollView>
    </View>
  );
}
