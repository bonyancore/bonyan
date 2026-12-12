import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ErrorState,
  Icon,
  ListRow,
  LoadingState,
  OfflineState,
  SectionContainer,
  StatusBadge,
  Text,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors } from '@/design/tokens';
import { CostCodesSheet, UnitsSheet } from '@/features/context/components/ReferenceCatalogSheets';
import { WorkPackagePickerSheet } from '@/features/context/components/WorkPackagePickerSheet';
import { ZonePickerSheet } from '@/features/context/components/ZonePickerSheet';
import {
  getProjectTypeLabel,
  getStatusBadgeSpec,
  pickLocalizedName,
} from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';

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

  const ctx = useValidatedFieldContext(projectId ?? null);
  const detail = ctx.projectDetailQuery.data;
  const isCurrentActiveProject = Boolean(projectId && storedProjectId === projectId);
  const recentZoneIds = projectId ? recentZoneIdsByProject[projectId] ?? [] : [];

  const title = detail
    ? pickLocalizedName(detail.nameAr, detail.nameEn, language)
    : ctx.selectedProject
      ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
      : t('project.summary');

  const statusSpec = detail ? getStatusBadgeSpec(detail.status) : null;

  const handleRefresh = () => {
    void ctx.projectDetailQuery.refetch();
    void ctx.permissionsQuery.refetch();
    void ctx.zonesQuery.refetch();
    void ctx.workPackagesQuery.refetch();
    void ctx.unitsQuery.refetch();
    void ctx.costCodesQuery.refetch();
  };

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={title}
        subtitle={detail?.code ?? ctx.selectedProject?.code}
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
            refreshing={ctx.projectDetailQuery.isRefetching}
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

        {ctx.projectDetailQuery.isLoading ? (
          <LoadingState count={3} />
        ) : ctx.projectDetailQuery.isError ? (
          <ErrorState
            title={t('context.projectDetailError')}
            subtitle={ctx.projectDetailQuery.error.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void ctx.projectDetailQuery.refetch();
            }}
          />
        ) : detail ? (
          <>
            {!isCurrentActiveProject && projectId ? (
              <Button
                label={t('context.selectProject')}
                variant="primary"
                onPress={() => selectProject(projectId)}
              />
            ) : null}

            <SectionContainer title={t('project.summary')} solidBody>
              <View className="gap-3 p-4">
                <View className="flex-row items-center justify-between gap-2">
                  <Text variant="overline" tone="muted">
                    {detail.code}
                  </Text>
                  {statusSpec ? (
                    <StatusBadge
                      status={statusSpec.badge}
                      label={t(statusSpec.labelKey)}
                      size="compact"
                    />
                  ) : null}
                </View>

                <View className="gap-1">
                  <Text variant="title2">
                    {pickLocalizedName(detail.nameAr, detail.nameEn, language)}
                  </Text>
                  {detail.nameEn && detail.nameAr ? (
                    <Text variant="caption" tone="muted">
                      {language === 'ar' ? detail.nameEn : detail.nameAr}
                    </Text>
                  ) : null}
                </View>

                <View className="h-px bg-line" />

                <SummaryRow
                  label={t('project.type')}
                  value={getProjectTypeLabel(detail.projectType, t)}
                />
                <SummaryRow label={t('project.currency')} value={detail.contractCurrency} />
                <SummaryRow label={t('project.setupStep')} value={detail.currentSetupStep} />
                <SummaryRow label={t('project.timezone')} value={detail.siteTimezone} />

                {detail.city || detail.governorate || detail.address ? (
                  <SummaryRow
                    label={t('project.location')}
                    value={[detail.address, detail.city, detail.governorate]
                      .filter(Boolean)
                      .join(', ')}
                  />
                ) : null}

                {detail.plannedStartDate || detail.plannedEndDate ? (
                  <SummaryRow
                    label={t('project.dates')}
                    value={`${detail.plannedStartDate ?? '—'} → ${detail.plannedEndDate ?? '—'}`}
                  />
                ) : null}

                <SummaryRow
                  label={t('project.contractValue')}
                  value={
                    detail.contractValueAmount !== null
                      ? `${detail.contractCurrency} ${detail.contractValueAmount.toLocaleString('en-US')}`
                      : t('project.contractValueHidden')
                  }
                />
              </View>
            </SectionContainer>

            <SectionContainer title={t('context.title')} solidBody>
              <ListRow
                leading={
                  <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                    <Icon name="target" size={18} color={colors.info} />
                  </View>
                }
                title={t('context.zone')}
                subtitle={
                  isCurrentActiveProject && ctx.selectedZone
                    ? `${ctx.selectedZone.code} · ${pickLocalizedName(ctx.selectedZone.nameAr, ctx.selectedZone.nameEn, language)}`
                    : ctx.canViewZones
                      ? `${ctx.zones.length} · ${t('context.selectZone')}`
                      : t('project.permissionRestricted')
                }
                onPress={
                  ctx.canViewZones
                    ? () => {
                        if (projectId && !isCurrentActiveProject) {
                          selectProject(projectId);
                        }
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
                  isCurrentActiveProject && ctx.selectedWorkPackage
                    ? `${ctx.selectedWorkPackage.code} · ${pickLocalizedName(ctx.selectedWorkPackage.nameAr, ctx.selectedWorkPackage.nameEn, language)}`
                    : ctx.canViewWorkPackages
                      ? `${ctx.workPackages.length} · ${t('context.selectWorkPackage')}`
                      : t('project.permissionRestricted')
                }
                onPress={
                  ctx.canViewWorkPackages
                    ? () => {
                        if (projectId && !isCurrentActiveProject) {
                          selectProject(projectId);
                        }
                        setWpSheetOpen(true);
                      }
                    : undefined
                }
              />
            </SectionContainer>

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
          </>
        ) : null}
      </ScrollView>

      <ZonePickerSheet
        visible={zoneSheetOpen}
        onClose={() => setZoneSheetOpen(false)}
        zones={ctx.zones}
        selectedZoneId={isCurrentActiveProject ? selectedZoneId : null}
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
        selectedZoneId={isCurrentActiveProject ? selectedZoneId : null}
        selectedWorkPackageId={isCurrentActiveProject ? selectedWorkPackageId : null}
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

function SummaryRow({ label, value }: { label: string; value: string }) {
  return (
    <View className="flex-row items-center justify-between gap-4">
      <Text variant="footnote" tone="muted">
        {label}
      </Text>
      <Text variant="footnote" tone="default" className="flex-1 text-end">
        {value}
      </Text>
    </View>
  );
}
