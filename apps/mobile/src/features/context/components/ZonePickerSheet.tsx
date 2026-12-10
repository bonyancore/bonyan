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
import type { ZoneSummary } from '@/core/api/contracts';
import { usePreferences } from '@/core/preferences/store';
import { colors, radius } from '@/design/tokens';
import {
  filterActiveZones,
  getStatusBadgeSpec,
  pickLocalizedName,
} from '@/features/context/model';

export interface ZonePickerSheetProps {
  visible: boolean;
  onClose: () => void;
  zones: readonly ZoneSummary[];
  selectedZoneId: string | null;
  recentZoneIds: readonly string[];
  onSelectZone: (zoneId: string | null) => void;
  isLoading?: boolean;
  error?: string | null;
  onRetry?: () => void;
}

export function ZonePickerSheet({
  visible,
  onClose,
  zones,
  selectedZoneId,
  recentZoneIds,
  onSelectZone,
  isLoading = false,
  error = null,
  onRetry,
}: ZonePickerSheetProps) {
  const { t } = useTranslation();
  const language = usePreferences((s) => s.language);
  const [query, setQuery] = useState('');

  const activeZones = filterActiveZones(zones, query);
  const recentZones = !query.trim()
    ? recentZoneIds
        .map((id) => zones.find((z) => z.id === id && z.status.toLowerCase() !== 'archived'))
        .filter((z): z is ZoneSummary => Boolean(z))
    : [];

  const handleSelect = (zoneId: string | null) => {
    onSelectZone(zoneId);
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
      title={t('context.selectZone')}
    >
      <View className="gap-3 pb-4">
        <SearchField
          value={query}
          onChangeText={setQuery}
          placeholder={t('context.searchZonesPlaceholder')}
          filters={[]}
        />

        {selectedZoneId ? (
          <Button
            label={t('context.allZones')}
            variant="secondary"
            size="compact"
            onPress={() => handleSelect(null)}
          />
        ) : null}

        {isLoading ? (
          <LoadingState count={3} />
        ) : error ? (
          <ErrorState title={error} retryLabel={t('action.retry')} onRetry={onRetry} />
        ) : activeZones.length === 0 ? (
          <EmptyState
            icon="target"
            title={t('context.noZonesTitle')}
            subtitle={t('context.noZonesSubtitle')}
          />
        ) : (
          <ScrollView style={{ maxHeight: 340 }} showsVerticalScrollIndicator={false}>
            <View className="gap-4 pb-2">
              {recentZones.length > 0 ? (
                <View className="gap-1.5">
                  <Text variant="overline" tone="muted">
                    {t('context.recentZones')}
                  </Text>
                  <View className="flex-row flex-wrap gap-2">
                    {recentZones.map((zone) => {
                      const selected = zone.id === selectedZoneId;
                      return (
                        <PressableScale
                          key={`recent-${zone.id}`}
                          onPress={() => handleSelect(zone.id)}
                          style={{
                            borderRadius: radius.chip,
                            paddingHorizontal: 12,
                            paddingVertical: 8,
                            borderWidth: 1,
                            borderColor: selected ? colors.action : colors.lineStrong,
                            backgroundColor: selected ? colors.actionTint : colors.surface,
                          }}
                        >
                          <Text
                            variant="footnote"
                            tone={selected ? 'action' : 'default'}
                            style={{ fontWeight: selected ? '600' : '500' }}
                          >
                            {`${zone.code} · ${pickLocalizedName(zone.nameAr, zone.nameEn, language)}`}
                          </Text>
                        </PressableScale>
                      );
                    })}
                  </View>
                </View>
              ) : null}

              <View className="gap-1.5">
                <Text variant="overline" tone="muted">
                  {t('context.allProjectZones')}
                </Text>

                {activeZones.map((zone) => {
                  const selected = zone.id === selectedZoneId;
                  const indent = Math.max(0, zone.depth - 1) * 14;
                  const statusSpec = getStatusBadgeSpec(zone.status);

                  return (
                    <PressableScale
                      key={zone.id}
                      onPress={() => handleSelect(zone.id)}
                      accessibilityRole="radio"
                      accessibilityState={{ selected }}
                      style={{
                        paddingStart: 12 + indent,
                        paddingEnd: 12,
                        paddingVertical: 10,
                        borderRadius: radius.control,
                        borderWidth: 1,
                        borderColor: selected ? colors.action : colors.line,
                        backgroundColor: selected ? colors.actionTint : colors.surface,
                        flexDirection: 'row',
                        alignItems: 'center',
                        justifyContent: 'space-between',
                        gap: 8,
                      }}
                    >
                      <View className="flex-1 gap-0.5">
                        <View className="flex-row items-center gap-2">
                          <Text variant="caption" tone="muted">
                            {zone.code}
                          </Text>
                          <StatusBadge
                            status={statusSpec.badge}
                            label={zone.zoneType}
                            size="compact"
                          />
                        </View>
                        <Text
                          variant="bodyStrong"
                          tone={selected ? 'action' : 'default'}
                          numberOfLines={1}
                        >
                          {pickLocalizedName(zone.nameAr, zone.nameEn, language)}
                        </Text>
                      </View>

                      {selected ? (
                        <Icon name="check" size={18} color={colors.action} strokeWidth={2.4} />
                      ) : null}
                    </PressableScale>
                  );
                })}
              </View>
            </View>
          </ScrollView>
        )}
      </View>
    </BottomSheet>
  );
}
