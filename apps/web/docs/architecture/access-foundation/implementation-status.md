# Bonyan Web — Access Foundation Implementation Status

## 1. Completed Functionality
- **Authentication & BFF Session Lifecycle**:
  - `POST /api/auth/login`, `POST /api/auth/refresh`, `POST /api/auth/logout` BFF route handlers storing `refreshToken` in an `HttpOnly`, `SameSite=Lax` cookie (`bonyan_refresh_token`).
  - In-memory `accessToken` in `useAuthStore` (`src/features/auth/store.ts`), deduplicated refresh (`inFlightBffRefresh` in `src/features/auth/api.ts`), and `AuthProvider` / `RequireAuth` (`src/features/auth/`).
  - Edge cookie presence guard in `src/proxy.ts` redirecting unauthenticated `(app)` requests to `/<locale>/login?next=...`.
- **Security Hardening**:
  - Open-redirect protection (`getSafeRedirectPath` in `src/lib/security/safe-redirect.ts`).
  - Same-origin CSRF guard (`assertSameOrigin` in `src/lib/security/bff-origin.ts`) on all `/api/auth/*` mutations.
- **Tenancy & Authorization Boundaries**:
  - `src/features/tenancy/` (`tenantQueryKey`, `useCurrentTenant`).
  - `src/features/authorization/` (`hasPermission`, `hasAnyPermission`, `useCan`, `useCanAny`).
- **Roles, Permissions, Limits & User-Role Assignment**:
  - Dynamic Permission Matrix (`src/features/roles/roles-admin.tsx`) driven by `GET /api/v1/platform/permissions`, `GET /api/v1/platform/roles`, and `GET /api/v1/platform/roles/{id}`.
  - Role Permission & Limits Editor (`src/features/roles/role-editor-drawer.tsx`) wired to `PUT /api/v1/platform/roles/{id}/permissions` and `PUT /api/v1/platform/roles/{id}/limits`.
  - User-Role Assignment (`src/features/roles/user-roles-admin.tsx` at `/system/users`) wired to `PUT /api/v1/platform/users/{id}/roles`.
- **Notification Inbox**:
  - Keyset-paginated inbox, unread count badge in `top-bar.tsx`, mark read, archive, and mark-all-read (`src/features/notifications/`).

## 2. Implemented API Endpoints
- `POST /api/v1/platform/auth/login`, `refresh`, `logout`, `GET /api/v1/platform/auth/me`
- `GET /api/v1/platform/permissions`
- `GET /POST /api/v1/platform/roles`, `GET /DELETE /api/v1/platform/roles/{id}`
- `PUT /api/v1/platform/roles/{id}/permissions`, `PUT /api/v1/platform/roles/{id}/limits`
- `PUT /api/v1/platform/users/{id}/roles`
- `GET /api/v1/platform/notifications/inbox`, `unread-count`, `POST .../read`, `.../archive`, `read-all`

## 3. Missing Backend Dependencies (Not Mocked)
- **User Directory (`GET /api/v1/platform/users`)**: Not exposed in `contracts/openapi/v1.d.ts`; `/system/users` accepts a User ID (UUID) directly.
- **Tenant Creation / Switching / Operator Auth**: No tenant-switching or self-serve tenant provisioning endpoints are exposed in `contracts/openapi/v1.d.ts`.

## 4. Verification
- `pnpm typecheck` (`tsc --noEmit`)
- `pnpm test` (`vitest run`)
- `pnpm lint` (`eslint`)
- `pnpm build` (`next build`)
