import { Tabs } from 'expo-router';
import { useTranslation } from 'react-i18next';

import { colors } from '@/design/tokens';
import { AppShell } from '@/features/shell/AppShell';

export default function TabsLayout() {
  const { t } = useTranslation();

  return (
    <AppShell>
      <Tabs
        tabBar={() => null}
        screenOptions={{
          headerShown: false,
          sceneStyle: { backgroundColor: colors.background },
        }}
      >
        <Tabs.Screen name="index" options={{ title: t('nav.home') }} />
        <Tabs.Screen name="projects" options={{ title: t('nav.projects') }} />
        <Tabs.Screen name="settings" options={{ title: t('nav.settings') }} />
      </Tabs>
    </AppShell>
  );
}
