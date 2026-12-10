# Cost module — adding a producer to the ledger (Round 3 note)

The cost ledger is append-only and has **one** write path: `ILedgerWriter` in `Cost.Contracts`. Nothing
else may insert into `cost.cost_entries` (the database rejects UPDATE, DELETE and TRUNCATE even for the
owner; only INSERT is granted to `app`).

## What a producer (CST-203: procurement cost consumers) must do

1. Handle the source event inside its **own transaction** (the outbox consumer's
   `IConsumerTransactionContext`) and call `ILedgerWriter.PostAsync`. Outside a transaction the writer
   throws `cost.ledger_outside_transaction` and writes nothing.
2. Map the event to one draft per cost line:
   - `Measure` + `Kind` must agree: `commitment`/`commitment_change`/`commitment_release`/
     `commitment_consumed` → `committed`; `accrual`/`accrual_trueup`/`manual_accrual`/
     `accrual_auto_reversal`/`backcharge` → `accrued`; `invoice` → `invoiced`; `payment` → `paid`.
   - Signs: `commitment`, `accrual`, `manual_accrual`, `invoice`, `payment` are positive only;
     `commitment_release`, `commitment_consumed`, `accrual_auto_reversal`, `backcharge` negative only;
     `commitment_change`, `accrual_trueup`, `reversal`, `reclass` take either sign.
   - VAT goes in `VatAmountBase`, never added to a measure.
3. Build a **deterministic posting key**:
   `{source_type}:{source_id}:{measure}:{line-or-version discriminator}` in lower case, e.g.
   `purchase_order:8f0b…:committed:line1` or `goods_receipt:8f0b…:accrued:v2`. The key is the
   idempotency identity: replaying the event writes nothing new and returns `Inserted = 0`.
4. Do not try to control the period. The writer resolves the month from `PostingDate` through
   `ICostPeriodGuard`, takes `FOR SHARE` on the period row, and applies the tenant's late-posting policy:
   `roll_forward` posts into the earliest open month with `is_late_posting` set and the original date
   kept; `suspend` parks the draft in `cost.posting_suspense` and returns its id.
5. Correct mistakes with `ReverseAsync(entryId, reason, postingKey)` — never by editing a row. One reversal
   per entry; a second attempt fails with `cost.entry_already_reversed`.

## Reading

`GET /api/v1/cost/ledger` (filters, cursor paging ≤ 200) and
`GET /api/v1/cost/ledger/summary?projectId=&periodId=` return the four measures **side by side**. There is
no total cost figure anywhere, by design (BR-X-02): a committed amount and a paid amount are different
facts, not parts of a sum. Closing a period freezes the per-measure totals into
`cost.period_snapshots.totals`.

## Earned value (CST-204)

`GET /api/v1/cost/earned-value?projectId=&statusDate=&workPackageId=` reads three real sources and
calculates in one place:

| Input | Source |
|---|---|
| BAC | the project's current approved budget (`cost.budgets` + lines) |
| Actual % | the latest verified progress per work package on or before the status date (`cost.wp_progress_points`, filled only by `planning.progress.verified.v1`) |
| AC | the `accrued` measure of `cost.cost_entries` up to the status date |

EV = BAC × actual %, CV = EV − AC, CPI = EV / AC (null when AC = 0). PV, SV and SPI need the Planning
schedule baseline curve, which is **not published yet**; they come back `null` and `missingInputs`
names `schedule_baseline`. Do not substitute a frozen schedule or a fixture for it.

`POST /api/v1/cost/earned-value/snapshots` stores the calculation for BR-CST-36: budget id and
version, baseline id and version (null today), progress identity, both percentages, accrued cost,
every result and `formulaVersion = ev-1.0`. The table is append-only and one row per project, work
package, status date and formula version is enforced by a unique index.

`GET /api/v1/cost/earned-value/s-curve?projectId=&from=&to=` returns one point per month end (plus the
end date, at most 60). Amounts are omitted unless the caller holds `cost.budget.view_amounts`;
every route requires `cost.budget.view`.
