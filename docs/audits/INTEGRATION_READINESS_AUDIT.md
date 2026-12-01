# bonyan — Cross-Platform Integration Readiness Audit

**Execution ID:** `CC-INT-AUDIT-001`  
**Date:** 2026-12-01  
**Scope:** Backend (`backend/`) + Web (`apps/web/`) + Mobile (`apps/mobile/`) + Contracts (`contracts/`)  
**Mode:** Repository-Wide, Read-Only Audit

---

## 1. Executive Summary

The **bonyan** (Construction Connect) repository consists of three well-structured but currently **disconnected** foundations:

- **Backend (`backend/`)**: A .NET 10 modular monolith (`Construction.sln`) with 14 domain modules, of which **only 2 (`Platform` and `Procurement`)** are registered in `AppModules.cs` and expose HTTP endpoints. Across Host, `Platform`, and `Procurement`, **48 endpoints** are implemented (47 production/module + 1 dev-only `/dev/messaging-test` + `/health`). All 48 are backed by EF Core / PostgreSQL (`PlatformDbContext`, `ProcurementDbContext`) with Development-only in-memory overrides for object storage, outbox dead-lettering, and idempotency.
- **Web (`apps/web/`)**: A Next.js 16 (`16.4.3`) App Router application with `next-intl` (EN/AR RTL). It has **0 API integrations**—no `fetch`/`axios`, no React Query/Zustand/Zod, no `.env*`, and no auth/session handling. Only Dashboard (`/`) and Tasks (`/tasks`) render mock data; all other sections (`procurement`, `site`, `money`, `quality`, `projects`, and `system/*`) are `ComingSoon` placeholders.
- **Mobile (`apps/mobile/`)**: An Expo 58 / React Native 0.88 application with `expo-router`, `@tanstack/react-query`, `zustand`, and `i18next` (EN/AR RTL) plus 40+ UI primitives. It has **0 API integrations**—only 1 screen (`/`) rendering a static design-system showcase with hardcoded data, no HTTP client, no `SecureStore`, and no `.env*`.
- **Contracts (`contracts/openapi/`)**: **Empty** (`.gitkeep` only). OpenAPI is served dynamically in Development at `/openapi/v1.json` and `/swagger`, but no generated TypeScript clients or shared schemas exist.

### Readiness Snapshot

- **Backend Endpoints Discovered:** 48 (46 active + 1 `/health` + 1 dev-only `/dev/messaging-test`; 0 in the other 12 modules)
- **Web Endpoints Integrated:** 0
- **Mobile Endpoints Integrated:** 0
- **Immediate Web Integration Potential:** **Auth (`login`, `refresh`, `logout`, `me`)**, **System > Roles & Users (`Platform.Rbac`)**, **System > Approvals (`Platform.Approvals`)**, **System > Notifications (`Platform.Notifications`)**, and **Procurement (`PurchaseRequests`)**—once foundational Web API client + CORS + Auth UI are added.
- **Immediate Mobile Integration Potential:** **Auth (`login`, `refresh`, `logout`, `me`)**, **Approvals**, and **Notifications**—once Mobile HTTP client + `expo-secure-store` + Auth screen are added.

---

## 2. Actual Architecture Discovered

### 2.1 Backend (`backend/src/Host/Construction.Api/`)
- **Entry Point**: `backend/src/Host/Construction.Api/Program.cs`
- **Registered Modules (`AppModules.cs`)**: `PlatformModule`, `ProcurementModule`.
- **Unregistered Modules (0 endpoints)**: `Cash`, `Closeout`, `Contracts`, `Cost`, `Core` (`CoreApiRegistration.cs` has empty `/api/v1/core` group), `Docs`, `Estimating`, `Intelligence`, `Planning`, `Reporting`, `Sourcing`, `Subcontracts`.
- **Authentication**: JWT Bearer (`JwtBearerDefaults.AuthenticationScheme`, `MapInboundClaims = false`, `ClockSkew = TimeSpan.Zero`). Development fallback: `DevHeaderAuthenticationHandler`.
- **Authorization**: `PlatformAuthorizationPolicyProvider` (DB-backed `PermissionRequirement` for `platform.*` and `procurement.*` permission codes; fail-closed deny for unknown codes).
- **CORS**: **Not configured** (`AddCors` / `UseCors` absent in `backend/src`).
- **OpenAPI / Swagger**: `AddOpenApi()` with `BearerSecuritySchemeTransformer` (`"Construction API"`, `"v1"`), mapped in Development only (`/openapi/v1.json`, `/swagger`).
- **Error Handling**: `UseWebExceptionHandler()`, `PlatformApiResults.FromError(Error)`, `error.ToProblemDetails()` (`application/problem+json`), and `Results.ValidationProblem`.

### 2.2 Web (`apps/web/`)
- **Framework**: Next.js `16.4.3`, React `19.3.0`, TypeScript `^5` (`strict: true`), Tailwind CSS `^4`, `next-intl` `^4.14.9`.
- **Routes (`src/app/[locale]/(app)/`)**:
  - `/` (`page.tsx`): Dashboard (mocked via `src/features/dashboard/queries.ts` -> `src/mocks/dashboard.ts`).
  - `/tasks` (`tasks/page.tsx`): Kanban/List Tasks (mocked via `src/features/tasks/queries.ts` -> `src/mocks/tasks.ts`; client-side `useState` only).
  - `/[section]` (`[section]/page.tsx`): `procurement`, `site`, `money`, `quality`, `projects` -> `ComingSoon` placeholder.
  - `/system` -> redirects to `/system/roles`.
  - `/system/[tab]` (`system/[tab]/page.tsx`): `roles`, `approvals`, `automation`, `master-data`, `notifications`, `users`, `operator` -> `ComingSoon` placeholder.
- **Missing Infrastructure**: No `fetch`/HTTP client, no `@tanstack/react-query`, no `zod`, no `react-hook-form`, no `.env*`, no auth/login route or token storage.

### 2.3 Mobile (`apps/mobile/`)
- **Framework**: Expo `~58.0.26`, React `19.3.0`, React Native `0.88.1`, `expo-router` `~58.0.32`.
- **Installed Infrastructure**: `@tanstack/react-query` `^5.108.0` (`src/core/query/client.ts` with `offlineFirst`), `zustand` `^5.1.0` (`src/core/preferences/store.ts` persisted via `expo-sqlite/kv-store`), `i18next` (`en`/`ar` RTL).
- **Routes (`src/app/`)**: `_layout.tsx` and `index.tsx` (single `DesignPreview` screen with hardcoded KPI/alert/approval/project mocks).
- **Missing Infrastructure**: No HTTP client (`fetch`/`axios`), no `expo-secure-store`, no `zod`, no `.env*`, no auth/login screen, no feature screens.

---

## 3. Backend Endpoint Inventory (48 Endpoints)

| Module | Method | Route | Auth / Policy | Status | Persistence | Tests |
|---|---|---|---|---|---|---|
| Host | `GET` | `/health` | Anonymous | Implemented | None | `Construction.Api.Tests` |
| Host | `POST` | `/dev/messaging-test` | Anonymous (Dev-only) | Implemented (Dev) | In-memory | `OutboxEndToEndTests` |
| Platform.Auth | `POST` | `/api/v1/platform/auth/login` | Anonymous | Implemented | `PlatformDbContext` | `AuthEndpointsTests` |
| Platform.Auth | `POST` | `/api/v1/platform/auth/refresh` | Anonymous | Implemented | `PlatformDbContext` | `AuthEndpointsTests` |
| Platform.Auth | `POST` | `/api/v1/platform/auth/logout` | Authenticated | Implemented | `PlatformDbContext` | `AuthEndpointsTests` |
| Platform.Auth | `GET` | `/api/v1/platform/auth/me` | Authenticated | Implemented | `PlatformDbContext` | `AuthEndpointsTests` |
| Platform.RBAC | `GET` | `/api/v1/platform/permissions` | `platform.role.view` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `GET` | `/api/v1/platform/roles` | `platform.role.view` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `POST` | `/api/v1/platform/roles` | `platform.role.manage` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `GET` | `/api/v1/platform/roles/{id:guid}` | `platform.role.view` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `PATCH` | `/api/v1/platform/roles/{id:guid}` | `platform.role.manage` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `DELETE` | `/api/v1/platform/roles/{id:guid}` | `platform.role.manage` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `GET` | `/api/v1/platform/roles/{id:guid}/permissions` | `platform.role.view` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `PUT` | `/api/v1/platform/roles/{id:guid}/permissions` | `platform.role.manage` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `GET` | `/api/v1/platform/roles/{id:guid}/limits` | `platform.role.view` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `PUT` | `/api/v1/platform/roles/{id:guid}/limits` | `platform.role.manage` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `GET` | `/api/v1/platform/users/{id:guid}/roles` | `platform.user.view` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.RBAC | `PUT` | `/api/v1/platform/users/{id:guid}/roles` | `platform.user.manage` | Implemented | `PlatformDbContext` | `RbacHttpAuthorizationTests` |
| Platform.Outbox | `GET` | `/api/v1/platform/outbox/dead` | `platform.outbox.view` | Implemented | `PlatformDbContext` / InMem (Dev) | `DeadLetterPostgresTests` |
| Platform.Outbox | `GET` | `/api/v1/platform/outbox/dead/{id:guid}` | `platform.outbox.view` | Implemented | `PlatformDbContext` / InMem (Dev) | `DeadLetterPostgresTests` |
| Platform.Outbox | `POST` | `/api/v1/platform/outbox/dead/{id:guid}/replay` | `platform.outbox.manage` | Implemented | `PlatformDbContext` / InMem (Dev) | `OutboxEndToEndTests` |
| Platform.Outbox | `POST` | `/api/v1/platform/outbox/dead/{id:guid}/discard` | `platform.outbox.manage` | Implemented | `PlatformDbContext` / InMem (Dev) | `OutboxEndToEndTests` |
| Platform.Outbox | `GET` | `/api/v1/platform/outbox/lag` | `platform.outbox.view` | Implemented | `PlatformDbContext` / InMem (Dev) | `OutboxEndToEndTests` |
| Platform.NumberSeries | `GET` | `/api/v1/platform/number-series` | `platform.number_series.view` | Implemented | `PlatformDbContext` | `NumberSeriesRulesTests` |
| Platform.NumberSeries | `PATCH` | `/api/v1/platform/number-series/{code}` | `platform.number_series.manage` + `If-Match` | Implemented | `PlatformDbContext` | `NumberSeriesRulesTests` |
| Platform.NumberSeries | `GET` | `/api/v1/platform/number-series/{code}/allocations` | `platform.number_series.view` | Implemented | `PlatformDbContext` | `NumberSeriesRulesTests` |
| Platform.Files | `POST` | `/api/v1/platform/files/uploads` | `platform.file.upload` | Implemented | `PlatformDbContext` + `IObjectStorage` | `FilePolicyTests` |
| Platform.Files | `POST` | `/api/v1/platform/files/{id:guid}/complete` | `platform.file.upload` | Implemented | `PlatformDbContext` + `IObjectStorage` | `FilePolicyTests` |
| Platform.Files | `GET` | `/api/v1/platform/files/{id:guid}` | `platform.file.view` | Implemented | `PlatformDbContext` | `FilePolicyTests` |
| Platform.Files | `POST` | `/api/v1/platform/files/{id:guid}/download` | `platform.file.view` | Implemented | `PlatformDbContext` + `IObjectStorage` | `FilePolicyTests` |
| Platform.Files | `DELETE` | `/api/v1/platform/files/{id:guid}` | `platform.file.manage` | Implemented | `PlatformDbContext` | `FilePolicyTests` |
| Platform.Files | `POST` | `/api/v1/platform/files/{id:guid}/links` | `platform.file.link` | Implemented | `PlatformDbContext` | `FilePolicyTests` |
| Platform.Files | `GET` | `/api/v1/platform/files/{id:guid}/links` | `platform.file.view` | Implemented | `PlatformDbContext` | `FilePolicyTests` |
| Platform.Approvals | `GET` | `/api/v1/platform/approvals/instances/{id:guid}` | `platform.approval.view_all` | Implemented | `PlatformDbContext` | `ApprovalPolicyMatcherTests` |
| Platform.Approvals | `POST` | `/api/v1/platform/approvals/instances/{id:guid}/approve` | `platform.approval.decide` + `If-Match` | Implemented | `PlatformDbContext` | `ApprovalPolicyMatcherTests` |
| Platform.Approvals | `POST` | `/api/v1/platform/approvals/instances/{id:guid}/reject` | `platform.approval.decide` + `If-Match` | Implemented | `PlatformDbContext` | `ApprovalPolicyMatcherTests` |
| Platform.Approvals | `POST` | `/api/v1/platform/approvals/policies/simulate` | `platform.approval_policy.view` | Implemented | `PlatformDbContext` | `ApprovalPolicyMatcherTests` |
| Platform.Approvals | `GET` | `/api/v1/platform/approvals/policies` | `platform.approval_policy.view` | Implemented | `PlatformDbContext` | `ApprovalPolicyMatcherTests` |
| Platform.Approvals | `POST` | `/api/v1/platform/approvals/policies` | `platform.approval_policy.manage` | Implemented | `PlatformDbContext` | `ApprovalPolicyMatcherTests` |
| Platform.Notifications | `GET` | `/api/v1/platform/notifications/inbox` | `platform.notification.view` | Implemented | `PlatformDbContext` | `NotificationRulesTests` |
| Platform.Notifications | `GET` | `/api/v1/platform/notifications/inbox/unread-count` | `platform.notification.view` | Implemented | `PlatformDbContext` | `NotificationRulesTests` |
| Platform.Notifications | `POST` | `/api/v1/platform/notifications/inbox/{id:guid}/read` | `platform.notification.view` | Implemented | `PlatformDbContext` | `NotificationRulesTests` |
| Platform.Notifications | `POST` | `/api/v1/platform/notifications/inbox/{id:guid}/archive` | `platform.notification.view` | Implemented | `PlatformDbContext` | `NotificationRulesTests` |
| Platform.Notifications | `POST` | `/api/v1/platform/notifications/inbox/read-all` | `platform.notification.view` | Implemented | `PlatformDbContext` | `NotificationRulesTests` |
| Platform.Notifications | `GET` | `/api/v1/platform/notifications/preferences` | `platform.notification.view` | Implemented | `PlatformDbContext` | `NotificationRulesTests` |
| Platform.Notifications | `PUT` | `/api/v1/platform/notifications/preferences` | `platform.notification.view` | Implemented | `PlatformDbContext` | `NotificationRulesTests` |
| Platform.Notifications | `GET` | `/api/v1/platform/notifications/templates` | `platform.notification.manage` | Implemented | `PlatformDbContext` | `NotificationRulesTests` |
| Procurement | `POST` | `/api/v1/procurement/purchase-requests` | `procurement.purchase_request.create` | Implemented | `ProcurementDbContext` | `PurchaseRequestTests` |
| Procurement | `GET` | `/api/v1/procurement/purchase-requests/{id:guid}` | `procurement.purchase_request.view` | Implemented | `ProcurementDbContext` | `PurchaseRequestTests` |
| Procurement | `POST` | `/api/v1/procurement/purchase-requests/{id:guid}/submit` | `procurement.purchase_request.create` | Implemented | `ProcurementDbContext` | `PurchaseRequestTests` |

---

## 4. Cross-Platform Integration Matrix

| Backend Capability | Backend Status | Web Status | Mobile Status | Classification |
|---|---|---|---|---|
| **Authentication** (`/api/v1/platform/auth/*`) | Implemented | Mocked (`src/mocks/session.ts`) | Missing | **READY WITH ADAPTER** (needs client HTTP + auth UI) |
| **RBAC / Roles & Users** (`/api/v1/platform/roles`, `permissions`, `users/{id}/roles`) | Implemented | Placeholder (`/system/roles`, `/system/users`) | Not Applicable | **CLIENT BLOCKED** (backend ready, Web UI is `ComingSoon`) |
| **Approvals** (`/api/v1/platform/approvals/*`) | Implemented | Placeholder (`/system/approvals`) | Mocked on `/` (`ApprovalCard`) | **CLIENT BLOCKED** (Web) / **READY WITH ADAPTER** (Mobile) |
| **Notifications** (`/api/v1/platform/notifications/*`) | Implemented | Placeholder (`/system/notifications`) | Missing | **CLIENT BLOCKED** (backend ready, client UIs missing) |
| **Procurement — Purchase Requests** (`/api/v1/procurement/purchase-requests/*`) | Implemented (no list endpoint) | Placeholder (`/procurement`) | Missing | **BACKEND BLOCKED** (missing `GET` list endpoint) + **CLIENT BLOCKED** |
| **Number Series** (`/api/v1/platform/number-series/*`) | Implemented | Placeholder (`/system/master-data`) | Not Applicable | **CLIENT BLOCKED** |
| **Outbox / Operator** (`/api/v1/platform/outbox/*`) | Implemented | Placeholder (`/system/operator`) | Not Applicable | **CLIENT BLOCKED** |
| **Files** (`/api/v1/platform/files/*`) | Implemented (InMem storage in Dev) | Missing (only mock attachments in `/tasks`) | Missing | **CLIENT BLOCKED** |
| **Dashboard KPIs** | Missing (0 endpoints) | Mocked (`/`) | Mocked (`/`) | **BACKEND BLOCKED** |
| **Tasks / Kanban** | Missing (0 endpoints) | Mocked (`/tasks`) | Mocked (`TaskCard`) | **BACKEND BLOCKED** |
| **Projects / Core / Site / Money / Quality** | Missing (0 endpoints) | Placeholder (`/[section]`) | Mocked (`ProjectCard`) | **BACKEND BLOCKED** |

---

## 5. Contract Compatibility & Infrastructure Findings

1. **No CORS Policy**: `Construction.Api` has no `AddCors`/`UseCors`. Browser requests from `apps/web` (`localhost:3000`) will fail until CORS is configured.
2. **Empty `contracts/openapi/`**: No static OpenAPI JSON/YAML or generated TypeScript types exist. Generating `openapi.json` from `/openapi/v1.json` + `openapi-typescript` will eliminate manual DTO drift.
3. **Keyset Pagination & ETag Concurrency**: Platform endpoints (`outbox/dead`, `number-series/{code}/allocations`, `notifications/inbox`) use **cursor/keyset pagination** (`cursorCreatedAt`, `cursorId`, `hasMore`) and **ETag `If-Match` headers** (`number-series`, `approvals/approve|reject`). Both Web and Mobile API clients must support `If-Match` and cursor pagination.
4. **Error Format**: Backend consistently returns RFC 7807 `ProblemDetails` (`application/problem+json`). Clients should normalize `ProblemDetails` (`title`, `detail`, `status`, `errors`).
5. **Dev Database Dependency**: `Construction.Platform.Domain.Tests` had 31 failures when PostgreSQL (`127.0.0.1:5432`) was not running. Local integration requires PostgreSQL running.

---

## 6. Verification Results

- **Backend Build**: `dotnet build backend/Construction.sln --no-restore` -> **Succeeded** (0 Warnings, 0 Errors).
- **Backend Tests**: `dotnet test backend/Construction.sln --no-build` -> `Construction.Api.Tests`: **26/26 Passed**; `Construction.Persistence.Tests`: **54 Passed, 40 Skipped, 0 Failed**; `Construction.Platform.Domain.Tests`: **306 Passed, 31 Failed** (all 31 failures due to `NpgsqlException: Failed to connect to 127.0.0.1:5432`).
- **Web TypeScript**: `cd apps/web && pnpm exec tsc --noEmit` -> **2 Errors** in `src/app/[locale]/(app)/page.tsx` (lines 32 & 56: `compact` prop does not exist on currency component).
- **Mobile TypeScript**: `cd apps/mobile && pnpm exec tsc --noEmit` -> **Passed** (0 Errors).
