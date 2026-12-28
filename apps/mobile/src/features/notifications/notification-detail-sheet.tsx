import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import { BottomSheet, Button, StatusBadge, Text } from '@/components/ui';
import { colors } from '@/design/tokens';

import type { NotificationDto } from './api';
import type { MobileNotificationActionResolution } from './notification-action-resolver';
import {
  categoryLabelKey,
  formatNotificationCreatedAt,
  priorityLabelKey,
  priorityStatus,
  relatedActionPresentation,
} from './notification-labels';

export type NotificationDetailSheetProps = {
  notification: NotificationDto | null;
  visible: boolean;
  onClose: () => void;
  action: MobileNotificationActionResolution;
  onOpenRelatedAction: () => void;
  projectName?: string | null;
};

export function NotificationDetailSheet({
  notification,
  visible,
  onClose,
  action,
  onOpenRelatedAction,
  projectName,
}: NotificationDetailSheetProps) {
  const { t, i18n } = useTranslation();

  if (!notification) {
    return null;
  }

  const categoryKey = categoryLabelKey(notification.category);
  const categoryText = categoryKey ? t(categoryKey) : notification.category;
  const priorityKey = priorityLabelKey(notification.priority);
  const priorityText = priorityKey ? t(priorityKey) : notification.priority;
  const related = relatedActionPresentation(action);

  return (
    <BottomSheet
      visible={visible}
      onClose={onClose}
      title={notification.title || t('notifications.untitled')}
    >
      <View className="gap-4 pb-2">
        <Text variant="body" tone="soft">
          {notification.body || t('notifications.untitled')}
        </Text>

        <View className="gap-3 rounded-control border border-line p-3.5">
          <View className="flex-row items-center justify-between gap-3">
            <Text variant="caption" tone="muted">
              {t('notifications.categoryLabel')}
            </Text>
            <Text variant="footnote" tone="default">
              {categoryText}
            </Text>
          </View>

          <View className="flex-row items-center justify-between gap-3">
            <Text variant="caption" tone="muted">
              {t('notifications.priorityLabel')}
            </Text>
            <StatusBadge
              status={priorityStatus(notification.priority)}
              label={priorityText}
              size="compact"
            />
          </View>

          {projectName ? (
            <View className="flex-row items-center justify-between gap-3">
              <Text variant="caption" tone="muted">
                {t('notifications.projectLabel')}
              </Text>
              <Text variant="footnote" tone="default">
                {projectName}
              </Text>
            </View>
          ) : null}

          {notification.moduleCode ? (
            <View className="flex-row items-center justify-between gap-3">
              <Text variant="caption" tone="muted">
                {t('notifications.sourceLabel')}
              </Text>
              <Text variant="footnote" tone="default">
                {notification.moduleCode}
              </Text>
            </View>
          ) : null}

          <View className="flex-row items-center justify-between gap-3">
            <Text variant="caption" tone="muted">
              {t('notifications.createdAtLabel')}
            </Text>
            <Text variant="footnote" tone="default">
              {formatNotificationCreatedAt(notification.createdAt, i18n.language)}
            </Text>
          </View>

          <View className="flex-row items-center justify-between gap-3">
            <Text variant="caption" tone="muted">
              {t('notifications.statusLabel')}
            </Text>
            <StatusBadge
              status={notification.isRead ? 'neutral' : 'info'}
              label={
                notification.isRead
                  ? t('notifications.readState')
                  : t('notifications.unreadState')
              }
              size="compact"
            />
          </View>
        </View>

        {related ? (
          <Button
            label={t(related.labelKey)}
            variant="primary"
            onPress={onOpenRelatedAction}
          />
        ) : (
          <Text variant="caption" tone="muted">
            {t('notifications.noRelatedAction')}
          </Text>
        )}

        <Button
          label={t('notifications.close')}
          variant="secondary"
          onPress={onClose}
          style={{ borderColor: colors.line }}
        />
      </View>
    </BottomSheet>
  );
}
