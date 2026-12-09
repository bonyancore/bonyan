# CST-203 — Procurement events to the cost ledger · Status: BLOCKED

Branch: `feat/cst-203-ledger-consumers-r2` · Base: `origin/main` @ `dcc720e21838831db913b686014b251d82a2e1ab`
(fetched 2026-12-09) · Depends on: Procurement producers that do not exist on `main`.

## 0. Re-check 2026-12-09 (second pass, latest main `dcc720e`)

Contracts now exist for the purchase-order family, but no producer does:

| Event | Contract on main | Producer on main | Producer in open PR #90 |
|---|---|---|---|
| `purchase_order.issued/changed/cancelled` | yes (`Procurement.Contracts/Events/PurchaseOrderEvents.cs`, 3 schemas, registered in `ProcurementOutboxEventTypeRegistration`) | **no** — no PO service or endpoint exists (`Procurement.Api` has purchase requests and suppliers only; no class publishes `PurchaseOrderIssuedV1`) | no |
| `goods_receipt.posted` | no | no | yes (`GoodsReceiptService`) |
| `supplier_invoice.matched` | no | no | yes (`SupplierInvoiceService`, `ThreeWayMatcher`) |
| `payment.executed` | no | no | schema + contract + registration only, **no payment service** |

So the four families still have no producer on `main`. Publication requires the owning tickets:
PRC-408 (purchase order issue workflow) plus PRC-409/410 (PR #90, unmerged) and PRC-411 (payment),
none of which may be modified from this branch.

## 1. What is needed and what exists

BR-CST-11 needs four event families, each published by a real Procurement workflow through its
transactional outbox. On `dcc720e` only one Procurement event exists at all.

| Event family | Contract on `main` | Outbox producer on `main` | Result |
|---|---|---|---|
| `purchase_order.issued` / changed / cancelled | **yes** (`PurchaseOrderEvents.cs` + 3 schemas + registration) | **absent** — the `PurchaseOrder` aggregate exists, but no service or endpoint publishes the event | blocked on PRC-408 |
| `goods_receipt.posted` | absent | absent | blocked on PR #90 (PRC-409) |
| `invoice.matched` | absent | absent | blocked on PR #90 (PRC-410) |
| `payment.executed` | absent | absent | blocked on PRC-411 (no payment aggregate) |

Evidence: `git ls-tree -r origin/main | grep -i payment` returns nothing, and the only PO-related
files are `Procurement.Contracts/Events/PurchaseOrderEvents.cs`, `Procurement.Core/Domain/PurchaseOrders/*`,
their EF configurations and the `20261208193357_AddRfqAndPurchaseOrders` migration. A purchase-request
approval is not a purchase-order commitment, and it carries no line, version, receipt, invoice,
payment, VAT or FX data, so it cannot stand in for the four missing producers.

Re-checked on 2026-12-09 against `origin/main` `dcc720e` (the same SHA the branch is based on):
still no procurement order, receipt, invoice or payment schema file and no producer.

PR #90 was open at planning time and described procurement event contracts, but contracts alone are
not a producer; nothing on `main` writes those rows to `platform.outbox`.

## 2. Why nothing was implemented

Building a consumer for an event that no producer publishes would mean inventing the event contract
and testing a hand-written envelope as if it were producer proof. The task instructions forbid exactly
that, so the ledger consumer work stops here and the missing producers are reported instead.

The ledger itself is ready and does not need changes: `ILedgerWriter` is the single write path, it
enforces measure/kind agreement, signs, the posting key, period resolution and the late-posting policy,
and it is already covered on real PostgreSQL by CST-202. `docs/modules/cost.md` documents the exact
contract a producer must satisfy (draft mapping, posting-key format, reversal rules), so the CST-203
consumer can be added as soon as the events exist.

## 3. What the upstream teams must deliver

1. `purchase_order.issued.v1` (and changed/cancelled variants or versions) with project, work package,
   cost code, source line ids, currency, FX rate, amount ex VAT, issue date, version, and the reversal
   identity for cancellations.
2. `goods_receipt.posted.v1` with receipt lines, quantities, values, the PO line they consume, and the
   group identity so accrual + commitment consumption post atomically.
3. `invoice.matched.v1` distinguishing matched material invoices from service accruals, with the VAT
   amount separate from the cost amount and the true-up value against the accrual.
4. `payment.executed.v1` with the ex-VAT cash amount, VAT evidence and the source version.
   Each needs a JSON schema in `contracts/events/`, a registered event type, and a producer that writes
   the outbox row inside the same transaction as the state change.

## 4. What was kept from the old branch

`feat/cst-203-cost-ledger-consumers` (PR #94) contained only four test files that are byte-identical to
the ones in PR #93 (`AssemblyInfo.cs`, `CostPostgresFixture.cs`, `BudgetEndToEndHttpTests.cs`,
`BudgetRouteWiringTests.cs`). They contain no CST-203 code, so no independent work is lost by closing
that PR. The commits remain reachable on the old branch until it is deleted, and its tip SHA is recorded
in the replacement PR description.

## 5. CI

This branch changes documentation only. GitHub does not run the workflow on it (the workflow triggers on
`pull_request` to `main` and `push` to `main`), so there is no run to report and no test result to claim
for this commit. The evidence for the Cost suites lives in PR #95.

## 6. Next action

When the four producers land, this branch takes the consumer slice: one `IdempotentConsumer<T>` per
event family translating the payload into `LedgerEntryDraft`s (via `Integration/Acl`), posting through
`ILedgerWriter` inside the consumer transaction, with contract tests against the producer schemas and
the PostgreSQL cases listed in the task (replay, tenant isolation, reclassification, true-up, close
race).
