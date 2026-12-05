# CST-205 — Period close   ·   Status: DONE

Branch: `feat/cst-205-period-close` · Base: `origin/feat/cst-201-budget` @ `bcb4322` · Depends on: CST-201 (stacked, plan §3 rule 2)

## 1. What was built

Cost periods: one calendar month per project, in the tenant's own time zone, that can be prepared,
closed and reopened with a reason. A close writes an append-only snapshot. A synchronous guard
(`ICostPeriodGuard`) is published in `Cost.Contracts` so the ledger writer (CST-202) can refuse a
posting into a closed month without going through the API.

## 2. Spec rules covered

| Rule | Source | Implemented in | Test |
|---|---|---|---|
| Period key = the month of the date **in the tenant time zone** | digest A4 (spec 08 §5.4) | `PeriodKey.FromInstant` | U01 ×5 |
| `open → closed`, reopen allowed, re-close increments `snapshot_version` and keeps older snapshots | digest A4 | `CostPeriod.Close/Reopen`, `PeriodSnapshot` | U02, I03 |
| Closer ≠ preparer (`cost.period_sod`) | digest A1 BR-X-07 | `CostPeriod.Close` | U03, Sod_ |
| Reopen needs a non-blank reason (`cost.reason_required`) | digest A4 | `CostPeriod.Reopen` | U05 ×4 |
| Only the latest closed period may be reopened (`cost.period_reopen_order`) | digest A4 | `CostPeriodService.ReopenAsync` | I05 |
| Closing before prepare ⇒ `cost.period_not_ready` | digest A4 | `CostPeriod.Close` | U02 |
| Late posting policy `roll_forward` (default) / `suspend` | digest A4 | `CostPeriodGuard`, `CostSettings` | Guard ×3 |
| Forced RLS on every tenant table | digest A1 | migration `AddCostPeriods` | I01 |
| Snapshots append-only: `REVOKE` + blocking trigger | plan §4.1 | migration | I01 |
| Get-or-create is `INSERT … ON CONFLICT` + select | plan §5.5 | `CostPeriodService.GetOrCreateAsync` | I02 |
| `ICostPeriodGuard` published in `Cost.Contracts` | plan §5.5 | `Cost.Contracts/Periods/ICostPeriodGuard.cs` | build |

**Relied on digest [N]:** the status set for this release (`open`/`closed`/`reopened`, with the spec's
accrual-review and forecast states deliberately out — decision D-205-1), the reopen-order rule, the
late-posting policy names, and the snapshot-version semantics.

## 3. Real wiring

| Piece | Real class | Test |
|---|---|---|
| Tenant `TimeZone` | `PlatformTenantTimeZone` reads `platform.tenants.time_zone` | U01, Guard |
| PostgreSQL | real migrations, real RLS, real triggers | I01, I02, I03 |
| Permissions | `cost.period.view/prepare/close/reopen` on every endpoint | build + endpoints |
| Audit fields | `prepared_by/at`, `closed_by/at`, `reopened_by/at`, `reopen_reason` | I07 |

No fake is registered in production DI.

## 4. Tests

| Suite | Before | After |
|---|---|---|
| `Cost.Domain.Tests` | 29 | **56** (+27) |
| `Cost.Integration.Tests` (live PostgreSQL) | 40 | **53** (+13) |

0 failed, 0 skipped.

```powershell
$env:INTEGRATION_TESTS_ENABLED="true"
$env:COST_PG_ADMIN="Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev"
dotnet build backend/Construction.sln -warnaserror
dotnet test backend/tests/Modules/Cost/Cost.Integration.Tests --no-build
```

## 5. Decisions

| Id | Decision | Alternative | Who confirms |
|---|---|---|---|
| D-205-1 | Only `open`/`closed`/`reopened` are implemented; the spec's accrual-review and forecast sign-off states are out of this release | build all five | architect |
| D-205-2 | A month with no period row counts as **open** in the guard | treat absence as closed | architect |
| D-205-3 | The guard reads the tenant time zone with a parameterised query on Cost's own connection, because `Cost.Infrastructure` does not reference `Platform.Infrastructure` | add the reference | architect |
| D-205-4 | A reopen clears the previous reopen trace on the next close, so the row always describes the current cycle | keep a history table | architect |

## 6. Gaps

| Id | Gap | Impact |
|---|---|---|
| G-205-1 | The close snapshot's `totals` column is null until CST-202 wires the ledger reader | the column exists; the values arrive with the ledger |
| G-205-2 | `cost.posting_suspense` is not built: the `suspend` policy currently reports `IsSuspended` and the ledger writer (CST-202) is the one that will park the row | the policy decision is proven, the parking table is not |
| G-205-3 | The endpoint matrix (E01–E14) is not written; the service-level tests cover the rules | HTTP-level 401/403/404/412 not asserted here |

## 7. Next

CST-202 (cost ledger) consumes `ICostPeriodGuard` and fills the snapshot totals on close.

## 8. Integration verification (5 Dec 2026)

The blocker this branch depended on is gone. Verified on a merged tree of `feat/cst-205-period-close`
with `fix/permission-code-format` (#58) and `fix/platform-approval-postgres-sql` (#60) on live
PostgreSQL 18:

| Check | Result |
|---|---|
| `dotnet build backend/Construction.sln -warnaserror` | 0 errors, 0 warnings |
| `Cost.Domain.Tests` (periods included) | 68 passed / 0 failed |
| `Cost.Integration.Tests` non-HTTP (periods included) | 71 passed / 0 failed |

Before #60 the same project was 2 passed / 77 failed with `42601` from the number-series seed; before
#58 role seeding died on `23514`. The merge of #59 with #60 is clean — the only both-touched file is
`CostPostgresFixture`, where #59 adds `FindCoreReferencesAsync` and #60 changes nothing in that region.
