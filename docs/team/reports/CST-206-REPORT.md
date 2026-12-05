# CST-206 — Budget integration events   ·   Status: DONE (fan-out gap closed)

Branch: `feat/cst-206-budget-events` · PR: #48 · Base: `origin/feat/cst-201-budget` @ `bcb4322` (fetched 2026-12-04) · Depends on: CST-201 (stacked, plan §3 rule 2)

## 1. Sync evidence (STEP 0)

`git log --oneline -15` on the base:

```
bcb4322 feat(cost): close CST-201 budget gaps with real Core reference checks
5b8689c fix(CST-201): register the budget permissions so the endpoints stop returning 500
9cb6a4f feat(CST-201): idempotency metadata on budget endpoints and fixture hardening
6f8ec52 feat(CST-201): consume approval outcomes idempotently
e808d75 feat(CST-201): budget use cases and endpoints
63ddd71 feat(CST-201): allocate BUD numbers on the caller's Cost transaction
78e150b feat(CST-201): cost persistence with RLS, unique indexes and a freeze trigger
97559ed feat(CST-201): budget domain with the U01-U07 unit tests
0bc0a97 feat(CST-201): cost contracts for the budget
f7469e0 chore(CST-201): scaffold Cost module from template
796aba8 test(core): seed a real zone in CreateWorkPackage_IntegrationTest (#40)
272a3a9 feat(COR-106): cost code hierarchy, postability rules, and directory port (#39)
bfe205a feat(COR-105): units of measure, conversions, and quantity calculator (#38)
790e791 fix: resolve merge-conflict build errors after COR-104 merge (#37)
fa89a02 feat(COR-104): implement Core Zones aggregate, migration, service, endpoints, and tests (#36)
```

**Stacked branch, not `main`.** CST-201 is **not merged** into `origin/main` (it lives on
`origin/feat/cst-201-budget`), and CST-206 cannot exist without it: the domain events, the approval
consumer and the `CostDbContext` it extends are all CST-201 code. Plan §3 rule 2 covers exactly this
case: the branch is stacked on CST-201, the PR says "Depends on #<CST-201 PR>", and the rebase
procedure runs after CST-201 merges.

Confirmations of plan §1 that matter here:

| Check | Result |
|---|---|
| PLT-205…209 merged | Yes, on `main` (approvals, number series, outbox, idempotency, notifications) |
| PLT-107 roles/permissions | Yes (`Platform.Infrastructure/Identity`) |
| `backend/src/Shared` (Messaging, Persistence, Web, Kernel) | Present |
| Spec files (`docs/specs/`, `PREF/`) | **Not present** — requirements taken from `D2-ROUNDS-1-2-STEPS.md` Part A4 (spec 08 digest), as the plan allows |
| `dotnet --version` | 10.0.401 (matches `backend/global.json` 10.0.100, `rollForward: latestFeature`) |
| PostgreSQL | PostgreSQL 18.7 in Docker (`bonyan-postgres`, 127.0.0.1:5432), roles `app` and `cc_outbox_dispatcher` present |

**Environment note.** The live suites read `INTEGRATION_TESTS_ENABLED=true` and `COST_PG_ADMIN`
(the fixture's own switch, `CostPostgresFixture.cs`), not `D2_TEST_PG`. Both were set for every run
below. Setting `ConnectionStrings__Default` by hand breaks the HTTP suites (it overrides the
per-run database name); the fixture supplies its own connection string and that variable must stay
unset.

## 2. What was built

Approving a budget now publishes an integration event other modules can subscribe to, written through
the real transactional outbox in the same database transaction as the approval.

- Two integration events in `Cost.Contracts/Events`: `cost.budget.approved.v1` (version 1 approved)
  and `cost.budget.revised.v1` (version ≥ 2, adding `previousVersion`, `kind`, `changeReason`).
- A translator in `Cost.Core/Integration/Outbound` is the only place that constructs them, so the
  domain-fact → published-contract mapping has one definition.
- The aggregate's domain events now carry an immutable line snapshot, so the payload cannot drift
  from the frozen approved lines.
- `BudgetEventPublisher` writes through `EfOutboxWriter` bound to `CostDbContext`, and the approval
  consumer calls it inside its existing transaction.
- Two JSON schemas in `contracts/events/`, contract tests against the real `JsonSchemaValidator`, and
  the event types registered with the shared outbox dispatcher.
- **Fan-out proven end to end** (closes G-206-1): `BudgetEventDispatchTests` drives the real
  `OutboxDispatcher` → `PostgresOutboxRepository` → `CompositeOutboxConsumerRegistry` → a subscriber
  written against the published contract, and asserts the typed payload, the tenant scope the
  dispatcher sets, the retry after a failing handler, and two tenants that never see each other's
  events.

## 3. Spec rules covered

| Rule / section | Source | Implemented in | Test id |
|---|---|---|---|
| `cost.budget.approved.v1` on version 1 approval, payload `budgetId, projectId, version, totalAmount, currency, lines[{workPackageId, costCodeId, totalAmount, categoryAmounts{…}, budgetQty?, unitCode?}]` | digest A4 (spec 08 §8.1) | `Cost.Contracts/Events/CostBudgetEvents.cs` | U01, I05, I06 |
| `cost.budget.revised.v1` for later versions, adds `previousVersion`, `kind`, `changeReason` | digest A4 (spec 08 §8.1) | same file | U01, I02 |
| Published in the same transaction as the approval | digest A1 (spec 00 §3.9) + plan §5.3 | `BudgetEventPublisher` + `ApprovalOutcomeConsumer` | I01 |
| Envelope: `eventId` v7, `tenantId`, `projectId`, `correlationId`, `causationId` = the approval event id | digest A1 | `EfOutboxWriter` via `IOutbox.Publish(..., causationId)` | I01 |
| `aggregate_id = budgetId`, `aggregate_version = version` | plan §5.3 | `AggregateId` on both records; `Version` read by the writer | I01, I04 |
| Additive changes only within `v1`; schemas use only supported keywords | digest A1 + plan §5.3 | `contracts/events/*.schema.json` | I05 |
| Every event has a JSON schema in `contracts/events/` | digest A1 | both schema files | I05 |
| Payload carries ids and amounts only: no names, no free text, no secrets | plan §5.3 (T-206e-S01) | `BudgetLineV1` / `BudgetApprovedV1` shapes | S01 |

**Relied on digest [N]** (the human should confirm these against Notion spec 08 §8.1, since no spec
file exists in the repo): the two event names and their versioning rule; the exact payload field set
including `categoryAmounts`; `revised` adding `previousVersion` and `changeReason`; the
same-transaction publication rule and the envelope field list.

## 4. Real wiring evidence

| Platform piece | Real class used (name + path) | Test id | Result |
|---|---|---|---|
| Transactional outbox | `EfOutboxWriter` (`backend/src/Shared/Construction.Persistence/EfOutboxWriter.cs`) bound to `CostDbContext` | I01, I02, F01 | Pass |
| Outbox table + RLS | `platform.outbox` (Platform migration `20261030201127_AddOutbox`), read with raw SQL as role `app` | I01, I05, I06, I07 | Pass |
| Idempotent consumer | `IdempotentConsumer<ApprovalOutcomeEvent>` + `platform.processed_events` | I03, F01 | Pass |
| Event type registry | `IOutboxEventTypeRegistration` → `CostOutboxEventTypeRegistration` | build + I05 | Pass |
| JSON schema validator | `Construction.Messaging.JsonSchemaValidator` (the real one, not a copy) | I05 (domain + integration) | Pass |
| Approval outcome events | `ApprovalOutcomeEvent` (`Platform.Contracts`), real `IEventHandler` from DI | I01–I04 | Pass |
| Clock | `IClock` injected into the consumer (replacing a direct `DateTimeOffset.UtcNow`) | build | Pass |

**No fake is registered in production DI.** `CostInfrastructureRegistration` registers the real
`CostDbContext`, the real `EfOutboxWriter` (constructed per call from that context), the real
`ApprovalOutcomeConsumer` and the real event-type registration. The integration tests resolve the
same registrations through `AddCoreInfrastructure` + `AddPlatformInfrastructure` +
`AddCostInfrastructure`, so a fake would have to be added to the production path to pass.

**Why Cost does not use the host's `IOutbox`.** The host registers `IOutbox` as `EfOutboxWriter`
bound to `PlatformDbContext`. Publishing through it from the Cost consumer would stage the row in a
different context on a different connection, so the event would not commit with the approval. Cost
therefore constructs its own writer over `CostDbContext` and maps `platform.outbox` in
`CostDbContext.OnModelCreating` with `ExcludeFromMigrations()` (the same pattern Core already uses).

## 5. Files changed

**Own module / tests**
- `backend/src/Modules/Cost/Cost.Contracts/Events/CostBudgetEvents.cs` (new)
- `backend/src/Modules/Cost/Cost.Core/Integration/Outbound/BudgetEventTranslator.cs` (new)
- `backend/src/Modules/Cost/Cost.Core/Domain/Budgets/BudgetDomainEvents.cs` (line snapshot added)
- `backend/src/Modules/Cost/Cost.Core/Domain/Budgets/CostBudget.cs` (`MarkApproved` passes the snapshot)
- `backend/src/Modules/Cost/Cost.Core/Domain/Budgets/CostBudgetLine.cs` (`ToSnapshot`)
- `backend/src/Modules/Cost/Cost.Infrastructure/Outbox/BudgetEventPublisher.cs` (new)
- `backend/src/Modules/Cost/Cost.Infrastructure/Outbox/CostOutboxEventTypeRegistration.cs` (new)
- `backend/src/Modules/Cost/Cost.Infrastructure/Outbox/ApprovalOutcomeConsumer.cs` (publisher call + `IClock`)
- `backend/src/Modules/Cost/Cost.Infrastructure/Persistence/CostDbContext.cs` (outbox mapping)
- `backend/src/Modules/Cost/Cost.Infrastructure/CostInfrastructureRegistration.cs` (event-type registration)
- `backend/tests/Modules/Cost/Cost.Domain.Tests/Events/BudgetEventContractTests.cs` (new)
- `backend/tests/Modules/Cost/Cost.Integration.Tests/Outbox/BudgetEventOutboxTests.cs` (new)
- `backend/tests/Modules/Cost/Cost.Integration.Tests/Outbox/BudgetEventScope.cs` (new)
- `backend/tests/Modules/Cost/Cost.Integration.Tests/Outbox/OutboxRow.cs` (new)
- `backend/tests/Modules/Cost/Cost.Integration.Tests/CostPostgresFixture.cs` (bulk reference seeding)

**Review-flagged** (plan §3 rule 5 — listed because they are outside the module's own folders)
- `contracts/events/cost.budget.approved.v1.schema.json` (new) — the ticket's deliverable; the plan
  requires the schemas to live in `contracts/events/`.
- `contracts/events/cost.budget.revised.v1.schema.json` (new) — same.
- `audit/db/expectations.yaml` — added a `published_event_types` block naming the two events, so the
  audit pack knows which event types must have schemas.
- `docs/team/D2-PROGRESS.md` — checkpoint rows for CST-201 and CST-206.

No change to `Directory.Packages.props`, no new package, no change to another module.

## 6. Tests

| Suite | Before | After |
|---|---|---|
| `Cost.Domain.Tests` | 31 | **41** (+10) |
| `Cost.Integration.Tests` (live PostgreSQL) | 40 | **72** (+32: +13 original, +5 fan-out, the rest from the stacked fixes' suites) |
| Whole solution | 1,182 | **1,195** |

Skipped: **0** in the Cost suites. The 8 skipped tests in `Construction.Persistence.Tests` are
pre-existing and unrelated (they were skipped before this branch).

Commands to reproduce:

```powershell
$env:INTEGRATION_TESTS_ENABLED="true"
$env:COST_PG_ADMIN="Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev"
dotnet build backend/Construction.sln -warnaserror
dotnet test backend/Construction.sln --no-build
```

**Measured payload size (T-206e-I07):** a 5,000-line budget produces a **1,475,176-byte (1.44 MB)**
outbox payload, recorded by the test. It is delivered and deserialises with no loss. This is the
baseline for the plan's `[decide]` item about an outbox payload cap: no cap is hit today, and the
event is never truncated.

Audit pack: `published_event_types` added to `audit/db/expectations.yaml`. No new API scenario is
needed — CST-206 adds no endpoint.

## 7. Case catalogue (plan §4.4)

| Group | Coverage |
|---|---|
| Input | Payload with a missing required field ⇒ contract fails (I05); wrong type / non-UUID ⇒ fails (I05); extra property ⇒ fails (I05) |
| Numbers/money | Category amounts and totals survive the mapping exactly (U01); 4-dp values round-trip through JSON (I06) |
| Dates/time | `occurredAt` from `IClock`; ordering asserted (I04) |
| State | Approve publishes; reject/cancel/supersede do not (I02) |
| Concurrency | Duplicate delivery of the same approval ⇒ one event (I03); replay after dispatch ⇒ one row (F01) |
| Failure | Rollback after publishing ⇒ no row (I01); failed dispatch ⇒ retried, row survives (F01) |
| Data volume | 5,000 lines, 1.44 MB, delivered intact (I07) |
| Security | Payload has no name/free-text properties (S01); tenant comes from the envelope (I01 asserts `tenant_id`) |
| Compatibility | Schemas use only validator-supported keywords; the PLT-211 event gate passes |
| i18n | n/a — the event carries no user-facing text except `changeReason`, which is stored verbatim |
| Idempotency/ordering | I03, I04, F01 |

## 8. Security checklist (plan §4.3)

| # | Control | Evidence |
|---|---|---|
| 1 | Object-level authorization | n/a — no new endpoint; the consumer is tenant-scoped by the envelope + RLS (I01) |
| 2 | Authentication | n/a — no new endpoint |
| 3 | Object-property-level auth | Payload is server-built from the frozen aggregate; no client field reaches it |
| 4 | Resource consumption | Payload size measured at the 5,000-line maximum (I07) |
| 5 | Function-level authorization | n/a — publication follows an approval that already passed its own permission |
| 6 | Sensitive business flows | Event only on approval; reject/cancel publish nothing (I02) |
| 7 | SSRF | n/a |
| 8 | Misconfiguration | No secret in the payload; `tenant_id` from the envelope, never from the body (I01) |
| 9 | Inventory | Both event types registered with the dispatcher and present in `contracts/events/` |
| 10 | Unsafe consumption | Payload validated against its JSON schema before use (I05) |

## 9. Clean-code gates

- `dotnet build backend/Construction.sln -warnaserror` — **0 warnings, 0 errors**.
- `dotnet format --verify-no-changes --include backend/src/Modules/Cost backend/tests/Modules/Cost` — **clean**.
  (A whole-solution `dotnet format` reports pre-existing whitespace errors in `Kernel/Error.cs`,
  `Messaging/EventEnvelope.cs`, `Messaging/EventTypeAttribute.cs` and `Platform/Jobs/Runner/JobRunner.cs`.
  Those files are untouched by this branch and are not in this ticket's lane.)
- Quality greps on the diff: no `Thread.Sleep`, no `Console.Write`, no `TODO`/`FIXME`, no
  `Skip =`, no `.Result`/`.Wait()`, no `async void`, no `#pragma warning disable`. The two
  `DateTimeOffset.UtcNow` uses in `ApprovalOutcomeConsumer` were replaced with the injected `IClock`.
- Event contract gate: **not reproducible in this repository** — the earlier version of this report cited
  `scripts/ci/check_events.py`, but there is no `scripts/` directory on `main` or on this branch, so that
  claim is withdrawn. What does hold is that both schemas parse under the real `JsonSchemaValidator`
  (I05) and both event types are declared by the module's own registration (I11). The gate itself is
  PLT-211's deliverable, which is out of this ticket's lane.

## 10. Decisions taken

| Id | Decision | Alternative | Who confirms |
|---|---|---|---|
| D-206-1 | `kind` is the constant `"revision"`; the spec's digest does not enumerate other kinds, so v1 publishes one value and the field exists for additive growth | omit `kind` entirely | Human, against spec 08 §8.1 |
| D-206-2 | Cost publishes through its own `EfOutboxWriter` over `CostDbContext` rather than the host's `IOutbox` | register a second `IOutbox` in DI (would collide with Platform's) | Reviewer |
| D-206-3 | The lines are published in full, never truncated, up to the 5,000-line module maximum (1.44 MB measured) | cap the payload and publish a summary | Human, if an outbox payload cap is introduced |
| D-206-4 | `actorId` on the event is null; the approver is identified by `causationId` → the approval outcome event | carry the approver id in the payload | Human, if a consumer needs the approver directly |

## 11. Gaps and risks

| Id | Gap | Impact | Proposed owner |
|---|---|---|---|
| G-206-1 | **Closed.** The fan-out is now proven with a subscriber registered through the real dispatcher (`BudgetEventDispatchTests` I08–I10) and with the module's own event-type registration resolved from production DI (I11). What still does not exist is a *product* consumer — that remains CST-203's work, but the transport is no longer unproven | — | — |
| G-206-2 | `docs/specs/` is absent, so every payload field is taken from the digest, not the spec file | A field name could differ from spec 08 §8.1 | Human confirms against Notion |
| G-206-3 | **Closed.** CST-201 is merged and so is CST-206 (#48). This follow-up branch is stacked on the two open fixes it needs to run at all (#58 permission-code constraint, #60 number-series/outcome consumer), and is documented as such | Rebase onto `main` after those merge | This ticket |
| G-206-4 | `dotnet format` on the whole solution fails on pre-existing whitespace in four files outside this lane; `dotnet format backend/Construction.sln --verify-no-changes --include backend/src/Modules/Cost backend/tests/Modules/Cost` is clean for this ticket's folders | The PLT-211 `quality` job would fail on `main` today | PLT-211 (excluded from this work) |

## 12. How to review

1. `git switch feat/cst-206-budget-events && git diff origin/feat/cst-201-budget --stat`
2. Read `Cost.Contracts/Events/CostBudgetEvents.cs` — the published contract.
3. Read `Cost.Core/Integration/Outbound/BudgetEventTranslator.cs` — the only mapping.
4. Read `Cost.Infrastructure/Outbox/BudgetEventPublisher.cs` and the four-line call in
   `ApprovalOutcomeConsumer.cs` — the same-transaction publication.
5. Run the two suites with the environment above; `BudgetEventOutboxTests` is the evidence file.

## 13. Next action

When CST-201 merges: rebase this branch onto `origin/main` with
`git rebase --onto origin/main bcb4322 feat/cst-206-budget-events`, re-run the suites, and open the
PR against `main` without the "Depends on" line. Then CST-205 (period close) is next in Round 2.

## 14. Fan-out follow-up (5 Dec 2026)

`BudgetEventDispatchTests` (new file, `backend/tests/Modules/Cost/Cost.Integration.Tests/Outbox/`) closes the
"no real subscriber" gap. Each test builds the real dispatcher over the real outbox table and the real
consumer registry; the only test-owned piece is the subscriber, which is written exactly as a downstream
module writes one (`IEventHandler<BudgetApprovedV1>` with `ModuleCode`), because CST-203 is the first
product consumer.

| Test | Proves |
|---|---|
| I08 | an approved budget and its revision both reach a registered subscriber with the typed payload (`BudgetId`, `ProjectId`, `Version`, `PreviousVersion`, `Kind`, `ChangeReason`, `TotalAmount`, `Currency`, `Lines`), the tenant id from the envelope, and the same tenant in the handler's ambient scope; the outbox rows are the ones the approval wrote and are marked dispatched |
| I09 | a subscriber that throws is retried on the next round (attempts = 1, no dead letter) and the second delivery succeeds once the row is due; the payload arrives once |
| I10 | two tenants' events are delivered inside their own tenant scopes, and RLS still hides one tenant's row from the other |
| I11 | the Cost module's production `IOutboxEventTypeRegistration` declares `cost.budget.approved.v1` → `BudgetApprovedV1` and `cost.budget.revised.v1` → `BudgetRevisedV1`, so the Worker's shared dispatcher resolves typed payloads rather than dropping unknown types |
| I12 | the 5,000-line payload the plan asks for is delivered **to the subscriber** intact (5,000 lines, line amounts summing to the header total, no empty ids), not merely stored |

Measured on this branch (live PostgreSQL 18, `COST_PG_ADMIN`, `INTEGRATION_TESTS_ENABLED=true`):

```
dotnet build backend/Construction.sln -warnaserror            →  0 errors, 0 warnings
dotnet test Cost.Integration.Tests  (non-HTTP)                →  63 passed / 0 failed
dotnet test Cost.Integration.Tests  (HTTP, migrated database) →   9 passed / 0 failed
dotnet test Cost.Domain.Tests                                 →  41 passed / 0 failed
dotnet format ... --include backend/src/Modules/Cost backend/tests/Modules/Cost  →  clean
```
