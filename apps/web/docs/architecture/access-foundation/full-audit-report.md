# Bonyan Web — Full Access Foundation Audit Report

**Date:** 2026-12-09  
**Branch:** `feat/web-phase1-auth-roles`  
**Sources Verified:** `contracts/openapi/v1.d.ts`, `backend/src/Modules/Platform/`, `apps/web/src/`

---

## 1. Executive Summary

| Domain | Backend / OpenAPI Status | Web Implementation Status | Gap Summary |
| --- | --- | --- | --- |
| **Platform Auth** | Exposed (`login`, `refresh`, `logout`, `me`) | **Implemented** (BFF `HttpOnly` cookie + in-memory token + `AuthProvider` + `proxy.ts`) | `OpenAPI` `200` responses have `content?: never`; Web normalizes `/me` at runtime. |
| **Platform RBAC** | Exposed (`permissions`, `roles`, `roles/{id}`, `permissions`, `limits`, `users/{id}/roles`, `projects/{projectId}/members`, `me/permissions`) | **Implemented** for Roles Matrix, Role CRUD, Permission/Limits Editor, User-Role Assignment | `GET /api/v1/platform/users` (user list) is missing in backend; `projects/{projectId}/members` & `me/permissions` not yet wired in Web. |
| **Platform Notifications** | Exposed (`inbox`, `unread-count`, `read`, `archive`, `read-all`, `preferences`, `templates`) | **Implemented** (Top-bar badge + keyset inbox + read/archive/read-all) | `preferences` update & `templates` UI not yet wired. |
| **Operator Auth** | **Exposed** (`/operator/v1/auth/login`, `mfa/enroll`, `mfa/activate`) | **Implemented** in `OperatorConsole` (`/system/operator`) | Complete (login + TOTP MFA enroll & activate). |
| **Operator Control Plane** | **Exposed** (`/operator/v1/tenants*`, `/operator/v1/catalog`, `/operator/v1/plans*`) | **Implemented** in `OperatorConsole` (`/system/operator`) | All 10 endpoints wired in `api.ts` & `OperatorConsole` UI (Tenants, Provisioning, Detail/Plan/Entitlements, Plans CRUD, Catalog). |

---

## 2. Detailed Domain Audit

### 2.1 Platform Auth

- **OpenAPI Endpoints**:
  - `POST /api/v1/platform/auth/login`
  - `POST /api/v1/platform/auth/refresh`
  - `POST /api/v1/platform/auth/logout`
  - `GET /api/v1/platform/auth/me`
- **Web Implementation**:
  - BFF Route Handlers (`apps/web/src/app/api/auth/{login,refresh,logout}/route.ts`) store `refreshToken` in an `HttpOnly`, `SameSite=Lax` cookie (`bonyan_refresh_token`) with `assertSameOrigin` CSRF protection.
  - Access token is kept **in-memory only** (`useAuthStore` in `src/features/auth/store.ts`).
  - `refreshSessionWithBff()` deduplicates concurrent StrictMode/401 refreshes.
  - `getSafeRedirectPath()` blocks open redirects on `next`.
  - `src/proxy.ts` redirects unauthenticated `(app)` requests at the edge when `bonyan_refresh_token` is absent.
- **Gaps**:
  - Backend `OpenAPI` `200` responses for `Login`, `RefreshToken`, and `GetCurrentUser` emit `content?: never`, requiring runtime normalization in `src/features/auth/api.ts`.

### 2.2 Platform RBAC & Permission Matrix

- **OpenAPI Endpoints**:
  - `GET /api/v1/platform/permissions` (wired)
  - `GET / POST /api/v1/platform/roles` (wired)
  - `GET / DELETE /api/v1/platform/roles/{id}` (wired)
  - `PUT /api/v1/platform/roles/{id}/permissions` (wired in `RoleEditorDrawer`)
  - `PUT /api/v1/platform/roles/{id}/limits` (wired in `RoleEditorDrawer`)
  - `PUT /api/v1/platform/users/{id}/roles` (wired in `UserRolesAdmin` at `/system/users`)
  - `GET / POST / DELETE /api/v1/platform/projects/{projectId}/members` (exposed in OpenAPI, **not yet wired in Web**)
  - `GET /api/v1/platform/me/permissions` (exposed in OpenAPI, **not yet wired in Web**)
- **Gaps**:
  - **No `GET /api/v1/platform/users` endpoint** in OpenAPI, so `/system/users` requires entering a User UUID directly.
  - **Project-scoped membership UI** (`/projects/{projectId}/members`) is deferred to Phase 2 (Projects).

### 2.3 Platform Notifications

- **OpenAPI Endpoints**:
  - `GET /api/v1/platform/notifications/inbox` (wired)
  - `GET /api/v1/platform/notifications/inbox/unread-count` (wired)
  - `POST /api/v1/platform/notifications/inbox/{id}/read` (wired)
  - `POST /api/v1/platform/notifications/inbox/{id}/archive` (wired)
  - `POST /api/v1/platform/notifications/inbox/read-all` (wired)
  - `GET /api/v1/platform/notifications/preferences` (API helper exists; UI deferred)
  - `GET /api/v1/platform/notifications/templates` (not wired)

### 2.4 Operator Auth & Operator Control Plane

- **OpenAPI Endpoints** (`/operator/v1/*`):
  - **Operator Auth**: `POST /operator/v1/auth/login`, `POST /operator/v1/auth/mfa/enroll`, `POST /operator/v1/auth/mfa/activate` — **all wired** in `src/features/operator/operator-console.tsx`.
  - **Operator Control Plane**: `GET / POST /operator/v1/tenants`, `GET /operator/v1/tenants/{id}`, `POST /operator/v1/tenants/{id}/retry-provisioning`, `POST /operator/v1/tenants/{id}/entitlements`, `POST /operator/v1/tenants/{id}/entitlements/{moduleCode}/change-plan`, `POST /operator/v1/tenants/{id}/plan`, `POST /operator/v1/tenants/{id}/plan/confirm-downgrade`, `GET /operator/v1/catalog`, `GET / POST /operator/v1/plans`, `PATCH /operator/v1/plans/{code}` — **all wired** in `src/features/operator/api.ts`, `queries.ts`, and `operator-console.tsx` (with `Idempotency-Key` headers on provisioning/retry).
- **Web Implementation**: `/system/operator` renders `OperatorConsole` with **Tenants**, **Plans**, and **Catalog** tabs.
- **Gaps**: None for `/operator/v1/*` endpoints.

---

## 3. Verification Status

- `pnpm typecheck` (`tsc --noEmit`): **Passed**
- `pnpm test` (`vitest run`): **Passed** (6 files, 29/29 tests)
- `pnpm lint` (`eslint`): **Passed** (0 errors, 1 pre-existing warning)
- `pnpm build` (`next build`): **Passed** (56/56 static pages + Proxy middleware)
