import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { KeyboardAvoidingView, Platform, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  DatePicker,
  ElevatedCard,
  EmptyState,
  FormSection,
  Icon,
  PressableScale,
  ProgressBar,
  SectionContainer,
  SolidSurface,
  Text,
  TextField,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { colors } from '@/design/tokens';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useGoodsReceiptsQuery } from '@/features/deliveries/queries';
import { PhotoEvidencePicker } from '@/features/files/components/PhotoEvidencePicker';
import type { PhotoAttachment } from '@/features/files/upload-manager';
import { useProgressEntriesQuery } from '@/features/progress/queries';
import { useCreateDailyReportMutation } from '@/features/site-reports/queries';

export default function NewSiteReportScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);

  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;

  const progressQuery = useProgressEntriesQuery(activeProjectId, Boolean(activeProjectId));
  const deliveriesQuery = useGoodsReceiptsQuery(activeProjectId, null, Boolean(activeProjectId));
  const createMutation = useCreateDailyReportMutation();

  const todayIso = new Date().toISOString().slice(0, 10);
  const [reportDate, setReportDate] = useState(todayIso);
  const [weather, setWeather] = useState('');
  const [manpowerTotal, setManpowerTotal] = useState('18');
  const [workStopped, setWorkStopped] = useState(false);
  const [summaryNote, setSummaryNote] = useState('');
  const [photos, setPhotos] = useState<PhotoAttachment[]>([]);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const todayProgressCount = (progressQuery.data ?? []).filter(
    (e) => e.entryDate === reportDate,
  ).length;
  const todayDeliveriesCount = (deliveriesQuery.data?.items ?? []).filter(
    (g) => g.receiptDate === reportDate,
  ).length;

  const sections = [
    {
      key: 'progress',
      title: t('siteReports.sectionProgress'),
      subtitle: t('siteReports.sectionProgressSub', {
        count: todayProgressCount || (progressQuery.data?.length ?? 0),
      }),
      done: (progressQuery.data?.length ?? 0) > 0,
    },
    {
      key: 'photos',
      title: t('siteReports.sectionPhotos'),
      subtitle: t('siteReports.sectionPhotosSub', { count: photos.length }),
      done: photos.length > 0,
    },
    {
      key: 'deliveries',
      title: t('siteReports.sectionDeliveries'),
      subtitle: t('siteReports.sectionDeliveriesSub', {
        count: todayDeliveriesCount || (deliveriesQuery.data?.items?.length ?? 0),
      }),
      done: (deliveriesQuery.data?.items?.length ?? 0) > 0,
    },
    {
      key: 'labour',
      title: t('siteReports.sectionLabour'),
      subtitle: `${manpowerTotal || '0'} · ${weather || '—'}`,
      done: Number(manpowerTotal) > 0,
    },
    {
      key: 'issues',
      title: t('siteReports.sectionIssues'),
      subtitle: workStopped
        ? t('siteReports.workStoppedYes')
        : t('siteReports.workStoppedNo'),
      done: true,
    },
    {
      key: 'tomorrow',
      title: t('siteReports.sectionTomorrow'),
      subtitle: summaryNote.trim() ? summaryNote.trim() : '—',
      done: summaryNote.trim().length > 0,
    },
  ];

  const completedSections = sections.filter((s) => s.done).length;
  const completionPct = Math.round((completedSections / sections.length) * 100);

  const projectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;
  const zoneSubtitle = ctx.selectedZone
    ? `${reportDate} · ${pickLocalizedName(ctx.selectedZone.nameAr, ctx.selectedZone.nameEn, language)}`
    : `${reportDate}${projectName ? ` · ${projectName}` : ''}`;

  const handleSubmit = async () => {
    if (!activeProjectId || !reportDate) return;
    setErrorMsg(null);
    const parsedManpower = Math.max(0, Math.round(Number(manpowerTotal) || 0));
    try {
      await createMutation.mutateAsync({
        projectId: activeProjectId,
        reportDate,
        photos,
        submitNow: true,
        title: `${t('siteReports.newTitle')} · ${reportDate}`,
        details: {
          weather: weather.trim() || null,
          manpowerTotal: parsedManpower,
          workStopped,
          summaryNote: summaryNote.trim() || null,
        },
      });
      router.back();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : t('auth.networkError'));
    }
  };

  return (
    <KeyboardAvoidingView
      behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      className="flex-1"
      style={{ backgroundColor: colors.background }}
    >
      <AppBar
        variant="compact"
        title={t('siteReports.newTitle')}
        subtitle={zoneSubtitle}
        onBackPress={() => router.back()}
      />

      {!activeProjectId ? (
        <View className="flex-1 justify-center px-5">
          <EmptyState
            icon="projects"
            title={t('context.noProjectSelected')}
            subtitle={t('context.selectProjectPrompt')}
          />
        </View>
      ) : (
        <>
          <ScrollView
            contentContainerClassName="gap-5 px-5"
            contentContainerStyle={{
              paddingTop: 4,
              paddingBottom: insets.bottom + 110,
            }}
            keyboardShouldPersistTaps="handled"
            showsVerticalScrollIndicator={false}
          >
            {/* Frame 18: Auto-Assembled "Built from today" Hero Card */}
            <ElevatedCard style={{ padding: 16 }}>
              <View className="gap-2.5">
                <View className="flex-row items-center justify-between">
                  <Text variant="headline">{t('siteReports.builtFromToday')}</Text>
                  <Text variant="figure" tone="action">
                    {t('siteReports.sectionsComplete', {
                      done: completedSections,
                      total: sections.length,
                    })}
                  </Text>
                </View>
                <ProgressBar
                  value={completionPct}
                  tone={completionPct >= 100 ? 'success' : 'info'}
                  label={t('siteReports.builtFromToday')}
                />
                <Text variant="caption" tone="muted">
                  {t('siteReports.builtHint')}
                </Text>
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

            {/* Frame 18: 6 Structured Section Rows With Green Completion Check Circles */}
            <SectionContainer title={t('siteReports.builtFromToday')} solidBody>
              {sections.map((sec, idx) => (
                <View key={sec.key}>
                  {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                  <View className="flex-row items-center justify-between p-4">
                    <View className="flex-row items-center gap-3 flex-1">
                      <View
                        className="h-7 w-7 items-center justify-center rounded-full"
                        style={{
                          backgroundColor: sec.done ? colors.successTint : colors.raised,
                        }}
                      >
                        <Icon
                          name={sec.done ? 'checkCircle' : 'clock'}
                          size={15}
                          color={sec.done ? colors.success : colors.foregroundMuted}
                        />
                      </View>
                      <View className="flex-1">
                        <Text variant="bodyStrong">{sec.title}</Text>
                        <Text variant="caption" tone="muted" numberOfLines={1}>
                          {sec.subtitle}
                        </Text>
                      </View>
                    </View>
                  </View>
                </View>
              ))}
            </SectionContainer>

            <FormSection title={t('siteReports.sectionLabour')}>
              <DatePicker
                label={t('siteReports.reportDate')}
                value={reportDate}
                onChangeDate={setReportDate}
                presets={[{ key: 'today', label: todayIso, dateStr: todayIso }]}
              />

              <View className="flex-row gap-3">
                <View className="flex-1">
                  <TextField
                    label={t('siteReports.manpowerLabel')}
                    value={manpowerTotal}
                    onChangeText={setManpowerTotal}
                    keyboardType="number-pad"
                    placeholder="18"
                  />
                </View>
                <View className="flex-1">
                  <TextField
                    label={t('siteReports.weatherLabel')}
                    value={weather}
                    onChangeText={setWeather}
                    placeholder={t('siteReports.weatherPlaceholder')}
                  />
                </View>
              </View>

              <View className="gap-1.5">
                <Text variant="footnote" tone="soft">
                  {t('siteReports.workStoppedLabel')}
                </Text>
                <View className="flex-row gap-2.5">
                  {([false, true] as const).map((stopped) => {
                    const active = workStopped === stopped;
                    return (
                      <PressableScale
                        key={String(stopped)}
                        onPress={() => setWorkStopped(stopped)}
                        className={`flex-1 items-center rounded-control border py-3 ${
                          active ? 'border-action bg-action-tint' : 'border-line bg-surface'
                        }`}
                      >
                        <Text
                          variant="footnote"
                          tone={active ? 'action' : 'soft'}
                          style={{ fontWeight: active ? '600' : '500' }}
                        >
                          {stopped
                            ? t('siteReports.workStoppedYes')
                            : t('siteReports.workStoppedNo')}
                        </Text>
                      </PressableScale>
                    );
                  })}
                </View>
              </View>

              <TextField
                label={t('siteReports.summaryLabel')}
                value={summaryNote}
                onChangeText={setSummaryNote}
                placeholder={t('siteReports.summaryPlaceholder')}
                multiline
              />
            </FormSection>

            <PhotoEvidencePicker
              projectId={activeProjectId}
              entityType="daily_report"
              attachments={photos}
              onChange={setPhotos}
            />
          </ScrollView>

          {/* Frame 18: Bottom Sticky Submit Report Bar */}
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
                createMutation.isPending
                  ? t('siteReports.submitting')
                  : t('siteReports.submitReport')
              }
              variant="primary"
              loading={createMutation.isPending}
              onPress={() => {
                void handleSubmit();
              }}
            />
          </View>
        </>
      )}
    </KeyboardAvoidingView>
  );
}
