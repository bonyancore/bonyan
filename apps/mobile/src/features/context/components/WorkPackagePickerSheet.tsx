import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';

import {
  BottomSheet,
  Button,
  EmptyState,
  ErrorState,
  Icon,
  LoadingState,
  PressableScale,
  SearchField,
  StatusBadge,
  Text,
} from '@/components/ui';
import type { WorkPackageSummary, ZoneSummary } from '@/core/api/contracts';
import { usePreferences } from '@/core/preferences/store';
import { colors, radius } from '@/design/tokens';
import {
  filterWorkPackages,
  getStatusBadgeSpec,
  pickLocalizedName,
} from '@/features/context/model';

export interface WorkPackagePickerSheetProps {
  visible: boolean;
  onClose: () => void;
  workPackages: readonly WorkPackageSummary[];
  zones: readonly ZoneSummary[];
  selectedZoneId: string | null;
  selectedWorkPackageId: string | null;
  onSelectWorkPackage: (id: string | null) => void;
  isLoading?: boolean;
  error?: string | null;
  onRetry?: () => void;
  hasMore?: boolean;
  isLoadingMore?: boolean;
  onLoadMore?: () => void;
}

export function WorkPackagePickerSheet({
  visible,
  onClose,
  workPackages,
  zones,
  selectedZoneId,
  selectedWorkPackageId,
  onSelectWorkPackage,
  isLoading = false,
  error = null,
  onRetry,
  hasMore = false,
  isLoadingMore = false,
  onLoadMore,
}: WorkPackagePickerSheetProps) {
  const { t } = useTranslation();
  const language = usePreferences((s) => s.language);
  const [query, setQuery] = useState('');
  const [scopeFilter, setScopeFilter] = useState<'all' | 'zone'>(
    selectedZoneId ? 'zone' : 'all',
  );

  const effectiveOnlyZone = Boolean(selectedZoneId) && scopeFilter === 'zone';
  const filtered = filterWorkPackages(workPackages, {
    query,
    zoneId: selectedZoneId,
    onlySelectedZone: effectiveOnlyZone,
  });

  const filters = selectedZoneId
    ? [
        { key: 'zone', label: t('context.onlyZonePackages') },
        { key: 'all', label: t('context.allPackages') },
      ]
    : [];

  const handleSelect = (id: string | null) => {
    onSelectWorkPackage(id);
    setQuery('');
    onClose();
  };

  return (
    <BottomSheet
      visible={visible}
      onClose={() => {
        setQuery('');
        onClose();
      }}
      title={t('context.selectWorkPackage')}
    >
      <View className="gap-3 pb-4">
        <SearchField
          value={query}
          onChangeText={setQuery}
          placeholder={t('context.searchWorkPackagesPlaceholder')}
          filters={filters}
          activeFilter={selectedZoneId ? scopeFilter : undefined}
          onFilterChange={(key) => setScopeFilter(key === 'zone' ? 'zone' : 'all')}
        />

        {selectedWorkPackageId ? (
          <Button
            label={t('action.clear')}
            variant="secondary"
            size="compact"
            onPress={() => handleSelect(null)}
          />
        ) : null}

        {isLoading ? (
          <LoadingState count={3} />
        ) : error ? (
          <ErrorState title={error} retryLabel={t('action.retry')} onRetry={onRetry} />
        ) : filtered.length === 0 ? (
          <EmptyState
            icon="tasks"
            title={t('context.noWorkPackagesTitle')}
            subtitle={t('context.noWorkPackagesSubtitle')}
          />
        ) : (
          <ScrollView style={{ maxHeight: 340 }} showsVerticalScrollIndicator={false}>
            <View className="gap-2 pb-2">
              {filtered.map((wp) => {
                const selected = wp.id === selectedWorkPackageId;
                const statusSpec = getStatusBadgeSpec(wp.status);
                const linkedZone = wp.zoneId
                  ? zones.find((z) => z.id === wp.zoneId)
                  : undefined;
                const zoneLabel = linkedZone
                  ? `${linkedZone.code} · ${pickLocalizedName(linkedZone.nameAr, linkedZone.nameEn, language)}`
                  : null;

                return (
                  <PressableScale
                    key={wp.id}
                    onPress={() => handleSelect(wp.id)}
                    accessibilityRole="radio"
                    accessibilityState={{ selected }}
                    style={{
                      padding: 12,
                      borderRadius: radius.control,
                      borderWidth: 1,
                      borderColor: selected ? colors.action : colors.line,
                      backgroundColor: selected ? colors.actionTint : colors.surface,
                      flexDirection: 'row',
                      alignItems: 'center',
                      justifyContent: 'space-between',
                      gap: 10,
                    }}
                  >
                    <View className="flex-1 gap-1">
                      <View className="flex-row items-center justify-between gap-2">
                        <Text variant="overline" tone="muted">
                          {wp.code}
                        </Text>
                        <StatusBadge
                          status={statusSpec.badge}
                          label={t(statusSpec.labelKey)}
                          size="compact"
                        />
                      </View>
                      <Text
                        variant="bodyStrong"
                        tone={selected ? 'action' : 'default'}
                        numberOfLines={2}
                      >
                        {pickLocalizedName(wp.nameAr, wp.nameEn, language)}
                      </Text>
                      <Text variant="caption" tone="muted" numberOfLines={1}>
                        {zoneLabel ? `${zoneLabel} · ${wp.progressMethod}` : wp.progressMethod}
                      </Text>
                    </View>

                    {selected ? (
                      <Icon name="check" size={18} color={colors.action} strokeWidth={2.4} />
                    ) : null}
                  </PressableScale>
                );
              })}

              {hasMore && onLoadMore ? (
                <View className="pt-2">
                  <Button
                    label={t('action.loadMore')}
                    variant="secondary"
                    size="compact"
                    loading={isLoadingMore}
                    onPress={onLoadMore}
                  />
                </View>
              ) : null}
            </View>
          </ScrollView>
        )}
      </View>
    </BottomSheet>
  );
}
