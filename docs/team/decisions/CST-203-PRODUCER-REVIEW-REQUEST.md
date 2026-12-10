# CST-203 — producer review request and missing work

Date: 2026-12-09 · Base: `origin/main` @ `dcc720e` · Related: PR #90 (branch `PRC-409-410-411`, head `379455e`)

> **Correction 2026-12-10:** PR #90 is merged. `GoodsReceiptService` and `SupplierInvoiceService` are on
> `main` @ `6518384` and publish `goods_receipt.posted`, `goods_receipt.reversed` and
> `supplier_invoice.matched` through the Procurement outbox. Sections 1, 2 and 6 below are kept as the
> 2026-12-09 record; the still-open items are the PO producer, the payment producer, and the missing
> work-package / cost-code fields on receipt and invoice lines.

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

The producer cannot be finished without a Platform change. Evidence on `main` @ `dcc720e`:

- `Platform.Contracts/IProcurementPlatformGateway.cs` hardcodes `const string RecordType = "procurement.purchase_request"`.
- `ProcurementPlatformGateway.AllocatePurchaseRequestNumberAsync` allocates from the `PR` series only.

Two of the three settings are already fixed outside the gateway, so they are no longer open questions:

| Setting | Value | Where it is already fixed |
|---|---|---|
| Approval record type | `procurement.purchase_order` | Notion 06 §2 lists it with `procurement.purchase_order_amendment`, `procurement.supplier_invoice` and `procurement.payment_batch`; `platform.project_members.limits` already uses this key in Platform code and tests |
| Number series | `PO`, prefix `PO`, padding 4, scope `tenant` | `PostgresNumberSeriesStore.EnsureDefaultsAsync` already seeds this row |
| Approval amount | `version.BaseTotalAmount` (base currency, without VAT) | Notion 06 §2 (limits by amount, no hard-coded value) |

So the remaining change is code, not a product decision: add a purchase-order method to the gateway (or generalize the two methods to take a record type and a series code) and let `ApprovalOutcomeConsumer` accept `procurement.purchase_order`.

**Request to the Platform owner (`@D1`, `@D2`):** approve that code change. It touches `Platform.Contracts`, `Platform.Infrastructure/Approvals` and the consumer in `Procurement.Infrastructure/Outbox`. No new number series and no migration are needed.

## 4. Payment producer (PRC-411)

**Owner:** Procurement, module code `@D4` (`.github/CODEOWNERS: /backend/src/Modules/Procurement/ @D4`).

**Existing requirements (Notion 06, read on 2026-12-09):**

| Item | Requirement |
|---|---|
| Scope | R1 includes "payment batches and execution records (no bank integration; bank file export for manual upload)" |
| Aggregates | `PaymentBatch` (batch with payments and allocations; approval; execution recording) and `PaymentAllocator` (allocates payments to invoices, updates outstanding amounts and PO payment status) |
| Statuses | `payment_batch.status`: `draft`, `pending_approval`, `approved`, `released`, `partly_executed`, `executed`, `cancelled`. `payment.status`: `scheduled`, `released`, `executed`, `failed`, `cancelled`, `reversed` |
| Methods | `bank_transfer`, `cheque`, `cash`, `other` |
| Approval | Record type `procurement.payment_batch` through `platform.approval`, limits by amount |
| Who acts | `finance_controller` builds and approves batches and records execution; `owner_executive` approves large payments |
| Downstream | `cost` receives the paid amount excluding VAT; `cash` receives payables |

**What the code has today:** nothing. `main` has no payment file, no `PaymentBatch` and no `procurement.payment.*` contract; PR #90 adds the contract and the schema only. So the gap is the whole Procurement payment slice, and its owner is `@D4`, not this ticket.

**What I need:** the Procurement owner to own PRC-411 and say which part is in scope for this release (batch only, or batch plus execution recording and bank-file export). I did not create a payment aggregate from the event contract alone, because a payment needs the batch, allocation and approval rules above.

## 5. What is ready to build now

| Work | Depends on | State |
|---|---|---|
| Four Cost consumers (commitment, accrual, true-up, paid) | producers above | designed against `docs/modules/cost.md`; BR-CST-11…18 mapping written |
| Consumer idempotency, replay, dead letter, tenant isolation | existing `IdempotentConsumer` and ledger unique index | patterns already used in CST-202 |
| End-to-end PostgreSQL tests | #90 merged + PO producer + payment producer | not started, because a synthetic event is not allowed |

## 6. Decision tracking

| Item | Owner | Status | Next executable task |
|---|---|---|---|
| Gateway + consumer accept `procurement.purchase_order` | Platform `@D1`, `@D2` | OPEN — code approval needed; the three values are already fixed (section 3) | After approval: gateway method, `ApprovalOutcomeConsumer` branch, then the PO service/endpoints on a Procurement branch |
| Receipt and invoice producers | Procurement `@D4`, PR #90 | OPEN — PR #90 not merged | After merge: Cost consumer plus producer-to-outbox-to-ledger tests |
| Payment slice (PRC-411) | Procurement `@D4` | OPEN — scope and ownership of PRC-411 | After scope: batch aggregate, execution recording, `procurement.payment.executed.v1`, then the Cost paid consumer |

CST-203 stays BLOCKED until the Platform owner approves the gateway change, #90 merges, and the Procurement owner accepts the payment slice.
