# Bonyan web app

Next.js 16 App Router frontend for tenant users, the platform operator console,
and the supplier / subcontractor / client portals (same codebase, restricted
routes, separate auth audience).

Related docs:

- `docs/AUTHORITATIVE_DESIGN.md` — visual source of truth
- `docs/DESIGN_TOKEN_AUDIT.md` — Site Ledger token audit and design-system handover
- `docs/FRONTEND_UX_ARCHITECTURE.md` — UX, module, auth, API, and state architecture
- `docs/FRONTEND_QA_REPORT.md` — Phase 9 E2E, authorization, localization, and release evidence
- `docs/FRONTEND_IMPLEMENTATION_PROGRESS.md` — phase-by-phase delivery history
- `docs/FRONTEND_BACKEND_DEPENDENCIES.md` — endpoint/permission dependency matrix

## Prerequisites

- Node.js 22+ and `pnpm` 10.x (`packageManager` is pinned in `package.json`)
- A running Bonyan API host for real data, or network-boundary mocks (E2E specs do this)

## Local development

Install dependencies and start the dev server:

```bash
cd apps/web
pnpm install
pnpm dev
```

Open `http://localhost:3000`. The app redirects to `/en/login` or `/ar/login`.

Environment:

- `NEXT_PUBLIC_API_URL` — backend base URL (for example `http://localhost:5045`).
  **Required in production builds**; `src/lib/api/config.ts` throws if it is
  missing or invalid when `NODE_ENV=production`.
- In development only, a missing `NEXT_PUBLIC_API_URL` falls back to
  `http://localhost:5045`.
- Auth cookies (`bonyan_rt`, operator `bonyan_op` / `__Host-bonyan_op`) are
  read by `src/proxy.ts` (server-side redirects) and the `/api/auth/*` route
  handlers. Never store access tokens in `localStorage`; tokens live in memory.

Start the API separately from the repository root (`.NET 10`); PostgreSQL is
available through the repository `docker-compose.yml` (`postgres` service). See
the repository root `README.md` and backend docs for connection strings and
seeded users.

## Quality gates

Run from `apps/web`:

```bash
pnpm lint        # ESLint
pnpm typecheck   # next typegen && tsc --noEmit
pnpm test        # Vitest unit/component tests
pnpm build       # production build
```

CI (`.github/workflows/web-contracts.yml`) verifies the OpenAPI contract,
typecheck, lint, unit tests, production build, and the Playwright suite.

## OpenAPI contract generation

The TypeScript contract (`contracts/openapi/v1.d.ts`) is generated from
`contracts/openapi/v1.json` by `scripts/gen-contracts.sh` at the repository
root:

```bash
bash scripts/gen-contracts.sh          # regenerate v1.d.ts from v1.json
bash scripts/gen-contracts.sh --check  # fail if v1.d.ts drifts from v1.json
```

When the backend endpoints change, regenerate `contracts/openapi/v1.json` from
the running API host first, then run the script and commit both files with the
frontend changes. Do not hand-edit generated types.

## End-to-end tests (Playwright)

Start the web app (dev server or production build) first, then:

```bash
cd apps/web
PLAYWRIGHT_BASE_URL=http://localhost:3000 pnpm exec playwright test
```

- Specs live in `e2e/` and mock the API at the network boundary
  (`page.route("**/api/v1/**")`), so procurement, revenue, management, and
  authorization journeys run without a backend. Shared helpers are in
  `e2e/phase-9-helpers.ts`.
- Live specs (`e2e/live-*.spec.ts`) are gated by `LIVE_BACKEND=1` and need a
  running backend with seeded data.
- Run one spec: `PLAYWRIGHT_BASE_URL=http://localhost:3000 pnpm exec playwright test e2e/phase-9-procurement-journey.spec.ts`
- If the server is slow to compile on first load, run with `--workers=1`.
- Phase 9 journey specs:
  - `e2e/phase-9-procurement-journey.spec.ts`
  - `e2e/phase-9-revenue-journey.spec.ts`
  - `e2e/phase-9-management-journey.spec.ts`
  - `e2e/phase-9-authorization.spec.ts`

## Project layout

- `src/app/[locale]/` — localized App Router routes (tenant app under `(app)`, operator console, login)
- `src/components/` — shared shell, UI primitives, data display, i18n, motion
- `src/features/` — one folder per backend module (procurement, contracts, reporting, auth, ...)
- `src/lib/api/` — API clients (`apiRequest`, `openapiRequest`), error mapping, file helpers
- `src/i18n/` and `messages/` — Arabic-first i18n and RTL setup
- `e2e/` — Playwright specs and Phase 9 helpers
- `docs/` — design system, QA, architecture, progress, and dependency docs
