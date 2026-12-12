import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AmbientBackground,
  AppBar,
  Button,
  ContextSwitcher,
  EmptyState,
  ErrorState,
  Icon,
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
import { usePermissions } from '@/features/auth/usePermissions';
import { WorkPackagePickerSheet } from '@/features/context/components/WorkPackagePickerSheet';
import { ZonePickerSheet } from '@/features/context/components/ZonePickerSheet';
import {
  getInitials,
  getProjectTypeLabel,
  getStatusBadgeSpec,
  getStatusDotColor,
  getUserDisplayName,
  pickLocalizedName,
} from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';
import { getSiteRequestStatusSpec } from '@/features/site-requests/model';
import { useSiteRequestsQuery } from '@/features/site-requests/queries';

export default function FieldHomeScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const selectedProjectId = useFieldContextStore((s) => s.selectedProjectId);
  const selectedZoneId = useFieldContextStore((s) => s.selectedZoneId);
  const selectedWorkPackageId = useFieldContextStore((s) => s.selectedWorkPackageId);
  const recentZoneIdsByProject = useFieldContextStore((s) => s.recentZoneIdsByProject);
  const accessNotice = useFieldContextStore((s) => s.accessNotice);
  const selectProject = useFieldContextStore((s) => s.selectProject);
  const selectZone = useFieldContextStore((s) => s.selectZone);
  const selectWorkPackage = useFieldContextStore((s) => s.selectWorkPackage);
  const clearAccessNotice = useFieldContextStore((s) => s.clearAccessNotice);

  const [contextOpen, setContextOpen] = useState(false);
  const [zoneSheetOpen, setZoneSheetOpen] = useState(false);
  const [wpSheetOpen, setWpSheetOpen] = useState(false);

  const ctx = useValidatedFieldContext();
  const permissions = usePermissions();
  const canViewRequests = permissions.has('planning.site_request.view');
  const siteRequestsQuery = useSiteRequestsQuery(selectedProjectId);
  const siteRequests = siteRequestsQuery.data ?? [];
  const userName = getUserDisplayName(ctx.user, language);
  const companyName = t('context.companyWorkspace');
  const companyInitials = getInitials(userName || companyName);

  const todayLabel = new Intl.DateTimeFormat(
    language === 'ar' ? 'ar-EG-u-nu-latn' : 'en-US',
    {
      weekday: 'long',
      day: 'numeric',
      month: 'long',
    },
  ).format(new Date());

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
    }
  };

  const isRefreshing =
    ctx.projectsQuery.isRefetching ||
    ctx.projectDetailQuery.isRefetching ||
    ctx.zonesQuery.isRefetching ||
    ctx.workPackagesQuery.isRefetching;

  const activeProjectBadge = ctx.selectedProject
    ? getStatusBadgeSpec(ctx.selectedProject.status)
    : null;

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AmbientBackground />
      <AppBar
        variant="large"
        title={userName || t('app.name')}
        subtitle={todayLabel}
        companyName={companyName}
        companyAvatar={companyInitials}
        projectName={activeProjectName ?? t('context.noProjectSelected')}
        onCompanyPress={() => setContextOpen(true)}
        hasUnreadNotifications={false}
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
            message={t('sync.offline')}
            subMessage={t('sync.offlineBanner')}
          />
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
                subtitle={`${ctx.selectedProject.code} · ${getProjectTypeLabel(ctx.selectedProject.projectType, t)} · ${ctx.selectedProject.contractCurrency}`}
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

        {ctx.selectedProject && canViewRequests ? (
          <SectionContainer
            title={t('siteRequests.myRequests')}
            actionLabel={siteRequests.length > 0 ? t('action.seeAll') : undefined}
            onAction={siteRequests.length > 0 ? () => router.push('/(app)/requests') : undefined}
          >
            {siteRequestsQuery.isLoading ? (
              <LoadingState count={2} />
            ) : siteRequests.length === 0 ? (
              <SolidSurface style={{ padding: 16 }}>
                <Text variant="footnote" tone="muted">
                  {t('siteRequests.emptySubtitle')}
                </Text>
              </SolidSurface>
            ) : (
              <SolidSurface style={{ overflow: 'hidden' }}>
                {siteRequests.slice(0, 3).map((request, index) => {
                  const spec = getSiteRequestStatusSpec(request.status);
                  const firstItem = request.lines[0];
                  const extra = request.lines.length - 1;

                  return (
                    <View key={request.id}>
                      {index > 0 ? <View className="h-px bg-line ms-14" /> : null}
                      <ListRow
                        leading={
                          <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                            <Icon name="procurement" size={18} color={colors.action} />
                          </View>
                        }
                        title={
                          firstItem
                            ? `${firstItem.itemDescription ?? firstItem.materialId ?? t('siteRequests.itemLabel')}${
                                extra > 0 ? ` +${extra}` : ''
                              }`
                            : request.requestNo
                        }
                        subtitle={`${request.requestNo} · ${request.neededByDate}`}
                        trailing={
                          <StatusBadge
                            status={spec.badge}
                            label={t(spec.labelKey)}
                            size="compact"
                          />
                        }
                        onPress={() => router.push(`/(app)/requests/${request.id}`)}
                      />
                    </View>
                  );
                })}
              </SolidSurface>
            )}
          </SectionContainer>
        ) : null}

        {ctx.selectedProject && permissions.has('planning.site_request.create') ? (
          <Button
            label={t('siteRequests.newRequest')}
            variant="primary"
            onPress={() => router.push('/(app)/requests/new')}
          />
        ) : null}

      </ScrollView>

      <ContextSwitcher
        visible={contextOpen}
        onClose={() => setContextOpen(false)}
        companies={[
          {
            id: ctx.user?.tenantId ?? 'tenant',
            name: companyName,
            initials: companyInitials,
            role:
              ctx.permissionsQuery.data?.roles.join(' · ') ||
              t('context.rolesCount', { count: ctx.user?.roles?.length ?? 0 }),
          },
        ]}
        selectedCompanyId={ctx.user?.tenantId ?? 'tenant'}
        onSelectCompany={() => {}}
        companyNote={t('auth.switchAccountNote')}
        projects={ctx.projects.map((p) => ({
          id: p.id,
          code: p.code,
          name: pickLocalizedName(p.nameAr, p.nameEn, language),
          statusDotColor: getStatusDotColor(p.status, colors),
        }))}
        selectedProjectId={selectedProjectId}
        onSelectProject={(id) => selectProject(id)}
        emptyProjectsText={t('context.noProjectsTitle')}
        onOpenSettings={() => {
          setContextOpen(false);
          router.push('/(app)/(tabs)/settings');
        }}
      />

      <ZonePickerSheet
        visible={zoneSheetOpen}
        onClose={() => setZoneSheetOpen(false)}
        zones={ctx.zones}
        selectedZoneId={selectedZoneId}
        recentZoneIds={recentZoneIds}
        onSelectZone={selectZone}
        isLoading={ctx.zonesQuery.isLoading}
        error={ctx.zonesQuery.error ? ctx.zonesQuery.error.message : null}
        onRetry={() => {
          void ctx.zonesQuery.refetch();
        }}
      />

      <WorkPackagePickerSheet
        visible={wpSheetOpen}
        onClose={() => setWpSheetOpen(false)}
        workPackages={ctx.workPackages}
        zones={ctx.zones}
        selectedZoneId={selectedZoneId}
        selectedWorkPackageId={selectedWorkPackageId}
        onSelectWorkPackage={selectWorkPackage}
        isLoading={ctx.workPackagesQuery.isLoading}
        error={ctx.workPackagesQuery.error ? ctx.workPackagesQuery.error.message : null}
        onRetry={() => {
          void ctx.workPackagesQuery.refetch();
        }}
        hasMore={Boolean(ctx.workPackagesQuery.hasNextPage)}
        isLoadingMore={ctx.workPackagesQuery.isFetchingNextPage}
        onLoadMore={() => {
          void ctx.workPackagesQuery.fetchNextPage();
        }}
      />

    </View>
  );
}
