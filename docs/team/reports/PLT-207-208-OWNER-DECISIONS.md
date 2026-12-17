# PLT-207 / PLT-208 — Owner decisions and remaining D2 gaps

This file records the decisions that are outside D2's authority. It does not choose an
infrastructure provider or invent a business rule. Each item names the owner, the impact and the
acceptance criteria that stay open until the decision is recorded.

## PLT-207 — File storage and malware scanner

**Owner:** `@Architect` / `DevOps` / `@D1`.

### Decisions required

1. **Object storage provider and provisioning.**
   - Choose the production adapter (and its configuration/secret names) that implements
     `IObjectStorage` for upload, download, head, read, delete and server-side write.
   - Until then the production default stays `UnavailableObjectStorage` and non-Development startup
     is blocked by `FileAdapterReadiness` validation (`ValidateOnStart`).

2. **Malware scanner provider and provisioning.**
   - Choose the production adapter for `IFileScanner` and its configuration/secret names.
   - Until then `UnavailableFileScanner` keeps scans unavailable; files stay in `scanning` and are
     quarantined with `scan_unavailable` after the 30-minute policy.

3. **Production `IFileAccessChecker`.**
   - Define which linked record types a user may read and the rule to evaluate them (project
     membership, role, or record owner).
   - Until then production uses `DenyAllFileAccessChecker`; downloads of linked files return 404
     and non-Development startup stays blocked.

4. **`file.available` event contract.**
   - Approve the event type name, schema version, payload fields (file id, tenant, actor, name,
     category, linkage) and consumers.
   - Current behaviour: `PostgresFileService.ScanAsync` transitions `scanning → available` and
     commits the metadata update in one transaction, but publishes no `file.available` event. The
     notification template `file.available` exists; the outbox event and its atomic write in the
     same transaction as the status update are not implemented.

### Affected acceptance criteria (Rev4 DoD)

- `ValidateOnStart` fail-closed in non-Development: implementation added in PR #151; it will still
  reject startup until decisions 1–3 are implemented as real adapters.
- Real upload/download + quarantine on malware/unavailable scanner: provider-independent
  quarantine and state-machine paths are tested on PostgreSQL (PR #151), but real provider
  upload/download remains blocked by decisions 1–2.
- `file.available` outbox atomicity: blocked by decision 4.
- 401/403 + `IFileAccessChecker` isolation: HTTP 401/403 and tenant isolation are tested in PR
  #151; the production access rule remains blocked by decision 3.

### Completed provider-independent work

- PR #151: reader/transaction fixes in `AddLinkAsync` and `DownloadAsync`, six PostgreSQL file
  service tests, HTTP 401/403/tenant-isolation tests, startup readiness validation and rule tests.
- PR #152: stale Platform test expectations fixed on main.

## PLT-208 — Approval engine: delegation, escalation and reminders

**Owner:** `PO` + `@D1`.

### Decision required

Confirm whether **Delegation**, **Escalation** and **Reminder jobs** (spec 01 §4.4) are in **R1**
or **Deferred to R1.5**. Record the decision in writing before any domain, schema, permission or
job work starts.

### Impact

- If **R1**: implement the delegation/escalation/reminder domain rules, PostgreSQL migration and
  tests, `IAuditLog` writes, permissions and OpenAPI/contracts, then re-run integration checks.
- If **R1.5**: record the formal scope deferral and update PLT-208 status and this file. Existing
  R1 approval engine (`PostgresApprovalService`, policy matching, approver directory, decisions,
  outbox events) stays as-is.

### Affected acceptance criteria

- Rev4 DoD: "Either formal `Deferred to R1.5` sign-off OR Delegation/Escalation/Reminders domain +
  PG18 tests + `IAuditLog`." Neither branch can be claimed until PO/@D1 decides.

## Other owner decisions / administrative dependencies

| Item | Owner | Decision / action | Affected work |
|---|---|---|---|
| PLT-204 DLQ columns | `@Architect` / `@D2` | Confirm whether `stack_trace`, `first_failed_at`, `last_failed_at` are added to `platform.outbox_dead`. Current schema has `last_error`, `last_error_category`, `dead_at`, `replayed_at/by/reason`, `resolution`, `resolved_by/at/note`, `error_class`. No migration is proposed until approved. | PLT-204 DLQ schema alignment |
| PLT-209 Push and identity events | `@D1` / `PO` / Mobile | Decide Push channel scope in R1 and decide producers for `user_suspended` and `tenant_*` events. | PLT-209 external producers/Push |
| PLT-210 audit API scenarios | Audit harness owner / `@D2` | The scenario schema has no `multipart/form-data` upload form. Add multipart support to the external audit harness or approve a seeded batch. `If-Match` remains blocked by D-210-7 (no row-version column in the approved spec). | PLT-210 audit pack |
| PLT-211 required checks | `Repo Admin` | Main ruleset requires 1 approving review and blocks deletion/force-push but has **no required status checks** configured. Confirm which checks must be required before proposing merge. | PLT-211 branch protection |
| `MigrationUpgradeSafetyTests` | `@D1` (PLT-113 test owner, M7mod / PR #138) with Cash (`@D4`) input | Test `Core_Procurement_And_Platform_Migrations_Upgrade_Safely_From_Immediately_Preceding_State` fails on main because `PlatformPrecedingMigration` is `20261215070000_AddProcurementDocumentPermissions` while Cash migrations `20261215100000_AddCashPermissions` and `20261215110000_AlignCashSpecPermissions` (PR #129) come after it. Fix: move predecessor to `20261215110000_AlignCashSpecPermissions` or extend the expected list; do not modify Cash migrations without authorization. | Integration suite green |
| PLT-204 Web E2E | Web owner | `contracts-and-web` fails at `Run Playwright E2E` for PR #150. Local run on main `apps/web` (no web changes in PR #150) fails 14 mocked E2E tests (approvals, auth, notifications, phases, onboarding, purchase orders, site requests), so this is a pre-existing Web failure, not a backend regression. | PR #150 check status only |
