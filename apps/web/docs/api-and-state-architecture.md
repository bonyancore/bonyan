# Web API, Session & State Architecture

## 1. Typed OpenAPI Transport (`src/lib/api`)

- **`contracts/openapi/v1.d.ts`** is the single source of truth for API paths, methods, parameters, request bodies, and response types. Do not hand-copy DTOs in features.
- **`src/lib/api/config.ts`** validates `NEXT_PUBLIC_API_URL`. Production builds/runtimes fail fast if missing or invalid; `http://localhost:5045` (the backend dev port) is only used in development/test.
- **`src/lib/api/client.ts`** provides `apiRequest` with `X-Request-Id`, query serialization, `AbortSignal` cancellation, `If-Match` / `ETag` support, `204` handling, Problem Details (`ApiError`), and coordinated single-flight 401 token refresh.
- **`src/lib/api/openapi.ts`** wraps `apiRequest` with compile-time `paths` types from `@contracts/openapi/v1`.

## 2. Server / Client Boundary & Session Strategy

- **Server Components** must not depend on browser-only token state (`localStorage`, `sessionStorage`, or client memory).
- **Authenticated reads** in the control desk use Client Components + TanStack Query (or, once BFF/HttpOnly cookie session is wired in Phase 1, server-forwarded cookies).
- **Public / static / i18n shell** rendering remains in Server Components.

## 3. Server-State & Cache Strategy

- **TanStack Query** (`@tanstack/react-query`) is the single server-state cache for authenticated API data.
- Do not maintain a second competing cache (e.g., Zustand stores duplicating API entities).
- Mutations must invalidate affected query keys on success.

## 4. Feature Conventions (`src/features/<feature>/`)

Each business feature lives under `src/features/<feature>/`:

- `api.ts` — thin typed wrappers calling `openapiRequest` (no duplicated DTOs).
- `queries.ts` — TanStack Query `queryOptions` / `useQuery` hooks and query key factories.
- `mutations.ts` — TanStack Query `useMutation` hooks with cache invalidation and `If-Match` handling.
- `schemas.ts` — UI form validation schemas (client-side UX only; backend remains authoritative).
- Route-level `loading.tsx`, `error.tsx`, and explicit empty states for every data screen.
