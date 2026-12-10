# CST-202 — Cost ledger

**Branch:** `feat/cst-202-ledger` · **Base:** `origin/fix/main-material-events` (PR #70) @ `5d37319`
· **Depends on:** #70 only because `main` does not compile without it (material events); CST-205's periods
are already on `main`. **Status: DONE_WITH_GAPS**

## 1. What was built

The append-only ledger that keeps the four cost states apart and is the single write path for every
later cost posting (spec 08 §4.3, BR-CST-11…18, BR-X-02).

| Piece | Where |
|---|---|
| `cost.cost_entries` (append-only) and `cost.posting_suspense` | migration `AddCostLedger` |
| `CostEntry`, `PostingSuspense` (no setters on money) | `Cost.Core/Domain/Ledger` |
| `LedgerRules` (rounding, sign/measure map, posting key, FX) | `Cost.Core/Domain/Ledger/LedgerRules.cs` |
| `ILedgerWriter` / `ILedgerReader` | `Cost.Contracts/Ledger` |
| `LedgerWriter` (guard, `FOR SHARE`, `ON CONFLICT DO NOTHING`, reversal, suspense) | `Cost.Infrastructure/Ledger` |
| `LedgerReader` (keyset paging ≤200, per-measure summary) | `Cost.Infrastructure/Ledger` |
| `GET /api/v1/cost/ledger`, `GET /api/v1/cost/ledger/summary` | `Cost.Api/LedgerEndpoints.cs` |
| Close snapshot totals (`period_snapshots.totals`) | `CostPeriodService.SerializeTotalsAsync` |
| `cost.period.*` and `cost.ledger.view` in the permission catalogue (they were missing) | `ModulePermissionCatalog` |

### Data model (as the plan's §5.6 recipe, spec 08 §4.3 fields)

`amount numeric(18,4)` signed, `amount_base numeric(18,4)`, `vat_amount_base numeric(18,4)` separate
(never inside a measure), `currency`, `fx_rate numeric(18,8)`, `posting_date`, `original_posting_date`,
`is_late_posting`, `period_id` **not null**, `source_type/source_id/source_line_id/source_version`,
`posting_key`, `reverses_entry_id`, `group_id`, `reason`, `created_at`.

Constraints: `UNIQUE (tenant_id, posting_key)`; partial `UNIQUE (reverses_entry_id) WHERE NOT NULL`;
`CHECK sign(amount) = sign(amount_base)`, `amount <> 0`, `fx_rate > 0`, `vat_amount_base >= 0`, measure and
kind domains, category domain; indexes on `(tenant, project, wp, cost code, measure)` and
`(tenant, project, period, measure)`. Forced RLS on both tables.

### Append-only

`REVOKE UPDATE, DELETE, TRUNCATE ON cost.cost_entries FROM app` **and** `BEFORE UPDATE OR DELETE` row
trigger plus `BEFORE TRUNCATE` statement trigger that raise `restrict_violation` (23001). The trigger is
proven separately from the grant, with the owner role, because a grant alone would be a policy that a
future migration could undo.

### Posting

`ILedgerWriter.PostAsync` refuses to run outside the caller's transaction (`InvalidOperationException`
carrying `cost.ledger_outside_transaction`), validates the whole batch before writing anything, resolves
the month through `ICostPeriodGuard`, **locks the period row `FOR SHARE` and re-reads its status under the
lock** (so a close that committed in between cannot be missed; the posting re-resolves and lands in the
next open month), converts money once (`round(amount × fx, 4)`, away from zero), and inserts with
`ON CONFLICT (tenant_id, posting_key) DO NOTHING` returning only the rows that were new.

`ReverseAsync` writes the exact opposite, links it with `reverses_entry_id`, and refuses a second reversal
(`cost.entry_already_reversed`).

### Period integration

Every entry carries a `period_id`; a posting into a closed month follows the tenant policy: `roll_forward`
→ earliest open month with `is_late_posting = true` and the original date kept, `suspend` → a
`cost.posting_suspense` row and nothing in the ledger. Closing a period stores the real totals per measure
(plus open commitment and accrued-not-paid) in `period_snapshots.totals`, in the same transaction as the
status change; a reopen + re-close writes version 2 and leaves version 1 untouched.

### API

Read-only by design: `GET /api/v1/cost/ledger` (project, work package, cost code, measure, period, date
range; cursor paging, cap 200) and `GET /api/v1/cost/ledger/summary?projectId=&periodId=`. Permission
`cost.ledger.view`. There is no write route, so `POST/PUT/PATCH/DELETE /ledger` do not exist.

## 2. Evidence (real PostgreSQL)

Server: `bonyan-postgres` (PostgreSQL 18, port 5432). Each test creates its own database, runs **all**
migrations (platform, core, cost) and drops it. `INTEGRATION_TESTS_ENABLED=true`.

| Suite | Command | Result |
|---|---|---|
| Ledger | `dotnet test tests/Modules/Cost/Cost.Integration.Tests --filter FullyQualifiedName~LedgerPostgresTests` | **17 passed, 0 failed** |
| CST-205 periods (re-run) | `--filter FullyQualifiedName~Periods` | **13 passed, 0 failed** |
| Budget import handler | `--filter FullyQualifiedName~Imports` | **4 passed, 0 failed** |
| Ledger rules (unit) | `dotnet test tests/Modules/Cost/Cost.Domain.Tests` | **97 passed, 0 failed** |

The 17 ledger tests prove: forced RLS hides another tenant; UPDATE/DELETE/TRUNCATE are rejected for `app`
and, separately, for the owner with full privileges (trigger); a duplicate posting key is stored once;
a reversal restores the totals exactly and a second reversal is refused; 2,000 shuffled postings over
1,000 keys leave exactly 1,000 rows and the exact total; a closed period rolls forward with the late flag
and the original date; the suspend policy parks the posting with no ledger row; a reopen lets the posting
land in its own month; a close that commits first moves the following posting out of the closed month;
VAT stays out of every measure; the golden figures (900,000 / 540,000 / 450,000 / 300,000, open commitment
360,000, accrued-not-paid 240,000) hold; an unallocated entry is posted and listed; the snapshot carries
the real totals and stays frozen across a re-close; a writer outside a transaction writes nothing;
a foreign amount needs a rate and is converted once (100 USD × 3.75 = 375); 100 concurrent postings with
30 % duplicate keys store exactly 70 rows.

## 3. Decisions

- **D-202-1** `amount_base` rounds **away from zero** at 4 decimals, in one place (`LedgerRules.ToBase`).
- **D-202-2** `cost_category` is stored on the entry (`material, labour, subcontract, equipment, other,
  unclassified`). The plan's summary asks for totals per category and spec 08's cost code is a Core
  reference with no replicated category table yet; Round 3 replaces the column with the replica lookup.
- **D-202-3** The reversal lands in the original entry's period when that period is open; if it is closed,
  the same late-posting policy applies, so nothing enters a signed-off month.
- **D-202-4** Base currency is read from `platform.tenants.base_currency` through
  `ITenantBaseCurrency`; a same-currency amount is rate 1, a foreign amount without a positive rate is
  rejected (`cost.fx_rate_required`).
- **D-202-5** Paging is keyset on `id` (UUIDv7 is time ordered), so the cursor is stable and chronological
  without a composite key.
- **D-202-6** `cost.period.*` were never added to the permission catalogue by CST-205, so the period
  endpoints could not be authorized; they are added here with the ledger permission.

## 4. Gaps

| Id | Gap | Impact | Owner |
|---|---|---|---|
| G-202-1 | No field-level amount visibility on the ledger read (the budget has `cost.budget.view_amounts`); every holder of `cost.ledger.view` sees amounts | Acceptable for the R1 roles granted the permission; a `superintendent` is not granted it | This lane, when the shared visibility mechanism covers read models |
| G-202-2 | `cost_category` is supplied by the producer instead of resolved from Core's cost code | A wrong category splits a summary row; totals per measure are unaffected | CST-203 (first producer) with the Core replica |
| G-202-3 | `posting_suspense` has no replay endpoint: a parked posting is re-posted by the producer after a reopen | Nothing is lost, but the operator cannot drain the table from the API | Round 3 with the first real producer |
| G-202-4 | The `IX` for summary p95 at 200,000 rows (C02) and the 10,000-key replay storm were executed at 1,000 keys / 2,000 postings | Performance at volume is not measured | CST-203 or a perf ticket |
| G-202-5 | `cost.period.*` permissions were missing from the catalogue before this branch | Period endpoints could not be called at all | Fixed here; call out in the CST-205 follow-up |

## 5. Harness repairs made on the way (needed to run the suite)

`COR-107` made a project's client a real party, and a merge left a duplicated tenant insert in the HTTP
suite. Both broke the shared Cost fixtures on `main`; they are fixed in this branch:
`CostPostgresFixture` and the two test helpers now seed the client party, and the duplicated
`db.Tenants.Add` (with a corrupted Arabic name) is removed. Without these, no Cost integration test can
start.

## 6. Still failing in the shared suite (not this ticket)

`BudgetEndToEndHttpTests`, `BudgetEventOutboxTests` and `ApprovalOutcomeTests` fail on this base for two
reasons that are not CST-202's: the fresh test database has no `platform.tenants.entitlements_version`
even though migration `20261204120000` defines it (schema drift to investigate), and
`ApprovalOutcomeConsumer` throws `cost.invalid_state_transition` on the second delivery of an approval
outcome — which is exactly what PR #60's duplicate-transition fix addresses. Both are reported, not
worked around.
