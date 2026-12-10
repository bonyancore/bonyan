# Mobile Implementation Report — Phase 0 & Phase 1

**Date:** 2026-12-08  
**Scope:** `apps/mobile` — Phase 0 (API & Secure Session Foundation) and Phase 1 (Field Context & Project Selection)  
**Source of Truth:** Notion *Mobile Implementation Plan — Site-first Money Loop (2026-12-03)*, `apps/mobile/ARCHITECTURE.md`, `contracts/openapi/v1.d.ts`, and `backend/src/Modules/*`.

---

## 1. Executive Summary

Phase 0 and Phase 1 of the Bonyan Mobile application (`apps/mobile`) have been implemented and verified. The hardcoded design preview (`src/app/index.tsx`) has been replaced with an authenticated, server-backed Expo Router application using **Obsidian Liquid** design tokens and existing UI primitives, wired to the backend Platform and Core APIs.

---

## 2. Phase 0 — Mobile API & Secure Session Foundation

### Implemented Deliverables
1. **Validated Environment Configuration (`src/core/api/config.ts`)**:
   - Reads `EXPO_PUBLIC_API_URL`, strips trailing slashes, and validates `http:` / `https:` protocol.
   - Fails fast outside development if missing, invalid, or targeting `localhost` / `127.0.0.1`.
2. **Hardened API Transport (`src/core/api/client.ts`)**:
   - Added `serializeQuery`, `X-Request-Id` correlation headers, combined timeout + caller `AbortSignal` cancellation, and `204` / empty-body handling.
   - Normalized `ApiError` (RFC 7807 Problem Details) and `NetworkError` (`isTimeout`, `isCancelled`).
   - Implemented single-flight coordinated 401 token refresh (`inFlightRefresh`) so concurrent 401 responses trigger only one refresh request. Transient `NetworkError` during refresh preserves stored tokens; auth rejection invokes `onSessionExpired`.
3. **Typed OpenAPI Wrapper (`src/core/api/openapi.ts`, `src/core/api/contracts.ts`, `tsconfig.json`)**:
   - Added `@contracts/*` path alias pointing to `../../contracts/*`.
   - Built `openapiRequest` against `contracts/openapi/v1.d.ts`.
   - Added `PendingBackendPaths` in `contracts.ts` for the 4 backend endpoints merged after the `4d7721a` OpenAPI snapshot (`GET /api/v1/core/projects`, `GET /api/v1/core/work-packages`, `GET /api/v1/platform/me/permissions`, `GET /api/v1/platform/entitlements/me`).
4. **Secure Token Storage (`src/core/auth/token-storage.ts`, `app.json`)**:
   - Replaced `expo-sqlite/kv-store` token persistence with `expo-secure-store` (`WHEN_UNLOCKED_THIS_DEVICE_ONLY`) on iOS/Android and added the `expo-secure-store` plugin in `app.json`.
   - Web uses ephemeral in-memory storage instead of `localStorage`.
5. **Session Lifecycle & Auth Guards**:
   - `src/core/auth/session-store.ts`, `src/features/auth/api.ts`, `src/features/auth/session.ts`, `src/features/auth/queries.ts`.
   - Supports cold-start `bootstrap()`, `login()`, single-flight `refreshSession()`, `logout()`, and `expireSession()`.
   - Expo Router auth route groups & deep-link preservation/restoration in `src/app/_layout.tsx`, `src/app/(auth)/_layout.tsx`, `src/app/(auth)/login.tsx`, and `src/app/(app)/_layout.tsx`.
6. **Tenant-Scoped Query Cache & Connectivity**:
   - `src/core/query/keys.ts` scopes all authenticated query keys by `[tenantId, userId, ...]`.
   - `src/core/query/online.ts` wires TanStack Query `onlineManager` to `expo-network`.
   - `src/core/query/client.ts` skips retries on `400`, `401`, `403`, `404`, and cancelled requests.

---

## 3. Phase 1 — Field Context & Project Selection

### Implemented Deliverables
1. **Server-Backed Context & Revalidation (`src/features/context/`)**:
   - `api.ts`: Typed wrappers for `GET /api/v1/core/projects`, `GET /api/v1/core/projects/{id}`, `GET /api/v1/core/projects/{id}/zones`, `GET /api/v1/core/work-packages`, `GET /api/v1/core/units`, `GET /api/v1/core/cost-codes/tree`, and `GET /api/v1/core/cost-codes`.
   - `store.ts`: Persists `ownerKey` (`tenantId:userId`), `selectedProjectId`, `selectedZoneId`, `selectedWorkPackageId`, and `recentZoneIdsByProject` (max 5 per project) via `expo-sqlite/kv-store`. Automatically clears on logout or tenant/user switch.
   - `queries.ts`: `useValidatedFieldContext()` revalidates persisted project/zone/work-package selections against live backend responses and effective permissions (`GET /api/v1/platform/me/permissions`), revoking inaccessible projects with a user notice.
2. **Screens & Pickers**:
   - `src/app/(app)/(tabs)/_layout.tsx`: Floating Glass tab bar (`Home`, `Projects`, `Settings`).
   - `src/app/(app)/(tabs)/index.tsx`: Field Home with real user greeting, server-backed `ContextSwitcher`, active Project/Zone/Work Package summary, reference data access, offline banner, and explicit empty/error/loading states.
   - `src/app/(app)/(tabs)/projects.tsx`: Searchable, filterable, keyset-paginated authorized projects list.
   - `src/app/(app)/projects/[id].tsx`: Project summary (respecting `contractValueAmount === null` field cost-hiding), Zone picker, Work Package selector, and Units / Cost Codes reference sheets.
   - `src/app/(app)/(tabs)/settings.tsx`: User profile, tenant/roles/permissions summary, EN/AR RTL language toggle, network/API diagnostics, and Sign Out confirmation.
   - `src/features/context/components/ZonePickerSheet.tsx`, `WorkPackagePickerSheet.tsx`, `ReferenceCatalogSheets.tsx`.
3. **Design System & Localization**:
   - Reused existing **Obsidian Liquid** tokens and UI primitives; minimally extended `ProjectCard.tsx` and `ContextSwitcher.tsx` to support real server data without hardcoded mock counts.
   - Updated `src/core/i18n/locales/en.ts` and `ar.ts` with full Phase 0 & Phase 1 translations.

---

## 4. Dependencies Added

- `expo-secure-store@58.0.3`
- `expo-network@58.0.6`

---

## 5. Verification Results

| Check | Command | Result |
| --- | --- | --- |
| TypeScript | `.\node_modules\.bin\tsc.cmd --noEmit` | **Passed** (`TSC=0`) |
| ESLint | `.\node_modules\.bin\eslint.cmd .` | **Passed** (`ESLINT=0`, 0 errors, 0 warnings) |
| WCAG Contrast | `node scripts/check-contrast.mjs` | **Passed** (16/16 color pairs >= 4.5:1) |
| Unit & Integration Tests | `npx --yes tsx --test src/core/api/__tests__/client.test.ts src/core/auth/__tests__/session.test.ts src/features/context/__tests__/context.test.ts` | **Passed** (`20/20` tests across 6 suites) |

---

## 6. Deferred to Phase 2+

- **Phase 2**: 30-second Site Purchase Request creation, draft recovery, and submission.
- **Phase 3**: Photo evidence upload & file-linking flow.
- **Phase 4+**: Notifications inbox, supervisor approvals, delivery/GRN receipts, and offline write command queue.
- **OpenAPI Regeneration**: Regenerate `contracts/openapi/v1.json` and `contracts/openapi/v1.d.ts` from `Construction.Api` on .NET 10 and remove `PendingBackendPaths` from `src/core/api/contracts.ts`.
