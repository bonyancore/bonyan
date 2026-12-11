import { usePathname, useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import { FloatingTabBar, type TabItem } from '@/components/ui';
import { useEntitlement, usePermissions } from '@/features/auth/usePermissions';

import { CreateSheet } from './CreateSheet';
import { SHELL_TABS } from './tabs';
import { visibleCreateActions, visibleTabs } from './visibility';

export function AppShell({ children }: { children: React.ReactNode }) {
  const { t } = useTranslation();
  const router = useRouter();
  const pathname = usePathname();
  const permissions = usePermissions();
  const planning = useEntitlement('planning');
  const [createOpen, setCreateOpen] = useState(false);

  const tabs: TabItem[] = visibleTabs(permissions.permissions).map((tab) => ({
    key: tab.key,
    label: t(tab.labelKey as never),
    icon: tab.icon,
  }));

  const activeKey =
    SHELL_TABS.find((tab) => tab.key !== 'home' && pathname.includes(tab.key))?.key ?? 'home';

  const canCreate =
    visibleCreateActions(permissions.permissions, (code) =>
      code === 'planning' ? planning.isEnabled : false,
    ).length > 0;

  return (
    <View className="flex-1">
      {children}
      <FloatingTabBar
        tabs={tabs}
        activeKey={activeKey}
        createLabel={t('create.title')}
        onSelect={(key) => {
          const tab = SHELL_TABS.find((item) => item.key === key);
          if (tab) {
            router.navigate(tab.route as never);
          }
        }}
        onCreate={() => {
          if (canCreate) {
            setCreateOpen(true);
          }
        }}
      />
      <CreateSheet visible={createOpen} onClose={() => setCreateOpen(false)} />
    </View>
  );
}
