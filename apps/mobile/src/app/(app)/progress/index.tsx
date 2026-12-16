import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  DatePicker,
  ElevatedCard,
  EmptyState,
  ErrorState,
  FormSection,
  LoadingState,
  OfflineState,
  ProgressBar,
  SelectField,
  SolidSurface,
  StatusBadge,
  Text,
  TextField,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { getStatusBadgeSpec, pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { PhotoEvidencePicker } from '@/features/files/components/PhotoEvidencePicker';
import type { PhotoAttachment } from '@/features/files/upload-manager';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { useProjectScheduleQuery } from '@/features/planning/queries';
import {
  useCreateProgressEntryMutation,
  useProgressEntriesQuery,
} from '@/features/progress/queries';

export default function ProgressScreen() {
  const { activityId: initialActivityId } = useLocalSearchParams<{ activityId?: string }>();
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();

  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;
  const canCreate = canAnyPermission(ctx.effectivePermissions, ['planning.progress.create']);

  const query = useProgressEntriesQuery(activeProjectId);
  const scheduleQuery = useProjectScheduleQuery(activeProjectId);
  const createMutation = useCreateProgressEntryMutation();

  const todayIso = new Date().toISOString().slice(0, 10);
  const [formOpen, setFormOpen] = useState(Boolean(initialActivityId));
  const [activityId, setActivityId] = useState(
    typeof initialActivityId === 'string' ? initialActivityId : '',
  );
  const [entryDate, setEntryDate] = useState(todayIso);
  const [quantityDone, setQuantityDone] = useState('');
  const [photos, setPhotos] = useState<PhotoAttachment[]>([]);
  const [formError, setFormError] = useState<string | null>(null);

  const activities = scheduleQuery.data?.activities ?? [];
  const activityOptions = activities.map((a) => ({
    value: a.id,
    label: `${a.activityCode} · ${pickLocalizedName(a.nameAr ?? a.activityCode, a.nameEn ?? a.activityCode, language)}`,
  }));
  const selectedAct = activities.find((a) => a.id === activityId);

  const handleSubmit = async () => {
    if (!activeProjectId) return;
    if (!activityId) {
      setFormError(t('progress.validationActivity'));
      return;
    }
    const qty = Number(quantityDone);
    if (!Number.isFinite(qty) || qty <= 0) {
      setFormError(t('progress.validationQuantity'));
      return;
    }
    setFormError(null);
    try {
      await createMutation.mutateAsync({
        projectId: activeProjectId,
        photos,
        title: `${selectedAct?.activityCode ?? activityId.slice(0, 8)} · ${qty}`,
        input: {
          activityId,
          entryDate,
          quantityDone: qty,
          unitCode: selectedAct?.unitCode ?? ctx.unitsQuery.data?.[0]?.code ?? 'EA',
          milestoneDone: false,
        },
      });
      setQuantityDone('');
      setPhotos([]);
      setFormOpen(false);
    } catch (err) {
      setFormError(err instanceof Error ? err.message : t('auth.networkError'));
    }
  };

  const projectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('progress.title')}
        subtitle={projectName ?? t('context.noProjectSelected')}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-4 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={query.isRefetching}
            onRefresh={() => {
              void query.refetch();
              void scheduleQuery.refetch();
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
                label={formOpen ? t('action.cancel') : t('progress.newEntryTitle')}
                variant={formOpen ? 'secondary' : 'primary'}
                onPress={() => setFormOpen((prev) => !prev)}
              />
            ) : null}

            {formOpen ? (
              <View className="gap-4">
                {formError ? (
                  <SolidSurface
                    style={{
                      padding: 12,
                      borderColor: colors.danger,
                      backgroundColor: colors.dangerTint,
                    }}
                  >
                    <Text variant="footnote" tone="danger">
                      {formError}
                    </Text>
                  </SolidSurface>
                ) : null}

                <FormSection title={t('progress.newEntryTitle')}>
                  <SelectField
                    label={t('progress.activityLabel')}
                    value={activityId}
                    options={activityOptions}
                    onSelect={setActivityId}
                  />
                  <DatePicker
                    label={t('progress.entryDateLabel')}
                    value={entryDate}
                    onChangeDate={setEntryDate}
                    presets={[{ key: 'today', label: todayIso, dateStr: todayIso }]}
                  />
                  <TextField
                    label={`${t('progress.quantityDoneLabel')}${selectedAct?.unitCode ? ` (${selectedAct.unitCode})` : ''}`}
                    value={quantityDone}
                    onChangeText={setQuantityDone}
                    keyboardType="decimal-pad"
                    placeholder="0"
                  />
                </FormSection>

                <PhotoEvidencePicker
                  projectId={activeProjectId}
                  entityType="progress_entry"
                  attachments={photos}
                  onChange={setPhotos}
                />

                <Button
                  label={t('progress.submitEntry')}
                  variant="primary"
                  loading={createMutation.isPending}
                  onPress={() => {
                    void handleSubmit();
                  }}
                />
              </View>
            ) : null}

            {query.isLoading ? (
              <LoadingState count={3} />
            ) : query.isError ? (
              <ErrorState
                title={t('progress.loadError')}
                subtitle={query.error.message}
                retryLabel={t('action.retry')}
                onRetry={() => {
                  void query.refetch();
                }}
              />
            ) : (query.data?.length ?? 0) === 0 ? (
              <EmptyState
                icon="trendingUp"
                title={t('progress.emptyTitle')}
                subtitle={t('progress.emptySubtitle')}
              />
            ) : (
              <View className="gap-3">
                {(query.data ?? []).map((item) => {
                  const pct = Math.round(item.verifiedPct ?? item.reportedPct ?? 0);
                  const badge = getStatusBadgeSpec(item.status);
                  return (
                    <ElevatedCard key={item.id} style={{ padding: 16 }}>
                      <View className="gap-2.5">
                        <View className="flex-row items-center justify-between">
                          <Text variant="overline" tone="muted">
                            {`${item.entryNo} · ${item.entryDate}`}
                          </Text>
                          <StatusBadge
                            status={badge.badge}
                            label={t(badge.labelKey)}
                            size="compact"
                          />
                        </View>
                        <View className="flex-row items-center justify-between">
                          <Text variant="bodyStrong">
                            {item.quantityDone !== null
                              ? `${item.quantityDone} ${item.unitCode ?? ''}`.trim()
                              : t('progress.reportedPct', { pct: Math.round(item.reportedPct) })}
                          </Text>
                          <Text variant="figure" tone="action">
                            {`${pct}%`}
                          </Text>
                        </View>
                        <ProgressBar
                          value={pct}
                          tone={item.verifiedPct !== null ? 'success' : 'info'}
                          label={item.entryNo}
                        />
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
