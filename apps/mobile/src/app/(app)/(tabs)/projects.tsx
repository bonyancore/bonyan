import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  EmptyState,
  ErrorState,
  LoadingState,
  OfflineState,
  ProjectCard,
  SearchField,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { getStatusBadgeSpec, pickLocalizedName } from '@/features/context/model';
import { useProjectsQuery, useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { toNum } from '@/features/reporting/api';
import { useApprovalBacklogQuery, useProjectDashboardQuery } from '@/features/reporting/queries';

export default function ProjectsScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const selectedProjectId = useFieldContextStore((s) => s.selectedProjectId);
  const selectProject = useFieldContextStore((s) => s.selectProject);
  const ctx = useValidatedFieldContext();

  const [searchText, setSearchText] = useState('');
  const [statusFilter, setStatusFilter] = useState('all');

  const projectsQuery = useProjectsQuery({
    q: searchText.trim() || undefined,
    status: statusFilter === 'all' ? undefined : statusFilter,
  });

  const canViewDashboard = canAnyPermission(
    ctx.effectivePermissions,
    ['reporting.dashboard.view'],
    false,
  );
  const canViewApprovals = canAnyPermission(
    ctx.effectivePermissions,
    ['reporting.approval_backlog.view', 'platform.approval.view_all'],
    false,
  );
  const activeDashboard = useProjectDashboardQuery(selectedProjectId, canViewDashboard);
  const backlogQuery = useApprovalBacklogQuery(null, canViewApprovals);

  const projects = projectsQuery.data?.pages.flatMap((page) => page.items) ?? [];
  const activeCount = projects.filter((p) => p.status.toLowerCase() === 'active').length;

  const filters = [
    { key: 'all', label: t('action.all') },
    { key: 'active', label: t('status.active') },
    { key: 'setup', label: t('status.setup') },
  ];

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('nav.projects')}
        subtitle={
          projects.length > 0
            ? t('project.activeCount', { count: activeCount || projects.length })
            : t('context.selectProject')
        }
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
            refreshing={projectsQuery.isRefetching}
            onRefresh={() => {
              void projectsQuery.refetch();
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

        <SearchField
          value={searchText}
          onChangeText={setSearchText}
          placeholder={t('context.searchProjectsPlaceholder')}
          filters={filters}
          activeFilter={statusFilter}
          onFilterChange={setStatusFilter}
        />

        {projectsQuery.isLoading ? (
          <LoadingState count={3} />
        ) : projectsQuery.isError ? (
          <ErrorState
            title={t('context.projectLoadError')}
            subtitle={projectsQuery.error.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void projectsQuery.refetch();
            }}
          />
        ) : projects.length === 0 ? (
          <EmptyState
            icon="projects"
            title={t('context.noProjectsTitle')}
            subtitle={t('context.noProjectsSubtitle')}
          />
        ) : (
          <View className="gap-3">
            {projects.map((project) => {
              const badge = getStatusBadgeSpec(project.status);
              const isSelected = project.id === selectedProjectId;
              const progress =
                isSelected && activeDashboard.data
                  ? Math.round(toNum(activeDashboard.data.actualPct) ?? 0)
                  : undefined;
              const plan =
                isSelected && activeDashboard.data
                  ? Math.round(toNum(activeDashboard.data.plannedPct) ?? 0)
                  : undefined;
              const projectApprovals = backlogQuery.data
                ? backlogQuery.data.filter((a) => a.projectId === project.id).length
                : undefined;

              const dateRange =
                project.plannedStartDate || project.plannedEndDate
                  ? `${project.plannedStartDate ?? '—'} → ${project.plannedEndDate ?? '—'}`
                  : undefined;

              return (
                <ProjectCard
                  key={project.id}
                  name={pickLocalizedName(project.nameAr, project.nameEn, language)}
                  typeSubtitle={`${project.code} · ${project.projectType}`}
                  status={badge.badge}
                  statusLabel={t(badge.labelKey)}
                  progress={progress}
                  plan={plan}
                  approvalsCount={
                    projectApprovals && projectApprovals > 0 ? projectApprovals : undefined
                  }
                  footerLeft={dateRange ?? project.originType}
                  footerRight={
                    projectApprovals && projectApprovals > 0
                      ? undefined
                      : project.contractCurrency
                  }
                  selected={isSelected}
                  onPress={() => {
                    selectProject(project.id);
                    router.push(`/(app)/projects/${project.id}`);
                  }}
                  onApprovalsPress={() => {
                    selectProject(project.id);
                    router.push('/(app)/(tabs)/approvals');
                  }}
                />
              );
            })}

            {projectsQuery.hasNextPage ? (
              <Button
                label={t('action.loadMore')}
                variant="secondary"
                loading={projectsQuery.isFetchingNextPage}
                onPress={() => {
                  void projectsQuery.fetchNextPage();
                }}
              />
            ) : null}
          </View>
        )}
      </ScrollView>
    </View>
  );
}
