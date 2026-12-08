import { Redirect, Stack } from 'expo-router';

import { useAuthStore } from '@/core/auth/session-store';
import { colors } from '@/design/tokens';

export default function ProtectedAppLayout() {
  const status = useAuthStore((s) => s.status);

  if (status !== 'authenticated') {
    return <Redirect href="/(auth)/login" />;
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
