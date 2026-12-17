# BONYAN Mobile — Implementation & Backend Integration Master Plan

**Repository:** https://github.com/bonyancore/bonyan  
**Product:** Construction Connect — BONYAN  
**Target:** Arabic-first, multi-tenant construction operating system for Egypt and Saudi Arabia  
**Primary mobile users:** Site engineers, project managers, and authorized finance/management users

> **Important:** This document is an implementation blueprint, not a claim that every listed capability is already implemented. Before coding, reconcile the current branch, backend OpenAPI contract, database migrations, authorization policies, and Notion plan. Do not invent endpoints or infer completeness from folder names, DTOs, or service registrations.

---

## 1. Executive Summary

The mobile app should become the field execution layer of BONYAN. It should make high-frequency site workflows fast, reliable, evidence-backed, and usable in Arabic under real construction-site conditions.

The primary business loop is:

**Site Request → Purchase Order → Delivery & Photo Receipt → Progress / Certificate → Retention → Cash Forecast**

The mobile app should prioritize site operations and field capture. Complex configuration, large data tables, and advanced financial administration can remain web-first unless there is a clear field-use case.

The existing mobile implementation is a meaningful foundation rather than a complete mobile operating system. The current implementation has been described as including Expo Router, authentication/session infrastructure, API and OpenAPI integration, React Query, tenant-aware query keys, project context, procurement hooks, persistent purchase-request drafts, evidence upload/linking, request submission, localization, RTL support, and shared UI components.

These are implementation signals that must be verified against the live repository and tested end to end. In particular:

- A create → upload/link evidence → submit sequence is not automatically exactly-once.
- A draft saved locally is not necessarily a durable offline queue.
- A backend module does not prove that a mobile-ready API exists.
- A screen that renders data does not prove that permissions, tenant isolation, retries, and lifecycle transitions are correct.

---

## 2. Product Principles

1. **Arabic-first and RTL by default.** English remains supported, but Arabic is the primary field experience.
2. **Site-first workflows.** Common actions should take seconds, not require navigating complex ERP screens.
3. **Evidence-backed operations.** Photos, attachments, timestamps, authorship, and entity relationships must be traceable.
4. **Tenant and project isolation.** Every request, cache entry, local draft, upload, and queued operation must be scoped to the authenticated user and tenant; project scope should be applied where relevant.
5. **Financial precision.** Do not use JavaScript floating-point arithmetic for authoritative financial calculations. Respect backend decimal precision and currency rules (including the established `numeric(18,4)` approach where applicable).
6. **Append-only financial history.** Do not silently overwrite posted financial records. Corrections should follow explicit reversal/adjustment workflows.
7. **Human-in-the-loop.** The app supports decisions and execution; it must not silently approve, certify, or post financial actions.
8. **Resilient field use.** Handle weak connectivity, interrupted uploads, app restarts, and duplicate taps.
9. **Backend is authoritative.** Client-side validation and permission checks improve UX but never replace server-side validation and authorization.
10. **Design-system consistency.** Use BONYAN's actual design tokens and components. Do not introduce a generic template or a parallel design system.

---

## 3. Current-State Audit — What Must Be Verified

Use the following as an audit checklist. Mark each item only after finding implementation evidence and running relevant tests.

### 3.1 Mobile foundation

- [ ] Expo SDK and React Native versions are compatible with the supported build environment.
- [ ] Expo Router route groups and navigation guards are understood.
- [ ] Authentication lifecycle is complete: login, refresh, logout, expiry, revoked session, app restart.
- [ ] Secure token storage is used appropriately; secrets are not stored in plain AsyncStorage.
- [ ] Refresh-token rotation and concurrent refresh requests are handled safely.
- [ ] Tenant and active-project context survive app restart appropriately.
- [ ] API client has consistent base URL, headers, timeout, cancellation, and error normalization.
- [ ] Generated OpenAPI client is reproducible and committed/generated according to repository conventions.
- [ ] React Query keys include the correct tenant/user/project dimensions.
- [ ] Logout and tenant switching clear or isolate sensitive cached data.
- [ ] Localization and RTL behavior are consistent across all routes.
- [ ] Crash reporting and structured client logging avoid sensitive data.

### 3.2 Procurement flow

Verify the current flow in code and tests:

1. User opens a project and chooses the relevant context.
2. User creates or resumes a purchase-request draft.
3. User enters items, quantities, units, cost codes, and required details.
4. User captures or selects evidence.
5. Files are uploaded and associated with the correct request.
6. User reviews the request.
7. User submits the request.
8. Backend validates permissions and business rules.
9. User sees the authoritative server status and request history.

Audit specifically:

- [ ] Draft persistence survives app restart.
- [ ] Drafts are isolated by user and tenant.
- [ ] Existing draft IDs are reused safely.
- [ ] Repeated submit taps cannot create duplicate business records.
- [ ] Interrupted upload can resume or retry without orphaning files.
- [ ] A partial failure is recoverable and visible to the user.
- [ ] Server-side idempotency exists for create/submit operations where required.
- [ ] Request detail and history reflect server state, not optimistic assumptions.
- [ ] Validation errors map to the correct fields.
- [ ] Permissions are enforced by the backend for every mutation.

### 3.3 Backend capability verification

A backend module, migration, repository, DTO, or service registration is not sufficient evidence of a complete capability. For each business capability, verify:

- Domain model and lifecycle rules.
- Application command/query handlers.
- API endpoint and authorization policy.
- Persistence and migrations.
- Validation and concurrency handling.
- Audit/event behavior.
- Integration and acceptance tests.
- OpenAPI contract.
- Mobile usability and error semantics.

Use this initial status matrix, then replace every status with repository evidence:

| Capability | Initial assessment | Evidence required |
|---|---|---|
| Authentication and tenant context | Foundation exists; verify completeness | Endpoints, policies, refresh/logout tests |
| Projects and site context | Foundation exists; verify coverage | Project, zone, work-package and cost-code APIs |
| Purchase requests | Core flow appears present; verify lifecycle | Create, detail, submit, approve/reject, history |
| Purchase orders | Partial / requires verification | Create/issue/amend/cancel and request linkage |
| File upload and evidence | Foundation appears present | Upload lifecycle, ownership, linking, retry |
| Delivery / goods receipt | Not yet proven complete | Expected deliveries, partial receipt, discrepancy |
| Daily site reports | Not yet proven complete | Create/edit/submit, media, approvals |
| Progress tracking | Not yet proven complete | Quantities, work packages, evidence, review |
| Approvals and notifications | Partial / requires verification | Inbox, unread state, actions, push/deep links |
| Certificates / مستخلصات | Not yet proven mobile-ready | Measurement, review, approval, posting |
| Retention | Backend capability requires mobile-contract verification | Rules, calculations, release, audit |
| Cash forecast | Backend cash services/migrations have been reported; mobile integration unverified | Read APIs, filters, snapshot freshness, permissions |
| Offline sync | Partial at best until proven | Durable outbox, idempotency, conflict policy |

A prior repository review reported cash-related migrations and services, including initial cash, payable lifecycle, forecast settings, dirty-state tracking, payable-plan audit, and forecast snapshots. Re-check the current branch and migration history before relying on this. Backend capability does not establish that the mobile app has the required endpoints or permission model.

---

## 4. Business Workflow and Ownership

### 4.1 Core workflow

```mermaid
flowchart TD
    A[Site engineer creates request] --> B[Project / cost-code validation]
    B --> C[Evidence upload and linking]
    C --> D[Request submitted]
    D --> E[Manager review / approval]
    E --> F[Purchase order issued]
    F --> G[Materials delivered to site]
    G --> H[Photo receipt and quantity verification]
    H --> I[Discrepancy / partial receipt handling]
    I --> J[Progress and measured work]
    J --> K[Certificate / مستخلص]
    K --> L[Retention and payable lifecycle]
    L --> M[Cash forecast]
```

### 4.2 Mobile vs web responsibility

**Mobile-first**
- Field purchase requests.
- Photo evidence capture.
- Delivery receipt and discrepancy capture.
- Daily site reports.
- Progress updates and field measurements.
- Approval inbox and lightweight approve/reject actions.
- Notifications and task deep links.
- Read-only project financial summaries where authorized.

**Web-first unless validated otherwise**
- Tenant-wide administration.
- Complex role and permission matrix editing.
- Bulk procurement and ERP data management.
- Detailed accounting configuration.
- Advanced cash planning and forecasting configuration.
- Large reports, exports, and reconciliation work.

The mobile app may expose simplified views for web-first capabilities, but must not duplicate complex administration without a validated user need.

---

## 5. Mobile Screen Inventory

Treat this as the target inventory. For each screen, document its route, persona, data dependencies, permissions, loading/error/empty states, and acceptance tests.

### 5.1 Authentication and account

1. Splash / session restoration
2. Login
3. Session-expired / re-authentication
4. Account profile
5. Logout confirmation

**Integration:** authentication endpoints, refresh lifecycle, current-user endpoint, tenant memberships, secure storage.

### 5.2 Home and project context

6. Home dashboard
7. Project selector
8. Project overview
9. Project/site context selector
10. Zone / work-package selector
11. Cost-code and unit selection

**Integration:** current user, tenant, projects, project membership, zones, work packages, cost codes, units, materials, and project summary APIs.

### 5.3 Procurement

12. Purchase-request list
13. Request filters/search
14. New request
15. Request draft editor
16. Request item editor
17. Evidence capture and attachment picker
18. Request review
19. Request detail
20. Request activity/history
21. Request status and approval outcome

**Integration:** purchase-request list/detail/create/update/submit APIs, reference-data APIs, file upload lifecycle, evidence linking, and activity/history.

### 5.4 Purchase orders and deliveries

22. Purchase-order list
23. Purchase-order detail
24. Expected delivery list
25. Receive delivery
26. Partial receipt
27. Discrepancy / damaged / missing items
28. Delivery evidence and photos
29. Receipt history

**Integration:** purchase-order read APIs, delivery scheduling/expected delivery, receipt creation, receipt item quantities, discrepancy records, file linking, and receipt history. Do not build these screens against guessed endpoints.

### 5.5 Site operations

30. Daily report list
31. Create daily report
32. Weather / workforce / equipment / activities sections (only if supported by the product contract)
33. Daily report evidence
34. Progress overview
35. Progress update
36. Work-package progress detail

**Integration:** daily-report lifecycle, progress records, project work packages, units, evidence, review/approval, and activity history.

### 5.6 Approvals and notifications

37. Approval inbox
38. Approval detail
39. Approve / reject with reason
40. Notification center
41. Notification detail / deep link

**Integration:** inbox queries, unread counts, notification read state, approval commands, action permissions, and deep-link resolution.

### 5.7 Commercial and finance visibility

42. Certificate / مستخلص list
43. Certificate detail
44. Certificate measurement/review (only if explicitly supported for mobile)
45. Retention summary
46. Payables summary
47. Cash forecast summary

**Integration:** certificate lifecycle, retention rules and balances, payable lifecycle, cash forecast snapshots, freshness metadata, and finance permissions. Financial values must come from authoritative backend calculations.

### 5.8 Files and settings

48. Project files
49. Attachment preview
50. Upload retry/status
51. Language and preferences
52. App diagnostics / sync status

---

## 6. Recommended Mobile Architecture

Keep the architecture feature-oriented and reuse existing repository conventions. Do not create a second API client, query layer, or design system if one already exists.

```text
apps/mobile/
  app/                         # Expo Router routes and layouts
  src/
    core/
      api/                     # Shared API client and generated client
      auth/                    # Session and authentication lifecycle
      query/                   # Query client and cache policy
      storage/                 # Secure and durable storage adapters
      offline/                 # Outbox, sync worker, retry policy
      permissions/             # Permission helpers for UX only
      localization/            # Arabic/English, RTL, formatting
      telemetry/               # Safe structured logs and crash reporting
      navigation/              # Deep-link and route helpers
    design-system/             # Existing BONYAN tokens and components
    features/
      dashboard/
      projects/
      project-context/
      procurement/
      purchase-orders/
      deliveries/
      site-reports/
      progress/
      approvals/
      notifications/
      files/
      certificates/
      cash/
      profile/
```

### 6.1 Data flow

```mermaid
flowchart TD
    UI[Screen / route] --> HOOK[Feature query or mutation hook]
    HOOK --> SERVICE[Feature service]
    SERVICE --> CLIENT[Generated OpenAPI client]
    CLIENT --> API[Shared API client]
    API --> BACKEND[ASP.NET Core API]
    BACKEND --> APP[Application / domain rules]
    APP --> DB[(Database)]
    HOOK --> CACHE[React Query cache]
    HOOK --> LOCAL[Durable local draft / outbox]
```

### 6.2 Integration rules

- Generate or update the API client from the current backend OpenAPI document.
- Keep API transport concerns in the shared client.
- Keep business-specific request/response mapping in feature services.
- Keep React Query hooks in feature query modules.
- Use typed DTOs; avoid `any` and ad-hoc response shapes.
- Normalize API errors centrally, but preserve field validation details.
- Cancel stale queries when changing tenant/project context.
- Invalidate only relevant query families after mutations.
- Never treat an optimistic update as authoritative for approvals or financial posting.
- Do not put business rules only in React components.
- Do not hardcode endpoint paths until verified against the OpenAPI contract.

### 6.3 Tenant-aware cache and local data

Every tenant-scoped query key must include the tenant identifier. Include user identity when data visibility can differ by user, and project identity for project-specific resources.

On logout or tenant switch:
- Cancel in-flight requests.
- Clear or isolate sensitive cache entries.
- Remove or quarantine local drafts that do not belong to the active identity.
- Ensure pending uploads/outbox items cannot be replayed under another user or tenant.
- Re-fetch the authoritative user and tenant context.

---

## 7. API Contract and Integration Matrix

Create and maintain `apps/mobile/docs/API_INTEGRATION_MATRIX.md` with one row per screen action.

Required columns:

| Field | Meaning |
|---|---|
| Feature / screen | Where the API is used |
| User action | Exact interaction |
| HTTP method + path | Exact OpenAPI operation |
| Request schema | Generated request type |
| Response schema | Generated response type |
| Auth requirement | Authenticated / public / refresh |
| Tenant scope | How tenant context is enforced |
| Project scope | Whether project context is required |
| Permission | Exact server-side policy/permission |
| Lifecycle transition | State change caused |
| Idempotency | Key or server behavior |
| Offline behavior | Online-only, draft-only, queued |
| Cache impact | Query keys to update/invalidate |
| Error mapping | Expected errors and UI behavior |
| Tests | Contract/integration/E2E coverage |

Do not use placeholder endpoint paths in implementation. If an operation is missing, record it as a backend gap and agree on the contract before building the client feature.

### 7.1 Proposed contract groups to verify

These are capability groups, not guaranteed endpoint names:

- Authentication: login, refresh, logout, current user.
- Tenant: memberships, active tenant context, permissions.
- Projects: list, detail, membership, site context.
- Reference data: zones, work packages, cost codes, materials, units.
- Procurement: list, detail, create/update draft, submit, activity.
- Files: create upload, upload bytes, complete upload, link/unlink, metadata.
- Purchase orders: list, detail, expected deliveries.
- Deliveries: receive, partial receive, discrepancy, evidence, history.
- Site reports: create/update/submit/detail/list.
- Progress: read/update/submit/review.
- Approvals: inbox, detail, approve, reject.
- Notifications: list, unread count, mark read.
- Certificates: list/detail/measurement/review/approval.
- Retention: read balances and release lifecycle.
- Cash: forecast summary/snapshot, payables summary.

---

## 8. Critical Procurement Mutation Design

A typical request submission workflow may require multiple server operations:

1. Create a request or reuse an existing draft ID.
2. Upload evidence files.
3. Link uploaded files to the request.
4. Submit the request.
5. Refresh detail and list state.

This workflow can partially fail. The UI and backend contract must support recovery.

### 8.1 Required safeguards

- Generate a client operation ID for each logical submission attempt.
- Use server-supported idempotency keys for create/submit operations.
- Persist the server-created request ID immediately after creation.
- Persist upload IDs and completion state.
- Do not clear the local draft until the server confirms the final intended state.
- On retry, reconcile server state before repeating a mutation.
- Make duplicate taps harmless.
- Show which step failed and provide a safe retry path.
- Ensure uploaded files are owned by the correct tenant/user and can be safely linked.
- Provide cleanup for abandoned temporary uploads where supported.

### 8.2 State model

```text
DRAFT
  -> CREATING
  -> CREATED
  -> UPLOADING_EVIDENCE
  -> EVIDENCE_LINKED
  -> SUBMITTING
  -> SUBMITTED

Recoverable failure states:
CREATE_FAILED
UPLOAD_FAILED
LINK_FAILED
SUBMIT_FAILED
RECONCILIATION_REQUIRED
```

Do not invent these as backend enum values. They may be client-side workflow states; map them to the real server lifecycle.

---

## 9. File Upload and Evidence Lifecycle

Recommended flow:

1. Capture/select media.
2. Validate file type, size, and count.
3. Compress or resize images according to product policy.
4. Create upload metadata using the backend contract.
5. Upload bytes to the returned destination.
6. Complete/finalize the upload.
7. Receive authoritative file ID and metadata.
8. Link the file to the business entity.
9. Verify the link in the entity detail response.
10. Persist retry state until completion.

Required behavior:
- Progress indication.
- Cancel/retry where safe.
- App restart recovery.
- Duplicate-safe upload completion.
- File ownership validation.
- Tenant isolation.
- Clear failure messages.
- No assumption that a local file URI is a durable server attachment.
- Avoid logging signed upload URLs, tokens, or private file metadata.

---

## 10. Offline and Synchronization Strategy

Do not describe the app as offline-first until it has a durable queue and tested reconciliation.

### 10.1 Local persistence

Use appropriate storage by data type:
- Secure storage for credentials/secrets.
- Durable database for drafts and outbox records.
- Temporary cache for non-sensitive read data.
- File-system storage for pending media, with lifecycle cleanup.

Every local record should include:
- Local record ID.
- Tenant ID.
- User ID.
- Project ID where applicable.
- Entity type and local/server entity ID.
- Operation type.
- Payload version.
- Created/updated timestamps.
- Retry count and next retry time.
- Idempotency/operation ID.
- Sync status and last error category.

### 10.2 Sync policy

- Draft creation/editing can be available offline.
- Photo capture can be queued locally.
- Uploads can retry when connectivity returns.
- Read-only cached data can be shown with a visible stale indicator.
- Approval, rejection, certificate approval, payment, posting, and other high-impact financial actions should remain online-only unless an explicit backend-supported offline protocol exists.
- Conflicts must be surfaced; do not silently overwrite server changes.
- Reconcile server state before replaying an uncertain operation.

### 10.3 Outbox lifecycle

```mermaid
flowchart TD
    A[User action] --> B[Persist local operation]
    B --> C{Network available?}
    C -- No --> D[Keep queued and show pending]
    C -- Yes --> E[Send with idempotency key]
    E --> F{Server result}
    F -- Success --> G[Persist server ID and sync state]
    F -- Retryable --> H[Backoff and retry]
    F -- Conflict --> I[Reconcile / ask user]
    F -- Permanent error --> J[Show actionable error]
```

---

## 11. BONYAN Design System Requirements

The mobile implementation must use the actual design-system source in the repository (including any authoritative design specification such as `apps/web/docs/final.md`, if still current) and existing mobile tokens/components.

Before UI work:
1. Locate the canonical design-system document.
2. Locate mobile theme/token definitions.
3. Locate shared components and typography.
4. Compare web and mobile semantic tokens.
5. Document any platform-specific differences.
6. Obtain confirmation before introducing new brand-level tokens.

### 11.1 Shared component inventory

Reuse existing equivalents first. Create only missing components:

- `AppScreen`
- `AppHeader`
- `ProjectSelector`
- `BottomNavigation`
- `StatusBadge`
- `MetricCard`
- `EmptyState`
- `ErrorState`
- `LoadingSkeleton`
- `SearchField`
- `FilterSheet`
- `FormSection`
- `TextField`
- `SelectField`
- `DatePicker`
- `PhotoEvidencePicker`
- `AttachmentPreview`
- `Timeline`
- `ApprovalCard`
- `ConfirmDialog`
- `SyncStatusIndicator`

### 11.2 Arabic and RTL checklist

- RTL is applied at the correct app/navigation level.
- Use logical start/end spacing rather than hardcoded left/right assumptions.
- Verify text alignment, icons, chevrons, back navigation, and gestures.
- Do not mirror direction-neutral icons unnecessarily.
- Test mixed Arabic/English content.
- Format currency, quantities, dates, and numbers consistently.
- Use a font that renders Arabic correctly at all supported weights.
- Ensure form fields and keyboard behavior work in RTL.
- Test long Arabic labels, validation messages, and truncation.
- Verify accessibility labels and screen-reader order.

### 11.3 Screen quality checklist

Every screen must account for relevant states:
- Initial loading.
- Refreshing.
- Empty state.
- Error and retry.
- Permission denied.
- Offline / stale data.
- Partial data.
- Validation errors.
- Long content and scrolling.
- Keyboard visibility.
- Small screen and safe areas.
- Accessibility.
- Light/dark mode if supported by the current product system.

---

## 12. Phased Implementation Roadmap

Do not start all phases at once. Complete each phase's exit criteria before moving to dependent work.

### Phase 0 — Repository, Notion, and Contract Reconciliation

**Goal:** Establish the true implementation baseline.

Tasks:
- Check current branch, working tree, commit, and remotes.
- Read the mobile app structure and all existing feature modules.
- Read backend solution structure, modules, endpoints, policies, migrations, and tests.
- Export/read the current OpenAPI document.
- Review the relevant Notion product plan and implementation status.
- Locate the canonical BONYAN design-system source.
- Build a screen-to-endpoint-to-permission matrix.
- Mark each feature as implemented, partial, missing, or blocked, with file/test evidence.
- Identify backend gaps separately from mobile gaps.

Deliverables:
- `IMPLEMENTATION_MASTER_PLAN.md`
- `BACKEND_MOBILE_CONTRACT.md`
- `SCREEN_INVENTORY.md`
- `API_INTEGRATION_MATRIX.md`
- `PERMISSION_MATRIX.md`
- `DESIGN_SYSTEM_RULES.md`
- `OFFLINE_SYNC_SPEC.md`
- `QA_ACCEPTANCE_MATRIX.md`

Exit criteria:
- Every target screen has a verified data contract or a documented backend gap.
- No endpoint is assumed based on naming alone.
- Design-system source of truth is identified.
- Current-state claims have code/test evidence.

### Phase 1 — Foundation Hardening

**Goal:** Make the existing app safe and predictable.

Tasks:
- Stabilize auth refresh and logout.
- Verify tenant switching and cache isolation.
- Normalize API errors.
- Validate generated OpenAPI client workflow.
- Add request cancellation and safe timeout handling.
- Ensure secure token storage.
- Harden deep links and protected routes.
- Add safe telemetry.
- Add integration tests for session expiry and tenant switching.

Exit criteria:
- No cross-tenant cache/data leakage in tests.
- Refresh races and expired sessions are handled.
- Logout clears sensitive state.
- API failures produce consistent UI states.

### Phase 2 — Projects and Home Dashboard

**Goal:** Provide reliable project context and useful field landing screen.

Screens:
- Home dashboard.
- Project selector.
- Project overview.
- Site/context selector.

Tasks:
- Integrate authoritative project and membership APIs.
- Load zones, work packages, cost codes, units, and materials as supported.
- Make active project context explicit.
- Add permission-aware shortcuts.
- Show meaningful empty and error states.
- Keep dashboard metrics sourced from backend APIs.

Exit criteria:
- Project context cannot leak across tenants.
- Every dashboard card links to a valid destination.
- No fabricated metrics or placeholder production data.

### Phase 3 — Complete Procurement

**Goal:** Deliver the full purchase-request field workflow.

Screens:
- Request list and filters.
- Create/edit draft.
- Item editor.
- Evidence picker.
- Review and submit.
- Request detail and history.

Tasks:
- Verify all request lifecycle endpoints.
- Complete item/unit/cost-code validation.
- Implement robust draft persistence.
- Implement upload/link recovery.
- Add idempotent submission behavior.
- Add server-state reconciliation.
- Implement history and status transitions.
- Add permission-aware actions.

Exit criteria:
- Request can be created, resumed, submitted, and inspected end to end.
- Repeated actions do not create duplicate requests.
- App restart during upload/submission is recoverable.
- Backend tests cover lifecycle and authorization.

### Phase 4 — Purchase Orders and Delivery Receiving

**Goal:** Close the procurement-to-site-receipt loop.

Screens:
- PO list/detail.
- Expected deliveries.
- Receive delivery.
- Partial receipt.
- Discrepancy capture.
- Receipt evidence/history.

Tasks:
- Confirm PO and delivery APIs with backend team.
- Support partial quantities and multiple receipt events.
- Capture photos and delivery evidence.
- Capture damaged/missing/incorrect items.
- Preserve links between request, PO, delivery, receipt, and files.
- Add server-side validation and audit history.

Exit criteria:
- A PO can be traced to one or more receipts.
- Partial receipt and discrepancy cases work.
- Receipt quantities and statuses are server-authoritative.
- Evidence is accessible from the correct business entity.

### Phase 5 — Daily Site Reports and Progress

**Goal:** Capture site execution with structured evidence.

Screens:
- Daily report list/create/detail.
- Progress overview/update.
- Work-package detail.

Tasks:
- Confirm report and progress domain rules.
- Capture supported site conditions and activity data.
- Attach photos and relevant files.
- Validate units and measured quantities.
- Add draft/submit/review lifecycle as supported.
- Show timeline and historical changes.

Exit criteria:
- Reports and progress updates are attributable and traceable.
- Quantities use authoritative units and validation.
- Evidence links are stable and visible.

### Phase 6 — Approvals and Notifications

**Goal:** Make pending work actionable.

Screens:
- Approval inbox.
- Approval detail.
- Approve/reject with reason.
- Notification center/detail.

Tasks:
- Integrate server-authoritative inbox and unread count.
- Resolve deep links safely.
- Display action permissions and current status.
- Require confirmation and reason where policy demands.
- Handle stale items and concurrent decisions.
- Add push notifications only when the backend/device registration contract is ready.

Exit criteria:
- Unauthorized actions are blocked by backend and hidden/disabled in UX.
- Stale approvals refresh safely.
- Duplicate approval actions are handled.
- Notification links open the correct tenant-scoped entity.

### Phase 7 — Certificates, Retention, and Cash Visibility

**Goal:** Expose the downstream commercial status without duplicating accounting logic.

Screens:
- Certificate list/detail.
- Retention summary.
- Payables summary.
- Cash forecast summary.

Tasks:
- Verify certificate and payable lifecycle APIs.
- Confirm finance permissions and project/tenant scope.
- Display backend-calculated values only.
- Show currency, as-of date, forecast freshness, and relevant status.
- Avoid client-side authoritative retention or cash calculations.
- Keep complex edits/configuration web-first unless approved.

Exit criteria:
- Displayed financial values reconcile with backend source.
- Currency and precision are consistent.
- Access is permission-checked.
- Forecast freshness/staleness is visible.

### Phase 8 — Durable Offline and Sync

**Goal:** Support resilient field capture under unreliable connectivity.

Tasks:
- Implement durable local drafts.
- Implement a tenant/user-scoped outbox.
- Add idempotency and retry/backoff.
- Persist pending media safely.
- Add sync status UI.
- Add conflict detection and reconciliation.
- Add app restart and network-transition tests.
- Keep high-impact approval/financial actions online-only unless explicitly supported.

Exit criteria:
- Pending operations survive app restart.
- Retries do not duplicate business records.
- Tenant/user switching cannot replay another user's queued operations.
- Conflicts are surfaced, not silently overwritten.

### Phase 9 — Quality, Security, and Release

**Goal:** Release a reliable production field app.

Tasks:
- Unit tests for domain/UI helpers.
- API contract tests.
- Integration tests for feature flows.
- E2E tests on real supported device sizes.
- RTL and Arabic visual regression checks.
- Accessibility checks.
- Performance profiling on representative Android devices.
- Upload/network interruption tests.
- Security review of tokens, local data, deep links, and logs.
- Build/release pipeline and environment validation.
- Crash and operational monitoring.
- Release notes and rollback plan.

Exit criteria:
- Critical workflows pass E2E.
- No known tenant-isolation or authorization defects.
- No critical crash or data-loss issues.
- Release build is reproducible.
- Support/diagnostic process is documented.

---

## 13. Permission and Persona Model

The exact permission names must come from the backend. Do not invent permission strings in the client.

### Site Engineer
Typical responsibilities:
- View assigned projects and site context.
- Create/edit own eligible drafts.
- Submit purchase requests.
- Capture delivery evidence if assigned/authorized.
- Submit daily reports and progress updates.
- View relevant request and delivery history.

### Project Manager
Typical responsibilities:
- View project operations.
- Review assigned requests and site reports.
- Approve/reject where authorized.
- Monitor deliveries and progress.
- Review certificates where authorized.

### Finance / Management
Typical responsibilities:
- View authorized commercial summaries.
- Review payables, retention, and cash forecast.
- Access finance-sensitive records only within assigned tenant/project scope.
- Perform financial actions only where explicitly authorized.

For each role, map:
- Persona.
- Backend role/permission claims.
- Tenant scope.
- Project scope.
- Read actions.
- Write actions.
- Approval actions.
- Sensitive financial actions.
- UI visibility behavior.
- Server enforcement policy.
- Tests proving allow and deny cases.

---

## 14. Testing Strategy and Acceptance Matrix

Every feature should have tests at the appropriate levels.

### Unit tests
- Formatting and localization.
- Validation.
- Query-key construction.
- Permission helper behavior.
- State mapping.
- Retry/backoff calculations.
- Draft serialization/versioning.

### API/contract tests
- Request/response schema compatibility.
- Auth and tenant headers/context.
- Validation error mapping.
- Idempotency behavior.
- Upload lifecycle.
- Authorization failures.

### Integration tests
- Draft persistence.
- Tenant switch and cache cleanup.
- Request create/submit.
- Evidence upload/link.
- Partial failure and retry.
- App restart recovery.
- Approval concurrency.
- Offline outbox reconciliation.

### E2E tests
At minimum:
1. Login and restore session.
2. Switch project.
3. Create purchase request.
4. Add item and evidence.
5. Submit request.
6. Reopen request detail and history.
7. Receive a PO delivery, including partial receipt if supported.
8. Submit a daily report.
9. Review an approval as an authorized user.
10. Verify unauthorized user cannot perform the same action.
11. Restart app during a pending upload and recover.
12. Switch tenant and verify no prior tenant data appears.

### Definition of Done

A feature is not complete until:
- UI follows BONYAN design-system rules.
- Arabic and RTL are tested.
- Loading, error, empty, offline, and permission states are handled where relevant.
- API contract is verified.
- Server-side authorization is in place.
- Tenant/project scoping is tested.
- Unit/integration/E2E coverage is appropriate.
- Analytics/logging contain no secrets or sensitive payloads.
- Documentation and screen/API matrix are updated.

---

## 15. Recommended Sprint Order

### Sprint A — Stabilize and finish existing mobile foundation
- Audit current branch and remove duplicate infrastructure.
- Verify auth, tenant, and project context.
- Verify API client and generated client.
- Complete dashboard and project selection.
- Harden purchase-request drafts.
- Harden upload retry and submission reconciliation.
- Complete request detail/history.
- Add E2E coverage for procurement.

### Sprint B — Delivery workflow
- Agree backend PO/receipt contracts.
- Implement PO list/detail.
- Implement expected deliveries.
- Implement partial receiving.
- Implement discrepancy capture.
- Link and display receipt evidence.

### Sprint C — Site execution
- Daily reports.
- Progress updates.
- Work-package views.
- Evidence and history.

### Sprint D — Approvals and commercial visibility
- Approval inbox and actions.
- Notifications and deep links.
- Certificates and retention visibility.
- Payables and cash forecast summaries.

### Sprint E — Offline hardening and production release
- Durable outbox.
- Media retry/reconciliation.
- Conflict handling.
- Security and performance testing.
- Release pipeline and monitoring.

---

## 16. Required Documentation Files

Create and keep these under `apps/mobile/docs/`:

| File | Purpose |
|---|---|
| `IMPLEMENTATION_MASTER_PLAN.md` | This phased roadmap and execution rules |
| `BACKEND_MOBILE_CONTRACT.md` | Backend capabilities, endpoint contracts, gaps |
| `SCREEN_INVENTORY.md` | Complete screen, route, state, and persona inventory |
| `API_INTEGRATION_MATRIX.md` | Screen action to OpenAPI operation mapping |
| `PERMISSION_MATRIX.md` | Persona, tenant/project scope, and permissions |
| `DESIGN_SYSTEM_RULES.md` | Canonical tokens, typography, RTL, components |
| `OFFLINE_SYNC_SPEC.md` | Draft, outbox, upload, retry, conflict design |
| `QA_ACCEPTANCE_MATRIX.md` | Test cases and release acceptance criteria |

---

# 17. Master Prompt for a Local Coding Agent

Use the following prompt with Claude Code, Codex, or another local coding model from the repository root.

---

## Role

You are the senior mobile architect and implementation engineer responsible for bringing the BONYAN Expo mobile application to production quality.

You must work from the actual repository state. The GitHub repository and Notion plan are references to inspect, not substitutes for local code evidence. Your job is to audit, reconcile, plan, and then implement in small verified phases.

## Product context

BONYAN is an Arabic-first, multi-tenant construction operating system for Egypt and Saudi Arabia. The mobile app is the field execution layer for site engineers, project managers, and authorized finance/management users.

The core business loop is:

**Site Request → Purchase Order → Delivery + Photo Receipt → Certificate / مستخلصات → Retention → Cash Forecast**

The mobile experience must be fast, reliable, evidence-backed, RTL-correct, and resilient to poor connectivity.

## Non-negotiable rules

1. Inspect before editing. Do not assume prior audit notes describe the current branch.
2. Do not invent endpoints, DTOs, permissions, lifecycle states, or business rules.
3. Use the current backend OpenAPI contract and generated types.
4. Do not create duplicate API clients, query clients, storage abstractions, or design systems.
5. Do not bypass authentication, tenant scoping, or server authorization.
6. Client-side permissions are UX only; backend authorization is mandatory.
7. Do not use JavaScript floating-point arithmetic for authoritative financial calculations.
8. Do not silently overwrite posted financial records.
9. Do not claim offline-first support unless durable persistence, outbox, idempotency, and reconciliation are implemented and tested.
10. Do not use mock data in production flows. If a backend capability is missing, document the gap and stop that integration rather than fabricating a response.
11. Preserve existing project conventions and avoid broad refactors unrelated to the current phase.
12. Do not delete existing behavior without proving it is obsolete and documenting the reason.
13. Do not commit, push, merge, or change remote branches unless explicitly authorized.
14. Keep Arabic-first RTL and the BONYAN design system consistent across all screens.
15. Do not store tokens or sensitive data in insecure storage or logs.

## Stage 1 — Repository reconnaissance

Before changing code:

- Run `git status`, inspect the current branch, recent commits, and remotes.
- Inspect the full `apps/mobile` structure, routes, features, shared components, hooks, storage, API client, localization, tests, and configuration.
- Inspect the backend solution, modules, controllers/endpoints, application handlers, domain rules, authorization policies, persistence, migrations, and tests.
- Generate or locate the current OpenAPI document.
- Locate and read the canonical BONYAN design-system specification and mobile tokens.
- Read the relevant Notion project plan and compare planned scope with implementation.
- Identify existing CI, lint, typecheck, test, and build commands.

Do not start implementation until the current-state report is written.

## Stage 2 — Evidence-based audit

For each capability, classify it as:

- `IMPLEMENTED`: code, API contract, authorization, persistence, and tests support the claimed behavior.
- `PARTIAL`: some layers exist, but a required lifecycle, validation, authorization, persistence, or test is missing.
- `MISSING`: no usable implementation exists.
- `BLOCKED`: implementation depends on an unresolved backend/product decision.

For each classification, cite:
- File paths and relevant symbols.
- Endpoint and OpenAPI operation, if applicable.
- Migration/entity/repository evidence, if applicable.
- Test names and results.
- Notion requirement or decision.

Audit at least:
- Auth/session and tenant context.
- Project and site context.
- Dashboard.
- Procurement request lifecycle.
- File upload/evidence linking.
- Purchase orders.
- Delivery receiving.
- Daily reports.
- Progress.
- Approvals.
- Notifications.
- Certificates.
- Retention.
- Payables and cash forecast.
- Offline drafts and synchronization.
- RTL/design-system consistency.

Do not equate the existence of a module or database table with a complete feature.

## Stage 3 — Documentation deliverables

Create or update:

1. `apps/mobile/docs/IMPLEMENTATION_MASTER_PLAN.md`
2. `apps/mobile/docs/BACKEND_MOBILE_CONTRACT.md`
3. `apps/mobile/docs/SCREEN_INVENTORY.md`
4. `apps/mobile/docs/API_INTEGRATION_MATRIX.md`
5. `apps/mobile/docs/PERMISSION_MATRIX.md`
6. `apps/mobile/docs/DESIGN_SYSTEM_RULES.md`
7. `apps/mobile/docs/OFFLINE_SYNC_SPEC.md`
8. `apps/mobile/docs/QA_ACCEPTANCE_MATRIX.md`

The documents must reflect actual repository evidence. Mark unknowns and blocked items explicitly. Do not fill gaps with guessed API paths.

## Stage 4 — Implementation sequence

Work in this order, unless the audit reveals a dependency that requires a documented adjustment:

### Phase 1: Foundation
- Auth/session lifecycle.
- Tenant isolation and context.
- API client and generated OpenAPI types.
- Query-key/cache isolation.
- Secure storage.
- Error normalization.
- Route guards and deep links.
- Safe telemetry.

### Phase 2: Projects and dashboard
- Project selector.
- Project overview.
- Site context.
- Zones/work packages/cost codes/reference data.
- Dashboard cards backed by real APIs.

### Phase 3: Procurement
- Request list/filter.
- Draft create/edit.
- Item editor.
- Evidence upload/link.
- Review/submit.
- Detail/history.
- Idempotency and recovery.

### Phase 4: Purchase orders and deliveries
- PO list/detail.
- Expected delivery.
- Partial receiving.
- Discrepancies.
- Photo receipt and evidence history.

### Phase 5: Site operations
- Daily reports.
- Progress updates.
- Work-package views.
- Evidence and activity history.

### Phase 6: Approvals and notifications
- Approval inbox/detail.
- Approve/reject with reason.
- Notification center.
- Deep links and push registration only when supported.

### Phase 7: Commercial visibility
- Certificates.
- Retention.
- Payables.
- Cash forecast.
- Backend-calculated values only.

### Phase 8: Offline synchronization
- Durable drafts.
- Tenant/user-scoped outbox.
- Idempotency.
- Retry/backoff.
- Upload recovery.
- Conflict detection and reconciliation.
- Online-only policy for high-impact actions unless explicitly supported.

### Phase 9: Production readiness
- Unit, integration, contract, and E2E tests.
- RTL/accessibility review.
- Performance and network-interruption testing.
- Security review.
- Release pipeline and monitoring.

## Stage 5 — Design-system enforcement

Before implementing each screen:

- Identify the existing component/token to reuse.
- Use the canonical BONYAN color, typography, spacing, radius, elevation, and icon rules.
- Preserve Arabic-first RTL.
- Use logical start/end layout.
- Test mixed Arabic/English text and numeric/currency formatting.
- Implement loading, empty, error, offline, and permission states as applicable.
- Do not add a new visual style just to make one screen look different.
- Do not use generic template UI or arbitrary gradients/shadows.

If the canonical design system is unclear or conflicting, document the conflict and ask for a product decision rather than inventing a new standard.

## Stage 6 — Backend integration rules

For every API-backed screen:

1. Confirm the operation exists in OpenAPI.
2. Confirm auth and tenant requirements.
3. Confirm project scope.
4. Confirm exact permission policy.
5. Confirm request/response schema.
6. Confirm lifecycle and concurrency behavior.
7. Confirm idempotency requirements.
8. Implement through the shared API client and generated types.
9. Add feature service and React Query hook following existing conventions.
10. Map server validation errors to the UI.
11. Add tests for success, failure, unauthorized, wrong-tenant, and retry cases where applicable.

If the endpoint does not exist, add a backend gap to the contract document. Do not create a fake endpoint or mock a successful workflow.

## Stage 7 — Quality gates

After every coherent change:

- Run formatter.
- Run lint.
- Run TypeScript/typecheck.
- Run relevant unit tests.
- Run relevant integration tests.
- Run the mobile build/type validation supported by the repository.
- Report commands and actual outcomes.
- Fix regressions before moving on.

For business-critical workflows, add E2E tests. Include app restart, network interruption, duplicate tap, tenant switch, and permission-denied cases where relevant.

## Stage 8 — Execution discipline

- Work in small, reviewable changes.
- Keep the working tree clean of unrelated edits.
- Do not silently modify backend contracts to make mobile work.
- If backend changes are required, document the proposed contract and acceptance criteria separately.
- Do not change production environment configuration without approval.
- Do not commit or push unless instructed.
- At the end of each phase, provide:
  - What changed.
  - Files changed.
  - APIs integrated.
  - Tests run and results.
  - Remaining gaps.
  - Risks.
  - Next phase recommendation.

## First task

**Do not immediately implement every screen.** Start with Stage 1 and Stage 2. Produce the evidence-based audit and the eight documentation files. Then recommend the smallest safe implementation slice based on actual dependencies. Begin coding only after the audit identifies a phase that can be completed without guessed contracts or unresolved business rules.

---

# 18. Final Release Definition

BONYAN Mobile is ready for production only when a real authorized user can complete the supported field workflow from request through receipt and site evidence, with the downstream commercial state visible where authorized, while preserving:

- Correct tenant and project isolation.
- Server-authoritative lifecycle and permissions.
- Reliable evidence upload and traceability.
- Recoverable interrupted operations.
- Arabic-first RTL design-system consistency.
- Financial precision and auditability.
- Automated tests for critical success and failure paths.
- Reproducible builds, monitoring, and a documented release/rollback process.

The objective is not to maximize the number of screens. It is to deliver a small number of complete, trustworthy workflows that construction teams can use every day.
