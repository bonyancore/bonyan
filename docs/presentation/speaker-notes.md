# Construction Connect (Bonyan) — Speaker Notes

## Slide 1: Title Slide
"Good morning/afternoon, Professor. Today we are presenting **Construction Connect**, internally known as **Bonyan** — an Arabic-first, multi-tenant construction operating system. Our goal today is to walk you through the original product vision, the software architecture we engineered, what we have actually built and tested, and an honest assessment of what remains unfinished."

## Slide 2: The Problem
"In the regional construction market — particularly Egypt and Saudi Arabia — contractors still rely on fragmented tools: spreadsheets for cost control, messaging apps for site approvals, and generic accounting software that doesn't understand construction work packages or Arabic RTL workflows."

## Slide 3: Our Vision & Proposed Solution
"Bonyan was designed to unify field execution, procurement, and commercial control in one system. Three core principles guided our engineering: first, an Arabic-first RTL experience; second, strict financial precision using `numeric(18,4)` and append-only ledgers; and third, human-in-the-loop AI where agents suggest, but humans confirm."

## Slide 4: Product Scope
"The full vision spans 14 modules across foundation, site, supply chain, and commercial finance. Rather than building everything superficially, we focused on depth: we implemented the **Platform** foundation, the **Core** project structure module, and the **Procurement** purchase request module, while leaving the remaining 11 modules as empty scaffolds."

## Slide 5: System Architecture
"Architecturally, we chose a **.NET 10 Modular Monolith** backed by **PostgreSQL 18**. A modular monolith gives us strict domain boundaries without the operational overhead of distributed microservices. `Construction.Api` serves REST endpoints documented via OpenAPI v1, and `Construction.Worker` handles background jobs and async event dispatch."

## Slide 6: Backend Engineering & ADR-001
"Inside each module, we enforce Clean Architecture using a 5-project structure documented in ADR-001: `Contracts`, `Core`, `Infrastructure`, `Api`, and `Module` as the composition root. The entire solution compiles with `TreatWarningsAsErrors=true` and currently builds with zero warnings and zero errors."

## Slide 7: Database Design & Multi-Tenancy
"For multi-tenancy, each module owns its own PostgreSQL schema — `platform`, `core`, and `procurement` — with no cross-schema foreign keys. Tenant isolation is enforced at the database level using PostgreSQL Row-Level Security (RLS) policies, and we implemented a hash-chained, append-only audit log for tamper-evident history."

## Slide 8: Async Messaging & Outbox Pattern
"To keep domain state and integration events consistent, we implemented the Transactional Outbox pattern. Events are saved to `platform.outbox` in the same database transaction as the domain entity. `Construction.Worker` polls using `FOR UPDATE SKIP LOCKED` and routes failed messages to a dead-letter table with admin replay endpoints."

## Slide 9: Core & Procurement Modules
"On the business side, **Core** (83 C# files) implements Projects, Work Packages, Zones, Units of Measure, and hierarchical Cost Codes. **Procurement** (36 C# files) implements Purchase Requests with a domain state machine and RLS-protected persistence. We also exported `contracts/openapi/v1.json` and generated TypeScript types."

## Slide 10: Web & Mobile Applications
"To be completely transparent about our frontend status: both **Web** (Next.js 16.5 with Arabic RTL, `@visx` charts, and `@dnd-kit` Kanban) and **Mobile** (React Native / Expo with 42+ UI components) have strong UI foundations and `ApiClient` utilities, but neither is wired to the live backend yet — they currently run on mock data and design previews."

## Slide 11: Testing & Quality Assurance
"We ran the full .NET test suite prior to this presentation. Out of 1,158 total tests across 9 assemblies, **990 tests pass**. However, **46 tests** in `Platform.Domain.Tests` are currently failing, and **122 PostgreSQL integration tests** are skipped when no live database is running."

## Slide 12: Development Journey & Honest Status
"Between October and December 2026, we built a production-grade backend foundation, Core, Procurement, and UI shells. Our immediate next steps are: fixing the 46 failing platform tests, verifying RLS on a live PostgreSQL 18 instance, wiring the Web and Mobile apps to our OpenAPI TypeScript client, and adding CI/CD pipelines. Thank you, and we welcome your questions."
