# CST-203 — Procurement Cost Consumers

**Branch:** `feat/cst-203-ledger-consumers-r2` (PR #96) · **Status:** `DONE_WITH_GAPS` (all 7 Cost consumers implemented and proven on PostgreSQL 18.7; upstream PO service/endpoints and PaymentBatch producer remain owned by Procurement `@D4`).

## 1. What was built in Cost (`Cost.Infrastructure/Outbox`)

| Consumer | Event | Ledger effect |
|---|---|---|
| `PurchaseOrderIssuedCostConsumer` | `procurement.purchase_order.issued.v1` | `committed` / `Commitment` per line |
| `PurchaseOrderChangedCostConsumer` | `procurement.purchase_order.changed.v1` | `committed` / `CommitmentChange` delta per line (throws to retry if PO not yet issued) |
| `PurchaseOrderCancelledCostConsumer` | `procurement.purchase_order.cancelled.v1` | `committed` / `CommitmentRelease` negative release |
| `GoodsReceiptPostedCostConsumer` | `procurement.goods_receipt.posted.v1` | `accrued` / `Accrual` (+amount) + `committed` / `CommitmentConsumed` (-amount) sharing `GroupId` |
| `GoodsReceiptReversedCostConsumer` | `procurement.goods_receipt.reversed.v1` | `ILedgerWriter.ReverseAsync` on original GRN entries |
| `SupplierInvoiceMatchedCostConsumer` | `procurement.supplier_invoice.matched.v1` | `invoiced` / `Invoice` + `accrued` / `AccrualTrueUp` for variance |
| `PaymentExecutedCostConsumer` | `procurement.payment.executed.v1` | `paid` / `Payment` (`PaidExVatAmount`) or `ReverseAsync` when `Reversal == true` |

Shared transaction + `app.tenant_id` RLS + `CostDbContext` enlistment lives in `CostLedgerConsumerBase<TEvent>` extending `IdempotentConsumer<TEvent>`.

## 2. PostgreSQL 18.7 Integration Test Evidence

- `dotnet test .tmp/wt203r2/backend/tests/Modules/Cost/Cost.Integration.Tests/Cost.Integration.Tests.csproj --filter "FullyQualifiedName~ProcurementCostConsumersPostgresTests"` (`INTEGRATION_TESTS_ENABLED=true`):
  - **3 passed, 0 failed, 0 skipped**:
    1. `FullProcurementLifecycle_ProducesExactGoldenMeasureTotals_AndIsIdempotent`: PO 900,000 (duplicate delivery ignored) -> GRN 540,000 -> Invoice 450,000 -> Payment 300,000 => `committed=360,000`, `accrued=540,000`, `invoiced=450,000`, `paid=300,000`, `committed+accrued=900,000`, `AccruedNotPaid=240,000`.
    2. `InvoiceTrueUp_PoChangeAndCancel_AndReversals_UpdateMeasuresAccurately`: PO change +50,000, invoice true-up +1,200, GRN reversal, payment reversal, PO cancel.
    3. `OutOfOrderPoChange_ThrowsForRetry_AndTenantIsolationHidesOtherTenantEntries`: out-of-order `PurchaseOrderChangedV1` throws `InvalidOperationException` for outbox retry; tenant B sees 0 entries under forced RLS.

## 3. Remaining Upstream Gaps (Outside Cost Ownership)

1. **Platform PO/Payment gateway (`feat/platform-po-approval-gateway`)**: PR opened to generalize `IProcurementPlatformGateway` and seed `PAY` number series (`16/16` `Platform.Integration.Tests` passed on PostgreSQL 18.7).
2. **Procurement PO producer (`PRC-408`, `@D4`)**: `PurchaseOrder` aggregate exists on `main`, but `PurchaseOrderService`, `PurchaseOrderEndpoints`, and `ApprovalOutcomeConsumer` PO/Payment branches are still needed in Procurement.
3. **Procurement Payment producer (`PRC-411`, `@D4`)**: `PaymentScheduledV1` / `PaymentExecutedV1` contracts exist from `#90`, but `PaymentBatch`, `PaymentAllocator`, `PaymentService`, and `PaymentEndpoints` are not yet implemented in Procurement.
