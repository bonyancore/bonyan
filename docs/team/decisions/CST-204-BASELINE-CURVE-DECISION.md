# CST-204 / BR-CST-31 — decision request: planned baseline curve

Date: 2026-12-09 · Base: `origin/main` @ `dcc720e` · Decision owner: Planning, module code `@D3` (`.github/CODEOWNERS: /backend/src/Modules/Planning/ @D3`)

## 1. What the ticket already does

| Item | State |
|---|---|
| `PV = BAC × planned%` | implemented and tested (`EarnedValueCalculator`) |
| Linear interpolation between curve points | implemented and tested |
| `SV = EV − PV`, `SPI = EV / PV`, null ratio on zero denominator | implemented and tested |
| Source of `planned%` | **missing** — no current baseline curve exists |
| Output today | `null` with `missingInputs: ["schedule_baseline"]` |

So the calculation is ready. Only the data source is missing.

## 2. What blocks it

`docs/team/plans/PLT-CST-GAP-REMEDIATION-PLAN.md:157` and the technical plan both say:

- PV uses the current baseline curve `wp_planned_curve.is_current`;
- the curve must come from a real Planning producer, not from `Schedule.Freeze`;
- the current version must be replaced atomically when a baseline is revised.

Planning on `main` has no baseline entity, no curve and no `planning.schedule.*` event:

- `Schedules/Schedule.cs` has `Status Active|Frozen`, `Revision`, `DataDate` and `Freeze()`;
- `Activity` has `PlannedStart`, `PlannedFinish`, `DurationDays`, `PlannedQuantity` and no weight;
- the Planning outbox registers progress, daily report and site request events only;
- no `wp_planned_curve` table exists in the `cost` schema.

## 3. The rule that is not defined anywhere

To turn planned activities into a cumulative planned percent per work package, three things must be decided. None of them is in Notion (08 §6.5 is not readable in one call), in the Planning code, or in the repository docs:

| # | Question | Why it matters |
|---|---|---|
| Q1 | What weights an activity inside a work package? Options: `PlannedQuantity`, `DurationDays × PlannedQuantity`, equal weight, or cost weight from the budget. | Different weights give different PV on the same schedule. |
| Q2 | How does planned progress spread between `PlannedStart` and `PlannedFinish`? Options: linear by day, S-curve, or all on the finish date. | Changes PV at every status date. |
| Q3 | What curve granularity does the event carry: daily points, weekly points, or points per activity finish? | Sets payload size and interpolation accuracy. |

## 4. Proposed design (awaiting approval, not implemented)

1. Planning adds a baseline aggregate: `ScheduleBaseline` (tenant, project, schedule, revision, `BaselinedAt`, `BaselinedBy`), with immutable per-work-package points `(WorkPackageId, AsOfDate, CumulativePlannedPercent)`.
2. Freezing or explicitly baselining a schedule writes the baseline rows and publishes `planning.schedule.baselined.v1` and `planning.schedule.revised.v1` in the same transaction, through the Planning outbox.
3. Cost adds a consumer that writes `cost.wp_planned_curve` with `is_current` per project and work package, in one transaction, so a revision replaces the current curve atomically and keeps history.
4. Cost computes PV from the current curve at the status date with linear interpolation, as already implemented.

Steps 1 and 3 need Q1–Q3 answered. Step 4 is done.

## 5. What I need

Approve or replace Q1, Q2 and Q3 with the Planning rule. Then the remaining work is one Planning PR (baseline + event) and one Cost consumer plus six tests in #95.

I did not implement Q1–Q3 myself, because a wrong weight or spread silently changes every reported PV and SPI.

## 6. Decision tracking

| Item | Owner | Status | Next executable task when answered |
|---|---|---|---|
| Q1 activity weight inside a work package | Planning `@D3` | OPEN — waiting for answer | Add `ScheduleBaseline` + weights in Planning, then the curve rows |
| Q2 spread of planned progress between start and finish | Planning `@D3` | OPEN — waiting for answer | Build the cumulative points from the approved spread rule |
| Q3 curve granularity in the event payload | Planning `@D3` | OPEN — waiting for answer | Define `planning.schedule.baselined.v1` payload and JSON schema |

Split of the follow-up work, so no PR crosses an owner boundary:

1. Planning PR (owner `@D3`): baseline aggregate, atomic current-version replacement, `planning.schedule.baselined.v1` and `planning.schedule.revised.v1` through the Planning outbox, plus tests.
2. Cost PR (owner `@D2`): consumer that writes `cost.wp_planned_curve.is_current`, plus the PostgreSQL tests, on top of this branch.

This branch stays open and unchanged until the three answers exist. Nothing in it assumes a weight, a spread or a granularity.
