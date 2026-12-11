import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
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
  const [unitsSheetOpen, setUnitsSheetOpen] = useState(false);
  const [costCodesSheetOpen, setCostCodesSheetOpen] = useState(false);

  const ctx = useValidatedFieldContext();
  const userName = getUserDisplayName(ctx.user, language);
  const companyName = ctx.user?.jobTitle?.trim() || t('context.companyWorkspace');
  const companyInitials = getInitials(userName || companyName);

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
    }
    void ctx.unitsQuery.refetch();
    void ctx.costCodesQuery.refetch();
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

        {ctx.selectedProject ? (
          <Button
            label={t('procurement.newRequest')}
            variant="primary"
            onPress={() => router.push('/(app)/requests/new')}
          />
        ) : null}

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
              onPress={() => setUnitsSheetOpen(true)}
            />

            <View className="h-px bg-line ms-14" />

            <ListRow
              leading={
                <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                  <Icon name="fileText" size={18} color={colors.info} />
                </View>
              }
              title={t('project.costCodes')}
              subtitle={
                !ctx.canViewCostCodes
                  ? t('project.permissionRestricted')
                  : ctx.costCodesQuery.isLoading
                    ? '...'
                    : t('project.costCodesCount', { count: ctx.costCodesQuery.data?.length ?? 0 })
              }
              onPress={() => setCostCodesSheetOpen(true)}
            />
          </SectionContainer>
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

      <UnitsSheet
        visible={unitsSheetOpen}
        onClose={() => setUnitsSheetOpen(false)}
        units={ctx.unitsQuery.data ?? []}
        permitted={ctx.canViewUnits}
        isLoading={ctx.unitsQuery.isLoading}
        error={ctx.unitsQuery.error ? ctx.unitsQuery.error.message : null}
        onRetry={() => {
          void ctx.unitsQuery.refetch();
        }}
      />

      <CostCodesSheet
        visible={costCodesSheetOpen}
        onClose={() => setCostCodesSheetOpen(false)}
        costCodes={ctx.costCodesQuery.data ?? []}
        permitted={ctx.canViewCostCodes}
        isLoading={ctx.costCodesQuery.isLoading}
        error={ctx.costCodesQuery.error ? ctx.costCodesQuery.error.message : null}
        onRetry={() => {
          void ctx.costCodesQuery.refetch();
        }}
      />
    </View>
  );
}
