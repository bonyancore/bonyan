# BONYAN — Backend & Mobile Contract Reconciliation

> Verified directly against `contracts/openapi/v1.d.ts` (299 paths / 359 operations) and `backend/src/Modules/*/*.Api/*.cs` (366 runtime operations across 8 active modules).

## 1. Backend Module Availability

| Module | Notion Spec | Backend Status | Mobile Integration Status |
|---|---|---|---|
| `Platform` | Spec 01, 17 | **Active** (78 ops) | Integrated: Auth, `/me`, Permissions, Entitlements, Files/Evidence, Approvals (`If-Match`), Notifications Inbox |
| `Core` | Spec 02 | **Active** (125 ops) | Integrated: Projects, Zones, Work Packages, Units, Cost Codes, Trades, Materials |
| `Procurement` | Spec 06 | **Active** (61 ops) | Integrated: Purchase Requests, RFQ Quote Comparison, Purchase Orders (`versions[]`), Goods Receipts + `:bulk` |
| `Planning` | Spec 05 | **Active** (41 ops) | Integrated: Site Requests (`PLN-203`), Schedules/Activities, Planned Progress, Daily Reports (`POST` + `PATCH` + `submit`), Progress Entries, Work-Package Stages |
| `Reporting` | Spec 03 | **Active** (14 ops) | Integrated: Project Dashboard, KPI Trends, Trade Scorecard, Critical Exceptions (`acknowledge`/`snooze`/`dismiss`), Approval Backlog |
| `Cash` | Spec 10 | **Active** (14 ops; 9 in `v1.d.ts` + 5 newer C# ops) | Integrated: 13-Week Rolling Cash Forecast, Consolidated Forecast, Payables & Receivables |
| `Cost` | Spec 08 | **Active** (22 ops; 21 in `v1.d.ts` + `GET /budgets` in C#) | Integrated: 4-Measure Cost Ledger Summary (`committed`, `accrued`, `invoiced`, `paid`), Budgets & Earned Value |
| `Docs` | Spec 12 | **Active** (5 ops) | Read-only document listing where needed; full revision control remains web-first |
| `Contracts` | Spec 09 | **Unbuilt (`0` `.cs` files)** | **Blocked on Backend:** Client Payment Certificates (مستخلصات العميل), BOQ, Variations, Client Retention |
| `Subcontracts` | Spec 11 | **Unbuilt (`0` `.cs` files)** | **Blocked on Backend:** Subcontractor Valuations/Certificates & Subcontractor Retention |
| `Closeout` | Spec 13 | **Unbuilt (`0` `.cs` files)** | **Blocked on Backend:** Formal Snagging/Punch Lists (mobile Inspection screen uses `Planning` Work-Package Stages where configured and surfaces honest Closeout gap otherwise) |
| `Sourcing`, `Estimating`, `Intelligence` | Specs 04, 07, 14 | **Unbuilt (`0` `.cs` files)** | Web-first / Deferred |

## 2. Critical Contract Nuances Enforced in Mobile

1. **Untyped Minimal API `200: void` in `v1.d.ts`:**
   339 of 359 operations in `contracts/openapi/v1.d.ts` omit `.Produces<T>()` in C#, emitting `content?: never` on `responses[200]`. Mobile defines exact response DTO interfaces in `src/core/api/contracts.ts` and feature `api.ts` files matching the C# `*.Contracts` records 1-to-1.
2. **Purchase Request Pricing vs Site Request (`PLN-203` vs `PRC-401`):**
   - `POST /api/v1/procurement/purchase-requests/{id}/submit` rejects any PR whose total estimated amount is `<= 0` (`400 procurement.purchase_request_estimate_invalid`), and `PurchaseRequestItem.CreateManual` turns `0` into `null`.
   - Therefore, unpriced field material needs submit to **`POST /api/v1/planning/site-requests`** (+ `POST /{id}/submit` with `If-Match`), while priced Purchase Requests require a positive `estimatedUnitPrice > 0`. Mobile supports both cleanly!
3. **Paginated Collection Envelopes:**
   - `GET /api/v1/core/projects` & `GET /api/v1/core/work-packages`: `{ items, nextCursor, hasMore }`
   - `GET /api/v1/platform/notifications/inbox`: `{ items, hasMore, nextCursorCreatedAt, nextCursorId }` and `/unread-count`: `{ unreadCount }`
   - `GET /api/v1/procurement/purchase-orders` & `GET /api/v1/procurement/goods-receipts`: `{ items, page, pageSize, totalCount }` (requires `projectId` query param!)
   - `GET /api/v1/cash/payables` & `GET /api/v1/cash/receivables`: `{ items, hasMore }`
4. **PurchaseOrder Versioned Structure:**
   `PurchaseOrderDetails` nests `currency`, `totalAmount`, `orderDate`, `notes`, and `lines[]` (`description`, `quantity`, `unitCode`, `unitPrice`, `lineTotal`) inside `versions: PurchaseOrderVersionDetails[]` (active version matches `currentVersionNo`).
5. **Two-Step Daily Report Mutation & `If-Match`:**
   `POST /api/v1/planning/daily-reports` requires `Idempotency-Key` and accepts `{ projectId, reportDate }`, returning `DailyReportDto` + `ETag` (`rowVersion`). Saving weather, manpower, and summary notes requires `PATCH /api/v1/planning/daily-reports/{id}` with `If-Match` and `{ weather, manpowerTotal, workStopped, summaryNote }`, followed by `POST /api/v1/planning/daily-reports/{id}/submit` with `If-Match`.
6. **Approval Concurrency & Payload:**
   `POST /api/v1/platform/approvals/instances/{id}/approve` and `/reject` both require `If-Match` (`rowVersion` / `ETag`) and body `{ comment: string | null }` (`ApprovalDecisionRequest`). Inbox listing comes from `GET /api/v1/reporting/approval-backlog`.
