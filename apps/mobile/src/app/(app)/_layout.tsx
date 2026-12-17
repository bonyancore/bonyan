import { Redirect, Stack } from 'expo-router';
import { View } from 'react-native';

import { useAuthStore } from '@/core/auth/session-store';
import { colors } from '@/design/tokens';
import { AppDrawerModal } from '@/features/navigation/AppDrawerModal';
import { QuickCreateSheet } from '@/features/navigation/QuickCreateSheet';

export default function ProtectedAppLayout() {
  const status = useAuthStore((s) => s.status);

  if (status !== 'authenticated') {
    return <Redirect href="/(auth)/login" />;
  }

  return (
    <View className="flex-1" style={{ backgroundColor: colors.background }}>
      <Stack
        screenOptions={{
          headerShown: false,
          contentStyle: { backgroundColor: colors.background },
        }}
      />
      <QuickCreateSheet />
      <AppDrawerModal />
    </View>
  );
}
