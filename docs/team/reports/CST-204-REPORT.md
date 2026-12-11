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
`Cost.Integration.Tests/EarnedValue/{EarnedValueProjectionTests,ProgressVerifiedContractTests}.cs`,
`Cost.Integration.Tests/Http/EarnedValueHttpTests.cs`.
Docs: `docs/modules/cost.md` (earned-value section), this report, `docs/team/D2-PROGRESS.md`.
Review-flagged files: none.

## 6. Tests

| Command | Result |
|---|---|
| `dotnet test Cost.Domain.Tests` | **116 passed, 0 failed, 0 skipped** |
| `INTEGRATION_TESTS_ENABLED=true COST_PG_ADMIN=… dotnet test Cost.Integration.Tests` | **116 passed, 0 failed, 0 skipped** (real PostgreSQL) |
| Earned-value filter (domain) | **19 passed** |
| Earned-value filter (integration + HTTP + contract) | **14 passed** |
| `dotnet build Cost.Api.csproj`, `Construction.Api.csproj`, `Cost.Integration.Tests.csproj` | succeeded, 0 warnings |

New in this round: `Multiple_work_packages_sum_their_money_then_derive_the_ratio`,
`An_unknown_snapshot_is_not_found`, and `EarnedValueHttpTests` (401 anonymous on five routes, 403 for the
`foreman` role, 404 unknown snapshot, 404 another tenant's snapshot, 200 for the owner).
Skipped live-DB tests: 0.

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

## 9a. Schedule-baseline source: evidence (2026-12-09, main `dcc720e`)

Planning has a schedule model (`Schedules/Schedule.cs`: `Status` `Active|Frozen`, `Revision`,
`DataDate`, activities and dependencies, `Freeze()`), but **no baseline concept and no event**:

- no `planning.schedule.*` schema in `contracts/events/`
- `PlanningOutboxEventTypeRegistration` registers only `progress.verified`, `daily_report.submitted`,
  `site_request.confirmed`
- `ScheduleConfiguration` stores the schedule itself, not a versioned baseline curve
- no `wp_planned_curve` table or replica exists in `cost`

So PV cannot be computed from a real source. A baseline producer (a versioned, approved curve per
project and work package, published through Planning's outbox) is a Planning ticket, not a Cost change.
The Cost side needs only a consumer for that event plus the curve table it already leaves null.

## 10. Gaps

- **G-204-1 (blocker for BR-CST-31):** Planning publishes no `schedule.baselined.v1` or baseline curve.
  Until it does, PV, SV and SPI cannot be real. Needed: a versioned current baseline contract with
  project/WP, effective dates and curve points, published through Planning's outbox.
- **G-204-2 (partly closed):** 401/403/404 and cross-tenant 404 are now covered by HTTP tests. Amount
  masking and paging are still not exercised over HTTP.
- **G-204-3 (closed):** a two-work-package project now proves the roll-up sums money (EV 500,000 from
  800,000 × 50% + 400,000 × 25%) and derives the ratio (41.67%), not the average of child ratios (37.5%).

## 10a. CI verification of the reported test counts

The 116 / 116 figures in §6 are the totals of run `48314645438` on head
`1889e4ce7da325f05abb60eff9223d942cac1609`, which is the same commit this PR points at. Both suite
steps report `Failed: 0, Skipped: 0`. Later commits to this branch touch documentation only; a docs-only
commit does not change these test results.

## 10b. CI

`.github/workflows/ci.yml` was added: on `pull_request` to `main` and `push` to `main` it starts
PostgreSQL 18, applies `deploy/docker/initdb/01-roles-schemas.sql`, restores, builds the solution and
runs the Cost domain and integration suites with `INTEGRATION_TESTS_ENABLED=true`. Actions use version
tags (`@v4`), not commit SHAs, which the repository rules prefer; pin them before enabling branch
protection.

First run on `fac8107`: **success** —
https://github.com/bonyancore/bonyan/actions/runs/48308757351

Latest run on the current head `1889e4ce7da325f05abb60eff9223d942cac1609`: **success** —
https://github.com/bonyancore/bonyan/actions/runs/48314645438 (attempt 1, event `pull_request`,
2026-12-09T13:39:02Z). The run `head_sha` equals the PR head exactly, and the job `build-and-test`
ran on that SHA:

| Step | Result |
|---|---|
| `Cost domain tests` | Failed 0, Passed 116, Skipped 0, Total 116 (144 ms) |
| `Cost integration tests (real PostgreSQL)` | Failed 0, Passed 116, Skipped 0, Total 116 (35 s) |

| Step | Result |
|---|---|
| Create roles and schemas | success |
| Restore / Build | success |
| Cost domain tests | 116 passed, 0 skipped |
| Cost integration tests (PostgreSQL 18 service) | 116 passed, 0 skipped |

## 11. How to review

1. `git diff origin/main...HEAD -- backend/src/Modules/Cost` — start with `EarnedValueService.ComputeAsync`.
2. Read `EarnedValueProjection.Calculate`; note PV is nullable by design.
3. Run the two test commands in §6.
4. Inspect the migration: RLS, unique calculation index, revoke + triggers.

## 12. Local re-verification (2026-12-09, after the CI run)

Re-run on this machine against the live PostgreSQL container, not taken from the earlier report:

| Command | Result |
|---|---|
| `dotnet build Cost.Api.csproj -warnaserror` | succeeded, 0 warnings |
| `dotnet build Cost.Domain.Tests.csproj -warnaserror` | succeeded, 0 warnings |
| `dotnet build Cost.Integration.Tests.csproj -warnaserror` | succeeded, 0 warnings |
| `dotnet test Cost.Domain.Tests --filter EarnedValue` | **19 passed**, 0 failed |
| `dotnet test Cost.Integration.Tests --filter EarnedValue` (live PostgreSQL) | **14 passed**, 0 failed |
| `dotnet test Cost.Domain.Tests` (full) | **116 passed**, 0 failed, 0 skipped |
| `dotnet test Cost.Integration.Tests` (full, live PostgreSQL) | **116 passed**, 0 failed, 0 skipped |

These match the CI figures in section 10a, so the counts are confirmed twice: once on GitHub and once
locally.

**Environment note.** A whole-solution `dotnet build backend/Construction.sln` could not complete on
this machine because the system drive was full (0 bytes free at the time). The three Cost projects and
both Cost test projects build and run clean; the solution-wide build is the only step not reproduced
locally. This is an environment limit, not a code defect, and it is why the CI run remains the
authority for the full-solution build.
