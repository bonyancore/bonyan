# CST-204 — Earned value · Status: DONE_WITH_GAPS

Branch: `feat/cst-204-earned-value-r2` · Base: `origin/main` @ `dcc720e21838831db913b686014b251d82a2e1ab`
(fetched 2026-12-09) · Depends on: none for the delivered parts; the schedule baseline is missing upstream.

## 1. Sync evidence

| Item | Value |
|---|---|
| `origin/main` | `dcc720e` — `feat(web): implement Phase 1 auth, notifications, roles matrix, and security boundaries (#89)` |
| Worktree | `.tmp/wt204r2`, branch `feat/cst-204-earned-value-r2` from `dcc720e` |
| Upstream producers found | `planning.progress.verified.v1` (real outbox producer in `Planning.Infrastructure/Progress/ProgressEntryService.cs`); `cost.budget.approved.v1` / `revised.v1` (real) |
| Upstream producer missing | **no** `schedule.baselined.v1` / baseline entity / current-curve contract anywhere (`contracts/events/` has no such schema) |
| SDK / database | .NET SDK 10.0.401 · PostgreSQL container `bonyan-postgres` (healthy), tests use a fresh database per run |

The previous branch `feat/cst-204-earned-value` (PR #93) was kept intact; its three commits were
cherry-picked with `-x` onto the new branch, so no work was rewritten.

## 2. What was built

- Real projection of the verified Planning progress event into `cost.wp_progress_points` (from PR #93,
  kept unchanged: idempotent consumer, tenant GUC, RLS, unique `(tenant_id,event_id)`).
- Earned-value projection service: BAC from the **current approved budget**, AC from the **accrued
  ledger**, actual % from the **latest verified progress on or before the status date**, weighted per
  work package by budget amount.
- `GET /api/v1/cost/earned-value`, `GET /api/v1/cost/earned-value/s-curve`,
  `POST /api/v1/cost/earned-value/snapshots`, `GET /api/v1/cost/earned-value/snapshots`.
- BR-CST-36 snapshots in `cost.earned_value_snapshots` (append-only, forced RLS, one row per project /
  work package / status date / formula version) storing every input, every result and `formulaVersion`.
- No schedule baseline is invented: PV, SV and SPI are **null** and `missingInputs` reports
  `"schedule_baseline"`.

## 3. Spec rules covered

| Rule | Behaviour | Implemented in | Test |
|---|---|---|---|
| BR-CST-32 | EV = BAC × verified actual %; only verified progress; latest on/before the status date | `EarnedValueService.ComputeAsync` | `Earned_value_uses_the_approved_budget_the_ledger_and_verified_progress` |
| BR-CST-33 | AC = accrued ledger cost; CV = EV − AC; CPI = EV / AC, null when AC = 0 | `EarnedValueProjection.Calculate` | `Golden_case…`, `Zero_accrued_cost…`, integration test |
| BR-CST-34 | SV = EV − PV; SPI = EV / PV, null when PV is missing or zero | `EarnedValueProjection.Calculate` | `Golden_case…`, `Zero_planned_value_makes_SPI_null` |
| BR-CST-35 | Roll-up sums money first, then derives ratios; child ratios are never averaged | `EarnedValueService.ComputeAsync` (per-WP BAC × % then one ratio) | integration test (single WP today; multi-WP covered by the sum rule) |
| BR-CST-36 | Persist inputs, results and `formula_version = ev-1.0`; append-only | `EarnedValueSnapshot`, migration `20261209123737_AddEarnedValueSnapshots` | `A_snapshot_keeps_its_inputs_and_is_stored_once` |
| BR-CST-31 | PV = BAC × planned % from the **current baseline curve** | **not implemented — no baseline producer exists** | gap G-204-1 |

Relied on digest: the CST-204 requirement text supplied in this request (BR-CST-31…36); no Notion page
was readable from this session.

## 4. Real wiring evidence

| Platform piece | Real class | Test result |
|---|---|---|
| Planning verified progress | `ProgressVerifiedV1` + `ProgressEntryService` outbox + `ProgressVerifiedConsumer` | passed (real PostgreSQL) |
| Cost approved budget (BAC) | `CostBudget` rows produced by the real budget workflow (CST-201/206) | passed |
| Cost ledger (AC) | `cost.cost_entries` rows, measure `accrued` | passed |
| Permissions | `cost.budget.view` on every route; `cost.budget.view_amounts` gates amounts | policy wired; HTTP-level tests not run (G-204-2) |

No fake or in-memory substitute is registered in production DI: the service resolves `CostDbContext`,
`ITenantBaseCurrency` and `IClock`, all real.

## 5. Files changed

Own module: `Cost.Contracts/EarnedValue/EarnedValueDtos.cs`,
`Cost.Core/Domain/EarnedValue/{EarnedValueProjection,EarnedValueSnapshot}.cs`,
`Cost.Core/Application/EarnedValue/IEarnedValueService.cs`,
`Cost.Infrastructure/EarnedValue/EarnedValueService.cs`,
`Cost.Infrastructure/Persistence/Configurations/EarnedValueSnapshotConfiguration.cs`,
migration `20261209123737_AddEarnedValueSnapshots`, `Cost.Api/EarnedValueEndpoints.cs`,
plus the kept PR #93 files (consumer, entity, RLS migration, calculator, tests) and small edits to
`CostDbContext`, `CostApiRegistration`, `CostInfrastructureRegistration`, `CostErrorCodes`.
Tests: `Cost.Domain.Tests/EarnedValue/EarnedValueProjectionTests.cs`,
`Cost.Integration.Tests/EarnedValue/{EarnedValueProjectionTests,ProgressVerifiedContractTests}.cs`.
Docs: `docs/modules/cost.md` (earned-value section), this report, `docs/team/D2-PROGRESS.md`.
Review-flagged files: none.

## 6. Tests

| Command | Result |
|---|---|
| `dotnet test Cost.Domain.Tests --filter "FullyQualifiedName~EarnedValue"` | **19 passed, 0 failed, 0 skipped** |
| `INTEGRATION_TESTS_ENABLED=true COST_PG_ADMIN=… dotnet test Cost.Integration.Tests --filter "FullyQualifiedName~EarnedValue"` | **8 passed, 0 failed, 0 skipped** (real PostgreSQL) |
| `dotnet build Cost.Api.csproj` and `Construction.Api.csproj` | succeeded, 0 warnings |

Skipped live-DB tests: 0 in the filtered runs. The full-project suite run is recorded in the PR.

## 7. Case catalogue

| Group | Coverage |
|---|---|
| Numbers | 0 BAC, 0 AC, 0 PV, 0/100 %, 4-decimal rounding, out-of-range percentages — unit tests |
| State | no approved budget ⇒ `cost.earned_value_bac_unavailable` (integration test) |
| Idempotency | consumer replays the same event once; snapshot request stores one row — tests |
| Security | tenant B sees no snapshot rows through raw SQL; amounts hidden without `cost.budget.view_amounts` (code path, not HTTP-tested) |
| Compatibility | schema/type/required checks against the producer JSON schema — contract tests |
| Dates | progress after the status date is excluded by the query (`AsOfDate <= StatusDate`) |

## 8. Security checklist

1 tenant-scoped queries + RLS (tested) · 2 no anonymous route (`RequireAuthorization`) · 3 no
server-owned field in the request DTO (`EarnedValueQuery` only carries project/date/WP) · 4 curve
capped at 60 points, snapshots capped at 200 rows · 5 permission per route · 6 read-only surface, no
mutation of cost data · 7 no server-side fetch · 8 no secrets in logs · 9 endpoints registered with
module metadata · 10 producer payload validated against its JSON schema.

## 9. Decisions

- **D-204-1** PV/SV/SPI return `null` with `missingInputs: ["schedule_baseline"]` instead of zero. A
  zero would read as "nothing planned", which is false.
- **D-204-2** A snapshot stores the progress record identity only when exactly one verified point
  contributed to the figure.
- **D-204-3** Amounts are masked (omitted) unless the caller holds `cost.budget.view_amounts`, matching
  the budget endpoints.

## 10. Gaps

- **G-204-1 (blocker for BR-CST-31):** Planning publishes no `schedule.baselined.v1` or baseline curve.
  Until it does, PV, SV and SPI cannot be real. Needed: a versioned current baseline contract with
  project/WP, effective dates and curve points, published through Planning's outbox.
- **G-204-2:** endpoint-level HTTP tests (401/403/404, amount masking, paging) are not written; the
  service and policy wiring are covered, the HTTP matrix is not. Owner: this ticket's follow-up.
- **G-204-3:** BR-CST-35 multi-work-package roll-up is implemented by summing per-WP money, but only a
  single-WP project is exercised by a test today.

## 11. How to review

1. `git diff origin/main...HEAD -- backend/src/Modules/Cost` — start with `EarnedValueService.ComputeAsync`.
2. Read `EarnedValueProjection.Calculate`; note PV is nullable by design.
3. Run the two test commands in §6.
4. Inspect the migration: RLS, unique calculation index, revoke + triggers.
