import { useState } from 'react';
import { ScrollView, StyleSheet, TextInput, View } from 'react-native';

import { BottomSheet } from '@/components/ui/BottomSheet';
import { Icon } from '@/components/ui/Icon';
import { PressableScale } from '@/components/ui/PressableScale';
import { Text } from '@/components/ui/Text';
import { colors, layout, radius } from '@/design/tokens';

export type SelectOption = {
  value: string;
  label: string;
};

export type SelectFieldProps = {
  label: string;
  value: string;
  options: readonly SelectOption[];
  onSelect: (value: string) => void;
  placeholder?: string;
  searchPlaceholder?: string;
  emptyLabel?: string;
  error?: string;
  testID?: string;
};

export function SelectField({
  label,
  value,
  options,
  onSelect,
  placeholder = 'Select option...',
  searchPlaceholder = 'Search...',
  emptyLabel = '',
  error,
  testID,
}: SelectFieldProps) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const current = options.find((option) => option.value === value);

  const hasSearch = options.length > 8;
  const filtered = hasSearch
    ? options.filter((option) => option.label.toLowerCase().includes(query.toLowerCase()))
    : options;

  return (
    <View className="gap-1.5">
      <Text variant="footnote" tone={error ? 'danger' : 'soft'}>
        {label}
      </Text>

      <PressableScale
        onPress={() => setOpen(true)}
        accessibilityRole="button"
        accessibilityLabel={`${label}: ${current?.label || placeholder}`}
        testID={testID}
        style={[styles.box, error ? styles.boxError : null]}
      >
        <Text variant="body" tone={current ? 'default' : 'muted'} numberOfLines={1}>
          {current?.label || placeholder}
        </Text>
        <Icon name="chevronDown" size={16} color={colors.foregroundSoft} />
      </PressableScale>

      {error ? (
        <View className="flex-row items-center gap-1.5 pt-0.5">
          <Icon name="warning" size={14} color={colors.danger} />
          <Text variant="caption" tone="danger">
            {error}
          </Text>
        </View>
      ) : null}

      <BottomSheet
        visible={open}
        onClose={() => {
          setOpen(false);
          setQuery('');
        }}
        title={label}
      >
        <View className="gap-3 pb-4">
          {hasSearch ? (
            <View className="h-10 flex-row items-center gap-2 rounded-control bg-sunken px-3 border border-line">
              <Icon name="search" size={16} color={colors.foregroundMuted} />
              <TextInput
                value={query}
                onChangeText={setQuery}
                placeholder={searchPlaceholder}
                placeholderTextColor={colors.foregroundMuted}
                style={styles.searchInput}
              />
              {query ? (
                <PressableScale onPress={() => setQuery('')}>
                  <Icon name="close" size={14} color={colors.foregroundMuted} />
                </PressableScale>
              ) : null}
            </View>
          ) : null}

          <ScrollView style={{ maxHeight: 300 }} keyboardShouldPersistTaps="handled">
            <View className="gap-1">
              {filtered.length === 0 && emptyLabel ? (
                <Text variant="footnote" tone="muted" className="p-3">
                  {emptyLabel}
                </Text>
              ) : null}

              {filtered.map((option, index) => {
                const isSelected = option.value === value;
                return (
                  <PressableScale
                    key={option.value}
                    testID={testID ? `${testID}-option-${index}` : undefined}
                    onPress={() => {
                      onSelect(option.value);
                      setOpen(false);
                      setQuery('');
                    }}
                    accessibilityRole="button"
                    accessibilityState={{ selected: isSelected }}
                    className={`flex-row items-center justify-between rounded-control p-3.5 ${
                      isSelected ? 'bg-action-tint border border-action' : 'bg-surface'
                    }`}
                  >
                    <Text
                      variant="body"
                      tone={isSelected ? 'action' : 'default'}
                      style={{ fontWeight: isSelected ? '600' : '400' }}
                      numberOfLines={2}
                    >
                      {option.label}
                    </Text>
                    {isSelected ? (
                      <Icon name="check" size={18} color={colors.action} strokeWidth={2.4} />
                    ) : null}
                  </PressableScale>
                );
              })}
            </View>
          </ScrollView>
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
    justifyContent: 'space-between',
    gap: 8,
    paddingHorizontal: 14,
  },
  boxError: {
    borderColor: colors.danger,
  },
  searchInput: {
    flex: 1,
    color: colors.foreground,
    fontSize: 14,
    padding: 0,
  },
});
