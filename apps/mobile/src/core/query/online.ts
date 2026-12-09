import { onlineManager } from '@tanstack/react-query';
import * as Network from 'expo-network';

function isNetworkOnline(state: Pick<Network.NetworkState, 'isConnected' | 'isInternetReachable'>): boolean {
  if (state.isConnected === false) {
    return false;
  }
  if (state.isInternetReachable === false) {
    return false;
  }
  return true;
}

/**
 * Connects TanStack Query's `onlineManager` to `expo-network`.
 * Returns an unsubscribe cleanup function.
 */
export function subscribeOnlineManager(): () => void {
  let active = true;

  Network.getNetworkStateAsync()
    .then((state) => {
      if (active) {
        onlineManager.setOnline(isNetworkOnline(state));
      }
    })
    .catch(() => {
      // Leave current state unchanged if network state query fails.
    });

  const subscription = Network.addNetworkStateListener((state) => {
    onlineManager.setOnline(isNetworkOnline(state));
  });

  return () => {
    active = false;
    subscription.remove();
  };
}

export function useOnlineStatus(): boolean {
  const networkState = Network.useNetworkState();
  return isNetworkOnline(networkState);
}
