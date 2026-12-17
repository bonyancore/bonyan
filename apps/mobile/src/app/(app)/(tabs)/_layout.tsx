import { Tabs } from 'expo-router';
import { useTranslation } from 'react-i18next';

import { FloatingTabBar, type TabItem } from '@/components/ui';
import { colors } from '@/design/tokens';
import { useValidatedFieldContext } from '@/features/context/queries';
import { canAnyPermission, useNavShellStore } from '@/features/navigation/shell-store';
import { useApprovalBacklogQuery } from '@/features/reporting/queries';

type CustomTabBarProps = {
  state: {
    index: number;
    routes: { key: string; name: string }[];
  };
  navigation: {
    emit: (options: {
      type: 'tabPress';
      target: string;
      canPreventDefault: true;
    }) => { defaultPrevented: boolean };
    navigate: (routeName: string) => void;
  };
};

function ObsidianTabBar({ state, navigation }: CustomTabBarProps) {
  const { t } = useTranslation();
  const setQuickCreateOpen = useNavShellStore((s) => s.setQuickCreateOpen);
  const ctx = useValidatedFieldContext();
  const canViewBacklog = canAnyPermission(
    ctx.effectivePermissions,
    ['reporting.approval_backlog.view', 'platform.approval.view_all', 'platform.approval.decide'],
    false,
  );
  const backlogQuery = useApprovalBacklogQuery(ctx.activeProjectId, canViewBacklog);
  const pendingCount = backlogQuery.data?.length ?? 0;

  const activeRouteName = state.routes[state.index]?.name ?? 'index';

  const tabs: TabItem[] = [
    { key: 'index', label: t('nav.home'), icon: 'home' },
    { key: 'projects', label: t('nav.projects'), icon: 'projects' },
    { key: 'tasks', label: t('nav.tasks'), icon: 'tasks' },
    {
      key: 'approvals',
      label: t('nav.approvals'),
      icon: 'approvals',
      badge: pendingCount > 0 ? pendingCount : undefined,
    },
  ];

  return (
    <FloatingTabBar
      tabs={tabs}
      activeKey={activeRouteName === 'settings' ? 'index' : activeRouteName}
      createLabel={t('nav.create')}
      onCreate={() => setQuickCreateOpen(true)}
      onSelect={(tabKey) => {
        const targetRoute = state.routes.find((r) => r.name === tabKey);
        if (!targetRoute) return;
        const event = navigation.emit({
          type: 'tabPress',
          target: targetRoute.key,
          canPreventDefault: true,
        });
        if (activeRouteName !== tabKey && !event.defaultPrevented) {
          navigation.navigate(tabKey);
        }
      }}
    />
  );
}

export default function TabsLayout() {
  const { t } = useTranslation();

  return (
    <Tabs
      tabBar={(props) => <ObsidianTabBar {...(props as unknown as CustomTabBarProps)} />}
      screenOptions={{
        headerShown: false,
        sceneStyle: { backgroundColor: colors.background },
      }}
    >
      <Tabs.Screen name="index" options={{ title: t('nav.home') }} />
      <Tabs.Screen name="projects" options={{ title: t('nav.projects') }} />
      <Tabs.Screen name="tasks" options={{ title: t('nav.tasks') }} />
      <Tabs.Screen name="approvals" options={{ title: t('nav.approvals') }} />
      <Tabs.Screen name="settings" options={{ title: t('nav.settings'), href: null }} />
    </Tabs>
  );
}
