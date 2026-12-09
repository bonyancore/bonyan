# CST-203 — producer review request and missing work

Date: 2026-12-09 · Base: `origin/main` @ `dcc720e` · Related: PR #90 (branch `PRC-409-410-411`, head `379455e`)

## 1. Verified state of each event family

| Event | Contract | Producer | Where |
|---|---|---|---|
| `procurement.purchase_order.issued/changed/cancelled` | yes, 3 schemas, registered in the outbox registry | **no** | `main` has the aggregate (`PurchaseOrder.Create/SubmitForApproval/ApplyApprovalOutcome/Issue/CreateAmendment/Cancel/DrainIntegrationEvents`) but no service, no endpoint and nothing that publishes `PurchaseOrderIssuedV1` |
| `procurement.goods_receipt.posted` | yes | yes, `GoodsReceiptService` | PR #90 only |
| `procurement.supplier_invoice.matched` | yes | yes, `SupplierInvoiceService` | PR #90 only |
| `procurement.payment.executed` | yes, registered | **no**, and no `Payments` aggregate exists | PR #90 has contract and schema only |

So the Cost consumers can only be tested end to end after #90 is merged (receipts, invoices) and after a PO producer and a payment producer exist.

## 2. Purchase order producer (PRC-408): exact missing work

`PurchaseOrder` is complete. The missing layer is application and API:

1. `IPurchaseOrderService` + `PurchaseOrderService`: create manual draft, replace draft version, submit for approval, apply approval outcome, issue, create amendment, replace amendment, cancel, get.
2. Publish `DrainIntegrationEvents()` through the Procurement outbox inside the same transaction, as `SiteRequestConfirmedConsumer` does today.
3. `PurchaseOrderEndpoints`: `POST /api/v1/procurement/purchase-orders`, `PUT /{id}/draft`, `POST /{id}/submit`, `POST /{id}/issue`, `POST /{id}/amendments`, `PUT /{id}/amendments/current`, `POST /{id}/cancel`, `GET /{id}`.
4. `PurchaseOrderPermissions` and error codes.
5. Extend `ApprovalOutcomeConsumer` to handle `procurement.purchase_order` records (today it returns early unless the record type is `procurement.purchase_request`).

## 3. Blocking interface in Platform

The producer cannot be finished without a Platform change. Evidence:

- `Platform.Contracts/IProcurementPlatformGateway.cs` hardcodes `const string RecordType = "procurement.purchase_request"`.
- `ProcurementPlatformGateway.AllocatePurchaseRequestNumberAsync` allocates from the `PR` series only.

A purchase order needs its own record type (`procurement.purchase_order`) and its own number series (`PO`). Both live in `Platform.Infrastructure/Approvals` and `Platform.Core/Application/NumberSeries`.

I did not change Platform, because that module has its own owner and the change adds a number series to every tenant.

**Request to the Platform owner:** confirm these two values, then the gateway change is about 40 lines plus one seed row:

| Setting | Proposed value |
|---|---|
| Approval record type | `procurement.purchase_order` |
| Number series prefix | `PO` |
| Approval amount | `version.BaseTotalAmount` (base currency, without VAT) |

## 4. Payment producer (PRC-411)

There is no payment aggregate at all. A real payment needs a batch, a payment row, allocation rows with `PaidExVatAmount` and `SettledFraction`, and a bank reference. Those are product decisions that are not in the repository, and the Notion rules for payments could not be read. I did not design it from assumptions.

## 5. What is ready to build now

| Work | Depends on | State |
|---|---|---|
| Four Cost consumers (commitment, accrual, true-up, paid) | producers above | designed against `docs/modules/cost.md`; BR-CST-11…18 mapping written |
| Consumer idempotency, replay, dead letter, tenant isolation | existing `IdempotentConsumer` and ledger unique index | patterns already used in CST-202 |
| End-to-end PostgreSQL tests | #90 merged + PO producer + payment producer | not started, because a synthetic event is not allowed |

CST-203 stays BLOCKED until the Platform owner answers section 3, #90 merges, and a payment rule is agreed.
