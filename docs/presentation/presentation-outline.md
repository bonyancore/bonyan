# Construction Connect (Bonyan) — Presentation Outline

## Slide 1: Title Slide
- **Title:** Construction Connect (Bonyan)
- **Main Message:** An Arabic-first, multi-tenant construction operating system engineered for financial precision and field-to-office integration.
- **Key Points:**
  - University Project Presentation — Architecture, Implementation & Honest Status
  - Tech Stack: .NET 10 Modular Monolith, PostgreSQL 18 (RLS), Next.js 16.5, React Native / Expo
- **Visual:** Clean title slide with system badge.

## Slide 2: The Problem
- **Title:** Challenges in the Construction Industry
- **Main Message:** Contractors struggle with fragmented tools, weak financial controls, and poor Arabic-first UX.
- **Key Points:**
  - Disconnected spreadsheets, site messaging apps, and legacy accounting software.
  - Lack of real-time cost-code tracking and approval auditability.
  - Generic ERPs lack native Arabic RTL workflows for Egypt and Saudi Arabia.
- **Visual:** Problem-to-impact comparison diagram.

## Slide 3: Our Vision & Proposed Solution
- **Title:** Bonyan: A Unified Construction Operating System
- **Main Message:** One modular platform connecting site execution, procurement, and commercial control.
- **Key Points:**
  - **Arabic-first RTL** experience on Web and Mobile.
  - **Financial rigor:** `numeric(18,4)` precision, append-only ledgers, frozen approved records.
  - **AI-assisted, human-confirmed:** "Agents suggest, humans confirm."
- **Visual:** 3-pillar value proposition graphic.

## Slide 4: Product Scope (14 Planned Modules)
- **Title:** Full Product Scope vs. Current Focus
- **Main Message:** We designed a 14-module ERP and prioritized the foundational and supply-chain core first.
- **Key Points:**
  - **Implemented:** `Platform` (foundation), `Core` (projects, zones, work packages, cost codes), `Procurement` (purchase requests).
  - **Planned (11 modules):** `Estimating`, `Planning`, `Sourcing`, `Cost`, `Contracts`, `Cash`, `Subcontracts`, `Docs`, `Closeout`, `Reporting`, `Intelligence`.
- **Visual:** Module map color-coded by status (Implemented vs. Scaffolded).

## Slide 5: System Architecture
- **Title:** High-Level System Architecture
- **Main Message:** A .NET 10 Modular Monolith backed by PostgreSQL 18 with schema isolation and Row-Level Security.
- **Key Points:**
  - Single deployable API (`Construction.Api`) + background worker (`Construction.Worker`).
  - Strict module boundaries: no cross-schema foreign keys; async events via Outbox.
  - Web (Next.js) and Mobile (Expo) consume versioned OpenAPI v1 contracts.
- **Visual:** `docs/presentation/diagrams/system-architecture.mmd`

## Slide 6: Backend Engineering & ADR-001
- **Title:** 5-Project Module Architecture
- **Main Message:** Clean Architecture enforced at the project-reference level.
- **Key Points:**
  - Each module is split into `Contracts`, `Core`, `Infrastructure`, `Api`, and `Module` ([ADR-001](file:///home/alaar/Desktop/proDev/bonyan/docs/adr/ADR-001-module-entry-point.md)).
  - Shared kernel (`Construction.Kernel`, `Construction.Persistence`, `Construction.Messaging`, `Construction.Web`).
  - Compiles with `TreatWarningsAsErrors=true` — **0 warnings, 0 errors**.
- **Visual:** `docs/presentation/diagrams/backend-layered-architecture.mmd`

## Slide 7: Database Design & Multi-Tenancy
- **Title:** Schema Isolation & PostgreSQL RLS
- **Main Message:** Tenant isolation is enforced at the database engine level, not just in application code.
- **Key Points:**
  - Separate schemas: `platform`, `core`, `procurement`.
  - PostgreSQL Row-Level Security (RLS) using tenant session GUC.
  - Hash-chained, append-only `platform.audit_log` for tamper-evident history.
- **Visual:** `docs/presentation/diagrams/database-erd.mmd`

## Slide 8: Async Messaging & Outbox Pattern
- **Title:** Reliable Event Processing
- **Main Message:** Transactional Outbox ensures domain state and integration events never diverge.
- **Key Points:**
  - Events written to `platform.outbox` in the same DB transaction as domain entities.
  - `Construction.Worker` polls with `FOR UPDATE SKIP LOCKED` and custom job runner ([ADR-002](file:///home/alaar/Desktop/proDev/bonyan/docs/adr/ADR-002-job-runner.md)).
  - Failed events move to `platform.outbox_dead` with admin Replay/Discard endpoints.
- **Visual:** `docs/presentation/diagrams/outbox-event-flow.mmd`

## Slide 9: Core & Procurement Modules
- **Title:** Implemented Business Capabilities
- **Main Message:** Core project structure and Procurement workflows are built end-to-end in the backend.
- **Key Points:**
  - **Core (83 `.cs` files):** Projects, Work Packages, Zones, Units of Measure, Cost Code hierarchies.
  - **Procurement (36 `.cs` files):** Purchase Request state machine, persistence with RLS, workflow APIs.
  - **Contracts:** Exported `contracts/openapi/v1.json` and `v1.d.ts` TypeScript types.
- **Visual:** Endpoint & migration summary table.

## Slide 10: Web & Mobile Applications
- **Title:** Frontend & Mobile Status (Honest View)
- **Main Message:** Rich UI foundations exist, but live backend integration has not started yet.
- **Key Points:**
  - **Web (`apps/web`):** Next.js 16.5, Arabic RTL, `@visx` charts, `@dnd-kit` Kanban — currently backed by `src/mocks/`.
  - **Mobile (`apps/mobile`):** Expo / React Native with 42+ UI components and design tokens — currently a `DesignPreview` showcase.
- **Visual:** Side-by-side comparison of UI readiness vs. API wiring.

## Slide 11: Testing & Quality Assurance
- **Title:** Automated Testing & Verification
- **Main Message:** Strong unit test coverage, with clear visibility into remaining failures and DB-dependent tests.
- **Key Points:**
  - **990 tests passing** across 9 test assemblies (`Kernel`, `Core.Domain`, `Procurement.Domain`, `Web`, `Api`, etc.).
  - **46 failures** in `Platform.Domain.Tests` requiring investigation.
  - **122 integration tests skipped** when no live PostgreSQL 18 instance is running.
- **Visual:** Test results breakdown chart.

## Slide 12: Development Journey & Honest Status
- **Title:** Timeline, Current Status & Next Steps
- **Main Message:** Solid architectural foundation built between Oct–Dec 2026; ready for UI wiring and commercial modules.
- **Key Points:**
  - **Oct–Nov 2026:** Platform foundation, Outbox, Jobs, Identity, RBAC, Mobile UI kit.
  - **Dec 2026:** Core & Procurement modules, Hash-chained Audit Log, OpenAPI v1 contracts.
  - **Next Steps:** Fix 46 tests, verify RLS on live Postgres, wire Web/Mobile to OpenAPI, add CI/CD.
- **Visual:** Roadmap timeline + Status table from `project-research.md`.
