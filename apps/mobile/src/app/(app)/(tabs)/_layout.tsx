import { Tabs } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { StyleSheet, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { GlassSurface, Icon, type IconName, PressableScale, Text } from '@/components/ui';
import { colors, layout } from '@/design/tokens';
import { useNotificationUnreadCountQuery } from '@/features/notifications/queries';

type FieldTabBarProps = {
  state: {
    index: number;
    routes: { key: string; name: string; params?: object }[];
  };
  descriptors: Record<string, { options: { title?: string } }>;
  emitter: {
    emit: (options: {
      type: 'tabPress';
      target: string;
      canPreventDefault: true;
    }) => { defaultPrevented: boolean };
  };
  navigateToTab: (routeKey: string) => void;
};

const TAB_ICONS: Record<string, IconName> = {
  index: 'home',
  projects: 'projects',
  inbox: 'bell',
  settings: 'settings',
};

function FieldTabBar({ state, descriptors, emitter, navigateToTab }: FieldTabBarProps) {
  const insets = useSafeAreaInsets();
  const unreadQuery = useNotificationUnreadCountQuery();
  const unreadCount = unreadQuery.data?.unreadCount ?? 0;

  return (
    <View
      pointerEvents="box-none"
      style={[styles.root, { bottom: insets.bottom + layout.tabBarOffset }]}
    >
      <GlassSurface
        material="navigation"
        radius={layout.tabBarHeight / 2}
        style={styles.bar}
      >
        <View style={styles.row} accessibilityRole="tablist">
          {state.routes.map((route, index) => {
            const { options } = descriptors[route.key];
            const label =
              typeof options.title === 'string' ? options.title : route.name;
            const focused = state.index === index;
            const iconName = TAB_ICONS[route.name] ?? 'home';

            const onPress = () => {
              const event = emitter.emit({
                type: 'tabPress',
                target: route.key,
                canPreventDefault: true,
              });
              if (!focused && !event.defaultPrevented) {
                navigateToTab(route.key);
              }
            };

            return (
              <PressableScale
                key={route.key}
                haptic
                onPress={onPress}
                accessibilityRole="tab"
                accessibilityLabel={label}
                accessibilityState={{ selected: focused }}
                style={[styles.tab, focused && styles.activeTab]}
              >
                <Icon
                  name={iconName}
                  size={layout.icon.lg}
                  color={focused ? colors.action : colors.foregroundSoft}
                  strokeWidth={focused ? 2.2 : 1.8}
                />
                {focused ? (
                  <Text
                    variant="label"
                    tone="action"
                    numberOfLines={1}
                    style={{ fontWeight: '600' }}
                  >
                    {label}
                  </Text>
                ) : null}
                {route.name === 'inbox' && unreadCount > 0 ? (
                  <View
                    style={{
                      minWidth: 16,
                      height: 16,
                      borderRadius: 8,
                      paddingHorizontal: 4,
                      backgroundColor: colors.action,
                      alignItems: 'center',
                      justifyContent: 'center',
                    }}
                  >
                    <Text variant="caption" tone="onAction" style={{ fontSize: 10, fontWeight: '700' }}>
                      {unreadCount > 99 ? '99+' : unreadCount}
                    </Text>
                  </View>
                ) : null}
              </PressableScale>
            );
          })}
        </View>
      </GlassSurface>
    </View>
  );
}

export default function TabsLayout() {
  const { t } = useTranslation();

  return (
    <Tabs
      tabBar={(props) => <FieldTabBar {...props} />}
      screenOptions={{
        headerShown: false,
        sceneStyle: { backgroundColor: colors.background },
      }}
    >
      <Tabs.Screen
        name="index"
        options={{
          title: t('nav.home'),
        }}
      />
      <Tabs.Screen
        name="projects"
        options={{
          title: t('nav.projects'),
        }}
      />
      <Tabs.Screen
        name="inbox"
        options={{
          title: t('inbox.title'),
        }}
      />
      <Tabs.Screen
        name="settings"
        options={{
          title: t('nav.settings'),
        }}
      />
    </Tabs>
  );
}

const styles = StyleSheet.create({
  root: {
    position: 'absolute',
    start: layout.gutter,
    end: layout.gutter,
  },
  bar: {
    height: layout.tabBarHeight,
    borderRadius: layout.tabBarHeight / 2,
    overflow: 'hidden',
  },
  row: {
    flex: 1,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-around',
    paddingHorizontal: 8,
  },
  tab: {
    minWidth: layout.touchTarget,
    height: layout.touchTarget,
    borderRadius: layout.touchTarget / 2,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    gap: 8,
    paddingHorizontal: 14,
  },
  activeTab: {
    backgroundColor: 'rgba(255, 255, 255, 0.10)',
    borderWidth: 1,
    borderColor: colors.lineFocus,
    paddingHorizontal: 16,
  },
});
