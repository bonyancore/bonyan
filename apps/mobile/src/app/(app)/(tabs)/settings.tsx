import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  AppBar,
  Button,
  Dialog,
  Icon,
  ListRow,
  SectionContainer,
  SolidSurface,
  StatusBadge,
  Text,
} from '@/components/ui';
import { getApiBaseUrl } from '@/core/api/config';
import { useAuthStore } from '@/core/auth/session-store';
import { changeLanguage } from '@/core/i18n';
import { scopeOutboxRecords, useOfflineOutboxStore } from '@/core/offline/outbox';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { colors, layout } from '@/design/tokens';
import { useMyPermissionsQuery } from '@/features/auth/queries';
import { authSession } from '@/features/auth/session';
import { getUserDisplayName } from '@/features/context/model';
import { useFieldContextStore } from '@/features/context/store';

export default function SettingsScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();
  const user = useAuthStore((s) => s.user);
  const selectedProjectId = useFieldContextStore((s) => s.selectedProjectId);
  const permissionsQuery = useMyPermissionsQuery(selectedProjectId);
  const outboxRecords = useOfflineOutboxStore((s) => s.records);

  const [signOutDialogOpen, setSignOutDialogOpen] = useState(false);

  const roles = permissionsQuery.data?.roles ?? user?.roles ?? [];
  const permissions = permissionsQuery.data?.permissions ?? user?.permissions ?? [];
  const queuedCount = scopeOutboxRecords(outboxRecords, user?.tenantId, user?.id).filter(
    (r) => r.syncStatus !== 'synced',
  ).length;

  let apiHost = '';
  try {
    apiHost = getApiBaseUrl();
  } catch (err) {
    apiHost = err instanceof Error ? err.message : 'Invalid API URL';
  }

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <AppBar
        variant="compact"
        title={t('settings.title')}
        onBackPress={() => router.back()}
      />

      <ScrollView
        contentContainerClassName="gap-5 px-5"
        contentContainerStyle={{
          paddingTop: 4,
          paddingBottom: insets.bottom + layout.listBottomPadding,
        }}
        showsVerticalScrollIndicator={false}
      >
        <SectionContainer title={t('settings.profile')} solidBody>
          <View className="gap-2 p-4">
            <Text variant="headline">{getUserDisplayName(user, language)}</Text>
            <Text variant="footnote" tone="soft">
              {user?.email ?? ''}
            </Text>
            {user?.jobTitle ? (
              <Text variant="caption" tone="muted">
                {user.jobTitle}
              </Text>
            ) : null}
            <View className="pt-1">
              <StatusBadge
                status={roles.length > 0 ? 'onTrack' : 'neutral'}
                label={roles.length > 0 ? roles.join(' · ') : t('context.rolesCount', { count: 0 })}
                size="compact"
              />
            </View>
          </View>

          <View className="h-px bg-line ms-4" />

          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="company" size={18} color={colors.action} />
              </View>
            }
            title={t('settings.tenant')}
            subtitle={user?.tenantId ?? '—'}
          />

          <View className="h-px bg-line ms-14" />

          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="approvals" size={18} color={colors.info} />
              </View>
            }
            title={t('settings.permissions')}
            subtitle={`${permissions.length}`}
          />
        </SectionContainer>

        <SectionContainer title={t('settings.language')} solidBody>
          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="settings" size={18} color={colors.action} />
              </View>
            }
            title={t('settings.language')}
            subtitle={
              language === 'en' ? t('settings.switchToArabic') : t('settings.switchToEnglish')
            }
            onPress={() => {
              void changeLanguage(language === 'en' ? 'ar' : 'en');
            }}
          />

          <View className="h-px bg-line ms-14" />

          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="bell" size={18} color={colors.info} />
              </View>
            }
            title={t('settings.notificationsCenter')}
            onPress={() => router.push('/(app)/notifications')}
          />

          <View className="h-px bg-line ms-14" />

          <ListRow
            leading={
              <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                <Icon name="refresh" size={18} color={colors.success} />
              </View>
            }
            title={t('settings.syncDiagnostics')}
            trailing={
              queuedCount > 0 ? (
                <StatusBadge status="warning" variant="count" count={queuedCount} />
              ) : undefined
            }
            onPress={() => router.push('/(app)/sync')}
          />
        </SectionContainer>

        <SectionContainer title={t('settings.environment')} solidBody>
          <ListRow
            title={t('settings.networkStatus')}
            subtitle={isOnline ? t('sync.synced') : t('sync.offline')}
            trailing={
              <StatusBadge
                status={isOnline ? 'onTrack' : 'atRisk'}
                label={isOnline ? t('sync.synced') : t('sync.offline')}
                size="compact"
              />
            }
          />
          <View className="h-px bg-line ms-4" />
          <ListRow title={t('settings.apiUrl')} subtitle={apiHost} />
        </SectionContainer>

        <SolidSurface style={{ padding: 14 }}>
          <Text variant="caption" tone="muted">
            {t('auth.switchAccountNote')}
          </Text>
        </SolidSurface>

        <Button
          label={t('action.signOut')}
          variant="destructive"
          onPress={() => setSignOutDialogOpen(true)}
        />
      </ScrollView>

      <Dialog
        visible={signOutDialogOpen}
        onClose={() => setSignOutDialogOpen(false)}
        title={t('settings.signOutConfirmTitle')}
        description={t('settings.signOutConfirmBody')}
        confirmLabel={t('action.signOut')}
        cancelLabel={t('action.cancel')}
        destructive
        onConfirm={() => {
          void authSession.logout();
        }}
      />
    </View>
  );
}
