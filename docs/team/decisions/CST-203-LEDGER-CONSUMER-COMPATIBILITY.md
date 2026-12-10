# CST-203 — producer/consumer compatibility and the budget-check gap

Written on the CST-203 producer branch (`feat/cst-203-outbox-atomicity`, PR #103), based on
`feat/prc-411-payment-batches` (#102) and `feat/prc-408-po-issue` (#100), and on the Cost consumer
code in the draft PR #96 (`696bbcf`, author other than the Procurement owner).

## 1. What the producer does now

`GoodsReceiptService` and `SupplierInvoiceService` write their integration events with
`EfOutboxWriter` over `ProcurementDbContext`, inside the same transaction and the same
`SaveChangesAsync` that stores the document. Before this change they used the DI `IOutbox`, which is
an `EfOutboxWriter` over `PlatformDbContext`: the rows went into a context the service never saved, so
the events were absent, not late.

Events produced per command:

| Command | Event |
|---|---|
| `GoodsReceiptService.PostAsync` | `procurement.goods_receipt.posted.v1` |
| `GoodsReceiptService.ReverseAsync` | `procurement.goods_receipt.reversed.v1` |
| `SupplierInvoiceService.MatchAsync` | `procurement.supplier_invoice.registered.v1`, `...matched.v1` |
| `SupplierInvoiceService.DisputeAsync` | `procurement.supplier_invoice.disputed.v1` |
| `SupplierInvoiceService.PostAsync` | `procurement.supplier_invoice.posted.v1` |
| `PaymentBatchService.CreateAsync` | `procurement.payment.scheduled.v1` |
| `PaymentBatchService.ExecuteAsync` / `ReverseAsync` | `procurement.payment.executed.v1` |

## 2. Verdict against the Cost consumers in PR #96

PR #96 adds seven consumers. Compared field by field with the contracts on this branch:

| Consumer | Reads | Verdict |
|---|---|---|
| `GoodsReceiptPostedCostConsumer` | `GoodsReceiptId`, `PurchaseOrderId`, `ProjectId`, `ReceiptDate`, `Lines[].AcceptedAmount`, `Lines[].PurchaseOrderLineId`, `Lines[].LineNo` | **Compatible.** All fields exist with these meanings. |
| `GoodsReceiptReversedCostConsumer` | `GoodsReceiptId`, `Reason` | **Compatible.** It reverses every ledger row with `SourceType = goods_receipt` and `SourceId = GoodsReceiptId`. |
| `SupplierInvoiceMatchedCostConsumer` | `SupplierInvoiceId`, `PurchaseOrderId`, `ProjectId`, `Currency`, `Lines[].AccruedAmountMatched`, `Lines[].AmountVariance`, `Lines[].PurchaseOrderLineId` | **Compatible.** The invoice measure comes from `matched`, not from `posted`; `supplier_invoice.posted.v1` has no consumer and the `invoiced` measure does not depend on it. |
| `PaymentExecutedCostConsumer` | `PaymentId`, `PaymentNumber`, `Reversal`, `ExecutedDate`, `Currency`, `Allocations[].InvoiceId`, `.ProjectId`, `.WorkPackageId`, `.PaidExVatAmount` | **Compatible.** `PaymentBatch.CreateExecutedEvent` keeps `PaymentId` and `PaymentNumber` unchanged on a reversal, marks `Reversal = true` and negates `Amount` and every allocation amount, so the consumer's reversal branch finds the original `payment` rows by `SourceId` and reverses them once. The normal branch filters `PaidExVatAmount > 0`, so VAT never enters the measure. |
| `PaymentScheduledV1` | — | No consumer. Nothing books a scheduled payment, which matches the approved rule that only execution moves `paid`. |

Two notes for the #96 owner, not changed here:

1. A reversal delivered **before** its original finds no rows and returns silently, so the later
   original stays posted. The other reversal consumers behave the same way. Delivery order is not
   guaranteed across two different messages.
2. The consumers write `WorkPackageId: null` for receipts and invoices and take the work package from
   the payment allocation, so per-work-package cost for receipts and invoices needs a source the
   events do not carry today. `GoodsReceiptPostedLineV1` has `PurchaseOrderLineId` only.

## 3. What CST-203 still needs

- PR #96 must leave Draft and be approved. Until then the ledger has no consumer for any procurement
  event and every CST-203 ledger assertion has to live in that PR's own tests.
- A PostgreSQL end-to-end test that runs one flow through both modules
  (`service → outbox → dispatcher → Cost consumer → cost.cost_entries`) needs both branches in one
  tree. It belongs to whichever of #96 or #103 merges second, and it is not written here to avoid a
  test that would be red on this base.

## 4. Budget check — `ProcurementBudgetDecision.NotChecked`

- **Current behaviour.** `PurchaseOrderService.SubmitAsync` always passes `NotChecked`
  (`PurchaseOrderService.cs` line 223). `ProcurementBudgetDecision` therefore reports `NotChecked` on
  every order, and `PurchaseOrder.Decision` maps `ProcurementBudgetMode.Off` to it as well. No order is
  ever `WithinBudget`, `Warning` or `HardBlock` from a real check.
- **Required inputs.** Project id, the lines' work package and cost code, the base-currency amount,
  the currency and FX rate, and the budget version the check must use.
- **Expected outputs.** One of `WithinBudget`, `Warning`, `HardBlock`, plus the overrun amount and the
  message the approver sees. A `Warning` must be acknowledgeable; a `HardBlock` must refuse submission.
- **Owning team.** Cost owns the budget figures (`Cost.Core.Application.Budgets`), Planning owns the
  approved budget line weights. Procurement only calls the port.
- **Missing contract.** No `IBudgetCheck` (or equivalent) exists in `Cost.Contracts`. Nothing in
  `contracts/events` carries a budget answer for an order either.
- **Decision needed.** Which budget version is current at submission time, whether the check blocks or
  warns per tenant policy, and whether an over-budget order may still be submitted with an
  acknowledgement recorded on the approval.
- **Blocking acceptance criteria.** BR-06 §3 (budget check on the purchase order) and CST-203's
  "no order is submitted without a budget decision".
