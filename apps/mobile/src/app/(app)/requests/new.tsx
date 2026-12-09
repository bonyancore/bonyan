import { useRouter } from 'expo-router';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { KeyboardAvoidingView, Platform, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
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
  Text,
  TextField,
} from '@/components/ui';
import { usePreferences } from '@/core/preferences/store';
import { colors, layout } from '@/design/tokens';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';
import { PhotoEvidencePicker } from '@/features/files/components/PhotoEvidencePicker';
import type { PhotoAttachment } from '@/features/files/upload-manager';
import { defaultNeededByDate, usePrDraftStore } from '@/features/procurement/draft-store';
import { useCreateAndSubmitPurchaseRequestMutation } from '@/features/procurement/queries';

export default function NewPurchaseRequestScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);

  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;
  const selectedZoneId = useFieldContextStore((s) => s.selectedZoneId);
  const selectedWorkPackageId = useFieldContextStore((s) => s.selectedWorkPackageId);

  const draftsByProject = usePrDraftStore((s) => s.draftsByProject);
  const saveDraft = usePrDraftStore((s) => s.saveDraft);
  const clearDraft = usePrDraftStore((s) => s.clearDraft);
  const savedDraft = activeProjectId ? draftsByProject[activeProjectId] : undefined;

  const [itemDescription, setItemDescription] = useState(savedDraft?.itemDescription ?? '');
  const [quantity, setQuantity] = useState(savedDraft?.quantity ?? '');
  const [unitCode, setUnitCode] = useState(savedDraft?.unitCode ?? '');
  const [workPackageId, setWorkPackageId] = useState(
    savedDraft?.workPackageId ?? selectedWorkPackageId ?? '',
  );
  const [costCodeId, setCostCodeId] = useState(savedDraft?.costCodeId ?? '');
  const [neededByDate, setNeededByDate] = useState(
    savedDraft?.neededByDate ?? defaultNeededByDate(),
  );
  const [priority, setPriority] = useState<'normal' | 'urgent'>(
    savedDraft?.priority ?? 'normal',
  );
  const [notes, setNotes] = useState(savedDraft?.notes ?? '');
  const [attachments, setAttachments] = useState<PhotoAttachment[]>([]);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const submitMutation = useCreateAndSubmitPurchaseRequestMutation();

  // Persist local draft as user edits
  useEffect(() => {
    if (!activeProjectId) return;
    if (!itemDescription && !quantity && !notes) return;
    saveDraft(activeProjectId, {
      zoneId: selectedZoneId,
      workPackageId: workPackageId || null,
      costCodeId: costCodeId || null,
      itemDescription,
      quantity,
      unitCode: unitCode || null,
      neededByDate,
      priority,
      notes,
    });
  }, [
    activeProjectId,
    selectedZoneId,
    workPackageId,
    costCodeId,
    itemDescription,
    quantity,
    unitCode,
    neededByDate,
    priority,
    notes,
    saveDraft,
  ]);

  if (!activeProjectId || !ctx.selectedProject) {
    return (
      <View className="flex-1" style={{ backgroundColor: colors.background }}>
        <AppBar
          variant="compact"
          title={t('procurement.newRequest')}
          onBackPress={() => router.back()}
        />
        <View className="flex-1 justify-center px-5">
          <EmptyState
            icon="projects"
            title={t('context.noProjectSelected')}
            subtitle={t('context.selectProjectPrompt')}
          />
        </View>
      </View>
    );
  }

  const workPackageOptions = ctx.workPackages
    .filter((wp) => wp.status.toLowerCase() !== 'archived')
    .map((wp) => ({
      value: wp.id,
      label: `${wp.code} · ${pickLocalizedName(wp.nameAr, wp.nameEn, language)}`,
    }));

  const costCodeOptions = (ctx.costCodesQuery.data ?? [])
    .filter((c) => c.isActive && c.isPostable)
    .map((c) => ({
      value: c.id,
      label: `${c.code} · ${pickLocalizedName(c.nameAr, c.nameEn, language)}`,
    }));

  const unitOptions = (ctx.unitsQuery.data ?? [])
    .filter((u) => u.isActive)
    .map((u) => ({
      value: u.code,
      label: `${u.code} · ${pickLocalizedName(u.nameAr, u.nameEn, language)}`,
    }));

  const validateForm = (): boolean => {
    const qty = Number(quantity);
    if (!itemDescription.trim()) {
      setFormError(t('procurement.validationItem'));
      return false;
    }
    if (!Number.isFinite(qty) || qty <= 0) {
      setFormError(t('procurement.validationQuantity'));
      return false;
    }
    if (!workPackageId) {
      setFormError(t('procurement.validationWorkPackage'));
      return false;
    }
    if (!costCodeId) {
      setFormError(t('procurement.validationCostCode'));
      return false;
    }
    if (!unitCode) {
      setFormError(t('procurement.validationUnit'));
      return false;
    }
    if (!neededByDate) {
      setFormError(t('procurement.validationDate'));
      return false;
    }
    setFormError(null);
    return true;
  };

  const handleConfirmSubmit = async () => {
    if (!activeProjectId || !ctx.selectedProject) return;
    try {
      const result = await submitMutation.mutateAsync({
        existingPrId: savedDraft?.createdPrId ?? null,
        attachments,
        request: {
          projectId: activeProjectId,
          currency: ctx.selectedProject.contractCurrency,
          priority,
          notes: notes.trim() ? notes.trim() : null,
          lines: [
            {
              workPackageId,
              costCodeId,
              materialId: null,
              itemDescription: itemDescription.trim(),
              quantity: Number(quantity),
              unitCode,
              neededByDate,
              estimatedUnitPrice: 0,
              zoneId: selectedZoneId ?? null,
            },
          ],
        },
      });
      router.replace(`/(app)/requests/${result.id}`);
    } catch (err) {
      setFormError(err instanceof Error ? err.message : t('auth.networkError'));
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
        title={t('procurement.newRequest')}
        subtitle={pickLocalizedName(
          ctx.selectedProject.nameAr,
          ctx.selectedProject.nameEn,
          language,
        )}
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
        {savedDraft?.itemDescription ? (
          <SolidSurface style={{ padding: 12 }}>
            <View className="flex-row items-center justify-between gap-2">
              <Text variant="caption" tone="soft">
                {t('procurement.draftRestored')}
              </Text>
              <Button
                label={t('procurement.discardDraft')}
                variant="secondary"
                size="compact"
                onPress={() => {
                  clearDraft(activeProjectId);
                  setItemDescription('');
                  setQuantity('');
                  setNotes('');
                }}
              />
            </View>
          </SolidSurface>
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

        <FormSection title={t('procurement.newRequest')}>
          <TextField
            label={t('procurement.itemLabel')}
            value={itemDescription}
            onChangeText={setItemDescription}
            placeholder={t('procurement.itemPlaceholder')}
          />

          <View className="flex-row gap-3">
            <View className="flex-1">
              <TextField
                label={t('procurement.quantityLabel')}
                value={quantity}
                onChangeText={setQuantity}
                placeholder={t('procurement.quantityPlaceholder')}
                keyboardType="decimal-pad"
              />
            </View>
            <View className="flex-1">
              <SelectField
                label={t('procurement.unitLabel')}
                value={unitCode}
                options={unitOptions}
                onSelect={setUnitCode}
              />
            </View>
          </View>

          <SelectField
            label={t('context.workPackage')}
            value={workPackageId}
            options={workPackageOptions}
            onSelect={setWorkPackageId}
          />

          <SelectField
            label={t('procurement.costCodeLabel')}
            value={costCodeId}
            options={costCodeOptions}
            onSelect={setCostCodeId}
          />

          <DatePicker
            label={t('procurement.neededByLabel')}
            value={neededByDate}
            onChangeDate={setNeededByDate}
            presets={[
              {
                key: 'tomorrow',
                label: t('procurement.priorityNormal'),
                dateStr: defaultNeededByDate(),
              },
            ]}
          />

          <View className="gap-1.5">
            <Text variant="footnote" tone="soft">
              {t('procurement.priorityLabel')}
            </Text>
            <View className="flex-row gap-2.5">
              {(['normal', 'urgent'] as const).map((level) => {
                const active = priority === level;
                return (
                  <PressableScale
                    key={level}
                    onPress={() => setPriority(level)}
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
                        ? t('procurement.priorityUrgent')
                        : t('procurement.priorityNormal')}
                    </Text>
                  </PressableScale>
                );
              })}
            </View>
          </View>

          <TextField
            label={t('procurement.notesLabel')}
            value={notes}
            onChangeText={setNotes}
            placeholder={t('procurement.notesPlaceholder')}
          />
        </FormSection>

        <PhotoEvidencePicker
          projectId={activeProjectId}
          attachments={attachments}
          onChange={setAttachments}
        />

        <Button
          label={
            submitMutation.isPending
              ? t('procurement.submitting')
              : t('procurement.reviewAndSubmit')
          }
          variant="primary"
          loading={submitMutation.isPending}
          onPress={() => {
            if (validateForm()) {
              setConfirmOpen(true);
            }
          }}
        />
      </ScrollView>

      <Dialog
        visible={confirmOpen}
        onClose={() => setConfirmOpen(false)}
        title={t('procurement.confirmTitle')}
        description={`${itemDescription.trim()} · ${quantity} ${unitCode}`}
        confirmLabel={t('procurement.submitNow')}
        cancelLabel={t('action.cancel')}
        loading={submitMutation.isPending}
        onConfirm={() => {
          void handleConfirmSubmit();
        }}
      />
    </KeyboardAvoidingView>
  );
}
