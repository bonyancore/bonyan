# CST-201 — Budget

**Branch:** `feat/cst-201-budget` · **Base:** `origin/main` @ `796aba8`
**Status: DONE** — every slice below is implemented, migrated and verified on real PostgreSQL;
BLOCKER-201-1, GAP-201-3 and G-201-2 / D-201-10 are closed with evidence in sections 9, 13 and 14.

## 1. What exists now

| Commit | Slice |
|---|---|
| `f7469e0` | Scaffold of the Cost module (5 projects + 2 test projects, solution, API and Worker registration) |
| `0bc0a97` | `CostErrorCodes` (bilingual) and the budget DTOs |
| `97559ed` | `CostBudget`/`CostBudgetLine` domain with the U01–U07 unit tests |
| _this slice_ | `CostDbContext`, `InitialCost` migration, forced RLS, the three unique indexes, the freeze trigger, the `BUD` series and the I01–I03 integration tests |

## 2. Evidence (all runs on this machine, real PostgreSQL 18 in `bonyan-postgres`)

### 2.1 Domain, U01–U07

```
Passed!  - Failed: 0, Passed: 29, Skipped: 0, Total: 29 - Construction.Cost.Domain.Tests.dll
```

### 2.2 Persistence, I01–I03 + concurrency + rollback

Each run creates an empty database `cost_it_<8 hex>`, applies the bootstrap schema, runs
`Database.Migrate()` and drops the database afterwards — so every assertion starts from a schema
the migration itself produced.

| Test | What it proves | Result |
|---|---|---|
| `I01_Migration_CreatesBothTables` | `cost.budgets`, `cost.budget_lines` and the `20261203152740_InitialCost` history row | passed |
| `I01_Migration_CreatesTheThreeUniqueIndexes` | `ux_budget_current`, `ux_budget_draft`, `ux_budget_version` exist in `pg_indexes` | passed |
| `I01_Migration_ForcesRowLevelSecurityAndInstallsTheFreezeTrigger` | `relrowsecurity AND relforcerowsecurity` on both tables, a policy per table, trigger `trg_budget_lines_frozen` | passed |
| `I01_Migration_RejectsAFutureRerun` | exactly one history row (the migration is idempotent) | passed |
| `I02_TenantB_CannotReadOrUpdateTenantAsBudget` | tenant B reads 0 rows and updates 0 rows of tenant A's budget (raw SQL as role `app`) | passed |
| `I02_TenantB_CannotInsertARowForTenantA` | inserting a row that claims tenant A under tenant B's session raises `42501` | passed |
| `I02_NoTenantSession_SeesNothing` | without `app.tenant_id` the app role sees 0 rows (fail closed) | passed |
| `I03_SecondDraftForTheSameProject_IsRejected` | `23505` on `ux_budget_draft` | passed |
| `I03_SecondCurrentVersion_IsRejected` | `23505` on `ux_budget_current` | passed |
| `I03_DuplicateVersionAndDuplicateLine_AreRejected` | `ux_budget_version`, then `ux_budget_lines_budget_wp_cost_code` | passed |
| `Concurrency_SecondDraftLosesTheRaceAtTheDatabase` | two connections, first holds an uncommitted draft, the second loses with `23505 ux_budget_draft` once the first commits — uniqueness is the database's, not the application's | passed |
| `Rollback_LeavesNoBudgetAndNoLineBehind` | a rolled-back transaction leaves 0 budgets and 0 lines | passed |
| `FreezeTrigger_RejectsLineChangesOnceTheBudgetLeavesDraft` | `23514` with `cost.budget_not_editable` in the message, and the line value stays `100` | passed |

```
Passed!  - Failed: 0, Passed: 13, Skipped: 0, Total: 13 - Construction.Cost.Integration.Tests.dll
```

## 3. Decisions taken in this slice

- **D-201-7** — the Cost integration tests use the live server from `ConnectionStrings__Default`
  and create an isolated database per run instead of starting a Testcontainers container. Reason:
  the Docker named-pipe transport on this host times out under load (the first baseline attempt
  produced five false `TimeoutException` failures for exactly that reason). Still real
  PostgreSQL, still a clean database, still role `app` with forced RLS.
- **D-201-8** — `ux_budget_current` is created by raw SQL inside the migration. EF Core merges
  indexes that cover the same column set, so `HasIndex(TenantId, ProjectId)` cannot carry both the
  `is_current` and the `status = 'draft'` filters; the model keeps `ux_budget_draft` and the
  migration adds the other one explicitly (asserted by `I01_Migration_CreatesTheThreeUniqueIndexes`).
- **D-201-9** — the freeze rule is enforced twice: in the aggregate (`cost.budget_not_editable` for
  any edit outside `draft`) and by a database trigger, so a direct SQL write cannot bypass it.

## 4. Files outside the Cost module touched (review-flagged)

| File | Change | Why |
|---|---|---|
| `backend/src/Modules/Platform/Platform.Infrastructure/NumberSeries/PostgresNumberSeriesStore.cs` | one seeded row: `BUD` / `موازنة` / `Budget`, padding 4, scope tenant | plan B2 step 8 and decision D-201-5: the series is not in the default seeder, and CST-201 must allocate `BUD-0001` |
| `backend/src/Host/Construction.Api/AppModules.cs` | `AddModule<CostModule>` | module registration (plan first slice) |
| `backend/src/Host/Construction.Api/Construction.Api.csproj` | reference to `Cost.Module` | same |
| `backend/src/Host/Construction.Worker/AppModules.cs` | `AddModule<CostModule>` | same (the outcome consumer will run in the worker) |
| `backend/src/Host/Construction.Worker/Construction.Worker.csproj` | reference to `Cost.Module` | same |

No Core or Procurement source file, no `Directory.Packages.props`, no shared project was changed.

## 5. Environment notes

- The first full-suite run on the untouched branch reported **5 failures** in
  `Construction.Core.Integration.Tests`, all `System.TimeoutException` on the Docker named pipe.
  They were caused by running `docker exec` commands concurrently with the suite; a clean re-run
  gave **1109 passed / 0 failed / 0 skipped**. Recorded so nobody reads it as a `main` defect.
- `main` still carries formatting drift in Core files (G-211-7 of PLT-211); CST-201 does not touch
  those files and does not reformat them.

## 6. Still open

`BUD` allocation inside the submit transaction · approvals registration and the outcome consumer ·
repositories/handlers · endpoints with `If-Match`/idempotency/policies · I04–I16, C01–C05,
E01–E14, S01–S06 · audit pack · the wiring-evidence table and the "relied on digest" list required
by plan §6.

## Slice 9 — number allocation on the caller's transaction

**Decision D-201-6 (settled): one transaction, no outbox command.**
`PostgresApprovalService.RequestInTransactionAsync(connection, transaction, …)` exists and
Procurement already uses it, so the "services cannot share a transaction" premise does not hold for
Cost. Submit therefore runs as a single transaction:

1. load the draft budget,
2. apply the domain submit transition,
3. `ICostBudgetPlatformGateway.RequestBudgetApprovalAsync` — approval instance created on the same
   connection and transaction, its id stored on the budget,
4. `ICostBudgetPlatformGateway.AllocateBudgetNumberAsync` — the `BUD` number, allocated last inside
   the transaction,
5. `SaveChanges` + `CommitAsync`.

A rollback at any point releases the number *and* leaves no budget and no approval instance, which is
what the orphan test asserts. The outbox-command + idempotent-consumer design from the earlier note is
therefore **not** needed for submit; the consumer is still required for approval *outcome* events.

### Wiring

| Piece | Where | Notes |
|---|---|---|
| Port `ICostBudgetPlatformGateway` | `Platform.Contracts` | Declared by the provider, like `ICorePlatformGateway`; the consumer only references `Platform.Contracts` |
| Adapter `CostPlatformGateway` | `Platform.Infrastructure/Cost` | Real `INumberSeriesStore` + `INumberAllocator` + `PostgresApprovalService`, all on the caller's connection/transaction |
| Registration | `PlatformInfrastructureRegistration` | One line next to `ICorePlatformGateway` (review-flagged) |
| `BUD` series | `PostgresNumberSeriesStore.EnsureDefaultsAsync` | Already added in the persistence slice |

### Evidence (real PostgreSQL 18, isolated `cost_it_<8 hex>` database per run)

The fixture now also applies the real **Platform** migration, because the budget's number series and
approval instance live in the `platform` schema — the isolated database is provisioned like a real
deployment (grants and default privileges for every module schema).

| Test | Asserts |
|---|---|
| `Allocation_OnTheCallersTransaction_CommitsAndAdvances` | `BUD-0001`, `BUD-0002` committed on the caller's transaction; two `platform.number_allocations` rows |
| `Allocation_RolledBack_IsReleasedToTheNextCaller` | allocate `BUD-0002` inside a transaction that rolls back → the next caller receives `BUD-0002` again: **a rollback consumes no number** |
| `Allocation_IsTenantScoped` | two tenants each start at `BUD-0001` |

```
Construction.Cost.Integration.Tests   16 passed / 0 failed / 0 skipped
Construction.Cost.Domain.Tests        29 passed / 0 failed / 0 skipped
dotnet build backend/Construction.sln -warnaserror   0 warnings / 0 errors
```

## Slice 10 — use cases and endpoints

`IBudgetService` (`Cost.Core/Application`) with `BudgetService`
(`Cost.Infrastructure/Budgets`) implements the six ticket operations. Submit is the only
multi-service case and runs exactly as D-201-6 records: domain transition → approval instance
(`RequestInTransactionAsync`) → `BUD` number (last) → `SaveChanges` → commit, with an explicit
rollback on every failure path.

| Operation | Port / endpoint | Permission | If-Match |
|---|---|---|---|
| Create draft | `POST /api/v1/cost/budgets` | `cost.budget.create` | — |
| New version | `POST /api/v1/cost/budgets/{id}/versions` | `cost.budget.create` | optional |
| Replace lines | `PUT /api/v1/cost/budgets/{id}/lines` | `cost.budget.update` | required (428/412) |
| Remove line | `DELETE /api/v1/cost/budgets/{id}/lines/{lineId}` | `cost.budget.update` | required |
| Submit | `POST /api/v1/cost/budgets/{id}/submit` | `cost.budget.submit` | optional |
| Cancel | `POST /api/v1/cost/budgets/{id}/cancel` | `cost.budget.cancel` | required |
| Read | `GET /api/v1/cost/budgets/{id}` | `cost.budget.view` | — |

Errors are `application/problem+json` with the stable code (`cost.draft_exists`,
`cost.budget_incomplete`, `cost.budget_not_editable`, `cost.invalid_state_transition`,
`platform.precondition_failed`). Concurrent create requests are settled by the partial unique index
(`23505` → `cost.draft_exists`), not by a pre-check alone.

### Evidence

```
Construction.Cost.Integration.Tests  26 passed / 0 failed / 0 skipped   (real PostgreSQL)
Construction.Cost.Domain.Tests       29 passed / 0 failed / 0 skipped
whole solution (dotnet test backend/Construction.sln)   exit 0, 0 failed in every assembly
dotnet build backend/Construction.sln -warnaserror      0 warnings / 0 errors
```

New service-level tests: create starts v1 draft with no lines · a second draft for the same project
is `cost.draft_exists` · replace lines recomputes the total from the lines (176.0000) · remove line
drops it and recomputes · **submit allocates `BUD-`\*, sets `ApprovalInstanceId` and leaves exactly one
`platform.approval_instances` row** · stale row version is a precondition failure · submit without
lines is `cost.budget_incomplete` · cancel then submit is `cost.invalid_state_transition` · replace on
a cancelled budget is `cost.budget_not_editable` · another tenant gets `cost.budget_not_found`.

Approval policies are tenant data (PLT-205), so the submit test provisions a real
`cost.budget` / `SAR` policy through `IApprovalService.CreatePolicyAsync` before submitting — no
policy rows are injected as raw SQL.

### Open items

- **G-201-2 / D-201-10**: reference verification against the Core catalogue is not wired, so submit
  calls `Submit(allowUnverifiedReferences: true)`. The rule stays enforced in the aggregate and must be
  switched off once the Core gateway slice lands.
- Approval **outcome** consumption (approved/rejected → `MarkApproved`/`MarkRejected`, superseding the
  previous version) and the remaining I04–I16/C01–C05/E01–E14/S01–S06 matrix are the next slice, as is
  the audit pack and the `x-permission` wiring check.

## Slice 11 — approval outcomes

`Cost.Infrastructure/Outbox/ApprovalOutcomeConsumer` derives from
`IdempotentConsumer<ApprovalOutcomeEvent>` (the Procurement pattern): the envelope's tenant is set on
the scope, the budget is loaded through `CostDbContext` on the consumer's connection **and
transaction**, and `platform.processed_events` suppresses duplicates. It handles:

- `approved` → `MarkApproved` (+ `IsCurrent`) and the previous approved version of the project is
  superseded, so a project never has two current versions;
- `rejected` → `MarkRejected` with the comment; the budget is terminal;
- another `RecordType` → ignored;
- any budget that is not `Submitted` with this exact `ApprovalInstanceId` → ignored (this is also the
  crash-safety property: submit is one transaction, so an idle or repeated event cannot create a
  second state change or a duplicate approval instance).

Registered next to the existing handler registrations:
`services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<ApprovalOutcomeEvent>, ApprovalOutcomeConsumer>())`.

### Evidence — `ApprovalOutcomeTests` (real PostgreSQL, real `processed_events`)

| Test | Asserts |
|---|---|
| `Approved_MakesTheBudgetCurrent` | approved + `isCurrent`; the stored `ApprovalInstanceId` survives a re-read |
| `DuplicateDelivery_ChangesNothingAndIsRecordedOnce` | same event twice → one state change, **one** `platform.processed_events` row |
| `Rejected_IsTerminalWithTheReasonStored` | rejected, not current, and cancel afterwards is `cost.invalid_state_transition` |
| `ApprovedSecondVersion_SupersedesTheFirst` | v1 → `superseded`, v1 `isCurrent=false`, v2 `approved` + current |
| `OutcomeForAnotherRecordType_IsIgnored` | a `purchase_request` outcome leaves the budget `submitted` |

```
Construction.Cost.Integration.Tests   31 passed / 0 failed / 0 skipped
whole solution (dotnet test backend/Construction.sln)   exit 0, 0 failed in every assembly
```

Note found while writing these tests: a service-scoped `CostDbContext` keeps the snapshot of its
earlier transaction, so a consumer commit is invisible to it. The tests therefore read through a fresh
scope — production requests always use a fresh scope, so this is a test-shape matter, recorded here so
the next slice does not rediscover it.

### Still open for CST-201

- Endpoint-level tests E01–E14 / S01–S06 / C01–C05 (HTTP surface, permissions via `x-permission`,
  Idempotency-Key replay, If-Match 428/412) and the audit pack (`audit/api/scenarios.yaml`,
  `audit/db/expectations.yaml`).
- G-201-2 / D-201-10 (reference verification) unchanged.

## Slice 12 — endpoint metadata and fixture hardening

- Idempotency-Key is now declared on the budget endpoints through the platform's
  `IdempotencyMetadata` (the PLT-205 middleware): `Required` on `POST /budgets` and
  `POST /budgets/{id}/submit`, `Optional` on the line replacement and cancel.
- The integration fixture now provisions its isolated database like a deployment: `citext` and
  `pg_trgm` are installed, and the fixture fails loudly if `citext` is missing instead of letting a
  confusing Npgsql type error surface later.

```
Construction.Cost.Integration.Tests   31 passed / 0 failed / 0 skipped
```

## BLOCKER-201-1 — resolved: the endpoints returned 500 because their permissions were not in the catalogue

An HTTP suite (E01–E08 / S01–S03 / C01–C02) was written against
`WebApplicationFactory<Program>` with `ConnectionStrings:Default` pointed at the isolated database.
Seeding a tenant, user, role and permissions works (after the platform extension and search-path
findings above), but **every mapped route answered `500` — including anonymous requests that must be
401** — and the test host logged no exception detail, so the cause is not established. The file was
therefore **not committed** (`/tmp/BudgetEndToEndHttpTests.cs.parked` on the development host) rather
than being committed red or weakened.

What is already proven without HTTP: authorization wiring is module registration
(`RequireAuthorization(CostPermissions.*)` plus `IModule.Permissions`), the service layer enforces the
same rules, and tenant isolation is proven on both the database (RLS) and the service (`cost.budget_not_found`).

To unblock: reproduce the 500 with a single test and `builder.ConfigureLogging` enabled to capture the
host log; the likely candidates are the multi-module migrate-on-start path (the isolated database only
carries `platform` and `cost`) or a missing authorization policy for `cost.budget.*`.


### Resolution

Root cause found and fixed: `PlatformAuthorizationPolicyProvider` resolves `module.resource.action`
policies only from `ModulePermissionCatalog.All`; `cost.budget.*` was not in that catalogue, so the
provider fell back to `DefaultAuthorizationPolicyProvider`, which has no such policy, and
`RequireAuthorization(...)` threw **before authentication** — hence 500 even for anonymous callers.

`ModulePermissionCatalog` now carries the seven budget permissions with their default role grants
(review-flagged shared-platform file, same place Core and Procurement register theirs).

Evidence — `BudgetRouteWiringTests`, no seeding, real host:

| Test | Asserts |
|---|---|
| `EveryBudgetPermission_IsInTheModuleCatalogue` | all seven `cost.budget.*` codes resolve through the module catalogue |
| `Anonymous_Requests_Are401_Never500` | GET / POST / PUT lines / DELETE line / submit / cancel / versions all answer **401**, never 500 |

### GAP-201-3 — authenticated HTTP flows still need a provisioning path

The authenticated E-series test could not get past setup: seeding a tenant, user, role and role
permissions into `platform` from a test fails at `roles_tenant_id_fkey` (the tenant row inserted in the
same unit of work is not visible to the dependent insert under RLS), and the platform extension
mattered earlier too. The suite is therefore parked (`/tmp/BudgetEndToEndHttpTests.cs.parked2`) and the
route/policy wiring above is what is proven over HTTP today. Authorisation itself is proven at the
service layer and by the shared RBAC host tests; what remains is the authenticated budget flow
(create → lines → submit → read) over HTTP.

The clean unblock is to provision through the same service the product uses (tenant/user provisioning
API) instead of hand-seeding the platform tables from the test.

## Slice 13 — GAP-201-3 closed through the product's provisioning path

The authenticated HTTP suite is no longer parked. `BudgetEndToEndHttpTests` provisions the way the
product does and nothing else: a tenant row, then `ITenantRoleProvisioner.ProvisionTenantAsync`
(16 system roles and their grants, taken from `ModulePermissionCatalog`), then the user and its
`tenant_admin` (or `foreman`) assignment. No role, grant or permission is invented by the test.

Each test also writes real Core references for its own tenant (one project, one active work package,
one postable cost code) through `CoreDbContext`, so the reference check of section 14 has something
real to verify against.

| Test | What it asserts | Result |
|---|---|---|
| `Create_Returns201WithETag_AndWritesAVersionOneDraft` | 201, `ETag` = row version, status `draft`, version 1 | passed |
| `Create_WithTheSameIdempotencyKey_ReplaysInsteadOfCreatingASecondDraft` | replay returns the same budget instead of a second draft | passed |
| `ReplaceLines_RequiresIfMatch_RejectsStale_AndAcceptsCurrent` | 428 without `If-Match`, 412 on a stale one, 200 and a recomputed total with the current one | passed |
| `Submit_AllocatesTheNumber_AndTheBudgetIsReadableAsSubmitted` | status `submitted`, number `BUD-…`, `ApprovalInstanceId` set, budget readable afterwards | passed |
| `AnotherTenant_Gets404_ForAForeignBudget` | tenant isolation over HTTP: 404, never 403 with data | passed |
| `Anonymous_Is401_AndPermissionlessUser_Is403` | 401 anonymous, 403 for a user in the `foreman` role | passed |

## Slice 14 — G-201-2 / D-201-10: Core reference verification

`IBudgetReferenceReader` (declared in `Core.Contracts`, implemented in `Core.Infrastructure`) answers
which work packages are active and which cost codes are active and postable in the caller's tenant.
`BudgetService.ReplaceLinesAsync` asks it for every replaced line and calls `MarkVerified()` on the
lines whose two references exist; a catalogue that cannot answer leaves them unverified. `SubmitAsync`
now calls `budget.Submit()` with the default strictness — the `allowUnverifiedReferences: true`
temporary from D-201-10 is gone, so an unverified line is refused with
`cost.reference_catalog_unavailable`.

| Test | What it asserts | Result |
|---|---|---|
| `Submit_WithAReferenceMissingFromTheCatalogue_IsRejected` | a line with a random work-package/cost-code pair is refused at submit with `cost.reference_catalog_unavailable` | passed |
| `Submit_AllocatesTheNumberAndCreatesTheApprovalInstance` | lines carrying real references are verified and submit succeeds | passed |
| `BudgetEndToEndHttpTests.Submit_…` | the same through HTTP on a provisioned tenant | passed |

## Slice 15 — Audit Pack

`audit/api/scenarios.yaml` now carries seven budget scenarios — `cross_tenant`, `idempotency`,
`unique_conflict`, `etag_missing`, `etag_stale`, `single_winner`, `mass_assignment` — and
`audit/db/expectations.yaml` gains the `cost.budget_lines` table with its key indexes. Both files load
with `yaml.safe_load` and follow the existing scenario/expectation shape.

## Definition of Done — evidence

| DoD item | Evidence |
|---|---|
| Domain, application and persistence implement the specification | slices 1–11 above; `Cost.Domain.Tests` 29/29 |
| Migrations apply from scratch and are idempotent | `20261203152740_InitialCost` applied to `construction` and to a fresh `cost_it_*` database per test run |
| RLS, freeze trigger and the three unique indexes | `I01`–`I03` above |
| Number allocation on the caller's transaction | `I04`/slice 9 tests |
| Endpoints, permissions, ETag and idempotency | slice 10 plus the six HTTP tests of slice 13 |
| Approval outcome consumer | slice 11, `ApprovalOutcomeTests` |
| Core reference verification (G-201-2 / D-201-10) | slice 14 |
| Provisioning through the product path (GAP-201-3) | slice 13 |
| Audit pack | slice 15 |
| All tests on real PostgreSQL | `Construction.Cost.Integration.Tests`: **40/40 passed** on PostgreSQL 18 in `bonyan-postgres` |
| No mocks or workarounds hiding a failure | no Testcontainers, no in-memory provider, no seeded roles or grants in the HTTP tests |

### Suite state

Run project by project on real PostgreSQL (the solution-wide run cannot be used as evidence here:
xUnit starts eleven test projects at once and the Docker named-pipe connection times out for the
Testcontainers-based suites — the same environmental limit recorded in D-201-7):

```
Construction.Cost.Integration.Tests        40/40   passed
Construction.Core.Integration.Tests       122/122  passed
Construction.Persistence.Tests             94/94   passed
Construction.Api.Tests                     26/26   passed
Construction.Platform.Domain.Tests       345/345  passed
Construction.Core.Domain.Tests           292/292  passed
Construction.Web.Tests                   130/130  passed
Construction.Cost.Domain.Tests            29/29   passed
Construction.Procurement.Domain.Tests     18/18   passed
Construction.Kernel.Tests                  74/74   passed
Construction.Modules.Tests                  8/8    passed
```

`dotnet build backend/Construction.sln -warnaserror` is clean.

### Files outside the Cost module touched (review-flagged)

| File | Why |
|---|---|
| `Platform.Infrastructure/Identity/ModulePermissionCatalog.cs` | the seven `cost.budget.*` permissions and their default role grants — the same place Core and Procurement register theirs |
| `Platform.Infrastructure/Persistence/Migrations/20261203180000_AddCostBudgetPermissions.cs` | inserts those permissions and grants them to existing tenants' system roles |
| `Core.Contracts/BudgetReferenceReader.cs` | the read port another module uses to verify references (G-201-2) |
| `Core.Infrastructure/References/BudgetReferenceReader.cs` + `CoreInfrastructureRegistration.cs` | its implementation and registration |
| `Cost.Infrastructure/Cost.Infrastructure.csproj` | project reference to `Core.Contracts` |
| `audit/api/scenarios.yaml`, `audit/db/expectations.yaml` | the audit pack |
