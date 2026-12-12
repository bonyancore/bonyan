import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AmbientBackground,
  AppBar,
  BottomSheet,
  Button,
  ErrorState,
  Icon,
  LoadingState,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
  TextField,
  TimelineItem,
  type TimelineStepState,
} from '@/components/ui';
import { PreconditionFailedError } from '@/core/api/client';
import { describeError } from '@/core/api/errors';
import { usePreferences } from '@/core/preferences/store';
import { colors } from '@/design/tokens';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { draftFromRequest } from '@/features/site-requests/draft-factory';
import { newDraftIds } from '@/features/site-requests/draft-ids';
import { useSiteRequestDraftStore } from '@/features/site-requests/draft-store';
import {
  canCancel,
  canEditAsNew,
  getSiteRequestStatusSpec,
  hasVisiblePrice,
  type SiteRequestDto,
} from '@/features/site-requests/model';
import {
  useCancelSiteRequestMutation,
  useInvalidateSiteRequests,
  useSiteRequestQuery,
} from '@/features/site-requests/queries';

type TimelineEntry = {
  key: string;
  label: string;
  state: TimelineStepState;
};

function buildTimeline(
  request: SiteRequestDto,
  labels: {
    requested: string;
    confirmed: string;
    returned: string;
    rejected: string;
    cancelled: string;
  },
): TimelineEntry[] {
  const requested: TimelineEntry = {
    key: 'requested',
    label: labels.requested,
    state: request.status === 'draft' ? 'active' : 'completed',
  };

  const submitted: TimelineEntry = {
    key: 'submitted',
    label: '',
    state:
      request.status === 'submitted'
        ? 'active'
        : request.status === 'draft'
          ? 'pending'
          : 'completed',
  };

  const outcome: TimelineEntry =
    request.status === 'confirmed'
      ? { key: 'confirmed', label: labels.confirmed, state: 'completed' }
      : request.status === 'returned'
        ? { key: 'returned', label: labels.returned, state: 'active' }
        : request.status === 'rejected'
          ? { key: 'rejected', label: labels.rejected, state: 'active' }
          : request.status === 'cancelled'
            ? { key: 'cancelled', label: labels.cancelled, state: 'active' }
            : { key: 'outcome', label: '', state: 'pending' };

  return request.status === 'draft' ? [requested] : [requested, submitted, outcome];
}

export default function SiteRequestDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const requestId = typeof id === 'string' ? id : undefined;
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const replaceDraft = useSiteRequestDraftStore((s) => s.replaceDraft);
  const invalidateSiteRequests = useInvalidateSiteRequests();

  const query = useSiteRequestQuery(requestId);
  const response = query.data;
  const request = response?.data;
  const ctx = useValidatedFieldContext(request?.projectId ?? null);
  const cancelMutation = useCancelSiteRequestMutation();

  const [cancelOpen, setCancelOpen] = useState(false);
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);

  const statusSpec = request ? getSiteRequestStatusSpec(request.status) : null;
  const badge = statusSpec ? (
    <StatusBadge status={statusSpec.badge} label={t(statusSpec.labelKey)} />
  ) : null;

  const workPackage = request
    ? ctx.workPackages.find((item) => item.id === request.workPackageId)
    : undefined;
  const zone = request && request.zoneId
    ? ctx.zones.find((item) => item.id === request.zoneId)
    : undefined;

  const timeline = request
    ? buildTimeline(request, {
        requested: t('siteRequests.requested'),
        confirmed: t('status.confirmed'),
        returned: t('status.returned'),
        rejected: t('status.rejected'),
        cancelled: t('siteRequests.cancelledStep'),
      })
    : [];

  const handleCancel = async () => {
    if (!request || !response?.etag) return;
    if (!reason.trim()) {
      setError(t('errors.reasonRequired'));
      return;
    }

    try {
      await cancelMutation.mutateAsync({
        id: request.id,
        etag: response.etag,
        reason: reason.trim(),
      });
      setCancelOpen(false);
      setReason('');
      setError(null);
      void invalidateSiteRequests(request.projectId);
    } catch (cancelError) {
      if (cancelError instanceof PreconditionFailedError) {
        setError(t('siteRequests.conflict'));
        void query.refetch();
        return;
      }
      setError(t(describeError(cancelError).key as never));
    }
  };

  const handleEditAsNew = () => {
    if (!request) return;
    replaceDraft(draftFromRequest(request, newDraftIds()));
    router.push('/(app)/requests/new');
  };

  return (
    <View className="flex-1" testID="site-request-detail" style={{ backgroundColor: colors.background }}>
      <AmbientBackground />
      <AppBar
        variant="compact"
        title={request?.requestNo ?? t('siteRequests.detailTitle')}
        subtitle={t('siteRequests.detailTitle')}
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
            refreshing={query.isRefetching}
            onRefresh={() => {
              void query.refetch();
            }}
            tintColor={colors.action}
          />
        }
      >
        {query.isLoading ? (
          <LoadingState count={3} />
        ) : query.isError ? (
          <ErrorState
            title={t('siteRequests.detailTitle')}
            subtitle={t(describeError(query.error).key as never)}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void query.refetch();
            }}
          />
        ) : request ? (
          <>
            <SolidSurface style={{ padding: 16 }}>
              <View className="gap-3">
                <View className="flex-row items-center justify-between gap-2">
                  <Text variant="overline" tone="muted">
                    {request.requestNo}
                  </Text>
                  {badge}
                </View>

                <View className="gap-1">
                  <Text variant="headline">
                    {pickLocalizedName(
                      ctx.selectedProject?.nameAr,
                      ctx.selectedProject?.nameEn,
                      language,
                    ) || request.projectId}
                  </Text>
                  <Text variant="caption" tone="muted">
                    {workPackage
                      ? `${workPackage.code} · ${pickLocalizedName(workPackage.nameAr, workPackage.nameEn, language)}`
                      : request.workPackageId}
                  </Text>
                  {zone ? (
                    <Text variant="caption" tone="muted">
                      {`${zone.code} · ${pickLocalizedName(zone.nameAr, zone.nameEn, language)}`}
                    </Text>
                  ) : null}
                </View>

                <View className="h-px bg-line" />

                <DetailRow label={t('siteRequests.neededByLabel')} value={request.neededByDate} />
                <DetailRow
                  label={t('siteRequests.priorityLabel')}
                  value={
                    request.priority === 'urgent'
                      ? t('siteRequests.priorityUrgent')
                      : t('siteRequests.priorityNormal')
                  }
                />
                <DetailRow label={t('project.currency')} value={request.currency} />

                {request.notes ? (
                  <Text variant="footnote" tone="soft">
                    {request.notes}
                  </Text>
                ) : null}
              </View>
            </SolidSurface>

            {request.decisionNote ? (
              <SolidSurface
                style={{
                  padding: 14,
                  borderColor: colors.danger,
                  backgroundColor: colors.dangerTint,
                }}
              >
                <View className="gap-1">
                  <Text variant="caption" tone="danger" style={{ fontWeight: '600' }}>
                    {t('siteRequests.decisionNote')}
                  </Text>
                  <Text variant="footnote" tone="soft">
                    {request.decisionNote}
                  </Text>
                </View>
              </SolidSurface>
            ) : null}

            <SectionContainer title={t('siteRequests.timeline')} solidBody>
              <View className="gap-2 p-4">
                {timeline.map((entry, index) => (
                  <TimelineItem
                    key={entry.key}
                    title={
                      entry.key === 'submitted'
                        ? t('status.submitted')
                        : entry.label
                    }
                    state={entry.state}
                    isLast={index === timeline.length - 1}
                  />
                ))}
              </View>
            </SectionContainer>

            <SectionContainer title={t('siteRequests.lines')} solidBody>
              <View className="gap-3 p-4">
                {request.lines.map((line, index) => (
                  <View
                    key={line.id}
                    className={index > 0 ? 'border-t border-line pt-3 gap-1' : 'gap-1'}
                  >
                    <Text variant="bodyStrong">
                      {line.itemDescription ?? line.materialId ?? t('siteRequests.itemLabel')}
                    </Text>
                    <Text variant="footnote" tone="soft">
                      {`${line.quantity} ${line.unitCode} · ${line.neededByDate}`}
                    </Text>
                    {hasVisiblePrice(line) ? (
                      <Text variant="caption" tone="muted">
                        {`${t('siteRequests.priceLabel')}: ${request.currency} ${line.estimatedUnitPrice}`}
                      </Text>
                    ) : null}
                  </View>
                ))}
              </View>
            </SectionContainer>

            {error ? (
              <SolidSurface
                style={{
                  padding: 12,
                  borderColor: colors.danger,
                  backgroundColor: colors.dangerTint,
                }}
              >
                <View className="flex-row items-center gap-2">
                  <Icon name="warning" size={16} color={colors.danger} />
                  <Text variant="footnote" tone="danger" className="flex-1">
                    {error}
                  </Text>
                </View>
              </SolidSurface>
            ) : null}

            {canEditAsNew(request.status) ? (
              <Button
                label={t('siteRequests.editAsNew')}
                variant="primary"
                onPress={handleEditAsNew}
              />
            ) : null}

            {canCancel(request.status) ? (
              <Button
                label={t('siteRequests.cancelTitle')}
                variant="destructive"
                testID="site-request-cancel"
                onPress={() => {
                  setError(null);
                  setCancelOpen(true);
                }}
              />
            ) : null}
          </>
        ) : null}
      </ScrollView>

      <BottomSheet
        visible={cancelOpen}
        onClose={() => setCancelOpen(false)}
        title={t('siteRequests.cancelTitle')}
      >
        <View className="gap-4 pb-4">
          <Text variant="footnote" tone="soft">
            {t('siteRequests.cancelBody')}
          </Text>
          <TextField
            label={t('siteRequests.cancelReason')}
            value={reason}
            onChangeText={(value) => {
              setReason(value);
              if (error) setError(null);
            }}
            placeholder={t('siteRequests.cancelReasonPlaceholder')}
            multiline
            numberOfLines={3}
            error={error ?? undefined}
          />
          <Button
            label={
              cancelMutation.isPending
                ? t('siteRequests.sending')
                : t('siteRequests.cancelConfirm')
            }
            variant="destructive"
            testID="site-request-cancel-confirm"
            loading={cancelMutation.isPending}
            onPress={() => {
              void handleCancel();
            }}
          />
        </View>
      </BottomSheet>
    </View>
  );
}

function DetailRow({ label, value }: { label: string; value: string }) {
  return (
    <View className="flex-row items-center justify-between gap-4">
      <Text variant="footnote" tone="muted">
        {label}
      </Text>
      <Text variant="footnote" className="flex-1 text-end">
        {value}
      </Text>
    </View>
  );
}
