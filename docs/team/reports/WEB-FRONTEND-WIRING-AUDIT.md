# BONYAN Web Frontend — Wiring Audit

Date: 2026-12-15
Scope: `apps/web` (tenant app + operator console) against `contracts/openapi/v1.json` and the backend modules.

## 1. Method

- Compared the 298 `/api/v1` paths in `contracts/openapi/v1.json` with the paths referenced by `openapiRequest` in `apps/web/src` (path-level match, ignoring parameter names).
- Read the route table, feature folders, mock imports, permission gates and feature API files.
- Ran the live procurement flow and the approvals policy screen against the local API.
- Operator console calls go through the Next BFF routes (`/api/operator/*`) and are not in the OpenAPI path count.

## 2. Endpoint coverage (path level)

| Area | Wired / total | Status |
| --- | --- | --- |
| Platform | 28 / 56 (+3 auth paths via BFF) | Roles, users, approvals, notifications, audit, entitlements, project members wired. Files, number series, imports, outbox dead-letter, plans, invitations accept are not wired. |
| Core | 52 / 102 | Projects, setup, work packages, zones, units, cost codes, trades/templates, list materials/parties wired. No screens for parties lifecycle, materials CRUD, material categories, unit conversions, party duplicates. |
| Procurement | 6 / 53 | Purchase orders (list, detail, create, submit, issue, cancel) and supplier list wired. Everything else is unwired. |
| Planning | 8 / 32 | Site requests wired (list, create, detail, submit, confirm, reject, return, cancel, queue). Schedule, activities, dependencies, baselines, daily reports, progress entries, work-package stages are unwired. |
| Cost | 0 / 18 | No Cost screen. All budget, period, ledger, earned-value endpoints are unwired. |
| Cash | 0 / 8 | No Cash screen. |
| Reporting | 0 / 12 | No Reporting screen. Dashboard and exceptions endpoints are unwired. |
| Docs | 0 / 4 | No Docs screen. |
| Operator console | Wired via BFF | Tenants, plans, catalog, operator auth/MFA use `/api/operator/*` BFF routes. |

These are path counts. A wired path does not mean every method is wired (for example `PUT /purchase-orders/{id}/draft` is a separate, unused path).

## 3. Screen status

| Screen / route | Status | Notes |
| --- | --- | --- |
| Login, session refresh, logout | Wired | Uses Next BFF auth routes and `/api/v1/platform/auth/me`. |
| Dashboard `/dashboard` | **Mock** | KPIs, charts, packages and procurement pipeline come from `mocks/dashboard.ts`. "Needs you" uses `mocks/tasks.ts`. No API call. |
| My tasks `/tasks` | **Mock, local only** | Board, cards, details, comments and attachments come from `mocks/tasks.ts` and `mocks/session.ts`. Drag, comment and attach only change local state. No backend task module exists in the API yet. |
| Global search (top bar) | **Not wired** | Renders an input and Ctrl+K focus. It has no submit handler and no query. |
| Procurement hub `/procurement` | Partial | Links only to Purchase Orders. |
| Purchase Orders register/detail/create | Wired | List, detail, create, submit, issue, cancel. Gaps: draft edit, amendments, supplier filter/UI, pagination, approval link on detail. Origin is manual only. |
| Site hub `/site` | Partial | Links only to Site Requests. |
| Site Requests list/detail/create | Wired | Full lifecycle actions are wired. |
| Money `/money` | **Coming soon** | Generic placeholder page. Cost and Cash APIs exist but have no screens. |
| Quality `/quality` | **Coming soon** | Generic placeholder page. No quality endpoints exist in the current OpenAPI. |
| Projects `/projects`, `/projects/new`, `/projects/[id]` and tabs | Wired | Register, create, details, setup, readiness, lifecycle, work packages, zones, members all call Core/Platform APIs. |
| System → Roles | Wired, **gating bug** | Manage actions hidden on projects whose member roles exclude `tenant_admin` (see section 4). |
| System → Approvals | Wired | Policy list, create, simulate and decision page work. No pending-approvals queue list; approvers need the notification deep link. |
| System → Automation | **Placeholder** | Static "coming soon" card. Job runs are not wired. |
| System → Master data | Partial | Links only to Cost Codes and Units pages. Materials, parties and trades have no management screens. |
| System → Notifications | Wired, **gating bug** | Inbox, preferences and bell are wired. Template management permission is checked with `useCan`. |
| System → Users | Wired, **gating bug** | User admin and role assignment wired. Manage buttons use `useCan`. |
| System → Audit | Wired, **gating bug** | Log and chain verify wired. Verify button uses `useCan`. |
| Operator console | Wired | Login, MFA, tenants, plans, catalog through BFF proxy routes. |

## 4. Critical finding: tenant permissions are narrowed by the active project

`/api/v1/platform/me/permissions?projectId=...` returns permissions narrowed by the active project's member role codes. `useCan` reads those effective permissions. When a user's project member roles do not include `tenant_admin`, tenant-wide permissions disappear from the UI, even though the tenant-level API still accepts them.

Observed live: with active project PRJ-0002 and project roles `{project_manager, procurement_officer}`, the tenant admin could not see "+ Policy" on the Approvals screen. This task fixes that screen by using the tenant-wide permission hook.

Remaining screens that still gate tenant-only actions with `useCan`:

| File | Permission | Tenant-only role |
| --- | --- | --- |
| `features/roles/roles-admin.tsx`, `role-editor-drawer.tsx` | `platform.role.manage` | `tenant_admin` |
| `features/users/users-admin.tsx`, `roles/user-roles-admin.tsx` | `platform.user.manage` | `tenant_admin` |
| `features/audit/audit-log-admin.tsx` | `platform.audit.verify` | `tenant_admin` |
| `features/notifications/notifications-inbox.tsx` | `platform.notification.manage_templates` | `tenant_admin` |

Recommended fix: either route every tenant-scoped check through `useCanTenant` (the pattern already used by cost codes and now approvals), or change the permission model so tenant-wide grants are never removed by project roles. Add a unit test with a project-narrowed permission list.

## 5. Procurement gaps

Unwired procurement areas (47 of 53 paths):

- **Purchase orders:** edit draft (`PUT /{id}/draft`), create amendment, replace amendment. The detail screen already renders `pendingVersionNo`, but there is no amend action.
- **Suppliers:** profile, status change; list is used only in the PO create form. No supplier management screen.
- **Purchase requests:** all endpoints (list, create, detail, submit).
- **RFQs:** invitations, send, quotes, revisions, extend deadline, close, reopen, comparison, freeze, award, cancel.
- **Goods receipts:** create, bulk create, list, detail, update, post, reverse, discard.
- **Supplier invoices:** list, detail, match result, rematch, disputes, hold, release hold, reject, cancel, approve for payment, post.
- **Payment batches:** list, detail, submit, release, payment execute/fail/reverse, cancel, bank file.

Other purchase-order notes:

- `features/purchase-orders/api.ts` hand-transcribes the response DTOs because Procurement responses have no OpenAPI schemas. This can drift from backend DTOs.
- No link from a purchase order to its approval instance, and no pending approval list in the Approvals screen.
- Approval outcomes depend on the Worker host running (outbox consumer). If the Worker is down, a PO stays Pending approval after an approve decision. The Worker needs `DOTNET_ENVIRONMENT=Development` for the development connection strings.

## 6. Other unwired modules

- **Planning:** project schedule, schedule activities/dependencies, baseline lifecycle, daily reports (list/detail/submit/review/return), progress entries and verification queue, work-package stages, planned progress.
- **Cost / Money:** budgets, periods (prepare/close/reopen), ledger, earned value, cost dashboard.
- **Cash:** receivables, payables, forecast, consolidated forecast.
- **Reporting:** project dashboard, trade scorecard, exceptions and acknowledgement, exception rules, approval backlog.
- **Docs:** documents, revisions, revision decisions.
- **Platform admin:** file upload/download/link, number series, imports, outbox lag and dead-letter replay, plans, invitation accept.
- **Core master data:** parties lifecycle (approve/reject/block/contacts/bank accounts/merge), materials CRUD/aliases/alternatives/categories/import, unit conversions, party duplicates.

## 7. Tests and quality

- Unit tests: 19 feature test files, 149 tests passing. Purchase orders, site requests, approvals, roles, notifications, audit, operator, auth and widgets have coverage.
- No unit tests for dashboard and tasks screens (both are mock).
- E2E: 7 Playwright specs (auth, operator, project onboarding, site requests, purchase orders, approvals, notifications/RBAC). They mock the API at the network boundary; there is no automated live-backend smoke test.
- Global search has no test and no behavior.
- Approvals policy drawer had a React "setState during render" warning. Fixed in this task.

## 8. Suggested order to finish wiring

1. Fix the permission model or switch remaining tenant-level screens to `useCanTenant`, and add a regression test.
2. Replace or clearly mark mock screens: wire Dashboard to Reporting/Cost/Cash, hide or wire My Tasks, implement or hide global search.
3. Add the approval queue and a purchase-order → approval link. Show approval status on the PO screen.
4. Finish Procurement: supplier management, PO draft edit and amendments, then purchase requests → RFQs → goods receipts → supplier invoices → payment batches.
5. Wire Money (Cost) and Planning (schedule, progress, daily reports, baselines) and Reporting (dashboard, exceptions, approval backlog).
6. Add master-data screens for parties, materials, trades and unit conversions.
7. Wire platform admin areas (files, number series, imports, outbox dead-letter) and publish Procurement response schemas so the web client stops hand-transcribing DTOs.

## 9. Changes made with this audit

- Added Platform migration `20261215030000_NormalizePurchaseOrderApprovalRecordType` to rewrite old `purchase_order` policy record types to `procurement.purchase_order`. Applied to the dev database; `PO-STD-100K` now matches.
- Created policy `PO-USD-P2-HIGH` through the Approvals screen (POST 201, stored with `procurement.purchase_order`, card rendered with the correct label).
- Fixed the "+ Policy" button being hidden by switching the Approvals policy screen and decision page to `useCanTenant`.
- Fixed the policy drawer state update during render by moving parent notifications into effects.
