import { QueryClientProvider } from '@tanstack/react-query';
import { type PropsWithChildren, useEffect } from 'react';
import { StyleSheet, View } from 'react-native';
import { GestureHandlerRootView } from 'react-native-gesture-handler';
import { SafeAreaProvider } from 'react-native-safe-area-context';

import { queryClient } from '@/core/query/client';
import { subscribeOnlineManager } from '@/core/query/online';
import { colors } from '@/design/tokens';
import { authSession } from '@/features/auth/session';

export function AppProviders({ children }: PropsWithChildren) {
  useEffect(() => {
    const unsubscribeNetwork = subscribeOnlineManager();
    void authSession.bootstrap();

    return () => {
      unsubscribeNetwork();
    };
  }, []);

  return (
    <GestureHandlerRootView style={styles.root}>
      <SafeAreaProvider>
        <QueryClientProvider client={queryClient}>
          <View style={styles.appContainer}>{children}</View>
        </QueryClientProvider>
      </SafeAreaProvider>
    </GestureHandlerRootView>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.background },
  appContainer: { flex: 1, backgroundColor: colors.background },
});
