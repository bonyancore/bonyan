# Construction Connect (Bonyan) — Project Research & Implementation Report

**Report Date:** 2026-12-03  
**Repository:** `/home/alaar/Desktop/proDev/bonyan` (`main` at commit `4d7721a`, PR #44)  
**Methodology:** Direct inspection of source code, EF Core migrations, OpenAPI contracts, Git history, `dotnet build` / `dotnet test` execution, and existing audit/ADR documents.

---

## 1. Project Vision & Product Scope

### 1.1 What is Construction Connect?
Construction Connect (internally **Bonyan**) is an **Arabic-first, multi-tenant construction operating system (ERP)** built for general contractors, targeting Egypt first and Saudi Arabia second (`README.md`).

### 1.2 Problem & Differentiation
Traditional construction management tools either focus narrowly on field punch-lists or rely on generic accounting software that lacks:
- **Arabic-first RTL UX** tailored to regional contractors.
- **Strict financial & quantity precision:** `numeric(18,4)` for all money and quantities, append-only ledgers, and frozen approved records.
- **Database-enforced multi-tenancy:** PostgreSQL Row-Level Security (RLS) with tenant GUC isolation.
- **Human-in-the-loop AI:** "Agents suggest, humans confirm" (`README.md`).

### 1.3 Original Product Scope (14 Modules)
Defined in `docs/modules/README.md`:
- **Foundation:** `Platform`, `Core`, `Reporting`
- **Tender & Estimate:** `Estimating`
- **Site & Quality:** `Planning`, `Docs` (+ proposed `Equipment`)
- **Supply Chain:** `Procurement`, `Sourcing` (+ proposed `Stores`)
- **Commercial & Finance:** `Cost`, `Contracts`, `Cash`, `Subcontracts`
- **Control & Learning:** `Closeout`, `Intelligence`

---

## 2. Repository & Architecture Investigation

### 2.1 Technology Stack
| Layer | Technology | Evidence |
|---|---|---|
| **Backend** | .NET 10 Modular Monolith | `backend/Construction.sln`, `dotnet --version` (`10.0.115`) |
| **Database** | PostgreSQL 18 + EF Core 10 (`Npgsql`) | `docker-compose.yml`, `Directory.Packages.props` |
| **API Docs** | OpenAPI v1 + TypeScript codegen | `contracts/openapi/v1.json`, `contracts/openapi/v1.d.ts` |
| **Web** | Next.js 16.5.0, React 19.3.0, Tailwind CSS v4, `next-intl` | `apps/web/package.json` |
| **Mobile** | React Native / Expo | `apps/mobile/package.json`, `apps/mobile/src/` |
| **AI Service (Planned)** | Python FastAPI | `backend/services/intelligence` (empty) |

### 2.2 Key Architectural Decisions
- **[ADR-001](file:///home/alaar/Desktop/proDev/bonyan/docs/adr/ADR-001-module-entry-point.md) (5-Project Module Pattern):** Each module has `Contracts`, `Core`, `Infrastructure`, `Api`, and `Module` (composition root) to prevent circular dependencies between `Api` and `Infrastructure`.
- **[ADR-002](file:///home/alaar/Desktop/proDev/bonyan/docs/adr/ADR-002-job-runner.md) (In-Process Job Runner):** A custom lightweight job runner with PostgreSQL advisory locks (`platform.job_runs`) was built instead of Hangfire.
- **One Schema Per Module, No Cross-Schema FKs:** `platform`, `core`, and `procurement` schemas are isolated; cross-module communication uses `.Contracts` (sync) or the transactional outbox (async).

---

## 3. Backend Implementation Audit

### 3.1 Module Classification
| Module | `.cs` Files | Classification | Verified Implementation |
|---|---|---|---|
| **Platform** | 181 | **Implemented (with test failures)** | Identity/JWT (`AuthEndpoints.cs`), RBAC (`RbacEndpoints.cs`), Hash-chained Audit Log (`AuditEndpoints.cs`), Outbox & Dead-Letter Replay, Job Runner, Idempotency, Number Series, Files, Approvals, Notifications. |
| **Core** | 83 | **Implemented** | `ProjectEndpoints.cs`, `WorkPackageEndpoints.cs`, `ZoneEndpoints.cs`, `UnitEndpoints.cs`, `CostCodeEndpoints.cs`; EF Core migrations (`InitCore`, `AddZones`, `AddUnits`, `AddCostCodes`). |
| **Procurement** | 36 | **Implemented (Initial Scope)** | `PurchaseRequestEndpoints.cs`, state machine (`PRC-401`), persistence & RLS (`PRC-402`), workflow (`PRC-403`). |
| **11 Other Modules** | 0 each | **Scaffolded / Empty** | `Cash`, `Closeout`, `Contracts`, `Cost`, `Docs`, `Estimating`, `Intelligence`, `Planning`, `Reporting`, `Sourcing`, `Subcontracts` contain only `.gitkeep`. |

### 3.2 Build & Automated Test Verification (2026-12-03)
- `dotnet build backend/Construction.sln --no-restore -v q`: **Succeeded (0 warnings, 0 errors)**.
- `dotnet test backend/Construction.sln --no-restore --verbosity minimal`:
  - `Construction.Kernel.Tests`: 74 passed
  - `Construction.Modules.Tests`: 8 passed
  - `Construction.Procurement.Domain.Tests`: 18 passed
  - `Construction.Web.Tests`: 130 passed
  - `Construction.Persistence.Tests`: 62 passed, 40 skipped (requires live PostgreSQL)
  - `Construction.Core.Domain.Tests`: 292 passed
  - `Construction.Platform.Domain.Tests`: 321 passed, **46 failed**, 8 skipped
  - `Construction.Core.Integration.Tests`: 48 passed, 74 skipped (requires live PostgreSQL)
  - `Construction.Api.Tests`: 37 passed
  - **Total:** 990 passed, 46 failed, 122 skipped (1,158 total).

---

## 4. Frontend & Mobile Investigation

- **Web (`apps/web`):**
  - Built with Next.js 16.5.0, React 19.3.0, Tailwind CSS v4, `next-intl` (Arabic RTL + English), `@visx` charts, and `@dnd-kit` Kanban board.
  - `apps/web/src/lib/api/client.ts` implements `ApiClient` with `ProblemDetails` and `If-Match` ETag support, **but** `features/dashboard/queries.ts` and `features/tasks/queries.ts` still read 100% from `src/mocks/`. Zero live API calls.
- **Mobile (`apps/mobile`):**
  - React Native / Expo with design tokens (`src/design/tokens/`), i18n RTL/LTR (`src/core/i18n/`), `ApiClient` (`src/core/api/client.ts`), and 42+ UI components (`src/components/ui/`).
  - `src/app/index.tsx` is a `DesignPreview` showcase; no feature screens or offline queue are wired to the backend.

---

## 5. Development Timeline (Verified via Git & Migrations)
1. **Oct 23 – Nov 1, 2026 (Foundation & PLT-201–204):** Repo setup, `Kernel`, `Messaging`, `Persistence`, `Platform` outbox, job runner, dead-letter replay.
2. **Nov 14 – Nov 21, 2026 (Audit & PLT-204–209):** Nov 14 audit (`PROJECT_IMPLEMENTATION_AUDIT.md`), followed by Idempotency (`PLT-205`), Number Series (`PLT-206`), Files (`PLT-207`), Approvals (`PLT-208`), Notifications (`PLT-209`).
3. **Nov 20 – Nov 26, 2026 (Identity, RBAC & Mobile):** Mobile design system initialized (`#16`), JWT Identity (`#23`), Roles & Permissions (`PLT-107`, `#28`).
4. **Nov 29 – Dec 3, 2026 (Procurement, Core & OpenAPI):** Procurement `PRC-401`–`403` (`#29`–`#31`), Core `COR-101`–`106` (`#24`–`#25`, `#33`, `#35`–`#40`), Hash-chained Audit Log (`#42`), Next.js 16.5.0 upgrade (`#43`), OpenAPI v1 contracts (`#44`).

---

## 6. Honest Project Status Snapshot

| Component | Status | Evidence | Remaining Work |
|---|---|---|---|
| **Backend** | Partially Implemented | `Platform` (181 `.cs`), `Core` (83 `.cs`), `Procurement` (36 `.cs`) build with 0 errors | Implement remaining 11 business modules |
| **Database** | Implemented (for 3 schemas) | EF Core migrations for `platform`, `core`, `procurement` | Run & verify RLS on live PostgreSQL 18 |
| **Authentication** | Implemented | `AuthEndpoints.cs`, `RbacEndpoints.cs`, JWT + refresh tokens | Wire to Web & Mobile clients |
| **Business Modules** | Partially Implemented | 2 of 13 domain modules (`Core`, `Procurement`) implemented | 11 domain modules at 0% |
| **Web Application** | Partially Implemented | Next.js 16.5 shell, RTL, dashboard & tasks UI | Replace `src/mocks/` with live API calls |
| **Mobile Application** | Partially Implemented | 42+ UI components, design tokens, `ApiClient` | Build feature screens & offline sync |
| **API Integration** | Implemented (Contracts) / Not Wired (UI) | `contracts/openapi/v1.json` & `v1.d.ts` generated | Connect Web & Mobile to `v1.d.ts` |
| **Automated Testing** | Implemented (with gaps) | 990 passed, 46 failed (`Platform.Domain.Tests`), 122 skipped | Fix 46 failures; run 122 DB tests |
| **Infrastructure** | Not Implemented | `docker-compose.yml` & `initdb/` exist; `.github/workflows/` empty | Add CI/CD pipelines & app Dockerfiles |
