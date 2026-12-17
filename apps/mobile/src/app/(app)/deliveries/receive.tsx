import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { KeyboardAvoidingView, Platform, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  DatePicker,
  EmptyState,
  FormSection,
  Icon,
  PressableScale,
  SectionContainer,
  SelectField,
  SolidSurface,
  Text,
  TextField,
} from '@/components/ui';
import { useAuthStore } from '@/core/auth/session-store';
import { generateClientUuid } from '@/core/offline/outbox';
import { usePreferences } from '@/core/preferences/store';
import { colors } from '@/design/tokens';
import { pickLocalizedName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useFieldContextStore } from '@/features/context/store';
import type { CreateGoodsReceiptLine } from '@/features/deliveries/api';
import { useCreateGoodsReceiptMutation } from '@/features/deliveries/queries';
import { PhotoEvidencePicker } from '@/features/files/components/PhotoEvidencePicker';
import type { PhotoAttachment } from '@/features/files/upload-manager';
import {
  getActivePoVersion,
  type PurchaseOrderLineDetails,
} from '@/features/purchase-orders/api';
import {
  usePurchaseOrderDetailQuery,
  usePurchaseOrdersQuery,
} from '@/features/purchase-orders/queries';

type LineDraft = {
  deliveredQty: string;
  rejectedQty: string;
  condition: 'good' | 'damaged' | 'short';
};

export default function ReceiveDeliveryScreen() {
  const { purchaseOrderId } = useLocalSearchParams<{ purchaseOrderId?: string }>();
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);

  const user = useAuthStore((s) => s.user);
  const ctx = useValidatedFieldContext();
  const activeProjectId = ctx.activeProjectId;
  const selectedZoneId = useFieldContextStore((s) => s.selectedZoneId);

  const todayIso = new Date().toISOString().slice(0, 10);
  const [selectedPoId, setSelectedPoId] = useState(
    typeof purchaseOrderId === 'string' ? purchaseOrderId : '',
  );
  const [receiptDate, setReceiptDate] = useState(todayIso);
  const [deliveryNoteNo, setDeliveryNoteNo] = useState('');
  const [vehicleRef, setVehicleRef] = useState('');
  const [comment, setComment] = useState('');
  const [lineDrafts, setLineDrafts] = useState<Record<string, LineDraft>>({});
  const [photos, setPhotos] = useState<PhotoAttachment[]>([]);
  const [formError, setFormError] = useState<string | null>(null);

  const posQuery = usePurchaseOrdersQuery(activeProjectId, Boolean(activeProjectId));
  const poDetailQuery = usePurchaseOrderDetailQuery(
    selectedPoId || undefined,
    Boolean(selectedPoId),
  );
  const createMutation = useCreateGoodsReceiptMutation();

  const poOptions = (posQuery.data?.items ?? []).map((po) => ({
    value: po.id,
    label: `${po.poNumber} · ${po.status}`,
  }));

  const activeVer = getActivePoVersion(poDetailQuery.data);
  const poLines = activeVer?.lines ?? [];

  const getLineDraft = (line: PurchaseOrderLineDetails): LineDraft =>
    lineDrafts[line.id] ?? {
      deliveredQty: String(line.quantity),
      rejectedQty: '0',
      condition: 'good',
    };

  const updateLine = (line: PurchaseOrderLineDetails, patch: Partial<LineDraft>) => {
    setLineDrafts((prev) => ({
      ...prev,
      [line.id]: {
        ...(prev[line.id] ?? {
          deliveredQty: String(line.quantity),
          rejectedQty: '0',
          condition: 'good',
        }),
        ...patch,
      },
    }));
  };

  const handleSubmit = async () => {
    if (!activeProjectId || !user?.id) return;
    if (!selectedPoId) {
      setFormError(t('deliveries.validationSelectPo'));
      return;
    }

    const builtLines: CreateGoodsReceiptLine[] = [];
    for (const line of poLines) {
      const draft = getLineDraft(line);
      const delivered = Number(draft?.deliveredQty ?? 0);
      const rejected = Math.max(0, Number(draft?.rejectedQty ?? 0));
      if (Number.isFinite(delivered) && delivered > 0) {
        const accepted = Math.max(0, delivered - rejected);
        builtLines.push({
          purchaseOrderLineId: line.id,
          purchaseOrderLineNo: line.lineNo,
          deliveredQty: delivered,
          acceptedQty: accepted,
          rejectedQty: rejected,
          unitCode: line.unitCode,
          condition: draft?.condition ?? 'good',
          rejectionReason:
            rejected > 0 ? comment.trim() || draft?.condition || 'discrepancy' : null,
        });
      }
    }

    if (builtLines.length === 0) {
      setFormError(t('deliveries.validationLines'));
      return;
    }

    setFormError(null);
    try {
      await createMutation.mutateAsync({
        photos,
        title: `${poDetailQuery.data?.poNumber ?? selectedPoId.slice(0, 8)} · ${receiptDate}`,
        input: {
          projectId: activeProjectId,
          purchaseOrderId: selectedPoId,
          clientRef: generateClientUuid(),
          receiptDate,
          receivedBy: user.id,
          siteZoneId: selectedZoneId ?? null,
          deviceCapturedAt: new Date().toISOString(),
          deliveryNoteNo: deliveryNoteNo.trim() || null,
          vehicleRef: vehicleRef.trim() || null,
          comment: comment.trim() || null,
          lines: builtLines,
        },
      });
      router.back();
    } catch (err) {
      setFormError(err instanceof Error ? err.message : t('auth.networkError'));
    }
  };

  const projectName = ctx.selectedProject
    ? pickLocalizedName(ctx.selectedProject.nameAr, ctx.selectedProject.nameEn, language)
    : undefined;

  return (
    <KeyboardAvoidingView
      behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      className="flex-1"
      style={{ backgroundColor: colors.background }}
    >
      <AppBar
        variant="compact"
        title={t('deliveries.receiveTitle')}
        subtitle={projectName ?? t('context.noProjectSelected')}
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

            <FormSection title={t('deliveries.receiveTitle')}>
              <SelectField
                label={t('deliveries.selectPo')}
                value={selectedPoId}
                options={poOptions}
                onSelect={setSelectedPoId}
              />

              <DatePicker
                label={t('deliveries.receiptDate')}
                value={receiptDate}
                onChangeDate={setReceiptDate}
                presets={[{ key: 'today', label: todayIso, dateStr: todayIso }]}
              />

              <View className="flex-row gap-3">
                <View className="flex-1">
                  <TextField
                    label={t('deliveries.deliveryNoteNo')}
                    value={deliveryNoteNo}
                    onChangeText={setDeliveryNoteNo}
                    placeholder={t('deliveries.deliveryNotePlaceholder')}
                  />
                </View>
                <View className="flex-1">
                  <TextField
                    label={t('deliveries.vehicleRef')}
                    value={vehicleRef}
                    onChangeText={setVehicleRef}
                    placeholder={t('deliveries.vehicleRefPlaceholder')}
                  />
                </View>
              </View>

              <TextField
                label={t('deliveries.comment')}
                value={comment}
                onChangeText={setComment}
                placeholder={t('deliveries.commentPlaceholder')}
                multiline
              />
            </FormSection>

            {poLines.length > 0 ? (
              <SectionContainer title={t('deliveries.linesSection')} solidBody>
                {poLines.map((line, idx) => {
                  const draft = getLineDraft(line);
                  return (
                    <View key={line.id}>
                      {idx > 0 ? <View className="h-px bg-line ms-4" /> : null}
                      <View className="gap-3 p-4">
                        <View className="flex-row items-center justify-between">
                          <Text variant="bodyStrong" className="flex-1 pe-2">
                            {line.description}
                          </Text>
                          <Text variant="caption" tone="muted">
                            {t('deliveries.orderedQty', {
                              qty: line.quantity,
                              unit: line.unitCode,
                            })}
                          </Text>
                        </View>

                        <View className="flex-row gap-3">
                          <View className="flex-1">
                            <TextField
                              label={`${t('deliveries.deliveredQty')} (${line.unitCode})`}
                              value={draft.deliveredQty}
                              onChangeText={(v) => updateLine(line, { deliveredQty: v })}
                              keyboardType="decimal-pad"
                            />
                          </View>
                          <View className="flex-1">
                            <TextField
                              label={`${t('deliveries.rejectedQty')} (${line.unitCode})`}
                              value={draft.rejectedQty}
                              onChangeText={(v) => updateLine(line, { rejectedQty: v })}
                              keyboardType="decimal-pad"
                            />
                          </View>
                        </View>

                        <View className="flex-row gap-2">
                          {(['good', 'damaged', 'short'] as const).map((cond) => {
                            const active = draft.condition === cond;
                            return (
                              <PressableScale
                                key={cond}
                                onPress={() => updateLine(line, { condition: cond })}
                                className={`flex-1 items-center rounded-control border py-2 ${
                                  active
                                    ? 'border-action bg-action-tint'
                                    : 'border-line bg-surface'
                                }`}
                              >
                                <Text
                                  variant="caption"
                                  tone={active ? 'action' : 'soft'}
                                  style={{ fontWeight: active ? '600' : '500' }}
                                >
                                  {cond === 'good'
                                    ? t('deliveries.conditionGood')
                                    : cond === 'damaged'
                                      ? t('deliveries.conditionDamaged')
                                      : t('deliveries.conditionShort')}
                                </Text>
                              </PressableScale>
                            );
                          })}
                        </View>
                      </View>
                    </View>
                  );
                })}
              </SectionContainer>
            ) : null}

            <PhotoEvidencePicker
              projectId={activeProjectId}
              entityType="goods_receipt"
              attachments={photos}
              onChange={setPhotos}
            />
          </ScrollView>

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
                  ? t('deliveries.submitting')
                  : t('deliveries.submitReceipt')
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
