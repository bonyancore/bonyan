import assert from 'node:assert/strict';
import { beforeEach, describe, it } from 'node:test';

import { ApiError, NetworkError } from '../../api/client';
import type { UserProfileResponse } from '../../api/contracts';
import { createSessionController, useAuthStore } from '../session-store';
import type { TokenStorageAdapter } from '../token-storage';

function createMemoryTokenStorage(): TokenStorageAdapter {
  let access: string | null = null;
  let refresh: string | null = null;
  return {
    async getAccessToken() {
      return access;
    },
    async getRefreshToken() {
      return refresh;
    },
    async setTokens(a, r) {
      access = a;
      refresh = r;
    },
    async clearTokens() {
      access = null;
      refresh = null;
    },
  };
}

const userA: UserProfileResponse = {
  id: 'u1',
  tenantId: 't1',
  email: 'foreman@company-a.com',
  fullNameAr: 'عمر',
  fullNameEn: 'Omar',
  phone: null,
  jobTitle: 'Site Foreman',
  status: 'active',
  locale: 'ar',
  numerals: 'western',
  calendarPref: 'gregorian',
  timeZone: 'Africa/Cairo',
  mfaEnabled: false,
  lastLoginAt: null,
  roles: ['foreman'],
  permissions: ['core.project.view'],
};

describe('createSessionController', () => {
  let storage: TokenStorageAdapter;
  let cacheClearedCount = 0;

  beforeEach(() => {
    storage = createMemoryTokenStorage();
    cacheClearedCount = 0;
    useAuthStore.setState({
      status: 'bootstrapping',
      user: null,
      pendingRedirect: null,
      bootstrapError: null,
      sessionNotice: null,
    });
  });

  it('transitions to unauthenticated when no tokens exist on bootstrap', async () => {
    const controller = createSessionController(storage, {
      login: async () => ({ accessToken: 'a', refreshToken: 'r', expiresIn: 900, tokenType: 'Bearer' }),
      refresh: async () => ({ accessToken: 'a2', refreshToken: 'r2', expiresIn: 900, tokenType: 'Bearer' }),
      logout: async () => {},
      getMe: async () => userA,
      clearCache: () => {
        cacheClearedCount += 1;
      },
    });

    await controller.bootstrap();
    assert.equal(useAuthStore.getState().status, 'unauthenticated');
    assert.equal(useAuthStore.getState().user, null);
  });

  it('restores authenticated session across app restart when tokens are valid', async () => {
    await storage.setTokens('access-1', 'refresh-1');
    const controller = createSessionController(storage, {
      login: async () => ({ accessToken: 'a', refreshToken: 'r', expiresIn: 900, tokenType: 'Bearer' }),
      refresh: async () => ({ accessToken: 'a2', refreshToken: 'r2', expiresIn: 900, tokenType: 'Bearer' }),
      logout: async () => {},
      getMe: async () => userA,
      clearCache: () => {
        cacheClearedCount += 1;
      },
    });

    await controller.bootstrap();
    assert.equal(useAuthStore.getState().status, 'authenticated');
    assert.equal(useAuthStore.getState().user?.id, 'u1');
  });

  it('keeps tokens intact and surfaces bootstrapError when offline on restart', async () => {
    await storage.setTokens('access-1', 'refresh-1');
    const controller = createSessionController(storage, {
      login: async () => ({ accessToken: 'a', refreshToken: 'r', expiresIn: 900, tokenType: 'Bearer' }),
      refresh: async () => ({ accessToken: 'a2', refreshToken: 'r2', expiresIn: 900, tokenType: 'Bearer' }),
      logout: async () => {},
      getMe: async () => {
        throw new NetworkError('Offline');
      },
      clearCache: () => {
        cacheClearedCount += 1;
      },
    });

    await controller.bootstrap();
    assert.equal(useAuthStore.getState().status, 'bootstrapping');
    assert.equal(useAuthStore.getState().bootstrapError, 'Offline');
    assert.equal(await storage.getRefreshToken(), 'refresh-1');
  });

  it('clears tokens and sets session_expired when bootstrap gets 401', async () => {
    await storage.setTokens('access-1', 'refresh-1');
    const controller = createSessionController(storage, {
      login: async () => ({ accessToken: 'a', refreshToken: 'r', expiresIn: 900, tokenType: 'Bearer' }),
      refresh: async () => ({ accessToken: 'a2', refreshToken: 'r2', expiresIn: 900, tokenType: 'Bearer' }),
      logout: async () => {},
      getMe: async () => {
        throw new ApiError(401, { status: 401, title: 'Unauthorized' });
      },
      clearCache: () => {
        cacheClearedCount += 1;
      },
    });

    await controller.bootstrap();
    assert.equal(useAuthStore.getState().status, 'unauthenticated');
    assert.equal(useAuthStore.getState().sessionNotice, 'session_expired');
    assert.equal(await storage.getAccessToken(), null);
    assert.equal(await storage.getRefreshToken(), null);
  });

  it('clears tokens and cache on logout even if server logout fails', async () => {
    await storage.setTokens('access-1', 'refresh-1');
    const events: (string | null)[] = [];

    const controller = createSessionController(storage, {
      login: async () => ({ accessToken: 'a', refreshToken: 'r', expiresIn: 900, tokenType: 'Bearer' }),
      refresh: async () => ({ accessToken: 'a2', refreshToken: 'r2', expiresIn: 900, tokenType: 'Bearer' }),
      logout: async () => {
        throw new NetworkError('Offline');
      },
      getMe: async () => userA,
      clearCache: () => {
        cacheClearedCount += 1;
      },
    });

    controller.subscribe((u) => events.push(u?.id ?? null));
    await controller.logout();

    assert.equal(useAuthStore.getState().status, 'unauthenticated');
    assert.equal(await storage.getAccessToken(), null);
    assert.equal(await storage.getRefreshToken(), null);
    assert.ok(cacheClearedCount >= 1);
    assert.deepEqual(events, [null]);
  });
});
