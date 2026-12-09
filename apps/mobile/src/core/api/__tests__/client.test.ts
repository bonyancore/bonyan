import assert from 'node:assert/strict';
import { afterEach, beforeEach, describe, it } from 'node:test';

import {
  ApiError,
  apiRequest,
  configureApiAuth,
  NetworkError,
  resetApiAuth,
  serializeQuery,
} from '../client';
import { getApiBaseUrl, resolveLocalhostToExpoHost } from '../config';

const originalFetch = globalThis.fetch;
const originalEnv = { ...process.env };

function jsonResponse(body: unknown, status = 200, headers: Record<string, string> = {}) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json', ...headers },
  });
}

describe('getApiBaseUrl', () => {
  afterEach(() => {
    process.env = { ...originalEnv };
  });

  it('fails fast in production when EXPO_PUBLIC_API_URL is missing', () => {
    process.env.NODE_ENV = 'production';
    delete process.env.EXPO_PUBLIC_API_URL;
    assert.throws(() => getApiBaseUrl(), /EXPO_PUBLIC_API_URL is required/);
  });

  it('fails fast in production when EXPO_PUBLIC_API_URL targets localhost', () => {
    process.env.NODE_ENV = 'production';
    process.env.EXPO_PUBLIC_API_URL = 'http://localhost:5045';
    assert.throws(() => getApiBaseUrl(), /cannot target localhost/);
  });

  it('returns trimmed HTTPS URL in production', () => {
    process.env.NODE_ENV = 'production';
    process.env.EXPO_PUBLIC_API_URL = 'https://api.bonyan.example///';
    assert.equal(getApiBaseUrl(), 'https://api.bonyan.example');
  });

  it('uses the Expo development host when the configured URL points to localhost', () => {
    assert.equal(
      resolveLocalhostToExpoHost(
        'http://localhost:5045',
        '192.168.1.42:8081',
      ),
      'http://192.168.1.42:5045',
    );
  });
});

describe('serializeQuery', () => {
  it('serializes primitives and arrays while skipping nullish values', () => {
    assert.equal(
      serializeQuery({ q: 'cement', status: ['active', 'setup'], empty: undefined, nil: null }),
      '?q=cement&status=active&status=setup',
    );
    assert.equal(serializeQuery({}), '');
  });
});

describe('apiRequest', () => {
  beforeEach(() => {
    process.env.NODE_ENV = 'test';
    process.env.EXPO_PUBLIC_API_URL = 'https://api.test.local';
    resetApiAuth();
  });

  afterEach(() => {
    globalThis.fetch = originalFetch;
    process.env = { ...originalEnv };
    resetApiAuth();
  });

  it('sends X-Request-Id, bearer token, If-Match and parses ETag', async () => {
    let capturedHeaders: Headers | undefined;
    globalThis.fetch = (async (_url: string | URL | Request, init?: RequestInit) => {
      capturedHeaders = new Headers(init?.headers);
      return jsonResponse({ ok: true }, 200, { ETag: '"v2"' });
    }) as typeof fetch;

    configureApiAuth(() => 'tok-1');
    const res = await apiRequest<{ ok: boolean }>('/api/v1/test', { ifMatch: '"v1"' });

    assert.equal(res.data.ok, true);
    assert.equal(res.etag, '"v2"');
    assert.equal(capturedHeaders?.get('Authorization'), 'Bearer tok-1');
    assert.equal(capturedHeaders?.get('If-Match'), '"v1"');
    assert.ok(capturedHeaders?.get('X-Request-Id'));
  });

  it('handles 204 No Content without parsing JSON', async () => {
    globalThis.fetch = (async () => new Response(null, { status: 204 })) as typeof fetch;
    const res = await apiRequest<void>('/api/v1/platform/auth/logout', { method: 'POST' });
    assert.equal(res.data, undefined);
  });

  it('throws NetworkError on airplane mode / fetch failure', async () => {
    globalThis.fetch = (async () => {
      throw new TypeError('Network request failed');
    }) as typeof fetch;

    await assert.rejects(
      () => apiRequest('/api/v1/core/projects'),
      (err: unknown) => err instanceof NetworkError && !err.isTimeout && !err.isCancelled,
    );
  });

  it('throws NetworkError with isTimeout on timeout', async () => {
    globalThis.fetch = ((_url: string | URL | Request, init?: RequestInit) =>
      new Promise((_resolve, reject) => {
        init?.signal?.addEventListener('abort', () => {
          const abortErr = new Error('Aborted');
          abortErr.name = 'AbortError';
          reject(abortErr);
        });
      })) as typeof fetch;

    await assert.rejects(
      () => apiRequest('/api/v1/core/projects', { timeoutMs: 25 }),
      (err: unknown) => err instanceof NetworkError && err.isTimeout === true,
    );
  });

  it('coordinates concurrent 401s into a single-flight refresh', async () => {
    let token = 'expired-token';
    let refreshCalls = 0;

    globalThis.fetch = (async (_url: string | URL | Request, init?: RequestInit) => {
      const auth = new Headers(init?.headers).get('Authorization');
      if (auth === 'Bearer fresh-token') {
        return jsonResponse({ ok: true });
      }
      return jsonResponse({ title: 'Unauthorized', status: 401 }, 401);
    }) as typeof fetch;

    configureApiAuth(
      () => token,
      async () => {
        refreshCalls += 1;
        await new Promise((r) => setTimeout(r, 20));
        token = 'fresh-token';
        return token;
      },
    );

    const results = await Promise.all([
      apiRequest<{ ok: boolean }>('/a'),
      apiRequest<{ ok: boolean }>('/b'),
      apiRequest<{ ok: boolean }>('/c'),
    ]);

    assert.equal(refreshCalls, 1);
    assert.deepEqual(
      results.map((r) => r.data.ok),
      [true, true, true],
    );
  });

  it('calls onSessionExpired when refresh fails', async () => {
    let expiredCalled = false;
    globalThis.fetch = (async () =>
      jsonResponse({ title: 'Unauthorized', status: 401 }, 401)) as typeof fetch;

    configureApiAuth(
      () => 'expired',
      async () => null,
      () => {
        expiredCalled = true;
      },
    );

    await assert.rejects(
      () => apiRequest('/api/v1/platform/auth/me'),
      (err: unknown) => err instanceof ApiError && err.status === 401,
    );
    assert.equal(expiredCalled, true);
  });

  it('preserves session when refresh fails due to NetworkError', async () => {
    let expiredCalled = false;
    globalThis.fetch = (async () =>
      jsonResponse({ title: 'Unauthorized', status: 401 }, 401)) as typeof fetch;

    configureApiAuth(
      () => 'expired',
      async () => {
        throw new NetworkError('Offline');
      },
      () => {
        expiredCalled = true;
      },
    );

    await assert.rejects(
      () => apiRequest('/api/v1/platform/auth/me'),
      (err: unknown) => err instanceof NetworkError,
    );
    assert.equal(expiredCalled, false);
  });
});
