import { useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import { BottomSheet, Icon, PressableScale, Text } from '@/components/ui';
import { colors } from '@/design/tokens';
import { useEntitlement, usePermissions } from '@/features/auth/usePermissions';

import { visibleCreateActions } from './visibility';

export type CreateSheetProps = {
  visible: boolean;
  onClose: () => void;
};

export function CreateSheet({ visible, onClose }: CreateSheetProps) {
  const { t } = useTranslation();
  const router = useRouter();
  const permissions = usePermissions();
  const planning = useEntitlement('planning');

  const actions = visibleCreateActions(permissions.permissions, (code) =>
    code === 'planning' ? planning.isEnabled : false,
  );

  return (
    <BottomSheet visible={visible} onClose={onClose} title={t('create.title')}>
      <View className="gap-2 px-5 pb-2">
        {actions.map((action) => (
          <PressableScale
            key={action.key}
            haptic
            testID={`create-action-${action.key}`}
            accessibilityRole="button"
            accessibilityLabel={t(action.labelKey as never)}
            onPress={() => {
              onClose();
              router.push(action.route as never);
            }}
            style={{
              height: 56,
              borderRadius: 16,
              paddingHorizontal: 14,
              flexDirection: 'row',
              alignItems: 'center',
              gap: 12,
              backgroundColor: 'rgba(255, 255, 255, 0.05)',
            }}
          >
            <Icon name={action.icon} size={20} color={colors.action} strokeWidth={1.8} />
            <Text variant="body">{t(action.labelKey as never)}</Text>
          </PressableScale>
        ))}

        <Text variant="caption" tone="muted" className="pt-2">
          {t('create.footnote')}
        </Text>
      </View>
    </BottomSheet>
  );
}
