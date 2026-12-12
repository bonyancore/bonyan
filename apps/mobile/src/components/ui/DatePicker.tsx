import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { BottomSheet } from '@/components/ui/BottomSheet';
import { Button } from '@/components/ui/Button';
import { Icon } from '@/components/ui/Icon';
import { PressableScale } from '@/components/ui/PressableScale';
import { Text } from '@/components/ui/Text';
import type { Language } from '@/core/i18n/languages';
import { usePreferences } from '@/core/preferences/store';
import { colors, layout, radius } from '@/design/tokens';

export type DatePreset = {
  key: string;
  label: string;
  date: string;
};

export type DatePickerProps = {
  label: string;
  value: string;
  minDate?: string;
  presets?: readonly DatePreset[];
  error?: string;
  testID?: string;
  onChangeDate: (date: string) => void;
};

type YearMonth = {
  year: number;
  month: number;
};

const WEEK_LENGTH = 7;

function parseDate(value: string): Date {
  const [year, month, day] = value.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, day));
}

function toDateString(year: number, month: number, day: number): string {
  const paddedMonth = String(month + 1).padStart(2, '0');
  const paddedDay = String(day).padStart(2, '0');
  return `${year}-${paddedMonth}-${paddedDay}`;
}

function formatDate(value: string, language: Language): string {
  if (!value) return '';
  return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG-u-nu-latn' : 'en-US', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    timeZone: 'UTC',
  }).format(parseDate(value));
}

function monthLabel(cursor: YearMonth, language: Language): string {
  return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG-u-nu-latn' : 'en-US', {
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  }).format(new Date(Date.UTC(cursor.year, cursor.month, 1)));
}

function weekdayLabels(language: Language): string[] {
  const formatter = new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG' : 'en-US', {
    weekday: 'narrow',
    timeZone: 'UTC',
  });
  return Array.from({ length: WEEK_LENGTH }, (_, index) =>
    formatter.format(new Date(Date.UTC(2024, 0, 7 + index))),
  );
}

function daysInMonth(cursor: YearMonth): number {
  return new Date(Date.UTC(cursor.year, cursor.month + 1, 0)).getUTCDate();
}

function firstWeekday(cursor: YearMonth): number {
  return new Date(Date.UTC(cursor.year, cursor.month, 1)).getUTCDay();
}

export function DatePicker({
  label,
  value,
  minDate,
  presets = [],
  error,
  testID,
  onChangeDate,
}: DatePickerProps) {
  const language = usePreferences((s) => s.language);
  const [sheetOpen, setSheetOpen] = useState(false);
  const [cursor, setCursor] = useState<YearMonth>(() => {
    const date = parseDate(value);
    return { year: date.getUTCFullYear(), month: date.getUTCMonth() };
  });
  const [selected, setSelected] = useState(value);

  const activePreset = presets.find((preset) => preset.date === value)?.key;
  const weeks = weekdayLabels(language);
  const totalDays = daysInMonth(cursor);
  const leadingBlanks = firstWeekday(cursor);
  const selectedDate = selected ? parseDate(selected) : null;

  const openSheet = () => {
    const date = parseDate(value);
    setCursor({ year: date.getUTCFullYear(), month: date.getUTCMonth() });
    setSelected(value);
    setSheetOpen(true);
  };

  const shiftMonth = (delta: number) => {
    setCursor((current) => {
      const next = new Date(Date.UTC(current.year, current.month + delta, 1));
      return { year: next.getUTCFullYear(), month: next.getUTCMonth() };
    });
  };

  const minMonth = minDate ? parseDate(minDate) : null;
  const canGoBack = minMonth
    ? cursor.year > minMonth.getUTCFullYear() ||
      (cursor.year === minMonth.getUTCFullYear() && cursor.month > minMonth.getUTCMonth())
    : true;

  return (
    <View className="gap-2">
      <Text variant="footnote" tone={error ? 'danger' : 'soft'}>
        {label}
      </Text>

      <PressableScale
        onPress={openSheet}
        accessibilityRole="button"
        accessibilityLabel={`${label}: ${formatDate(value, language)}`}
        testID={testID}
        style={[styles.box, error ? styles.boxError : null]}
      >
        <Icon name="calendar" size={layout.icon.md} color={colors.foregroundSoft} />
        <Text variant="body">{formatDate(value, language)}</Text>
      </PressableScale>

      {presets.length > 0 ? (
        <View className="flex-row items-center gap-2">
          {presets.map((preset) => {
            const active = preset.key === activePreset;
            return (
              <PressableScale
                key={preset.key}
                onPress={() => onChangeDate(preset.date)}
                accessibilityRole="button"
                accessibilityState={{ selected: active }}
                accessibilityLabel={preset.label}
                className={`h-8 flex-1 items-center justify-center rounded-chip ${
                  active ? 'bg-raised border border-action' : 'bg-surface border border-line'
                }`}
              >
                <Text
                  variant="caption"
                  tone={active ? 'action' : 'soft'}
                  style={{ fontWeight: active ? '600' : '500' }}
                >
                  {preset.label}
                </Text>
              </PressableScale>
            );
          })}
        </View>
      ) : null}

      {error ? (
        <View className="flex-row items-center gap-1.5 pt-0.5">
          <Icon name="warning" size={14} color={colors.danger} />
          <Text variant="caption" tone="danger">
            {error}
          </Text>
        </View>
      ) : null}

      <BottomSheet visible={sheetOpen} onClose={() => setSheetOpen(false)} title={label}>
        <View className="gap-4 pb-4">
          <View className="flex-row items-center justify-between px-2">
            <PressableScale
              onPress={() => shiftMonth(-1)}
              disabled={!canGoBack}
              accessibilityRole="button"
              accessibilityLabel={label}
              style={[styles.monthButton, !canGoBack ? styles.disabled : null]}
            >
              <Icon name="chevronLeft" size={16} color={colors.foregroundSoft} />
            </PressableScale>

            <Text variant="headline">{monthLabel(cursor, language)}</Text>

            <PressableScale
              onPress={() => shiftMonth(1)}
              accessibilityRole="button"
              accessibilityLabel={label}
              style={styles.monthButton}
            >
              <Icon name="chevronRight" size={16} color={colors.foregroundSoft} />
            </PressableScale>
          </View>

          <View style={styles.weekRow}>
            {weeks.map((weekday, index) => (
              <View key={`${weekday}-${index}`} style={styles.cell}>
                <Text variant="caption" tone="muted">
                  {weekday}
                </Text>
              </View>
            ))}
          </View>

          <View style={styles.grid}>
            {Array.from({ length: leadingBlanks }, (_, index) => (
              <View key={`blank-${index}`} style={styles.cell} />
            ))}

            {Array.from({ length: totalDays }, (_, index) => {
              const day = index + 1;
              const dateString = toDateString(cursor.year, cursor.month, day);
              const disabled = minDate ? dateString < minDate : false;
              const isSelected =
                selectedDate !== null &&
                selectedDate.getUTCFullYear() === cursor.year &&
                selectedDate.getUTCMonth() === cursor.month &&
                selectedDate.getUTCDate() === day;

              return (
                <View key={dateString} style={styles.cell}>
                  <PressableScale
                    onPress={() => setSelected(dateString)}
                    disabled={disabled}
                    accessibilityRole="button"
                    accessibilityState={{ selected: isSelected, disabled }}
                    accessibilityLabel={formatDate(dateString, language)}
                    style={[
                      styles.dayCell,
                      isSelected ? styles.selectedDayCell : null,
                      disabled ? styles.disabled : null,
                    ]}
                  >
                    <Text
                      variant="footnote"
                      tone={isSelected ? 'onAction' : disabled ? 'muted' : 'default'}
                      style={{ fontWeight: isSelected ? '600' : '400' }}
                    >
                      {String(day)}
                    </Text>
                  </PressableScale>
                </View>
              );
            })}
          </View>

          <Button
            label={formatDate(selected, language)}
            variant="primary"
            disabled={!selected}
            onPress={() => {
              onChangeDate(selected);
              setSheetOpen(false);
            }}
          />
        </View>
      </BottomSheet>
    </View>
  );
}

const styles = StyleSheet.create({
  box: {
    height: layout.controlHeight,
    borderRadius: radius.control,
    backgroundColor: colors.sunken,
    borderWidth: 1,
    borderColor: colors.lineStrong,
    flexDirection: 'row',
    alignItems: 'center',
    gap: 10,
    paddingHorizontal: 14,
  },
  boxError: {
    borderColor: colors.danger,
  },
  monthButton: {
    width: 36,
    height: 36,
    borderRadius: 18,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: colors.surface,
  },
  weekRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
  },
  grid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
  },
  cell: {
    width: `${100 / WEEK_LENGTH}%`,
    alignItems: 'center',
    justifyContent: 'center',
    paddingVertical: 3,
  },
  dayCell: {
    width: 38,
    height: 38,
    borderRadius: 19,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: colors.surface,
  },
  selectedDayCell: {
    backgroundColor: colors.action,
  },
  disabled: {
    opacity: 0.35,
  },
});
