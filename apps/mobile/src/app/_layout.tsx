import '@/global.css';
import '@/core/i18n';

import { useFonts } from 'expo-font';
import {
  Stack,
  useGlobalSearchParams,
  usePathname,
  useRouter,
  useSegments,
} from 'expo-router';
import * as SplashScreen from 'expo-splash-screen';
import { StatusBar } from 'expo-status-bar';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { ActivityIndicator, Platform, View } from 'react-native';

import { Button, ErrorState, Text } from '@/components/ui';
import { useAuthStore } from '@/core/auth/session-store';
import { ensureDirection } from '@/core/i18n/direction';
import { usePreferences } from '@/core/preferences/store';
import { AppProviders } from '@/core/providers/AppProviders';
import { fontSources } from '@/design/fonts';
import { colors } from '@/design/tokens';
import { authSession } from '@/features/auth/session';

if (Platform.OS !== 'web') {
  SplashScreen.preventAutoHideAsync().catch(() => {});
}

function buildTargetPath(
  pathname: string,
  params: Record<string, string | string[] | undefined>,
): string | null {
  if (!pathname || pathname === '/' || pathname.startsWith('/login')) {
    return null;
  }
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value === undefined) continue;
    if (Array.isArray(value)) {
      for (const item of value) {
        search.append(key, item);
      }
    } else {
      search.append(key, value);
    }
  }
  const qs = search.toString();
  return qs ? `${pathname}?${qs}` : pathname;
}

function AuthRouteGate() {
  const { t } = useTranslation();
  const router = useRouter();
  const segments = useSegments();
  const pathname = usePathname();
  const params = useGlobalSearchParams();

  const status = useAuthStore((s) => s.status);
  const bootstrapError = useAuthStore((s) => s.bootstrapError);
  const setPendingRedirect = useAuthStore((s) => s.setPendingRedirect);
  const consumePendingRedirect = useAuthStore((s) => s.consumePendingRedirect);

  const inAuthGroup = segments[0] === '(auth)';

  useEffect(() => {
    if (status === 'bootstrapping') {
      return;
    }

    if (status === 'unauthenticated' && !inAuthGroup) {
      const target = buildTargetPath(
        pathname,
        params as Record<string, string | string[] | undefined>,
      );
      if (target) {
        setPendingRedirect(target);
      }
      router.replace('/(auth)/login');
      return;
    }

    if (status === 'authenticated' && inAuthGroup) {
      const target = consumePendingRedirect();
      router.replace((target ?? '/(app)/(tabs)') as never);
    }
  }, [
    status,
    inAuthGroup,
    pathname,
    params,
    router,
    setPendingRedirect,
    consumePendingRedirect,
  ]);

  if (status === 'bootstrapping') {
    if (bootstrapError) {
      return (
        <View
          className="flex-1 items-center justify-center px-5"
          style={{ backgroundColor: colors.background }}
        >
          <View className="w-full max-w-md gap-4">
            <ErrorState
              title={t('auth.bootstrapOfflineTitle')}
              subtitle={t('auth.bootstrapOfflineSubtitle')}
              retryLabel={t('action.retry')}
              onRetry={() => {
                void authSession.bootstrap();
              }}
            />
            <Button
              label={t('action.signOut')}
              variant="secondary"
              onPress={() => {
                void authSession.logout();
              }}
            />
          </View>
        </View>
      );
    }

    return (
      <View
        className="flex-1 items-center justify-center gap-4 px-5"
        style={{ backgroundColor: colors.background }}
      >
        <ActivityIndicator size="large" color={colors.action} />
        <Text variant="footnote" tone="soft">
          {t('auth.bootstrapping')}
        </Text>
      </View>
    );
  }

  return (
    <Stack
      screenOptions={{
        headerShown: false,
        contentStyle: { backgroundColor: colors.background },
      }}
    />
  );
}

export default function RootLayout() {
  const [fontsLoaded, fontError] = useFonts(fontSources);
  const language = usePreferences((state) => state.language);

  useEffect(() => {
    ensureDirection(language);
  }, [language]);

  useEffect(() => {
    if (fontsLoaded || fontError) {
      if (Platform.OS !== 'web') {
        SplashScreen.hideAsync().catch(() => {});
      }
    }
  }, [fontsLoaded, fontError]);

  if (!fontsLoaded && !fontError && Platform.OS !== 'web') return null;

  return (
    <AppProviders>
      <StatusBar style="light" />
      <AuthRouteGate />
    </AppProviders>
  );
}
