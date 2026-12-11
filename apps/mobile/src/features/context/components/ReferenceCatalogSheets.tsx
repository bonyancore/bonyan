import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import {
  BottomSheet,
  EmptyState,
  ErrorState,
  LoadingState,
  SearchField,
  StatusBadge,
  Text,
} from '@/components/ui';
import type { CostCodeSummary, UnitSummary } from '@/core/api/contracts';
import { usePreferences } from '@/core/preferences/store';
import { colors, radius } from '@/design/tokens';
import { filterCostCodes, pickLocalizedName } from '@/features/context/model';

export interface UnitsSheetProps {
  visible: boolean;
  onClose: () => void;
  units: readonly UnitSummary[];
  permitted: boolean;
  isLoading?: boolean;
  error?: string | null;
  onRetry?: () => void;
}

export function UnitsSheet({
  visible,
  onClose,
  units,
  permitted,
  isLoading = false,
  error = null,
  onRetry,
}: UnitsSheetProps) {
  const { t } = useTranslation();
  const language = usePreferences((s) => s.language);

  return (
    <BottomSheet visible={visible} onClose={onClose} title={t('project.units')}>
      <View className="gap-3 pb-4">
        {!permitted ? (
          <EmptyState
            icon="alertCircle"
            title={t('project.units')}
            subtitle={t('project.permissionRestricted')}
          />
        ) : isLoading ? (
          <LoadingState count={3} />
        ) : error ? (
          <ErrorState title={error} retryLabel={t('action.retry')} onRetry={onRetry} />
        ) : units.length === 0 ? (
          <EmptyState icon="cube" title={t('project.units')} />
        ) : (
          <ScrollView style={{ maxHeight: 360 }} showsVerticalScrollIndicator={false}>
            <View className="gap-2 pb-2">
              {units.map((unit) => {
                const symbol = pickLocalizedName(unit.symbolAr, unit.symbolEn, language);
                return (
                  <View
                    key={unit.id}
                    style={{
                      padding: 12,
                      borderRadius: radius.control,
                      borderWidth: 1,
                      borderColor: colors.line,
                      backgroundColor: colors.surface,
                      flexDirection: 'row',
                      alignItems: 'center',
                      justifyContent: 'space-between',
                      gap: 8,
                    }}
                  >
                    <View className="flex-1 gap-0.5">
                      <Text variant="bodyStrong">
                        {pickLocalizedName(unit.nameAr, unit.nameEn, language)}
                      </Text>
                      <Text variant="caption" tone="muted">
                        {`${unit.code}${symbol ? ` (${symbol})` : ''} · ${unit.dimension}`}
                      </Text>
                    </View>
                    <StatusBadge
                      status="info"
                      label={unit.code}
                      size="compact"
                    />
                  </View>
                );
              })}
            </View>
          </ScrollView>
        )}
      </View>
    </BottomSheet>
  );
}

export interface CostCodesSheetProps {
  visible: boolean;
  onClose: () => void;
  costCodes: readonly CostCodeSummary[];
  permitted: boolean;
  isLoading?: boolean;
  error?: string | null;
  onRetry?: () => void;
}

export function CostCodesSheet({
  visible,
  onClose,
  costCodes,
  permitted,
  isLoading = false,
  error = null,
  onRetry,
}: CostCodesSheetProps) {
  const { t } = useTranslation();
  const language = usePreferences((s) => s.language);
  const [query, setQuery] = useState('');

  const filtered = filterCostCodes(costCodes, query);

  return (
    <BottomSheet
      visible={visible}
      onClose={() => {
        setQuery('');
        onClose();
      }}
      title={t('project.costCodes')}
    >
      <View className="gap-3 pb-4">
        {!permitted ? (
          <EmptyState
            icon="alertCircle"
            title={t('project.costCodes')}
            subtitle={t('project.permissionRestricted')}
          />
        ) : (
          <>
            <SearchField
              value={query}
              onChangeText={setQuery}
              placeholder={t('context.searchCostCodesPlaceholder')}
              filters={[]}
            />

            {isLoading ? (
              <LoadingState count={3} />
            ) : error ? (
              <ErrorState title={error} retryLabel={t('action.retry')} onRetry={onRetry} />
            ) : filtered.length === 0 ? (
              <EmptyState icon="fileText" title={t('project.costCodes')} />
            ) : (
              <ScrollView style={{ maxHeight: 340 }} showsVerticalScrollIndicator={false}>
                <View className="gap-1.5 pb-2">
                  {filtered.map((code) => {
                    const indent = Math.max(0, code.level - 1) * 12;
                    return (
                      <View
                        key={code.id}
                        style={{
                          paddingStart: 12 + indent,
                          paddingEnd: 12,
                          paddingVertical: 10,
                          borderRadius: radius.control,
                          borderWidth: 1,
                          borderColor: colors.line,
                          backgroundColor: colors.surface,
                          gap: 4,
                        }}
                      >
                        <View className="flex-row items-center justify-between gap-2">
                          <Text variant="overline" tone="muted">
                            {code.code}
                          </Text>
                          <StatusBadge
                            status={code.isPostable ? 'onTrack' : 'neutral'}
                            label={code.isPostable ? t('project.postable') : t('project.groupCode')}
                            size="compact"
                          />
                        </View>
                        <Text variant="bodyStrong" numberOfLines={2}>
                          {pickLocalizedName(code.nameAr, code.nameEn, language)}
                        </Text>
                        {code.category || code.defaultUnitCode ? (
                          <Text variant="caption" tone="muted">
                            {[code.category, code.defaultUnitCode].filter(Boolean).join(' · ')}
                          </Text>
                        ) : null}
                      </View>
                    );
                  })}
                </View>
              </ScrollView>
            )}
          </>
        )}
      </View>
    </BottomSheet>
  );
}
