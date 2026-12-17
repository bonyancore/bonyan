import { useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ElevatedCard,
  EmptyState,
  ErrorState,
  LoadingState,
  OfflineState,
  StatusBadge,
  Text,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { getStatusBadgeSpec, pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { useDailyReportsQuery } from '@/features/site-reports/queries';

export default function SiteReportsScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;
  const canCreate = canAnyPermission(ctx.effectivePermissions, [
    'planning.daily_report.create',
    'planning.daily_report.edit',
  ]);

  const query = useDailyReportsQuery(activeProjectId);
  const projectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('siteReports.title')}
        subtitle={projectName ?? t('context.noProjectSelected')}
        onBackPress={() => router.back()}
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
            refreshing={query.isRefetching}
            onRefresh={() => {
              void query.refetch();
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

        {!activeProjectId ? (
          <EmptyState
            icon="projects"
            title={t('context.noProjectSelected')}
            subtitle={t('context.selectProjectPrompt')}
          />
        ) : (
          <>
            {canCreate ? (
              <Button
                label={t('siteReports.newTitle')}
                variant="primary"
                onPress={() => router.push('/(app)/site-reports/new')}
              />
            ) : null}

            {query.isLoading ? (
              <LoadingState count={3} />
            ) : query.isError ? (
              <ErrorState
                title={t('siteReports.loadError')}
                subtitle={query.error.message}
                retryLabel={t('action.retry')}
                onRetry={() => {
                  void query.refetch();
                }}
              />
            ) : (query.data?.length ?? 0) === 0 ? (
              <EmptyState
                icon="fileText"
                title={t('siteReports.emptyTitle')}
                subtitle={t('siteReports.emptySubtitle')}
              />
            ) : (
              <View className="gap-3">
                {(query.data ?? []).map((item) => {
                  const badge = getStatusBadgeSpec(item.status);
                  return (
                    <ElevatedCard key={item.id} style={{ padding: 16 }}>
                      <View className="gap-2">
                        <View className="flex-row items-center justify-between">
                          <Text variant="overline" tone="muted">
                            {`${item.reportNo} · ${item.reportDate}`}
                          </Text>
                          <StatusBadge
                            status={badge.badge}
                            label={t(badge.labelKey)}
                            size="compact"
                          />
                        </View>
                        <View className="flex-row items-center justify-between">
                          <Text variant="bodyStrong">
                            {item.weather || t('siteReports.workStoppedNo')}
                          </Text>
                          <Text variant="figure" tone="action">
                            {String(item.manpowerTotal)}
                          </Text>
                        </View>
                        {item.summaryNote ? (
                          <Text variant="caption" tone="muted" numberOfLines={3}>
                            {item.summaryNote}
                          </Text>
                        ) : null}
                      </View>
                    </ElevatedCard>
                  );
                })}
              </View>
            )}
          </>
        )}
      </ScrollView>
    </View>
  );
}
