# BONYAN — Frontend Wiring Progress Roadmap

**Repository:** [https://github.com/bonyancore/bonyan](https://github.com/bonyancore/bonyan)
**Application:** `apps/web`
**Baseline commit:** `da9bd0d` (normalize PO approval record type + tenant-level permission gating)
**Last updated:** December 15, 2026

This roadmap tracks the frontend wiring work on top of `last-base.md`. It records what is done, what is in progress, and what comes next. Every entry references real files, routes, and backend endpoints.

## 1. Working Rules

1. Use the live backend (API `:5045`, Next dev `:3000`), not mocks.
2. Keep the Construction Connect design system and project conventions.
3. Wire only what is fully implemented in the backend.
4. Do not commit unless asked.
5. One small complete screen per step.

## 2. Environment

| Item | Value |
| --- | --- |
| Docker DB | `bonyan-postgres`, user `postgres`/`postgres_dev`, database `construction` |
| Login | `admin@example.com` / `YourPassword123!` |
| Tenant | `22222222-2222-2222-2222-222222222222` |
| Active project | `01a25d54-5e9c-7c4c-bf68-ca74aab7f72e` (PRJ-0002) |
| API | `http://localhost:5045` |
| Web | `http://localhost:3000` |
| Smoke test | `LIVE_BACKEND=1 npx playwright test e2e/live-smoke.spec.ts` |

## 3. Completed Work

### 3.1 Purchase order lifecycle (live)

- Create, submit, approve, issue, cancel flow passes end to end.
- Statuses: Draft → Pending approval → Approved → Issued → Cancelled.
- Migration `20261215030000_NormalizePurchaseOrderApprovalRecordType` added and applied; `PO-STD-100K` now matches.
- Approval record type is `procurement.purchase_order`.
- `issued` added to the PO `canCancel` rule.
- PO detail shows an approval link when `approvalInstanceId` exists.

Files: `src/features/purchase-orders/components/purchase-order-detail.tsx`, `src/features/approvals/api.ts`.

### 3.2 Permission gating (tenant-level)

- Centralized tenant-level permission set in `useCan` and auth provider `can`.
- Tenant-level permissions survive project role narrowing via `TENANT_LEVEL_PERMISSIONS`.
- Reporting approval backlog permission stays project-scoped in backend; removed from the frontend tenant-level set.
- Fixed roles, users, audit, notifications, approvals, and policies screens.

Files: `src/features/authorization/hooks/use-can.tsx`, `src/features/auth/auth-provider.tsx`, `src/features/authorization/permissions.ts`.

### 3.3 Approvals queue

- Wired to the reporting approval-backlog endpoint.
- Unit test added: `approvals-queue.test.tsx`.
- Reporting migrations applied to the dev DB.

Files: `src/features/approvals/approvals-queue.tsx`, `src/features/approvals/approvals-queue.test.tsx`.

### 3.4 Approvals policies

- Policy `PO-USD-P2-HIGH` created through the Approvals screen.

Files: `src/features/approvals/approvals-policies.tsx`.

### 3.5 Suppliers management (first pass)

- List plus status change (approve / hold / block).
- Route `/procurement/suppliers` and procurement hub link.
- Hardcoded strings replaced with message keys.

Files: `src/features/suppliers/api.ts`, `src/features/suppliers/suppliers-list.tsx`, `src/app/[locale]/(app)/procurement/suppliers/page.tsx`.

### 3.6 Reporting exceptions

- List screen with severity, state, category, and rule code.
- Acknowledge and dismiss actions wired (row-version If-Match, permission gated).
- Route `/reporting/exceptions` and sidebar nav entry.
- Permission constants `REPORTING_EXCEPTION_VIEW`, `REPORTING_EXCEPTION_ACKNOWLEDGE`, `REPORTING_EXCEPTION_DISMISS`.

Files: `src/features/reporting/api.ts`, `src/features/reporting/exceptions-list.tsx`, `src/app/[locale]/(app)/reporting/exceptions/page.tsx`.

### 3.7 Navigation and messages

- Added reporting nav item and `reporting` message namespace (en/ar).
- Added supplier and reporting nav labels.

Files: `src/config/navigation.ts`, `src/messages/en.json`, `src/messages/ar.json`.

## 4. Verification

- Typecheck, lint, and tests pass (152 tests).
- Live smoke test `apps/web/e2e/live-smoke.spec.ts` passes.

## 5. Next Steps

1. Add supplier profile detail and filtering (uses existing `getSupplierProfile` and `changeSupplierStatus`).
2. Add a reporting hub page at `/reporting`.
3. Wire the next unwired backend endpoint with OpenAPI schemas (e.g. planning baselines, exception acknowledge/dismiss already done).
4. Clean up the debug API process and `test-results/`.

## 6. Known Open Items

- Suppliers screen is a first pass (no profile detail or filtering).
- Reporting exceptions screen has no hub page yet (nav points directly to exceptions).
- Reporting migrations applied to the dev DB only.
- Debug API process still running with debug logging.
- All new work is committed in the latest commit.
