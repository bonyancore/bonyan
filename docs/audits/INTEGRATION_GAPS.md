# bonyan — Integration Gaps Register

**Execution ID:** `CC-INT-AUDIT-001`  
**Date:** 2026-12-01

| Gap ID | Category | Layer | Description | Evidence |
|---|---|---|---|---|
| **GAP-001** | Infrastructure | Backend | No CORS policy configured in `Construction.Api`. Browser requests from `apps/web` will be blocked. | `backend/src/Host/Construction.Api/Program.cs` |
| **GAP-002** | Contracts | Shared | `contracts/openapi/` is empty (`.gitkeep` only). No generated TypeScript client or shared DTOs. | `contracts/openapi/` |
| **GAP-003** | Infrastructure | Web | No HTTP client, no `NEXT_PUBLIC_API_URL`, no `.env*`, no React Query/Zustand/Zod. | `apps/web/package.json`, `apps/web/src/` |
| **GAP-004** | Infrastructure | Mobile | No HTTP client, no `EXPO_PUBLIC_API_URL`, no `.env*`, no `expo-secure-store` for token persistence. | `apps/mobile/package.json`, `apps/mobile/src/` |
| **GAP-005** | Authentication | Web & Mobile | No login screen or auth flow; Web uses static `src/mocks/session.ts`, Mobile has no auth state. | `apps/web/src/mocks/session.ts`, `apps/mobile/src/app/` |
| **GAP-006** | Backend Endpoint | Procurement | `PurchaseRequestEndpoints.cs` has `POST`, `GET /{id}`, `POST /{id}/submit`, but **no `GET` list endpoint** for grid/list views. | `backend/src/Modules/Procurement/Procurement.Api/PurchaseRequestEndpoints.cs` |
| **GAP-007** | Backend Endpoint | Approvals | `ApprovalEndpoints.cs` has `GET /instances/{id}`, `approve`, `reject`, but **no `GET /instances` list endpoint** for pending approvals inbox. | `backend/src/Modules/Platform/Platform.Api/Endpoints/ApprovalEndpoints.cs` |
| **GAP-008** | Backend Modules | Backend | 12 of 14 modules (`Core`, `Cash`, `Cost`, `Planning`, `Reporting`, `Docs`, `Sourcing`, `Subcontracts`, `Estimating`, `Contracts`, `Closeout`, `Intelligence`) are not registered in `AppModules.cs` and have 0 endpoints. | `backend/src/Host/Construction.Api/AppModules.cs` |
| **GAP-009** | Client UI | Web | All `/[section]` (`procurement`, `site`, `money`, `quality`, `projects`) and `/system/[tab]` routes are `ComingSoon` placeholders. | `apps/web/src/app/[locale]/(app)/[section]/page.tsx` |
| **GAP-010** | Client UI | Mobile | Only 1 screen (`/`) exists (`DesignPreview`); no feature screens or router tabs. | `apps/mobile/src/app/index.tsx` |
| **GAP-011** | Build Health | Web | `tsc --noEmit` fails with 2 TypeScript errors in `src/app/[locale]/(app)/page.tsx` (`compact` prop). | `apps/web/src/app/[locale]/(app)/page.tsx#L32-L56` |
| **GAP-012** | Test Env | Backend | 31 tests in `Construction.Platform.Domain.Tests` fail when PostgreSQL (`127.0.0.1:5432`) is not running. | `LivePostgreSqlRbacTests.cs` |
