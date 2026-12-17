import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ElevatedCard,
  EmptyState,
  Icon,
  LoadingState,
  PressableScale,
  ProgressBar,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { colors } from '@/design/tokens';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { PhotoEvidencePicker } from '@/features/files/components/PhotoEvidencePicker';
import type { PhotoAttachment } from '@/features/files/upload-manager';
import { useProjectScheduleQuery, useWorkPackageStagesQuery } from '@/features/planning/queries';
import { useCreateProgressEntryMutation } from '@/features/progress/queries';

type CheckState = 'open' | 'done' | 'failed';

export default function StageInspectionScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);

  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;

  const resolvedWpId =
    id && id !== 'active'
      ? id
      : ctx.selectedWorkPackage?.id ?? ctx.workPackages[0]?.id ?? undefined;

  const wp = ctx.workPackages.find((w) => w.id === resolvedWpId);
  const zone = wp?.zoneId ? ctx.zones.find((z) => z.id === wp.zoneId) : ctx.selectedZone;

  const stagesQuery = useWorkPackageStagesQuery(activeProjectId, resolvedWpId);
  const scheduleQuery = useProjectScheduleQuery(activeProjectId);
  const createProgress = useCreateProgressEntryMutation();

  const [checkStates, setCheckStates] = useState<Record<string, CheckState>>({});
  const [photos, setPhotos] = useState<PhotoAttachment[]>([]);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const stages = stagesQuery.data ?? [];
  const doneCount = stages.filter((s) => checkStates[s.id] === 'done').length;
  const pct = stages.length > 0 ? Math.round((doneCount / stages.length) * 100) : 0;

  const linkedActivity = (scheduleQuery.data?.activities ?? []).find(
    (a) => a.workPackageId === resolvedWpId,
  ) ?? scheduleQuery.data?.activities?.[0];

  const cycleState = (stageId: string) => {
    setCheckStates((prev) => {
      const curr = prev[stageId] ?? 'open';
      const next: CheckState = curr === 'open' ? 'done' : curr === 'done' ? 'failed' : 'open';
      return { ...prev, [stageId]: next };
    });
  };

  const handleSubmit = async () => {
    if (!activeProjectId || !linkedActivity || stages.length === 0) return;
    setErrorMsg(null);
    try {
      await createProgress.mutateAsync({
        projectId: activeProjectId,
        title: wp
          ? pickLocalizedName(wp.nameAr, wp.nameEn, language)
          : t('inspections.title'),
        photos,
        input: {
          activityId: linkedActivity.id,
          entryDate: new Date().toISOString().slice(0, 10),
          quantityDone: null,
          unitCode: linkedActivity.unitCode ?? null,
          milestoneDone: doneCount === stages.length,
          stages: stages.map((s) => ({
            stageId: s.id,
            pctDone: checkStates[s.id] === 'done' ? 100 : 0,
          })),
        },
      });
      router.back();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : t('auth.networkError'));
    }
  };

  const wpTitle = wp
    ? pickLocalizedName(wp.nameAr, wp.nameEn, language)
    : t('inspections.title');
  const subtitle = zone
    ? pickLocalizedName(zone.nameAr, zone.nameEn, language)
    : ctx.selectedProject
      ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
      : undefined;

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={wpTitle}
        subtitle={subtitle}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + 110,
        }}
        showsVerticalScrollIndicator={false}
      >
        {!activeProjectId ? (
          <EmptyState
            icon="projects"
            title={t('context.noProjectSelected')}
            subtitle={t('context.selectProjectPrompt')}
          />
        ) : stagesQuery.isLoading ? (
          <LoadingState count={3} />
        ) : stages.length === 0 ? (
          <>
            <EmptyState
              icon="tasks"
              title={t('inspections.emptyStagesTitle')}
              subtitle={t('inspections.emptyStagesSub')}
            />
            <PhotoEvidencePicker
              projectId={activeProjectId}
              entityType="work_package"
              attachments={photos}
              onChange={setPhotos}
            />
          </>
        ) : (
          <>
            {/* Frame 14: Checklist Progress Header */}
            <ElevatedCard style={{ padding: 16 }}>
              <View className="gap-2.5">
                <View className="flex-row items-center justify-between">
                  <Text variant="headline">{t('inspections.checklistHeader')}</Text>
                  <Text variant="figure" tone="action">
                    {t('inspections.completedOfTotal', {
                      done: doneCount,
                      total: stages.length,
                    })}
                  </Text>
                </View>
                <ProgressBar
                  value={pct}
                  tone={pct >= 100 ? 'success' : 'info'}
                  label={t('inspections.checklistHeader')}
                />
              </View>
            </ElevatedCard>

            {errorMsg ? (
              <SolidSurface
                style={{
                  padding: 12,
                  borderColor: colors.danger,
                  backgroundColor: colors.dangerTint,
                }}
              >
                <Text variant="footnote" tone="danger">
                  {errorMsg}
                </Text>
              </SolidSurface>
            ) : null}

            {/* Frame 14: Interactive Checklist Items (Done / Failed / Open) */}
            <SectionContainer title={t('inspections.checklistHeader')} solidBody>
              {stages.map((stage, idx) => {
                const state = checkStates[stage.id] ?? 'open';
                return (
                  <View key={stage.id}>
                    {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                    <PressableScale
                      haptic
                      onPress={() => cycleState(stage.id)}
                      className="flex-row items-center justify-between p-4"
                    >
                      <View className="flex-row items-center gap-3 flex-1 pe-2">
                        <View
                          className="h-8 w-8 items-center justify-center rounded-full"
                          style={{
                            backgroundColor:
                              state === 'done'
                                ? colors.successTint
                                : state === 'failed'
                                  ? colors.dangerTint
                                  : colors.raised,
                          }}
                        >
                          <Icon
                            name={
                              state === 'done'
                                ? 'checkCircle'
                                : state === 'failed'
                                  ? 'warning'
                                  : 'clock'
                            }
                            size={17}
                            color={
                              state === 'done'
                                ? colors.success
                                : state === 'failed'
                                  ? colors.danger
                                  : colors.foregroundMuted
                            }
                          />
                        </View>
                        <View className="flex-1">
                          <Text
                            variant="bodyStrong"
                            tone={state === 'failed' ? 'danger' : 'default'}
                          >
                            {stage.name}
                          </Text>
                          <Text variant="caption" tone="muted">
                            {`${stage.weightPct}%`}
                          </Text>
                        </View>
                      </View>
                      <StatusBadge
                        status={
                          state === 'done'
                            ? 'onTrack'
                            : state === 'failed'
                              ? 'blocked'
                              : 'neutral'
                        }
                        label={
                          state === 'done'
                            ? t('inspections.stateDone')
                            : state === 'failed'
                              ? t('inspections.stateFailed')
                              : t('inspections.stateOpen')
                        }
                        size="compact"
                      />
                    </PressableScale>
                  </View>
                );
              })}
            </SectionContainer>

            <PhotoEvidencePicker
              projectId={activeProjectId}
              entityType="progress_entry"
              attachments={photos}
              onChange={setPhotos}
            />
          </>
        )}
      </ScrollView>

      {/* Frame 14: Bottom Sticky Action Bar */}
      {activeProjectId && stages.length > 0 && linkedActivity ? (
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
          <Button
            label={
              createProgress.isPending
                ? t('inspections.submitting')
                : t('inspections.submitInspection')
            }
            variant="primary"
            loading={createProgress.isPending}
            onPress={() => {
              void handleSubmit();
            }}
          />
        </View>
      ) : null}
    </View>
  );
}
