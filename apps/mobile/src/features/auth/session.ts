import { createSessionController } from '@/core/auth/session-store';
import { tokenStorage } from '@/core/auth/token-storage';
import { queryClient } from '@/core/query/client';
import { useFieldContextStore } from '@/features/context/store';
import { usePrDraftStore } from '@/features/procurement/draft-store';

import {
  fetchCurrentUser,
  loginWithPassword,
  logoutFromServer,
  refreshAuthTokens,
} from './api';

export const authSession = createSessionController(tokenStorage, {
  login: loginWithPassword,
  refresh: (refreshToken) => refreshAuthTokens({ refreshToken }),
  logout: logoutFromServer,
  getMe: () => fetchCurrentUser(),
  clearCache: () => {
    queryClient.clear();
  },
});

authSession.subscribe((user) => {
  useFieldContextStore.getState().reconcileWithSession(user);
  usePrDraftStore.getState().reconcileWithSession(user?.tenantId ?? null, user?.id ?? null);
});
