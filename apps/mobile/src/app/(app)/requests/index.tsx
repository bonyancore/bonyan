import { useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AmbientBackground,
  AppBar,
  Button,
  EmptyState,
  ErrorState,
  Icon,
  ListRow,
  LoadingState,
  SectionContainer,
  StatusBadge,
  Text,
} from '@/components/ui';
import { describeError } from '@/core/api/errors';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { usePermissions } from '@/features/auth/usePermissions';
import { useValidatedFieldContext } from '@/features/context/queries';
import { getSiteRequestStatusSpec } from '@/features/site-requests/model';
import { useSiteRequestsQuery } from '@/features/site-requests/queries';

export default function SiteRequestsScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const isOnline = useOnlineStatus();
  const permissions = usePermissions();
  const ctx = useValidatedFieldContext();
  const projectId = ctx.activeProjectId;
  const query = useSiteRequestsQuery(projectId);

  const requests = query.data ?? [];
  const canCreate = permissions.has('planning.site_request.create');

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AmbientBackground />
      <AppBar
        variant="compact"
        title={t('siteRequests.listTitle')}
        subtitle={ctx.selectedProject ? ctx.selectedProject.code : undefined}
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
        {!projectId ? (
          <EmptyState
            icon="projects"
            title={t('context.noProjectSelected')}
            subtitle={t('siteRequests.noProject')}
          />
        ) : query.isLoading ? (
          <LoadingState count={3} />
        ) : query.isError ? (
          <ErrorState
            title={t('siteRequests.listTitle')}
            subtitle={t(describeError(query.error).key as never)}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void query.refetch();
            }}
          />
        ) : requests.length === 0 ? (
          <EmptyState
            icon="procurement"
            title={t('siteRequests.emptyTitle')}
            subtitle={t('siteRequests.emptySubtitle')}
          />
        ) : (
          <SectionContainer title={t('siteRequests.listTitle')} solidBody>
            {requests.map((request, index) => {
              const spec = getSiteRequestStatusSpec(request.status);
              const firstItem = request.lines[0];
              const extra = request.lines.length - 1;
              const title = firstItem
                ? `${firstItem.itemDescription ?? firstItem.materialId ?? t('siteRequests.itemLabel')}${
                    extra > 0 ? ` +${extra}` : ''
                  }`
                : request.requestNo;

              return (
                <View key={request.id}>
                  {index > 0 ? <View className="h-px bg-line ms-14" /> : null}
                  <ListRow
                    testID="site-request-row"
                    leading={
                      <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                        <Icon
                          name="procurement"
                          size={18}
                          color={spec.badge === 'onTrack' ? colors.success : colors.action}
                        />
                      </View>
                    }
                    title={title}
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
          </SectionContainer>
        )}

        {canCreate && projectId ? (
          <Button
            label={t('siteRequests.newRequest')}
            variant="primary"
            onPress={() => router.push('/(app)/requests/new')}
          />
        ) : null}

        {!isOnline ? (
          <View className="pt-2">
            <Text variant="caption" tone="muted">
              {t('sync.offlineBanner')}
            </Text>
          </View>
        ) : null}
      </ScrollView>
    </View>
  );
}
