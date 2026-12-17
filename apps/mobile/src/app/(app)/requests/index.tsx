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
  PressableScale,
  SolidSurface,
  StatusBadge,
  Text,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { getStatusBadgeSpec, pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { useSiteRequestsQuery } from '@/features/planning/queries';
import { usePrDraftStore } from '@/features/procurement/draft-store';

export default function RequestsListScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;
  const draftsByProject = usePrDraftStore((s) => s.draftsByProject);
  const savedDraft = activeProjectId ? draftsByProject[activeProjectId] : undefined;

  const canCreate = canAnyPermission(ctx.effectivePermissions, [
    'planning.site_request.create',
    'procurement.pr.create',
  ]);
  const query = useSiteRequestsQuery(activeProjectId);

  const projectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('procurement.requestsListTitle')}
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
                label={t('procurement.newRequest')}
                variant="primary"
                onPress={() => router.push('/(app)/requests/new')}
              />
            ) : null}

            {savedDraft?.itemDescription ? (
              <PressableScale onPress={() => router.push('/(app)/requests/new')}>
                <SolidSurface style={{ padding: 14 }}>
                  <View className="flex-row items-center justify-between">
                    <View className="flex-1 pe-2">
                      <Text variant="bodyStrong" numberOfLines={1}>
                        {savedDraft.itemDescription}
                      </Text>
                      <Text variant="caption" tone="muted">
                        {t('procurement.draftRestored')}
                      </Text>
                    </View>
                    <StatusBadge status="draft" label={t('status.draft')} size="compact" />
                  </View>
                </SolidSurface>
              </PressableScale>
            ) : null}

            {query.isLoading ? (
              <LoadingState count={3} />
            ) : query.isError ? (
              <ErrorState
                title={t('procurement.requestsListTitle')}
                subtitle={query.error.message}
                retryLabel={t('action.retry')}
                onRetry={() => {
                  void query.refetch();
                }}
              />
            ) : (query.data?.length ?? 0) === 0 ? (
              <EmptyState
                icon="procurement"
                title={t('procurement.emptyRequestsTitle')}
                subtitle={t('procurement.emptyRequestsSub')}
              />
            ) : (
              <View className="gap-3">
                {(query.data ?? []).map((req) => {
                  const badge = getStatusBadgeSpec(req.status);
                  const line = req.lines[0];
                  return (
                    <ElevatedCard key={req.id} style={{ padding: 16 }}>
                      <View className="gap-2">
                        <View className="flex-row items-center justify-between">
                          <Text variant="overline" tone="muted">
                            {`${req.requestNo} · ${req.neededByDate}`}
                          </Text>
                          <StatusBadge
                            status={badge.badge}
                            label={t(badge.labelKey)}
                            size="compact"
                          />
                        </View>
                        <Text variant="headline">
                          {line?.itemDescription || req.notes || req.requestNo}
                        </Text>
                        {line ? (
                          <View className="flex-row items-center justify-between pt-1">
                            <Text variant="caption" tone="muted">
                              {req.priority}
                            </Text>
                            <Text variant="figure" tone="action">
                              {`${line.quantity} ${line.unitCode}`}
                            </Text>
                          </View>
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
