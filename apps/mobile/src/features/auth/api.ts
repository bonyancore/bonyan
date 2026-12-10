import type {
  AuthTokenResponse,
  EntitlementSnapshotDto,
  LoginRequest,
  MePermissionsResponse,
  RefreshTokenRequest,
  UserProfileResponse,
} from '@/core/api/contracts';
import { openapiRequest } from '@/core/api/openapi';

export async function loginWithPassword(
  body: LoginRequest,
  signal?: AbortSignal,
): Promise<AuthTokenResponse> {
  const { data } = await openapiRequest<'/api/v1/platform/auth/login', 'post', AuthTokenResponse>(
    '/api/v1/platform/auth/login',
    'post',
    {
      body,
      skipAuth: true,
      signal,
    },
  );
  return data;
}

export async function refreshAuthTokens(
  body: RefreshTokenRequest,
  signal?: AbortSignal,
): Promise<AuthTokenResponse> {
  const { data } = await openapiRequest<'/api/v1/platform/auth/refresh', 'post', AuthTokenResponse>(
    '/api/v1/platform/auth/refresh',
    'post',
    {
      body,
      skipAuth: true,
      signal,
    },
  );
  return data;
}

export async function logoutFromServer(): Promise<void> {
  await openapiRequest('/api/v1/platform/auth/logout', 'post');
}

export async function fetchCurrentUser(signal?: AbortSignal): Promise<UserProfileResponse> {
  const { data } = await openapiRequest<'/api/v1/platform/auth/me', 'get', UserProfileResponse>(
    '/api/v1/platform/auth/me',
    'get',
    { signal },
  );
  return data;
}

export async function fetchMyPermissions(
  projectId?: string,
  signal?: AbortSignal,
): Promise<MePermissionsResponse> {
  const { data } = await openapiRequest('/api/v1/platform/me/permissions', 'get', {
    query: projectId ? { projectId } : undefined,
    signal,
  });
  return data;
}

export async function fetchMyEntitlements(signal?: AbortSignal): Promise<EntitlementSnapshotDto> {
  const { data } = await openapiRequest('/api/v1/platform/entitlements/me', 'get', {
    signal,
  });
  return data;
}
