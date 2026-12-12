import { useRouter } from 'expo-router';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { KeyboardAvoidingView, Platform, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AmbientBackground,
  AppBar,
  Button,
  DatePicker,
  Dialog,
  EmptyState,
  FormSection,
  Icon,
  PressableScale,
  SelectField,
  SolidSurface,
  StatusBadge,
  Text,
  TextField,
} from '@/components/ui';
import { describeError } from '@/core/api/errors';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';
import { PhotoEvidencePicker } from '@/features/files/components/PhotoEvidencePicker';
import type { PhotoAttachment } from '@/features/files/upload-manager';
import { createSiteRequest, submitSiteRequest } from '@/features/site-requests/api';
import { cairoToday, addCairoDays, newDraft, newDraftLine } from '@/features/site-requests/draft-factory';
import { newDraftIds } from '@/features/site-requests/draft-ids';
import { useSiteRequestDraftStore } from '@/features/site-requests/draft-store';
import { useInvalidateSiteRequests } from '@/features/site-requests/queries';
import {
  blockedPhotoCount,
  busyPhotoCount,
  linkAvailablePhotos,
} from '@/features/site-requests/photos';
import { submitDraft } from '@/features/site-requests/submit';
import { validateDraft, type DraftErrors } from '@/features/site-requests/validation';

const SELECTABLE_WORK_PACKAGE_STATUSES = new Set(['planned', 'active']);
const NO_ZONE = 'none';

export default function NewSiteRequestScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();
  const invalidateSiteRequests = useInvalidateSiteRequests();

  const ctx = useValidatedFieldContext();
  const projectId = ctx.activeProjectId;
  const project = ctx.selectedProject;
  const selectedZoneId = useFieldContextStore((s) => s.selectedZoneId);
  const selectedWorkPackageId = useFieldContextStore((s) => s.selectedWorkPackageId);

  const draft = useSiteRequestDraftStore((s) =>
    projectId ? s.draftsByProject[projectId] : undefined,
  );
  const startDraft = useSiteRequestDraftStore((s) => s.startDraft);
  const replaceDraft = useSiteRequestDraftStore((s) => s.replaceDraft);
  const saveDraft = useSiteRequestDraftStore((s) => s.saveDraft);
  const updateLine = useSiteRequestDraftStore((s) => s.updateLine);
  const addLine = useSiteRequestDraftStore((s) => s.addLine);
  const removeLine = useSiteRequestDraftStore((s) => s.removeLine);
  const clearDraft = useSiteRequestDraftStore((s) => s.clearDraft);

  const [errors, setErrors] = useState<DraftErrors | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [savedNotice, setSavedNotice] = useState(false);
  const [attachments, setAttachments] = useState<PhotoAttachment[]>([]);

  useEffect(() => {
    if (!projectId || draft) return;
    startDraft({
      ...newDraft(projectId, newDraftIds()),
      workPackageId: selectedWorkPackageId,
      zoneId: selectedZoneId,
    });
  }, [projectId, draft, startDraft, selectedWorkPackageId, selectedZoneId]);

  useEffect(() => {
    if (!savedNotice) return;
    const timer = setTimeout(() => setSavedNotice(false), 2500);
    return () => clearTimeout(timer);
  }, [savedNotice]);

  const canPickCostCode = ctx.canViewCostCodes;

  if (!projectId || !project) {
    return (
      <View className="flex-1" style={{ backgroundColor: colors.background }}>
        <AmbientBackground />
        <AppBar
          variant="compact"
          title={t('siteRequests.newRequest')}
          onBackPress={() => router.back()}
        />
        <View className="flex-1 justify-center px-5">
          <EmptyState
            icon="projects"
            title={t('context.noProjectSelected')}
            subtitle={t('siteRequests.noProject')}
          />
        </View>
      </View>
    );
  }

  const workPackageOptions = ctx.workPackages
    .filter((wp) => SELECTABLE_WORK_PACKAGE_STATUSES.has(wp.status.toLowerCase()))
    .map((wp) => ({
      value: wp.id,
      label: `${wp.code} · ${pickLocalizedName(wp.nameAr, wp.nameEn, language)}`,
    }));

  const zoneOptions = [
    { value: NO_ZONE, label: t('siteRequests.allZones') },
    ...ctx.zones
      .filter((zone) => zone.status.toLowerCase() !== 'archived')
      .map((zone) => ({
        value: zone.id,
        label: `${zone.code} · ${pickLocalizedName(zone.nameAr, zone.nameEn, language)}`,
      })),
  ];

  const unitOptions = (ctx.unitsQuery.data ?? [])
    .filter((unit) => unit.isActive)
    .map((unit) => ({
      value: unit.code,
      label: `${unit.code} · ${pickLocalizedName(unit.nameAr, unit.nameEn, language)}`,
    }));

  const costCodeOptions = (ctx.costCodesQuery.data ?? [])
    .filter((code) => code.isActive && code.isPostable)
    .map((code) => ({
      value: code.id,
      label: `${code.code} · ${pickLocalizedName(code.nameAr, code.nameEn, language)}`,
    }));

  const today = cairoToday();
  const presets = [
    { key: 'today', label: t('siteRequests.today'), date: today },
    { key: 'tomorrow', label: t('siteRequests.tomorrow'), date: addCairoDays(1) },
    { key: 'next-week', label: t('siteRequests.nextWeek'), date: addCairoDays(7) },
  ];

  const missingCostCode = draft
    ? draft.lines.some((line) => !line.costCodeId)
    : false;
  const costCodeBlocked = missingCostCode && !canPickCostCode;

  const handleHeaderDate = (date: string) => {
    if (!draft) return;
    saveDraft(projectId, { neededByDate: date });
    for (const line of draft.lines) {
      if (line.neededByDate < date) {
        updateLine(projectId, line.key, { neededByDate: date });
      }
    }
  };

  const handleDiscard = () => {
    clearDraft(projectId);
    replaceDraft({
      ...newDraft(projectId, newDraftIds()),
      workPackageId: selectedWorkPackageId,
      zoneId: selectedZoneId,
    });
    setErrors(null);
    setFormError(null);
    setAttachments([]);
  };

  const validate = (): boolean => {
    if (!draft) return false;
    const result = validateDraft(draft, cairoToday());
    setErrors(result);
    if (!result.isValid) {
      setFormError(t('siteRequests.fixErrors'));
      return false;
    }
    if (missingCostCode) {
      setFormError(
        `${t('siteRequests.costCodeBlockedTitle')}. ${t('siteRequests.costCodeBlockedBody')}`,
      );
      return false;
    }
    setFormError(null);
    return true;
  };

  const handleSend = async () => {
    if (!draft) return;
    if (!isOnline) {
      setFormError(t('siteRequests.offline'));
      return;
    }
    if (busyPhotoCount(attachments) > 0) {
      setFormError(t('siteRequests.photosBusy'));
      return;
    }
    if (blockedPhotoCount(attachments) > 0) {
      setFormError(t('siteRequests.photosBlocked'));
      return;
    }

    setSubmitting(true);
    setFormError(null);

    try {
      const outcome = await submitDraft(
        draft,
        project.contractCurrency,
        (next) => saveDraft(projectId, next),
        {
          create: createSiteRequest,
          submit: async (id, etag) => {
            const linked = await linkAvailablePhotos(id, attachments);
            if (linked.length > 0) {
              setAttachments((current) =>
                current.map((item) =>
                  linked.includes(item.localId)
                    ? { ...item, linked: true, status: 'linked' }
                    : item,
                ),
              );
            }
            return submitSiteRequest(id, etag);
          },
        },
      );

      if (outcome.status === 'submitted') {
        clearDraft(projectId);
        void invalidateSiteRequests(projectId);
        router.replace(`/(app)/requests/${outcome.request.id}`);
        return;
      }

      if (outcome.status === 'created-not-submitted') {
        setFormError(t(describeError(outcome.error).key as never));
        return;
      }

      if (outcome.status === 'failed') {
        setFormError(t(describeError(outcome.error).key as never));
        return;
      }

      setFormError(t('siteRequests.fixErrors'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <KeyboardAvoidingView
      behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      className="flex-1"
      style={{ backgroundColor: colors.background }}
    >
      <AmbientBackground />
      <AppBar
        variant="compact"
        title={t('siteRequests.newRequest')}
        subtitle={pickLocalizedName(project.nameAr, project.nameEn, language)}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
        {draft ? (
          <View className="flex-row items-center justify-between gap-2">
            <View className="flex-row items-center gap-1.5 flex-1">
              <Icon name="check" size={14} color={colors.success} strokeWidth={2.4} />
              <Text variant="caption" tone="muted">
                {t('siteRequests.savedOnDevice')}
              </Text>
            </View>
            <PressableScale onPress={handleDiscard} accessibilityRole="button">
              <Text variant="caption" tone="action">
                {t('siteRequests.discardDraft')}
              </Text>
            </PressableScale>
          </View>
        ) : null}

        {formError ? (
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
                {formError}
              </Text>
            </View>
          </SolidSurface>
        ) : null}

        {draft ? (
          <>
            <FormSection title={t('context.activeContext')}>
              <SelectField
                label={t('siteRequests.workPackage')}
                testID="site-request-work-package"
                value={draft.workPackageId ?? ''}
                options={workPackageOptions}
                placeholder={t('context.selectWorkPackage')}
                searchPlaceholder={t('context.searchWorkPackagesPlaceholder')}
                emptyLabel={t('context.noWorkPackagesTitle')}
                error={
                  errors?.workPackage ? t(errors.workPackage) : undefined
                }
                onSelect={(value) => saveDraft(projectId, { workPackageId: value })}
              />

              <SelectField
                label={t('siteRequests.zone')}
                testID="site-request-zone"
                value={draft.zoneId ?? NO_ZONE}
                options={zoneOptions}
                placeholder={t('context.selectZone')}
                searchPlaceholder={t('context.searchZonesPlaceholder')}
                emptyLabel={t('context.noZonesTitle')}
                onSelect={(value) =>
                  saveDraft(projectId, { zoneId: value === NO_ZONE ? null : value })
                }
              />

              <DatePicker
                label={t('siteRequests.neededByLabel')}
                testID="site-request-needed-by"
                value={draft.neededByDate}
                minDate={today}
                presets={presets}
                error={errors?.neededByDate ? t(errors.neededByDate) : undefined}
                onChangeDate={handleHeaderDate}
              />

              <View className="gap-1.5">
                <Text variant="footnote" tone="soft">
                  {t('siteRequests.priorityLabel')}
                </Text>
                <View className="flex-row gap-2.5">
                  {(['normal', 'urgent'] as const).map((level) => {
                    const active = draft.priority === level;
                    return (
                      <PressableScale
                        key={level}
                        onPress={() => saveDraft(projectId, { priority: level })}
                        accessibilityRole="button"
                        accessibilityState={{ selected: active }}
                        className={`flex-1 items-center rounded-control border py-3 ${
                          active ? 'border-action bg-action-tint' : 'border-line bg-surface'
                        }`}
                      >
                        <Text
                          variant="footnote"
                          tone={active ? 'action' : 'soft'}
                          style={{ fontWeight: active ? '600' : '500' }}
                        >
                          {level === 'urgent'
                            ? t('siteRequests.priorityUrgent')
                            : t('siteRequests.priorityNormal')}
                        </Text>
                      </PressableScale>
                    );
                  })}
                </View>
              </View>
            </FormSection>

            <FormSection
              title={t('siteRequests.items')}
              statusLabel={t('siteRequests.itemsCount', { count: draft.lines.length })}
            >
              {draft.lines.map((line, index) => {
                const lineErrors = errors?.lines[line.key];

                return (
                  <View
                    key={line.key}
                    style={{
                      gap: 12,
                      paddingBottom: index === draft.lines.length - 1 ? 0 : 12,
                      borderBottomWidth: index === draft.lines.length - 1 ? 0 : 1,
                      borderColor: colors.line,
                    }}
                  >
                    <View className="flex-row items-center justify-between gap-2">
                      <Text variant="overline" tone="muted">
                        {`${index + 1} / ${draft.lines.length}`}
                      </Text>
                      {draft.lines.length > 1 ? (
                        <PressableScale
                          onPress={() => removeLine(projectId, line.key)}
                          accessibilityRole="button"
                          accessibilityLabel={t('siteRequests.removeItem')}
                        >
                          <Icon name="trash" size={16} color={colors.foregroundMuted} />
                        </PressableScale>
                      ) : null}
                    </View>

                    <TextField
                      label={t('siteRequests.itemLabel')}
                      testID={`site-request-item-${index}`}
                      value={line.itemDescription}
                      onChangeText={(value) =>
                        updateLine(projectId, line.key, { itemDescription: value })
                      }
                      placeholder={t('siteRequests.itemPlaceholder')}
                      error={lineErrors?.item ? t(lineErrors.item) : undefined}
                    />

                    <View className="flex-row gap-3">
                      <View className="flex-1">
                        <TextField
                          label={t('siteRequests.quantityLabel')}
                          testID={`site-request-quantity-${index}`}
                          value={line.quantity}
                          onChangeText={(value) =>
                            updateLine(projectId, line.key, { quantity: value })
                          }
                          placeholder={t('siteRequests.quantityPlaceholder')}
                          keyboardType="decimal-pad"
                          error={lineErrors?.quantity ? t(lineErrors.quantity) : undefined}
                        />
                      </View>
                      <View className="flex-1">
                        <SelectField
                          label={t('siteRequests.unitLabel')}
                          testID={`site-request-unit-${index}`}
                          value={line.unitCode ?? ''}
                          options={unitOptions}
                          placeholder={t('siteRequests.unitLabel')}
                          searchPlaceholder={t('context.searchUnitsPlaceholder')}
                          error={lineErrors?.unit ? t(lineErrors.unit) : undefined}
                          onSelect={(value) =>
                            updateLine(projectId, line.key, { unitCode: value })
                          }
                        />
                      </View>
                    </View>

                    <DatePicker
                      label={t('siteRequests.neededByLabel')}
                      value={line.neededByDate}
                      minDate={draft.neededByDate}
                      presets={presets}
                      error={lineErrors?.neededBy ? t(lineErrors.neededBy) : undefined}
                      onChangeDate={(value) =>
                        updateLine(projectId, line.key, { neededByDate: value })
                      }
                    />

                    {canPickCostCode ? (
                      <SelectField
                        label={t('siteRequests.costCodeLabel')}
                        value={line.costCodeId ?? ''}
                        options={costCodeOptions}
                        placeholder={t('siteRequests.costCodePlaceholder')}
                        searchPlaceholder={t('context.searchCostCodesPlaceholder')}
                        error={lineErrors?.costCode ? t(lineErrors.costCode) : undefined}
                        onSelect={(value) =>
                          updateLine(projectId, line.key, { costCodeId: value })
                        }
                      />
                    ) : null}
                  </View>
                );
              })}

              <Button
                label={t('siteRequests.addItem')}
                variant="secondary"
                size="compact"
                testID="site-request-add-item"
                onPress={() =>
                  addLine(
                    projectId,
                    newDraftLine(`line-${draft.lines.length + 1}-${Date.now()}`, draft.neededByDate),
                  )
                }
              />
            </FormSection>

            <FormSection title={t('siteRequests.notesLabel')}>
              <TextField
                label={t('siteRequests.notesLabel')}
                value={draft.notes}
                onChangeText={(value) => saveDraft(projectId, { notes: value })}
                placeholder={t('siteRequests.notesPlaceholder')}
                multiline
                numberOfLines={4}
                error={errors?.notes ? t(errors.notes) : undefined}
              />
            </FormSection>

            <PhotoEvidencePicker
              projectId={projectId}
              attachments={attachments}
              onChange={(updater) => setAttachments(updater)}
            />

            {costCodeBlocked ? (
              <SolidSurface
                style={{
                  padding: 14,
                  borderColor: colors.warning,
                  backgroundColor: colors.warningTint,
                }}
              >
                <View className="flex-row items-start gap-2.5">
                  <Icon name="alertCircle" size={18} color={colors.warning} />
                  <View className="flex-1 gap-1">
                    <Text variant="footnote" tone="warning" style={{ fontWeight: '600' }}>
                      {t('siteRequests.costCodeBlockedTitle')}
                    </Text>
                    <Text variant="caption" tone="soft">
                      {t('siteRequests.costCodeBlockedBody')}
                    </Text>
                  </View>
                </View>
              </SolidSurface>
            ) : null}

            <View className="flex-row gap-3">
              <View className="flex-1">
                <Button
                  label={savedNotice ? t('siteRequests.draftSaved') : t('siteRequests.saveDraft')}
                  variant="secondary"
                  testID="site-request-save-draft"
                  onPress={() => {
                    saveDraft(projectId, {});
                    setSavedNotice(true);
                  }}
                />
              </View>
              <View className="flex-1">
                <Button
                  label={submitting ? t('siteRequests.sending') : t('siteRequests.send')}
                  variant="primary"
                  loading={submitting}
                  disabled={costCodeBlocked}
                  testID="site-request-send"
                  onPress={() => {
                    if (validate()) {
                      setConfirmOpen(true);
                    }
                  }}
                />
              </View>
            </View>

            <View className="flex-row items-center gap-2">
              <StatusBadge
                status={isOnline ? 'onTrack' : 'atRisk'}
                label={isOnline ? t('sync.synced') : t('sync.offline')}
                size="compact"
              />
              <Text variant="caption" tone="muted" className="flex-1">
                {isOnline ? t('siteRequests.savedOnDevice') : t('siteRequests.offline')}
              </Text>
            </View>
          </>
        ) : null}
      </ScrollView>

      <Dialog
        visible={confirmOpen}
        onClose={() => setConfirmOpen(false)}
        title={t('siteRequests.reviewTitle')}
        description={
          draft
            ? t('siteRequests.reviewBody', {
                count: draft.lines.length,
                date: draft.neededByDate,
              })
            : ''
        }
        confirmLabel={t('siteRequests.send')}
        cancelLabel={t('action.cancel')}
        loading={submitting}
        confirmTestID="site-request-confirm-send"
        onConfirm={() => {
          void handleSend();
        }}
      />
    </KeyboardAvoidingView>
  );
}
