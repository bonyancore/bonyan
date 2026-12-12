import { useTranslation } from 'react-i18next';
import { Modal, Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { GlassSurface } from '@/components/ui/GlassSurface';
import { Icon } from '@/components/ui/Icon';
import { PressableScale } from '@/components/ui/PressableScale';
import { Text } from '@/components/ui/Text';
import { colors, radius } from '@/design/tokens';

export type ContextCompany = {
  id: string;
  name: string;
  initials: string;
  role: string;
};

export type ContextProject = {
  id: string;
  name: string;
  code?: string;
  progress?: number;
  statusDotColor?: string;
};

export type ContextSwitcherProps = {
  visible: boolean;
  onClose: () => void;
  companies: readonly ContextCompany[];
  selectedCompanyId: string;
  onSelectCompany: (id: string) => void;
  projects: readonly ContextProject[];
  selectedProjectId: string | null;
  onSelectProject: (id: string) => void;
  emptyProjectsText?: string;
  companyNote?: string;
  onOpenSettings?: () => void;
};

export function ContextSwitcher({
  visible,
  onClose,
  companies,
  selectedCompanyId,
  onSelectCompany,
  projects,
  selectedProjectId,
  onSelectProject,
  emptyProjectsText,
  companyNote,
  onOpenSettings,
}: ContextSwitcherProps) {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();

  return (
    <Modal visible={visible} transparent animationType="slide" onRequestClose={onClose}>
      <Pressable style={styles.scrim} onPress={onClose}>
        <Pressable
          style={[styles.sheet, { paddingBottom: insets.bottom + 20 }]}
          onPress={(e) => e.stopPropagation()}
        >
          <GlassSurface material="overlay" style={StyleSheet.absoluteFill} topOnlyRadius />

          {/* Grabber */}
          <View className="items-center pt-3 pb-2">
            <View className="h-1 w-10 rounded-full bg-foreground-muted opacity-40" />
          </View>

          {/* Header */}
          <View className="flex-row items-center justify-between px-5 pt-1 pb-4">
            <Text variant="title2">
              {t('nav.switchContext')}
            </Text>
            <PressableScale
              onPress={onClose}
              accessibilityRole="button"
              accessibilityLabel={t('action.dismiss')}
              style={styles.closeButton}
            >
              <Icon name="close" size={16} color={colors.foregroundSoft} />
            </PressableScale>
          </View>

          <ScrollView style={{ maxHeight: 460 }} showsVerticalScrollIndicator={false}>
            <View className="gap-6 px-5 pb-2">
              {/* COMPANY Section */}
              <View className="gap-2">
                <Text variant="overline" tone="muted">
                  {t('scope.company')}
                </Text>

                <View className="gap-1.5">
                  {companies.map((c) => {
                    const isSelected = c.id === selectedCompanyId;
                    return (
                      <PressableScale
                        key={c.id}
                        onPress={() => onSelectCompany(c.id)}
                        accessibilityRole="radio"
                        accessibilityState={{ selected: isSelected }}
                        style={[
                          styles.companyCard,
                          isSelected && styles.selectedRow,
                        ]}
                      >
                        <View className="flex-row items-center gap-3 flex-1 pe-2">
                          <View className="h-10 w-10 items-center justify-center rounded-full bg-action">
                            <Text variant="footnote" tone="onAction" style={{ fontWeight: '700' }}>
                              {c.initials}
                            </Text>
                          </View>
                          <View className="gap-0.5 flex-1">
                            <Text variant="bodyStrong" tone="default" numberOfLines={1}>
                              {c.name}
                            </Text>
                            <Text variant="caption" tone="muted" numberOfLines={1}>
                              {c.role}
                            </Text>
                          </View>
                        </View>
                        {isSelected ? (
                          <Icon name="check" size={18} color={colors.action} strokeWidth={2.4} />
                        ) : null}
                      </PressableScale>
                    );
                  })}
                </View>

                {companyNote ? (
                  <Text variant="caption" tone="muted">
                    {companyNote}
                  </Text>
                ) : null}
              </View>

              {/* PROJECT Section */}
              <View className="gap-2">
                <Text variant="overline" tone="muted">
                  {t('scope.project')}
                </Text>

                {projects.length === 0 ? (
                  <View style={styles.emptyBox}>
                    <Text variant="footnote" tone="muted">
                      {emptyProjectsText ?? t('context.noProjectsTitle')}
                    </Text>
                  </View>
                ) : (
                  <View className="gap-1">
                    {projects.map((p) => {
                      const isSelected = p.id === selectedProjectId;
                      const dotColor = p.statusDotColor || colors.action;

                      return (
                        <PressableScale
                          key={p.id}
                          testID="context-project-row"
                          onPress={() => {
                            onSelectProject(p.id);
                            onClose();
                          }}
                          accessibilityRole="radio"
                          accessibilityState={{ selected: isSelected }}
                          style={[
                            styles.projectRow,
                            isSelected && styles.selectedRow,
                          ]}
                        >
                          <View className="flex-row items-center gap-3 flex-1 pe-2">
                            <View
                              style={[
                                styles.statusDot,
                                { backgroundColor: dotColor },
                              ]}
                            />
                            <View className="flex-1">
                              <Text
                                variant="body"
                                tone={isSelected ? 'default' : 'soft'}
                                numberOfLines={1}
                              >
                                {p.name}
                              </Text>
                              {p.code ? (
                                <Text variant="caption" tone="muted">
                                  {p.code}
                                </Text>
                              ) : null}
                            </View>
                          </View>

                          <View className="flex-row items-center gap-3">
                            {p.progress !== undefined ? (
                              <Text variant="footnote" tone="muted">
                                {`${p.progress}%`}
                              </Text>
                            ) : null}
                            {isSelected ? (
                              <Icon name="check" size={16} color={colors.action} strokeWidth={2.4} />
                            ) : null}
                          </View>
                        </PressableScale>
                      );
                    })}
                  </View>
                )}
              </View>
            </View>
          </ScrollView>

          {onOpenSettings ? (
            <View className="px-5 pt-3">
              <PressableScale
                onPress={onOpenSettings}
                accessibilityRole="button"
                accessibilityLabel={t('nav.settings')}
                style={styles.settingsRow}
              >
                <Icon name="settings" size={18} color={colors.foregroundSoft} />
                <Text variant="body" className="flex-1">
                  {t('nav.settings')}
                </Text>
                <View className="rtl:scale-x-[-1]">
                  <Icon name="chevronRight" size={18} color={colors.foregroundMuted} />
                </View>
              </PressableScale>
            </View>
          ) : null}
        </Pressable>
      </Pressable>
    </Modal>
  );
}

const styles = StyleSheet.create({
  scrim: {
    flex: 1,
    backgroundColor: colors.scrim,
    justifyContent: 'flex-end',
  },
  sheet: {
    width: '100%',
    maxHeight: '85%',
    borderTopLeftRadius: radius.sheet,
    borderTopRightRadius: radius.sheet,
    overflow: 'hidden',
  },
  closeButton: {
    width: 36,
    height: 36,
    borderRadius: 18,
    backgroundColor: 'rgba(255, 255, 255, 0.08)',
    alignItems: 'center',
    justifyContent: 'center',
  },
  companyCard: {
    height: 60,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingHorizontal: 14,
    borderRadius: radius.control,
    backgroundColor: colors.surface,
    borderWidth: 1,
    borderColor: 'rgba(255, 255, 255, 0.07)',
  },
  projectRow: {
    minHeight: 56,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingHorizontal: 14,
    paddingVertical: 8,
    borderRadius: radius.control,
    backgroundColor: 'transparent',
  },
  selectedRow: {
    backgroundColor: colors.actionTint,
    borderWidth: 1,
    borderColor: 'rgba(240, 160, 75, 0.30)',
  },
  statusDot: {
    width: 8,
    height: 8,
    borderRadius: 4,
  },
  emptyBox: {
    padding: 16,
    borderRadius: radius.control,
    backgroundColor: colors.surface,
    borderWidth: 1,
    borderColor: colors.line,
  },
  settingsRow: {
    minHeight: 52,
    flexDirection: 'row',
    alignItems: 'center',
    gap: 12,
    paddingHorizontal: 14,
    borderRadius: radius.control,
    backgroundColor: colors.surface,
    borderWidth: 1,
    borderColor: colors.line,
  },
});
