# bonyan — Integration Opportunities

**Execution ID:** `CC-INT-AUDIT-001`  
**Date:** 2026-12-01

---

## 1. Immediate Opportunities (Ready Once Foundational HTTP/Auth Client Exists)

### Web (`apps/web`)
1. **Authentication & User Context**
   - **Backend**: `POST /api/v1/platform/auth/login`, `POST /api/v1/platform/auth/refresh`, `POST /api/v1/platform/auth/logout`, `GET /api/v1/platform/auth/me`
   - **Web Target**: New `/[locale]/login` route + replace `src/mocks/session.ts` with live session/token state.
2. **System > Notifications Inbox**
   - **Backend**: `GET /api/v1/platform/notifications/inbox`, `GET .../unread-count`, `POST .../{id}/read`, `POST .../{id}/archive`, `POST .../read-all`, `GET|PUT .../preferences`
   - **Web Target**: `/[locale]/system/notifications` + TopBar unread badge.

### Mobile (`apps/mobile`)
1. **Authentication & User Context**
   - **Backend**: `POST /api/v1/platform/auth/login`, `POST /api/v1/platform/auth/refresh`, `POST /api/v1/platform/auth/logout`, `GET /api/v1/platform/auth/me`
   - **Mobile Target**: New `/login` route + `expo-secure-store` token persistence + `AppProviders` auth gate.
2. **Notifications Inbox**
   - **Backend**: `GET /api/v1/platform/notifications/inbox`, `GET .../unread-count`, `POST .../{id}/read`
   - **Mobile Target**: New Notifications screen/drawer + badge.

---

## 2. Opportunities Requiring Small Adapters

1. **Mobile Approvals (`ApprovalCard` on `/`)**
   - **Backend**: `GET /api/v1/platform/approvals/instances/{id:guid}`, `POST .../approve`, `POST .../reject`
   - **Adapter Needed**: `If-Match` ETag header handling in Mobile HTTP client; note that backend currently lacks a `GET /api/v1/platform/approvals/instances` **list** endpoint (only `GET .../instances/{id}`), so Mobile can wire `approve`/`reject` actions once an instance ID is known (e.g., from notification payload).
2. **Web System > Roles, Permissions & Users**
   - **Backend**: `GET|POST|PATCH|DELETE /api/v1/platform/roles`, `GET /api/v1/platform/permissions`, `GET|PUT /api/v1/platform/users/{id}/roles`
   - **Adapter Needed**: Build UI tables/forms in `/[locale]/system/roles` and `/[locale]/system/users` (currently `ComingSoon` placeholders).
3. **Web System > Number Series & Operator**
   - **Backend**: `GET|PATCH /api/v1/platform/number-series`, `GET /api/v1/platform/outbox/dead`, `POST .../replay|discard`, `GET .../lag`
   - **Adapter Needed**: Cursor pagination + `If-Match` ETag adapter in Web API client.

---

## 3. Blocked Opportunities

| Feature | Web / Mobile Target | Blocker |
|---|---|---|
| **Dashboard KPIs** | Web `/`, Mobile `/` | **Backend Blocked**: 0 endpoints for `Core`, `Cash`, `Cost`, `Reporting` |
| **Tasks / Kanban Board** | Web `/tasks`, Mobile `TaskCard` | **Backend Blocked**: 0 endpoints for Tasks |
| **Procurement List** | Web `/procurement` | **Backend Blocked**: `PurchaseRequestEndpoints.cs` has `POST`, `GET /{id}`, `POST /{id}/submit`, but **no `GET` list endpoint** |
| **Projects / Site / Money / Quality** | Web `/[section]`, Mobile `ProjectCard` | **Backend Blocked**: Modules not registered in `AppModules.cs` and have 0 endpoints |

---

## 4. Backend-Only Capabilities (Not Applicable to Clients)

- `GET /health` (infrastructure health probe)
- `POST /dev/messaging-test` (Development-only outbox/idempotency test probe)
- `GET /api/v1/platform/notifications/templates` (admin template inspection; optional for Web `/system/notifications` admin view)
