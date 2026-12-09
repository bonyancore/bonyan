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
