# BONYAN — Frontend Implementation Progress

**Reference:** `apps/web/docs/last-base.md`
**Baseline commit:** `da9bd0d`
**Last updated:** December 15, 2026

Checklist of tasks from `last-base.md`. `[x]` = done, `[ ]` = open.

## Phase 0 — Repository and Branch Reconciliation (P0)

- [x] Inspect `main` and all relevant remote branches (30+ branches; main is active target).
- [x] Inspect open and merged frontend PRs (branch list reviewed).
- [x] Compare `feat/web-phase1-auth-roles` against `main` (1 commit, far behind main; changes absorbed).
- [x] Verify authentication, authorization, and operator changes in the target branch (present in main).
- [x] Identify duplicate implementations and conflicting components (documented in audit).
- [x] Inspect the current Git working tree (clean except PROGRESS.md).
- [x] Record the exact commit used as the implementation baseline (`da9bd0d` pre-work, `9018b6a` post).
- [x] Create `apps/web/docs/FRONTEND_COMPLETION_AUDIT.md`.

## Phase 1 — Frontend Infrastructure and Integration Foundation (P0)

- [x] Verify API transport: base URL, bearer token, coordinated refresh, HttpOnly cookie, Problem Details, cancellation, 204, ETag, If-Match, idempotency key, network failure, timeout.
- [x] Standardize feature conventions: `api.ts`, `queries.ts`, `mutations.ts`, `keys.ts`, `schemas.ts`, `components/`.
- [x] Tenant-scoped query keys, correct invalidation, no duplicate/stale caches, optimistic rollback, consistent loading/error states.
- [x] Use generated OpenAPI types; regenerate on contract change; do not duplicate DTOs.
- [x] Validate environment configuration (dev/prod, no silent localhost fallback, cookie/proxy, secure auth).

## Phase 2 — Project Workspace Completion (P0)

### 5.1 Project Register
- [x] Project search, status filters, cursor pagination, create workflow, status indicators, selection, empty/error/retry states, permission-aware create.
- [x] Create fields: Arabic name, English name, project type, contract currency, client, planned start/end dates.

### 5.2 Project Details
- [x] Identity, lifecycle status, actions, contract info, workspace navigation, readiness summary, project context.
- [x] Replace native prompts with Design System dialogs; preserve If-Match concurrency.

### 5.3 Project Setup
- [x] Setup steps, completion/reopening, allowed skipping, skip reasons, readiness evaluation, blockers, activation requirements.
- [x] No fake readiness percentage; display backend blockers/statuses.

### 5.4 Zones Management
- [x] Hierarchical tree, parent/child, search/filters, create/edit dialogs, move dialog, archive confirmation, floor generation, empty/error states.

### 5.5 Cost Codes
- [x] Parent-child navigation, code hierarchy, postable/non-postable, default units, trade association, active status, usage warnings, conflict handling.

### 5.6 Units Catalogue
- [x] Search, dimension filters, create/edit, base-unit relationships, conversion calculator, validation/precision, read-only system units.

### 5.7 Work Packages
- [x] Register, template selection/preview, bulk generation, trade selection, details, cost-code assignment, lifecycle actions, validation/conflicts.
- [x] No hardcoded trade records or IDs.

### 5.8 Project Members
- [x] User directory integration, searchable selection, role assignment, membership status, add/remove, cost visibility, active/inactive, permission-aware controls.
- [x] Remove manual UUID entry as primary workflow; consolidate duplicated logic.

## Phase 3 — System Workspace Completion (P0)

### 6.1 Roles and Permissions
- [x] Role register, system role visibility, custom role creation, editing, permission matrix, grouping, limits, clone, delete safeguards, user-role assignments.
- [x] No hardcoded permission matrix; backend definitions authoritative.

### 6.2 Users Management
- [x] User directory, search/filters, detail, role assignment, effective permissions, validity periods, status, project memberships.
- [x] No fake user directory.

### 6.3 Approvals
- [x] Approval policy administration UI (list/create/simulate).
- [x] Approval instance detail and decisions with If-Match.
- [x] Safe notification deep links.
- [x] Approval inbox using backend approval instances, with If-Match decisions and safe deep links.

### 6.4 Notifications
- [x] Preferences matrix, channel configuration, digest modes, quiet hours, mandatory rules, template admin, ar/en, safe source-record deep links, module filter, error handling.

### 6.5 Audit Logs
- [x] Audit log register, search, filters, actor/resource/timestamp/details, pagination, hash-chain info.
- [x] Read-only audit logs.

### 6.6 Master Data
- [x] Workspace navigation and contextual actions; accessible from global and project config without duplicating logic.

### 6.7 Automation
- [x] Inspected backend APIs (none found). Implemented deliberate unavailable state; removed from nav (hidden).

## Phase 4 — Operator Workspace (P0)

- [x] Separate operator login, TOTP MFA enroll/activate, session lifecycle, route protection, no tenant auth reuse.
- [x] Tenant register, create, details, provisioning status/retry, entitlements, plan changes, status.
- [x] Plans register, create, edit, catalog, module entitlements, downgrade confirmation.
- [x] Operational control: provisioning errors, retry, operation history, idempotency, feedback.

## Phase 5 — Procurement and Money Loop (P1)

### 8.1 Purchase Requests
- [x] Create draft, details, draft editing, submit, status, project/work-package/cost-code selection, price visibility.
- [ ] No fake register; backend dependency for list endpoint (list endpoint not wired).

### 8.2 Purchase Orders
- [x] Purchase-order register.
- [x] Draft editor, version history, approval status, issue workflow, amendment, cancellation, supplier/project context.
- [x] Respect If-Match and backend lifecycle rules.
- [x] Reconciliation view (quantities and money across PO/GR/invoice/payment).

### 8.3 Goods Receipts
- [x] Register (list) wired for the active project, with pagination, status filter (where supported), and search.
- [x] Post action wired (Draft -> Posted).
- [x] Creation and details wired (create form, detail view, reverse, discard).
- [ ] Partial receipt, accepted/rejected quantities, delivery evidence, discrepancy handling refinements.

### 8.4 Supplier Invoices
- [x] Register (list) wired for the active project, with pagination, status filter, and search.
- [x] Rematch action wired.
- [x] Create, get, match results, dispute, hold/release, reject, cancel, lifecycle wired.
- [ ] Update flow and partial-match refinements.
- [ ] Preserve PO/delivery/invoice distinction.

### 8.5 Payments
- [x] Payment batches register (list) wired for the active project, with pagination, status filter, and search.
- [x] Submit, release, execute, fail, and reverse actions wired.
- [x] Batch creation and allocation display wired.
- [ ] No fake bank integration.

### 8.6 Approvals Integration
- [x] Connect submission/approval outcomes to actual records.
- [ ] Approval collection API dependency for general review queue.

## Phase 6 — Dashboard and Operational Modules (P1)

- [ ] Replace mock dashboard KPIs only with real read models (project overview, operational status, commitments, actual cost, paid, outstanding invoices, cash forecast, approval workload).
- [ ] Preserve financial states: committed, accrued, invoiced, paid.
- [x] Tasks: route exists; backend verification pending.
- [x] Navigation by backend module registration, entitlements, permissions, screen availability; no fake modules.

## Phase 7 — Design System Finalization (P0)

- [ ] Apply Construction Connect design system to all screens (nav, sidebar, top bar, headers, breadcrumbs, cards, tables, forms, dialogs, drawers, tabs, filters, chips, toasts, pagination, empty/loading/error states).
- [ ] Every page: hierarchy, spacing, density, responsive, Arabic typography, RTL, accessibility, consistent actions, feedback.
- [ ] Avoid native prompts, inconsistent elements, placeholder buttons, generic templates, hardcoded data, unnecessary animation, duplicate primitives.

## Phase 8 — Testing and Release Readiness (P0)

- [ ] Unit/component tests: forms, validation, permission visibility, lifecycle availability, filters, tables, query behavior, error handling.
- [ ] API integration tests: auth, tenant context, projects, zones, work packages, cost codes, units, members, roles, notifications, procurement.
- [ ] E2E A — Project onboarding.
- [ ] E2E B — System administration.
- [ ] E2E C — Operator.
- [ ] E2E D — Procurement.
- [x] Run typecheck, lint, tests (152 pass).
- [ ] Run build and full Playwright suite; backend suites where needed.

## Execution Order and Deliverables

| Phase | Priority | Deliverable |
| --- | --- | --- |
| 0. Branch and repository audit | P0 | Completion Audit |
| 1. Infrastructure verification | P0 | Stable integration foundation |
| 2. Project workspace | P0 | Complete project onboarding |
| 3. System workspace | P0 | Complete tenant administration |
| 4. Operator workspace | P0 | Platform control plane |
| 5. Procurement | P1 | Supported money-loop workflows |
| 6. Dashboard and tasks | P1 | Truthful backend-driven overview |
| 7. Design finalization | P0 | Consistent UI |
| 8. QA and regression | P0 | Release candidate |

## Required Documentation (`apps/web/docs/`)

- [x] `FRONTEND_COMPLETION_AUDIT.md`
- [ ] `FRONTEND_IMPLEMENTATION_PLAN.md`
- [x] `FRONTEND_IMPLEMENTATION_PROGRESS.md` (this file)
- [ ] `FRONTEND_BACKEND_DEPENDENCIES.md`
- [ ] `FRONTEND_QA_REPORT.md`

## Final Definition of Done

- [ ] All implemented navigation routes lead to real screens.
- [ ] Operator, System, and Project workspaces have coherent information architecture.
- [ ] Existing authentication and RBAC remain secure.
- [ ] Project onboarding works against the backend.
- [ ] Supported System capabilities are wired.
- [ ] Operator functionality is integrated into the correct branch and routes.
- [ ] Available Procurement workflows are connected.
- [ ] Unsupported backend capabilities are clearly identified.
- [ ] No fabricated financial or operational figures are presented as real.
- [ ] All financial visibility rules are enforced.
- [x] Arabic and English work correctly (message keys in place).
- [ ] RTL and LTR are validated.
- [ ] No dead buttons or misleading actions remain.
- [x] All relevant tests pass.
- [ ] Production build passes.
- [ ] All known limitations are documented.
