import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  Dialog,
  ErrorState,
  Icon,
  LoadingState,
  SolidSurface,
  StatusBadge,
  Text,
  TextField,
} from '@/components/ui';
import { ApiError } from '@/core/api/client';
import { colors } from '@/design/tokens';
import { hasPermission, useMyPermissionsQuery } from '@/features/auth/queries';
import { useApprovalDecisionMutation, useApprovalInstanceQuery } from '@/features/approvals/queries';
import { getStatusBadgeSpec } from '@/features/context/model';

export default function ApprovalDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const instanceId = typeof id === 'string' ? id : undefined;

  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();

  const instanceQuery = useApprovalInstanceQuery(instanceId);
  const instance = instanceQuery.data;
  const permissionsQuery = useMyPermissionsQuery(instance?.projectId ?? undefined);
  const { approve, reject } = useApprovalDecisionMutation(instanceId ?? '');

  const [comment, setComment] = useState('');
  const [confirmAction, setConfirmAction] = useState<'approve' | 'reject' | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [actionSuccess, setActionSuccess] = useState(false);

  const canDecide =
    Boolean(instance) &&
    instance!.status.toLowerCase() === 'pending' &&
    hasPermission(permissionsQuery.data?.permissions, 'platform.approval.decide');

  const badge = instance ? getStatusBadgeSpec(instance.status) : null;

  const handleDecision = async () => {
    if (!instance || !confirmAction) return;
    setActionError(null);
    setActionSuccess(false);

    if (confirmAction === 'reject' && !comment.trim()) {
      setActionError(t('approvals.rejectReasonRequired'));
      return;
    }

    try {
      if (confirmAction === 'approve') {
        await approve.mutateAsync({
          rowVersion: instance.rowVersion,
          comment: comment.trim() || null,
        });
      } else {
        await reject.mutateAsync({
          rowVersion: instance.rowVersion,
          comment: comment.trim(),
        });
      }
      setActionSuccess(true);
    } catch (err) {
      if (err instanceof ApiError && (err.status === 409 || err.status === 412)) {
        setActionError(t('approvals.conflictError'));
      } else {
        setActionError(err instanceof Error ? err.message : t('auth.networkError'));
      }
    }
  };

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('approvals.title')}
        subtitle={instance?.policyCode}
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
            refreshing={instanceQuery.isRefetching}
            onRefresh={() => {
              void instanceQuery.refetch();
            }}
            tintColor={colors.action}
          />
        }
      >
        {instanceQuery.isLoading ? (
          <LoadingState count={3} />
        ) : instanceQuery.isError ? (
          <ErrorState
            title={t('approvals.loadError')}
            subtitle={instanceQuery.error.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void instanceQuery.refetch();
            }}
          />
        ) : instance ? (
          <>
            <SolidSurface style={{ padding: 16 }}>
              <View className="gap-3">
                <View className="flex-row items-center justify-between gap-2">
                  <Text variant="overline" tone="muted">
                    {instance.recordType}
                  </Text>
                  {badge ? (
                    <StatusBadge
                      status={badge.badge}
                      label={t(badge.labelKey)}
                      size="compact"
                    />
                  ) : null}
                </View>

                <Text variant="figure">
                  {`${instance.currency} ${instance.amount.toLocaleString('en-US')}`}
                </Text>

                <Text variant="footnote" tone="soft">
                  {`${t('approvals.policy')}: ${instance.policyCode} (v${instance.policyVersion})`}
                </Text>

                {instance.activeStepStatus ? (
                  <Text variant="footnote" tone="soft">
                    {`${t('approvals.activeStep')}: ${instance.activeStepStatus}`}
                  </Text>
                ) : null}
              </View>
            </SolidSurface>

            {actionSuccess ? (
              <SolidSurface
                style={{
                  padding: 12,
                  borderColor: colors.success,
                  backgroundColor: colors.successTint,
                }}
              >
                <View className="flex-row items-center gap-2">
                  <Icon name="check" size={16} color={colors.success} />
                  <Text variant="footnote" tone="success">
                    {t('approvals.decidedSuccess')}
                  </Text>
                </View>
              </SolidSurface>
            ) : null}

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

            {canDecide ? (
              <SolidSurface style={{ padding: 16 }}>
                <View className="gap-4">
                  <TextField
                    label={t('approvals.commentLabel')}
                    value={comment}
                    onChangeText={setComment}
                    placeholder={t('approvals.rejectReasonPlaceholder')}
                  />

                  <View className="flex-row gap-3">
                    <View className="flex-1">
                      <Button
                        label={t('action.reject')}
                        variant="destructive"
                        loading={reject.isPending}
                        onPress={() => {
                          if (!comment.trim()) {
                            setActionError(t('approvals.rejectReasonRequired'));
                            return;
                          }
                          setActionError(null);
                          setConfirmAction('reject');
                        }}
                      />
                    </View>
                    <View className="flex-1">
                      <Button
                        label={t('action.approve')}
                        variant="primary"
                        loading={approve.isPending}
                        onPress={() => {
                          setActionError(null);
                          setConfirmAction('approve');
                        }}
                      />
                    </View>
                  </View>
                </View>
              </SolidSurface>
            ) : instance.status.toLowerCase() === 'pending' ? (
              <SolidSurface style={{ padding: 14 }}>
                <Text variant="footnote" tone="muted">
                  {t('approvals.notAuthorized')}
                </Text>
              </SolidSurface>
            ) : null}
          </>
        ) : null}
      </ScrollView>

      <Dialog
        visible={confirmAction !== null}
        onClose={() => setConfirmAction(null)}
        title={
          confirmAction === 'reject'
            ? t('approvals.rejectConfirmTitle')
            : t('approvals.approveConfirmTitle')
        }
        description={
          instance
            ? `${instance.currency} ${instance.amount.toLocaleString('en-US')}`
            : ''
        }
        confirmLabel={
          confirmAction === 'reject' ? t('action.reject') : t('action.approve')
        }
        cancelLabel={t('action.cancel')}
        destructive={confirmAction === 'reject'}
        loading={approve.isPending || reject.isPending}
        onConfirm={() => {
          void handleDecision();
        }}
      />
    </View>
  );
}
