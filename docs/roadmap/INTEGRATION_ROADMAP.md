# bonyan — Prioritized Integration Roadmap

**Execution ID:** `CC-INT-AUDIT-001`  
**Date:** 2026-12-01

---

## Phase 1: Foundational Infrastructure & Contracts (Prerequisites)

| Task ID | Module | Platform | Details | Complexity | Risk | Verification |
|---|---|---|---|---|---|---|
| **INT-001** | Host | Backend | Add CORS policy in `Program.cs` for `apps/web` origin (`localhost:3000` in Dev). | S | Low | Preflight `OPTIONS` returns `200` with `Access-Control-Allow-Origin`. |
| **INT-002** | Contracts | Shared | Export `/openapi/v1.json` to `contracts/openapi/v1.json` and generate TypeScript types (`openapi-typescript`). | S | Low | Generated `.d.ts` compiles cleanly. |
| **INT-003** | Infra | Web | Create `apps/web/.env.local` (`NEXT_PUBLIC_API_URL`), centralized `fetch` client with `ProblemDetails` normalization, `If-Match` support, and `@tanstack/react-query`. Fix 2 existing `tsc` errors in `page.tsx`. | M | Low | `pnpm exec tsc --noEmit` passes with 0 errors. |
| **INT-004** | Infra | Mobile | Create `apps/mobile/.env` (`EXPO_PUBLIC_API_URL`), centralized `fetch` client with timeout, `ProblemDetails` normalization, and `expo-secure-store` for tokens. | M | Low | `pnpm exec tsc --noEmit` passes with 0 errors. |

---

## Phase 2: Authentication & User Context (First End-to-End Milestone)

| Task ID | Module | Platform | Backend Endpoints | Target Screens | Complexity | Risk | Acceptance Criteria |
|---|---|---|---|---|---|---|---|
| **INT-005** | Platform.Auth | Web | `POST /api/v1/platform/auth/login`, `refresh`, `logout`, `GET /me` | `/[locale]/login`, `AppShell` | M | Med | User logs in, token refreshes on 401, `TopBar` shows real user from `/me`, logout clears session. |
| **INT-006** | Platform.Auth | Mobile | `POST /api/v1/platform/auth/login`, `refresh`, `logout`, `GET /me` | `/login`, `RootLayout` | M | Med | User logs in, tokens persist in `SecureStore`, `/me` populates context. |

---

## Phase 3: Notifications & Approvals (First Core Cross-Platform Workflow)

| Task ID | Module | Platform | Backend Endpoints | Target Screens | Complexity | Risk | Acceptance Criteria |
|---|---|---|---|---|---|---|---|
| **INT-007** | Platform.Notifications | Web | `GET /inbox`, `/unread-count`, `POST /{id}/read`, `/archive`, `/read-all`, `GET\|PUT /preferences` | `/[locale]/system/notifications`, `TopBar` | M | Low | Unread count badge updates; inbox lists keyset-paginated items; mark-read works. |
| **INT-008** | Platform.Notifications | Mobile | `GET /inbox`, `/unread-count`, `POST /{id}/read` | Notifications screen | M | Low | Mobile displays real notifications and marks them read. |
| **INT-009** | Platform.Approvals | Web & Mobile | `GET /approvals/instances/{id}`, `POST .../approve`, `.../reject` | Web `/system/approvals`, Mobile `/` | M | Med | Approve/reject sends `If-Match` ETag and updates state. |

---

## Phase 4: System Administration (Web-Only)

| Task ID | Module | Platform | Backend Endpoints | Target Screens | Complexity | Risk |
|---|---|---|---|---|---|---|
| **INT-010** | Platform.RBAC | Web | `/api/v1/platform/roles/*`, `/permissions`, `/users/{id}/roles` | `/[locale]/system/roles`, `/system/users` | L | Med |
| **INT-011** | Platform.NumberSeries & Outbox | Web | `/api/v1/platform/number-series/*`, `/api/v1/platform/outbox/*` | `/[locale]/system/master-data`, `/system/operator` | M | Low |

---

## Phase 5: Procurement & Future Modules (Blocked on Backend List/Domain Endpoints)

| Task ID | Module | Platform | Blocker / Prerequisite | Complexity |
|---|---|---|---|---|
| **INT-012** | Procurement | Web & Mobile | Add `GET /api/v1/procurement/purchase-requests` list endpoint on backend, then wire `/[locale]/procurement`. | L |
| **INT-013** | Core / Tasks / Dashboard | Web & Mobile | Implement and register `Core`, `Cost`, `Cash`, `Reporting` endpoints in `AppModules.cs` before replacing Web/Mobile dashboard & tasks mocks. | XL |
