import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { KeyboardAvoidingView, Platform, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ElevatedCard,
  ErrorState,
  FormSection,
  Icon,
  LoadingState,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
  TextField,
  TimelineItem,
} from '@/components/ui';
import { ApiError } from '@/core/api/client';
import { useOnlineStatus } from '@/core/query/online';
import { colors } from '@/design/tokens';
import {
  useApprovalInstanceQuery,
  useApproveInstanceMutation,
  useRejectInstanceMutation,
} from '@/features/approvals/queries';
import { getStatusBadgeSpec } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { canAnyPermission } from '@/features/navigation/shell-store';
import {
  useProjectRfqsQuery,
  usePurchaseRequestDetailQuery,
  useRfqComparisonQuery,
} from '@/features/procurement/queries';
import { usePurchaseOrderDetailQuery } from '@/features/purchase-orders/queries';

export default function ApprovalDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const instanceId = typeof id === 'string' ? id : undefined;

  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const isOnline = useOnlineStatus();

  const [comment, setComment] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);

  const ctx = useValidatedFieldContext();
  const canDecide = canAnyPermission(
    ctx.effectivePermissions,
    ['platform.approval.decide'],
    false,
  );

  const query = useApprovalInstanceQuery(instanceId);
  const instance = query.data?.instance;
  const ifMatchToken = query.data?.ifMatchToken;

  const isPr =
    instance?.recordType === 'purchase_request' || instance?.recordType === 'pr';
  const isPo =
    instance?.recordType === 'purchase_order' || instance?.recordType === 'po';

  const prQuery = usePurchaseRequestDetailQuery(isPr ? instance?.recordId : null, Boolean(isPr));
  const poQuery = usePurchaseOrderDetailQuery(isPo ? instance?.recordId : undefined, Boolean(isPo));

  const rfqsQuery = useProjectRfqsQuery(
    instance?.projectId ?? ctx.activeProjectId,
    Boolean(isPr && (instance?.projectId || ctx.activeProjectId)),
  );
  const matchingRfq = (rfqsQuery.data?.items ?? []).find(
    (r) => r.purchaseRequestId === instance?.recordId,
  );
  const comparisonQuery = useRfqComparisonQuery(matchingRfq?.id, Boolean(matchingRfq?.id));

  const approveMutation = useApproveInstanceMutation();
  const rejectMutation = useRejectInstanceMutation();
  const isBusy = approveMutation.isPending || rejectMutation.isPending;

  const handleDecision = async (mode: 'approve' | 'reject') => {
    if (!instance || !ifMatchToken) return;
    if (mode === 'reject' && !comment.trim()) {
      setActionError(t('approvals.rejectReasonRequired'));
      return;
    }
    setActionError(null);
    try {
      if (mode === 'approve') {
        await approveMutation.mutateAsync({
          id: instance.id,
          ifMatchToken,
          comment: comment.trim() || null,
        });
      } else {
        await rejectMutation.mutateAsync({
          id: instance.id,
          ifMatchToken,
          comment: comment.trim(),
        });
      }
      router.back();
    } catch (err) {
      if (err instanceof ApiError && (err.status === 409 || err.status === 412 || err.status === 428)) {
        setActionError(t('approvals.concurrencyError'));
        void query.refetch();
      } else {
        setActionError(err instanceof Error ? err.message : t('auth.networkError'));
      }
    }
  };

  if (query.isLoading) {
    return (
      <View className="flex-1" style={{ backgroundColor: colors.background }}>
        <AppBar
          variant="compact"
          title={t('approvals.detailTitle')}
          onBackPress={() => router.back()}
        />
        <View className="px-5 pt-4">
          <LoadingState count={3} />
        </View>
      </View>
    );
  }

  if (query.isError || !instance) {
    return (
      <View className="flex-1" style={{ backgroundColor: colors.background }}>
        <AppBar
          variant="compact"
          title={t('approvals.detailTitle')}
          onBackPress={() => router.back()}
        />
        <View className="flex-1 justify-center px-5">
          <ErrorState
            title={t('approvals.loadError')}
            subtitle={query.error?.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void query.refetch();
            }}
          />
        </View>
      </View>
    );
  }

  const badge = getStatusBadgeSpec(instance.status);
  const pr = prQuery.data;
  const po = poQuery.data;
  const quotes = comparisonQuery.data?.quotes ?? [];
  const isPendingDecision =
    instance.status.toLowerCase() === 'pending' ||
    instance.status.toLowerCase() === 'in_progress' ||
    instance.activeStepStatus?.toLowerCase() === 'pending';

  const headerCode = pr?.prNumber ?? po?.poNumber ?? instance.recordId.slice(0, 8);
  const heroTitle =
    pr?.lines?.[0]?.itemDescription ??
    po?.poNumber ??
    instance.recordType.replace(/_/g, ' ');

  return (
    <KeyboardAvoidingView
      behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      className="flex-1"
      style={{ backgroundColor: colors.background }}
    >
      <AppBar
        variant="compact"
        title={headerCode}
        subtitle={instance.recordType.replace(/_/g, ' ')}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + (canDecide && isPendingDecision ? 120 : 40),
        }}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        {/* Frame 16: Request Summary Hero Card */}
        <ElevatedCard style={{ padding: 16 }}>
          <View className="gap-3">
            <View className="flex-row items-center justify-between">
              <Text variant="overline" tone="muted">
                {`${instance.policyCode} · v${instance.policyVersion}`}
              </Text>
              <StatusBadge
                status={badge.badge}
                label={t(badge.labelKey)}
                size="compact"
              />
            </View>

            <Text variant="title2">{heroTitle}</Text>

            <Text variant="caption" tone="muted">
              {t('approvals.requestedAt', { date: instance.requestedAt.slice(0, 10) })}
            </Text>

            <View className="flex-row items-baseline justify-between border-t border-line pt-3">
              <Text variant="footnote" tone="soft">
                {t('approvals.amountLabel')}
              </Text>
              <Text variant="kpi">
                {`${instance.amount.toLocaleString('en-US')} ${instance.currency}`}
              </Text>
            </View>
          </View>
        </ElevatedCard>

        {actionError ? (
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
                {actionError}
              </Text>
            </View>
          </SolidSurface>
        ) : null}

        {/* Source PR Lines if linked to a Purchase Request */}
        {pr && pr.lines.length > 0 ? (
          <SectionContainer title={t('procurement.lines')} solidBody>
            {pr.lines.map((line, idx) => (
              <View key={line.id}>
                {idx > 0 ? <View className="h-px bg-line ms-4" /> : null}
                <View className="gap-1 p-4">
                  <Text variant="bodyStrong">{line.itemDescription}</Text>
                  <View className="flex-row items-center justify-between">
                    <Text variant="caption" tone="muted">
                      {line.neededByDate ?? '—'}
                    </Text>
                    <Text variant="figure" tone="action">
                      {`${line.quantity} ${line.unitCode}`}
                    </Text>
                  </View>
                </View>
              </View>
            ))}
          </SectionContainer>
        ) : null}

        {/* Frame 16: Quotes Compared (when an RFQ Comparison exists) */}
        {quotes.length > 0 ? (
          <SectionContainer title={t('approvals.quotesCompared')}>
            <View className="gap-2.5">
              {quotes.map((quote) => (
                <ElevatedCard
                  key={quote.quoteId}
                  style={{
                    padding: 14,
                    borderColor: quote.isLowestComplete ? colors.action : 'rgba(255,255,255,0.07)',
                  }}
                >
                  <View className="flex-row items-center justify-between">
                    <View className="gap-0.5 flex-1 pe-2">
                      <View className="flex-row items-center gap-2">
                        <Text variant="bodyStrong">
                          {quote.supplierName || quote.supplierId.slice(0, 8)}
                        </Text>
                        {quote.isLowestComplete ? (
                          <StatusBadge
                            status="onTrack"
                            label={t('approvals.lowestBadge')}
                            size="compact"
                          />
                        ) : null}
                      </View>
                      <Text variant="caption" tone="muted">
                        {t('approvals.leadTimeDays', { days: quote.maxLeadTimeDays })}
                      </Text>
                    </View>
                    <Text variant="figure">
                      {`${quote.totalLandedAmount.toLocaleString('en-US')} ${quote.currency}`}
                    </Text>
                  </View>
                </ElevatedCard>
              ))}
            </View>
          </SectionContainer>
        ) : null}

        {/* Approval Lifecycle Timeline */}
        <SolidSurface style={{ padding: 16 }}>
          <TimelineItem
            title={t('status.submitted')}
            subtitle={instance.requestedAt.slice(0, 10)}
            state="completed"
          />
          <TimelineItem
            title={t('approvals.detailTitle')}
            subtitle={instance.status}
            state={isPendingDecision ? 'active' : 'completed'}
            isLast
          />
        </SolidSurface>

        {/* Decision Comment Input (only rendered for authorized deciders) */}
        {canDecide && isPendingDecision ? (
          <FormSection title={t('approvals.commentLabel')}>
            <TextField
              label={t('approvals.commentLabel')}
              value={comment}
              onChangeText={setComment}
              placeholder={t('approvals.commentPlaceholder')}
              multiline
            />
          </FormSection>
        ) : null}
      </ScrollView>

      {/* Frame 16: Bottom Sticky Decision Bar (Hide, Never Disable for Unauthorized Roles) */}
      {canDecide && isPendingDecision && isOnline ? (
        <View
          style={{
            position: 'absolute',
            start: 0,
            end: 0,
            bottom: 0,
            paddingHorizontal: 20,
            paddingTop: 12,
            paddingBottom: insets.bottom + 14,
            backgroundColor: colors.surface,
            borderTopWidth: 1,
            borderTopColor: 'rgba(255,255,255,0.08)',
          }}
        >
          <View className="flex-row gap-3">
            <View className="flex-1">
              <Button
                label={t('action.reject')}
                variant="secondary"
                loading={rejectMutation.isPending}
                disabled={isBusy}
                onPress={() => {
                  void handleDecision('reject');
                }}
              />
            </View>
            <View className="flex-1">
              <Button
                label={t('action.approve')}
                variant="primary"
                loading={approveMutation.isPending}
                disabled={isBusy}
                onPress={() => {
                  void handleDecision('approve');
                }}
              />
            </View>
          </View>
        </View>
      ) : null}
    </KeyboardAvoidingView>
  );
}
