# Construction Connect (Bonyan) — Executive Summary

## What Construction Connect Is
**Construction Connect (Bonyan)** is an **Arabic-first, multi-tenant construction operating system (ERP)** designed for general contractors (targeting Egypt first, then Saudi Arabia). Its goal is to unify field execution, procurement, cost control, contracts, and cash flow into a single platform with strict financial precision (`numeric(18,4)`), append-only ledgers, and human-in-the-loop AI assistance.

## What Was Accomplished
- **Backend Architecture (.NET 10 Modular Monolith):**
  - Clean 5-project module architecture (`Contracts`, `Core`, `Infrastructure`, `Api`, `Module` per [ADR-001](file:///home/alaar/Desktop/proDev/bonyan/docs/adr/ADR-001-module-entry-point.md)) with shared kernel primitives (`Construction.Kernel`, `Construction.Messaging`, `Construction.Persistence`, `Construction.Modules`, `Construction.Web`).
  - **Platform Module (181 `.cs` files):** Multi-tenancy with PostgreSQL Row-Level Security (RLS), JWT authentication & refresh tokens, RBAC (roles & permissions), hash-chained append-only audit log, transactional outbox & dead-letter replay API, in-process job runner ([ADR-002](file:///home/alaar/Desktop/proDev/bonyan/docs/adr/ADR-002-job-runner.md)), idempotency middleware, number series, file upload sessions, approval workflows, and notifications.
  - **Core Module (83 `.cs` files):** Projects, Work Packages, Zones, Units of Measure (with conversions), and hierarchical Cost Codes with postability rules.
  - **Procurement Module (36 `.cs` files):** Purchase Request domain state machine, EF Core persistence with RLS, and workflow endpoints.
  - **OpenAPI Contracts:** Exported `contracts/openapi/v1.json` and generated TypeScript types (`contracts/openapi/v1.d.ts`).
- **Web & Mobile Foundations:**
  - **Web (`apps/web`):** Next.js 16.5 / React 19 / Tailwind CSS v4 app shell with Arabic-first RTL/LTR support (`next-intl`), interactive dashboard charts (`@visx`), and Kanban task board (`@dnd-kit`).
  - **Mobile (`apps/mobile`):** React Native / Expo app with design tokens, i18n RTL/LTR support, API client, and 42+ reusable UI components.

## What Is Currently Functional
- The backend solution (`backend/Construction.sln`) compiles cleanly with **0 warnings and 0 errors** (`TreatWarningsAsErrors=true`).
- **990 automated unit/API tests pass** across 9 test assemblies (with 46 failures in `Platform.Domain.Tests` and 122 PostgreSQL integration tests skipped when no live database is running).
- The Web and Mobile UI shells render cleanly using local mock data and design previews.

## What Remains Unfinished
1. **11 of 14 Business Modules:** `Estimating`, `Planning`, `Sourcing`, `Cost`, `Contracts`, `Cash`, `Subcontracts`, `Docs`, `Closeout`, `Reporting`, and `Intelligence` are empty scaffolds (`0 .cs` files).
2. **Frontend & Mobile Integration:** Both `apps/web` and `apps/mobile` have `ApiClient` utilities, but neither is wired to live backend endpoints or authentication; all web data comes from `src/mocks/`.
3. **AI / Intelligence Service:** `backend/services/intelligence` (planned Python FastAPI service) has not been started.
4. **CI/CD & Containerization:** `.github/workflows/` and `deploy/docker/` contain only `.gitkeep` (aside from `docker-compose.yml` and `deploy/docker/initdb/`).

## Next Development Phase Focus
1. Fix the 46 failing tests in `Construction.Platform.Domain.Tests` and run the 122 skipped PostgreSQL RLS/integration tests against a live PostgreSQL 18 instance.
2. Wire `apps/web` authentication and Core/Procurement pages to the generated OpenAPI TypeScript client (`contracts/openapi/v1.d.ts`).
3. Implement CI/CD pipelines in `.github/workflows/` and containerize `Construction.Api`, `Construction.Worker`, and `apps/web`.
4. Build the next commercial modules (`Cost`, `Contracts`, `Cash`) on top of the `Core` and `Procurement` foundation.
