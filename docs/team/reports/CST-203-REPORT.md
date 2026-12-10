# CST-203 — Procurement Cost Consumers

**Branch:** `feat/cst-203-ledger-consumers-r2` (PR #96) · **Base:** `main` @ `6518384` · **Status:** `DONE_WITH_GAPS`
**Scope owner:** D2 (Cost). Procurement producers are owned by D4.

> **Criteria source:** the CST-203 ticket page was not found in the shared Notion workspace
> (`NOTION_SEARCH_NOTION_PAGE "CST-203"` returns nothing). The Cost Control spec (`08`) is readable but
> its **Status is Proposal**, not Approved. The rules implemented below therefore follow the Proposal as
> approved direction by the D2 owner, not a signed-off acceptance criteria list. Two behavior decisions
> were confirmed with the owner on 2026-12-09: service invoices post `invoice` + `accrual`, and a
> reversal that arrives before its original throws for retry.

## 1. Implemented in Cost (`Cost.Infrastructure/Outbox`, `Ledger`, `Cost.Api`)

| Consumer / read path | Event | Ledger effect |
|---|---|---|
| `PurchaseOrderIssuedCostConsumer` | `procurement.purchase_order.issued.v1` | `committed` / `commitment` per line, document FX rate |
| `PurchaseOrderChangedCostConsumer` | `...purchase_order.changed.v1` | `committed` / `commitment_change` delta per line; throws to retry if the PO is not posted yet |
| `PurchaseOrderCancelledCostConsumer` | `...purchase_order.cancelled.v1` | `committed` / `commitment_release` negative release from `ReleasedBaseAmount` |
| `GoodsReceiptPostedCostConsumer` | `...goods_receipt.posted.v1` | `accrual` + `commitment_consumed`, same `group_id` per line |
| `GoodsReceiptReversedCostConsumer` | `...goods_receipt.reversed.v1` | `ReverseAsync` on each original entry; throws when no original exists yet |
| `SupplierInvoiceMatchedCostConsumer` | `...supplier_invoice.matched.v1` | `invoice` + `accrual_trueup`; for a `no_receipt` line `invoice` + `accrual` in one group |
| `PaymentExecutedCostConsumer` | `...payment.executed.v1` | `paid` / `payment` on `PaidExVatAmount`; `Reversal == true` reverses the originals |
| `ILedgerReader.UnallocatedAsync` + `GET /api/v1/cost/ledger/unallocated` | — | BR-CST-14: entries with no work package or no cost code, grouped per measure/category |

`CostLedgerConsumerBase<TEvent>` runs every consumer inside the outbox ADO.NET transaction, sets
`app.tenant_id` for forced RLS, enlists `CostDbContext`, and calls `ILedgerWriter`. The writer adds
`ON CONFLICT (tenant_id, posting_key) DO NOTHING`; the unique index `ux_cost_entries_tenant_posting_key`
and `ux_cost_entries_reverses_entry` are the database guards.

## 2. Tests executed (real PostgreSQL)

Command (in `.tmp/wt203r2`):
`INTEGRATION_TESTS_ENABLED=true dotnet test backend/tests/Modules/Cost/Cost.Integration.Tests/Cost.Integration.Tests.csproj --filter "FullyQualifiedName~ProcurementCostConsumersPostgresTests"`

Result: **7 passed, 0 failed, 0 skipped**.

1. Full lifecycle: PO 900,000 (duplicate delivery ignored) → GRN 540,000 → invoice 450,000 → payment 300,000; committed 360,000, accrued 540,000, invoiced 450,000, paid 300,000, accrued-not-paid 240,000.
2. PO change +50,000, invoice true-up +1,200, GRN reversal, payment reversal, PO cancel release.
3. Out-of-order PO change throws for retry; tenant B sees no tenant A entries under forced RLS.
4. Service invoice (`no_receipt`): invoiced 45,000 and accrued 45,000, both listed as unallocated.
5. Reversal before original (GRN and payment): throws `InvalidOperationException`, no rows written.
6. Redelivered GRN reversal: totals unchanged, no second reversal.
7. Foreign-currency PO (USD, rate 3.75): `amount_base = round(amount × rate, 4)` = 3,750.0002.

**Not verified:** the full pipeline `Procurement → outbox → dispatcher → consumer → cost_entries`.
The tests call the registered `IEventHandler<T>` directly with a real event envelope and a real
PostgreSQL transaction. A dispatcher test needs a PO producer and a payment producer, which do not exist.

## 3. Business rules coverage

| Rule | Status | Evidence |
|---|---|---|
| BR-CST-11 | Partial | PO issued/changed/cancelled, GRN posted/reversed, invoice matched, service invoice, payment. Subcontract, valuation and backcharge have no event contract → blocked |
| BR-CST-12 | Implemented | Posting key per source/line/version/kind, unique index, `ON CONFLICT DO NOTHING`; duplicate-delivery test |
| BR-CST-13 | Implemented | Opposite-sign entry, `reverses_entry_id`, one reversal per entry, retry when the original is missing; redelivery test |
| BR-CST-14 | Partial | Null references posted and the unallocated report exists; the `unallocated_cost` alert needs the alerts engine (CST-E5), which is not in this ticket |
| BR-CST-15 | Not implemented | no reclassification service yet; separate CST slice |
| BR-CST-16 | Partial | document rate and 4-dp rounding for PO/GRN/PO-change/payment; invoice uses the PO's stored rate; no tenant rate table, no `fx_date` |
| BR-CST-17 | Not implemented | producers send no category, so `cost_category` stays null |
| BR-CST-18 | Implemented by code | consumers post ex-VAT event amounts and `VatAmountBase = 0`; no VAT figure exists in the events to test |

## 4. Remaining blockers (not Cost-owned)

1. **Purchase order producer (D4, PRC-408):** the `PurchaseOrder` aggregate exists, but no
   `PurchaseOrderService`, no endpoints and nothing publishes the PO events to `platform.outbox`.
2. **Payment producer (D4, PRC-411):** contracts and outbox registration exist; `PaymentBatch` and the
   payment service do not. No `procurement.payment.executed.v1` is ever published.
3. **Missing attribution on receipt and invoice lines (D4 contract):** `GoodsReceiptPostedLineV1` and
   `SupplierInvoiceMatchedLineV1` carry no work package and no cost code, so accrual and invoiced cost
   stay unallocated until a contract change is approved. Cost does not guess the values.
4. **Invoice contract gaps:** no per-line ex-VAT invoice amount, no invoice date, no FX rate. Cost uses
   `AccruedAmountMatched + AmountVariance` and the event time and the PO rate.
5. **Alert engine:** the `unallocated_cost` alert needs the CST-E5 alerts/rules slice and its event contract.

Out of scope and not touched: PR #99 (Platform gateway), #100 (PRC-408), #102 (PRC-411), #103
(Procurement outbox atomicity), branch `feat/plt-procurement-document-gateway`.

## 5. Git

Branch `feat/cst-203-ledger-consumers-r2` based on `main` `6518384`; only Cost module, Cost tests and
Cost docs changed. `main` was not modified, no PR was merged, no history rewritten.
