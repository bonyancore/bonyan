import { Redirect, Stack } from 'expo-router';

import { useAuthStore } from '@/core/auth/session-store';
import { colors } from '@/design/tokens';

export default function AuthGroupLayout() {
  const status = useAuthStore((s) => s.status);

  if (status === 'authenticated') {
    return <Redirect href="/(app)/(tabs)" />;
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
