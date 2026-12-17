import { useLocalSearchParams, useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { RefreshControl, ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  ElevatedCard,
  ErrorState,
  Icon,
  ListRow,
  LoadingState,
  SectionContainer,
  StatusBadge,
  Text,
} from '@/components/ui';
import { colors, layout } from '@/design/tokens';
import { getStatusBadgeSpec } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';
import { useGoodsReceiptsQuery } from '@/features/deliveries/queries';
import { canAnyPermission } from '@/features/navigation/shell-store';
import { getActivePoVersion } from '@/features/purchase-orders/api';
import { usePurchaseOrderDetailQuery } from '@/features/purchase-orders/queries';

export default function PurchaseOrderDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const poId = typeof id === 'string' ? id : undefined;

  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();

  const ctx = useValidatedFieldContext();
  const canCreateGrn = canAnyPermission(ctx.effectivePermissions, [
    'procurement.grn.create',
    'procurement.goods_receipt.create',
  ]);

  const query = usePurchaseOrderDetailQuery(poId);
  const po = query.data;
  const activeVer = getActivePoVersion(po);
  const receiptsQuery = useGoodsReceiptsQuery(
    po?.projectId ?? ctx.activeProjectId,
    poId,
    Boolean(poId && (po?.projectId || ctx.activeProjectId)),
  );
  const receipts = receiptsQuery.data?.items ?? [];

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={po?.poNumber ?? t('purchaseOrders.detailTitle')}
        subtitle={
          po
            ? t('purchaseOrders.versionLabel', { version: po.currentVersionNo })
            : undefined
        }
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={query.isRefetching || receiptsQuery.isRefetching}
            onRefresh={() => {
              void query.refetch();
              void receiptsQuery.refetch();
            }}
            tintColor={colors.action}
          />
        }
      >
        {query.isLoading ? (
          <LoadingState count={3} />
        ) : query.isError || !po ? (
          <ErrorState
            title={t('purchaseOrders.loadError')}
            subtitle={query.error?.message}
            retryLabel={t('action.retry')}
            onRetry={() => {
              void query.refetch();
            }}
          />
        ) : (
          <>
            <ElevatedCard style={{ padding: 16 }}>
              <View className="gap-3">
                <View className="flex-row items-center justify-between">
                  <Text variant="overline" tone="muted">
                    {po.poNumber}
                  </Text>
                  <StatusBadge
                    status={getStatusBadgeSpec(po.status).badge}
                    label={t(getStatusBadgeSpec(po.status).labelKey)}
                    size="compact"
                  />
                </View>

                {activeVer ? (
                  <>
                    <Text variant="kpi">
                      {`${activeVer.totalAmount.toLocaleString('en-US')} ${activeVer.currency}`}
                    </Text>
                    <Text variant="caption" tone="muted">
                      {`${t('purchaseOrders.orderDate')}: ${activeVer.orderDate}`}
                    </Text>
                  </>
                ) : null}

                {canCreateGrn ? (
                  <View className="pt-1">
                    <Button
                      label={t('purchaseOrders.receiveDelivery')}
                      variant="primary"
                      onPress={() =>
                        router.push(
                          `/(app)/deliveries/receive?purchaseOrderId=${po.id}` as never,
                        )
                      }
                    />
                  </View>
                ) : null}
              </View>
            </ElevatedCard>

            <SectionContainer
              title={t('purchaseOrders.linesTitle', {
                count: activeVer?.lines.length ?? 0,
              })}
              solidBody
            >
              {(activeVer?.lines ?? []).map((line, idx) => (
                <View key={line.id}>
                  {idx > 0 ? <View className="h-px bg-line ms-4" /> : null}
                  <View className="gap-1.5 p-4">
                    <View className="flex-row items-center justify-between">
                      <Text variant="bodyStrong" className="flex-1 pe-2">
                        {line.description}
                      </Text>
                      <Text variant="figure" tone="action">
                        {`${line.quantity} ${line.unitCode}`}
                      </Text>
                    </View>
                    <View className="flex-row items-center justify-between">
                      <Text variant="caption" tone="muted">
                        {line.neededByDate}
                      </Text>
                      <Text variant="caption" tone="soft">
                        {`${line.lineAmount.toLocaleString('en-US')} ${activeVer?.currency ?? ''}`}
                      </Text>
                    </View>
                  </View>
                </View>
              ))}
            </SectionContainer>

            <SectionContainer title={t('purchaseOrders.receiptsTitle')} solidBody>
              {receipts.length === 0 ? (
                <View className="p-4">
                  <Text variant="caption" tone="muted">
                    {t('purchaseOrders.noReceipts')}
                  </Text>
                </View>
              ) : (
                receipts.map((grn, idx) => {
                  const grnSpec = getStatusBadgeSpec(grn.status);
                  return (
                    <View key={grn.id}>
                      {idx > 0 ? <View className="h-px bg-line ms-14" /> : null}
                      <ListRow
                        leading={
                          <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                            <Icon name="truck" size={18} color={colors.success} />
                          </View>
                        }
                        title={grn.grnNumber ?? grn.id.slice(0, 8)}
                        subtitle={`${grn.receiptDate}${grn.deliveryNoteNo ? ` · ${grn.deliveryNoteNo}` : ''}`}
                        trailing={
                          <StatusBadge
                            status={grnSpec.badge}
                            label={t(grnSpec.labelKey)}
                            size="compact"
                          />
                        }
                      />
                    </View>
                  );
                })
              )}
            </SectionContainer>
          </>
        )}
      </ScrollView>
    </View>
  );
}
