# BONYAN Web Wiring Completion Plan

Status: Draft for implementation
Source: `docs/team/reports/WEB-FRONTEND-WIRING-AUDIT.md`

## Goal

Wire the tenant web app to the backend APIs that already exist. Remove mock screens and placeholder pages, or mark them clearly until they are wired. Keep the Construction Connect design system and existing project rules.

## Non-goals

- Do not add new backend endpoints unless a screen needs one and no endpoint exists.
- Do not redesign the visual system.
- Do not change production data or release settings.
- Do not commit or deploy without a separate request.

## Phase 0 — Permission model and mock screens

Goal: make permission checks stable before adding more screens.

Tasks:

1. Decide one rule for tenant-wide permissions.
   - Option A: tenant screens use `useCanTenant`.
   - Option B: backend `me/permissions` always returns tenant-wide grants.
   - Recommended: document the rule and apply it everywhere.
2. Change these screens to `useCanTenant`:
   - `apps/web/src/features/roles/roles-admin.tsx`
   - `apps/web/src/features/roles/role-editor-drawer.tsx`
   - `apps/web/src/features/users/users-admin.tsx`
   - `apps/web/src/features/roles/user-roles-admin.tsx`
   - `apps/web/src/features/audit/audit-log-admin.tsx`
   - `apps/web/src/features/notifications/notifications-inbox.tsx`
3. Add unit tests with project-narrowed permissions.
   - Test that a tenant admin with `{project_manager, procurement_officer}` still sees tenant-level actions.
4. Handle mock screens.
   - Dashboard: wire to Reporting/Cost/Cash or add a visible "demo data" banner.
   - My Tasks: hide the nav item and route until a backend task module exists.
   - Global search: implement search or remove it from the top bar.
   - Money and Quality: keep Coming Soon, or add links to wired modules.
   - Automation: keep Coming Soon until job APIs are wired.

Exit criteria:

- `pnpm typecheck`, `pnpm lint` and `pnpm test` pass.
- No mock-only screen is reachable without a visible warning.

## Phase 1 — Approvals queue and purchase-order link

Goal: make approval decisions reachable from the system, not only from notifications.

Backend note: there is no list endpoint for pending approvals in Platform. Add one or use the reporting approval backlog.

Tasks:

1. Add a pending approvals list.
   - Option A: add `GET /api/v1/platform/approvals/instances` with filters.
   - Option B: wire the existing reporting approval backlog endpoints.
2. Add an approvals screen under System.
   - List pending items with link to `/system/approvals/instances/{id}`.
   - Show requester, record type, amount, project, due date.
3. Add approval status to the purchase-order detail screen.
   - Link to the approval instance when the PO status is pending approval or approved.
4. Add a regression test for the queue page.

Exit criteria:

- An approver can approve or reject a PO from the approvals screen.
- PO detail shows the current approval status and link.

## Phase 2 — Procurement completion

Goal: complete the procurement workflow from purchase request to payment.

Work in this order.

### 2.1 Supplier management

Backend endpoints: supplier profile, status change.

Tasks:

1. Add supplier detail and status actions to the supplier list.
2. Wire `GET /api/v1/procurement/suppliers/{partyId}/profile`.
3. Wire `PUT /api/v1/procurement/suppliers/{partyId}/status`.
4. Add tests for status change.

### 2.2 Purchase orders draft edit and amendments

Backend endpoints: `PUT /{id}/draft`, amendments create and replace.

Tasks:

1. Add an edit draft form on the PO detail screen.
2. Add amendment creation and replacement actions.
3. Show `pendingVersionNo` and amendment status.
4. Add tests for draft edit and amend.

### 2.3 Purchase requests

Backend endpoints: list, create, detail, submit.

Tasks:

1. Add a purchase requests feature folder, API and queries.
2. Add list, create and detail screens.
3. Allow creating a PO from a purchase request.
4. Add tests.

### 2.4 RFQs

Backend endpoints: list, create, detail, invitations, send, quotes, revisions, extend deadline, close, reopen, comparison, freeze, award, cancel.

Tasks:

1. Add RFQ list, create and detail screens.
2. Add invitation and quote flows.
3. Add comparison and award flow.
4. Add tests.

### 2.5 Goods receipts

Backend endpoints: create, bulk create, list, detail, update, post, reverse, discard.

Tasks:

1. Add goods receipt list and create screens.
2. Add post, reverse and discard actions.
3. Link goods receipts to purchase orders.
4. Add tests.

### 2.6 Supplier invoices

Backend endpoints: list, detail, match result, rematch, disputes, hold, release hold, reject, cancel, approve for payment, post.

Tasks:

1. Add supplier invoice list and detail screens.
2. Add match, rematch, dispute, hold and release actions.
3. Add approve-for-payment and post actions.
4. Add tests.

### 2.7 Payment batches

Backend endpoints: list, detail, submit, release, payment execute/fail/reverse, cancel, bank file.

Tasks:

1. Add payment batch list and detail screens.
2. Add submit, release and payment actions.
3. Add bank file download.
4. Add tests.

Exit criteria:

- Procurement pages cover all endpoints in section 5 of the audit.
- E2E smoke test runs the full flow: request → RFQ → award → PO → receipt → invoice → payment.

## Phase 3 — Money and planning

Goal: wire Cost, Cash and planning endpoints to screens.

### 3.1 Money

Backend endpoints: budgets, periods, ledger, earned value, cost dashboard.

Tasks:

1. Add a Money feature and pages.
2. Wire budgets and budget lines.
3. Wire periods: prepare, close, reopen.
4. Wire ledger views.
5. Wire earned value and cost dashboard.
6. Add tests.

### 3.2 Cash

Backend endpoints: receivables, payables, forecast, consolidated forecast.

Tasks:

1. Add cash receivables and payables screens.
2. Add mark received and mark paid actions.
3. Add forecast screens.
4. Add tests.

### 3.3 Planning

Backend endpoints: schedule, activities, dependencies, baselines, daily reports, progress entries, verification queue, work-package stages, planned progress.

Tasks:

1. Add schedule and activity screens.
2. Add baseline create, refresh, approve and cancel.
3. Add daily report create, submit, review and return.
4. Add progress entry create, verify and reject.
5. Add work-package stage management.
6. Add tests.

Exit criteria:

- `/money` is no longer a Coming Soon page.
- Planning pages cover schedule, progress and daily reports.

## Phase 4 — Master data and platform admin

Goal: wire remaining Core and Platform endpoints.

Tasks:

1. Master data screens:
   - Parties: list, detail, approve, reject, block, unblock, contacts, bank accounts, merge.
   - Materials: list, detail, approve, deactivate, reactivate, aliases, alternatives, categories, import.
   - Unit conversions.
   - Party duplicates and merge log undo.
2. Platform admin screens:
   - File upload, download and links.
   - Number series and allocations.
   - Import jobs and verification.
   - Outbox lag and dead-letter replay or discard.
   - Plans and invitation accept.
3. Update `features/master-data/api.ts` and queries to support all screens.
4. Add tests.

Exit criteria:

- No unwired Core or Platform endpoint remains except auth, health and operator endpoints.
- Master data screen links all modules, not only cost codes and units.

## Cross-cutting tasks

1. Replace hand-transcribed Procurement DTOs.
   - Publish response schemas in OpenAPI.
   - Regenerate `contracts/openapi/v1.d.ts`.
   - Remove manual types from `features/purchase-orders/api.ts`.
2. Add pagination to all list screens.
   - Purchase orders, approvals, suppliers, purchase requests, RFQs, goods receipts, invoices, payment batches, materials, parties.
3. Add a live-backend smoke test.
   - Run login, create PO, submit, approve, issue and cancel against the real API.
   - Run one full procurement flow.
4. Update docs.
   - Update `docs/team/reports/WEB-FRONTEND-WIRING-AUDIT.md` after each phase.
   - Remove the "mock" labels when a screen is wired.
5. Keep checks green.
   - Run `pnpm typecheck`, `pnpm lint` and `pnpm test` after each phase.
   - Run the relevant Playwright specs.

## Milestones

| Milestone | Includes | Done when |
| --- | --- | --- |
| M0 | Phase 0 | Permission checks stable and mock screens marked or removed. |
| M1 | Phase 1 | Approval queue and PO approval link work. |
| M2 | Phase 2.1 to 2.3 | Suppliers, PO edit/amend and purchase requests work. |
| M3 | Phase 2.4 to 2.7 | Full procurement flow works end to end. |
| M4 | Phase 3 | Money and planning wired. |
| M5 | Phase 4 | Master data and platform admin wired. |

## Risks

- The Worker host must run for approval outcomes. Add a clear startup note and health check.
- Docker DB access can fail during local work. Keep migration SQL files so they can be applied manually.
- Procurement DTOs are hand-written. Add schema generation before large changes.
- Mock screens can be mistaken for real data. Add banners until they are wired.
- Permission narrowing can hide tenant-level actions. Fix this before adding more tenant screens.