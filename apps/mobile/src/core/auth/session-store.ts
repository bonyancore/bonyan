import { create } from 'zustand';

import { ApiError, configureApiAuth, NetworkError, resetApiAuth } from '@/core/api/client';
import type { AuthTokenResponse, LoginRequest, UserProfileResponse } from '@/core/api/contracts';
import type { TokenStorageAdapter } from '@/core/auth/token-storage';

export type AuthStatus = 'bootstrapping' | 'authenticated' | 'unauthenticated';

export interface AuthTransportDeps {
  login: (req: LoginRequest) => Promise<AuthTokenResponse>;
  refresh: (refreshToken: string) => Promise<AuthTokenResponse>;
  logout: () => Promise<void>;
  getMe: () => Promise<UserProfileResponse>;
  clearCache: () => void;
}

export type SessionLifecycleListener = (user: UserProfileResponse | null) => void;

export interface AuthSessionState {
  status: AuthStatus;
  user: UserProfileResponse | null;
  pendingRedirect: string | null;
  bootstrapError: string | null;
  sessionNotice: string | null;
  setPendingRedirect: (path: string | null) => void;
  consumePendingRedirect: () => string | null;
  clearSessionNotice: () => void;
}

export const useAuthStore = create<AuthSessionState>((set, get) => ({
  status: 'bootstrapping',
  user: null,
  pendingRedirect: null,
  bootstrapError: null,
  sessionNotice: null,
  setPendingRedirect: (path) => set({ pendingRedirect: path }),
  consumePendingRedirect: () => {
    const target = get().pendingRedirect;
    if (target !== null) {
      set({ pendingRedirect: null });
    }
    return target;
  },
  clearSessionNotice: () => set({ sessionNotice: null }),
}));

export function createSessionController(
  storage: TokenStorageAdapter,
  transport: AuthTransportDeps,
) {
  const listeners = new Set<SessionLifecycleListener>();
  let bootstrapPromise: Promise<void> | null = null;

  const notifyListeners = (user: UserProfileResponse | null) => {
    for (const listener of listeners) {
      listener(user);
    }
  };

  const wireApiClient = () => {
    configureApiAuth(
      () => storage.getAccessToken(),
      () => refreshSession(),
      () => expireSession(),
    );
  };

  const clearSessionState = async (notice: string | null = null) => {
    await storage.clearTokens();
    transport.clearCache();
    notifyListeners(null);
    useAuthStore.setState({
      status: 'unauthenticated',
      user: null,
      bootstrapError: null,
      sessionNotice: notice,
    });
  };

  const expireSession = async () => {
    await clearSessionState('session_expired');
  };

  const refreshSession = async (): Promise<string | null> => {
    const currentRefreshToken = await storage.getRefreshToken();
    if (!currentRefreshToken) {
      return null;
    }

    try {
      const tokens = await transport.refresh(currentRefreshToken);
      await storage.setTokens(tokens.accessToken, tokens.refreshToken);
      return tokens.accessToken;
    } catch (error) {
      if (error instanceof NetworkError) {
        throw error;
      }
      await storage.clearTokens();
      return null;
    }
  };

  const bootstrap = async (): Promise<void> => {
    if (bootstrapPromise) {
      return bootstrapPromise;
    }

    bootstrapPromise = (async () => {
      wireApiClient();
      useAuthStore.setState({ status: 'bootstrapping', bootstrapError: null });

      const [accessToken, refreshToken] = await Promise.all([
        storage.getAccessToken(),
        storage.getRefreshToken(),
      ]);

      if (!accessToken && !refreshToken) {
        await clearSessionState(null);
        return;
      }

      try {
        const user = await transport.getMe();
        notifyListeners(user);
        useAuthStore.setState({
          status: 'authenticated',
          user,
          bootstrapError: null,
          sessionNotice: null,
        });
      } catch (error) {
        if (error instanceof NetworkError) {
          // Keep SecureStore tokens intact when offline or timed out during cold start.
          useAuthStore.setState({
            status: 'bootstrapping',
            bootstrapError: error.message,
          });
          return;
        }
        if (error instanceof ApiError && (error.status === 401 || error.status === 403)) {
          await clearSessionState('session_expired');
          return;
        }
        await clearSessionState(null);
      }
    })().finally(() => {
      bootstrapPromise = null;
    });

    return bootstrapPromise;
  };

  const login = async (request: LoginRequest): Promise<UserProfileResponse> => {
    wireApiClient();

    // Always clear any previous tenant/account cache before authenticating a new session.
    transport.clearCache();
    notifyListeners(null);

    const tokenResult = await transport.login(request);
    await storage.setTokens(tokenResult.accessToken, tokenResult.refreshToken);

    const user = await transport.getMe();
    notifyListeners(user);
    useAuthStore.setState({
      status: 'authenticated',
      user,
      bootstrapError: null,
      sessionNotice: null,
    });
    return user;
  };

  const logout = async (): Promise<void> => {
    try {
      const token = await storage.getAccessToken();
      if (token) {
        await transport.logout();
      }
    } catch {
      // Logout must always clear local tokens and state even if offline or token already expired.
    } finally {
      await clearSessionState(null);
      resetApiAuth();
      wireApiClient();
    }
  };

  const subscribe = (listener: SessionLifecycleListener): (() => void) => {
    listeners.add(listener);
    return () => {
      listeners.delete(listener);
    };
  };

  return {
    bootstrap,
    login,
    logout,
    refreshSession,
    expireSession,
    subscribe,
  };
}
