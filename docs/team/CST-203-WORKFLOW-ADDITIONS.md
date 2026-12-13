# CST-203 — Workflow Additions & Missing Event Contracts

**Ticket:** CST-203 (Cost Ledger Consumers)  
**Status:** BLOCKED (No Procurement event contracts)  
**Branch:** `feat/cst-203-ledger-consumers-r2`  
**Last Updated:** 2026-12-21  

---

## 1. Current Status (from D2-PROGRESS.md)

```markdown
CST-203 Cost consumers | BLOCKED | feat/cst-203-ledger-consumers-r2 (report only) | 0 new

No procurement `purchase_order.issued` / `goods_receipt.posted` / 
`invoice.matched` / `payment.executed` contract or producer on main.
```

**Problem:** Cost Ledger consumers cannot be implemented because Procurement module has not published the required event contracts.

---

## 2. Required Event Contracts (from Procurement Module)

### **2.1 PurchaseOrderIssuedEvent**

**Event Type:** `procurement.purchase_order.issued.v1`

**Purpose:** Create cost ledger entry when PO is issued (commitment).

**Contract:**
```csharp
// Procurement.Contracts/Events/PurchaseOrderIssuedEvent.cs
public sealed record PurchaseOrderIssuedV1
{
    public required Guid PurchaseOrderId { get; init; }
    public required Guid ProjectId { get; init; }
    public required string PoNumber { get; init; }
    public required DateTime IssuedDate { get; init; }
    public required decimal TotalAmount { get; init; }
    public required string Currency { get; init; }
    public required Guid SupplierId { get; init; }
    public required string SupplierName { get; init; }
    public required List<PurchaseOrderLineItemV1> LineItems { get; init; }
}

public sealed record PurchaseOrderLineItemV1
{
    public required Guid LineItemId { get; init; }
    public required Guid? CostCodeId { get; init; } // NULL for indirect costs
    public required string Description { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal UnitPrice { get; init; }
    public required decimal LineTotal { get; init; }
}
```

**Consumer Implementation:**
```csharp
// Cost.Infrastructure/Integration/Inbound/PurchaseOrderIssuedConsumer.cs
public sealed class PurchaseOrderIssuedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<PurchaseOrderIssuedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cost";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<PurchaseOrderIssuedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;

        await using var scope = scopeFactory.CreateAsyncScope();
        var costLedgerService = scope.ServiceProvider.GetRequiredService<ICostLedgerService>();

        // Create commitment entries for each line item
        foreach (var line in evt.LineItems.Where(l => l.CostCodeId.HasValue))
        {
            await costLedgerService.PostEntryAsync(new PostCostEntryRequest
            {
                TenantId = envelope.TenantId,
                ProjectId = evt.ProjectId,
                CostCodeId = line.CostCodeId!.Value,
                TransactionType = CostTransactionType.Commitment,
                SourceType = "purchase_order",
                SourceId = evt.PurchaseOrderId,
                SourceLineId = line.LineItemId,
                TransactionDate = DateOnly.FromDateTime(evt.IssuedDate),
                Amount = line.LineTotal,
                Currency = evt.Currency,
                Description = $"PO {evt.PoNumber} - {line.Description}",
                PostedBy = Guid.Empty
            }, cancellationToken);
        }
    }
}
```

---

### **2.2 GoodsReceiptPostedEvent**

**Event Type:** `procurement.goods_receipt.posted.v1`

**Purpose:** Convert commitment → actual cost when goods received.

**Contract:**
```csharp
// Procurement.Contracts/Events/GoodsReceiptPostedEvent.cs
public sealed record GoodsReceiptPostedV1
{
    public required Guid GoodsReceiptId { get; init; }
    public required Guid PurchaseOrderId { get; init; }
    public required Guid ProjectId { get; init; }
    public required string GrNumber { get; init; }
    public required DateTime ReceivedDate { get; init; }
    public required List<GoodsReceiptLineItemV1> LineItems { get; init; }
}

public sealed record GoodsReceiptLineItemV1
{
    public required Guid LineItemId { get; init; }
    public required Guid PoLineItemId { get; init; }
    public required Guid? CostCodeId { get; init; }
    public required decimal QuantityReceived { get; init; }
    public required decimal UnitPrice { get; init; }
    public required decimal LineTotal { get; init; }
}
```

**Consumer Implementation:**
```csharp
// Cost.Infrastructure/Integration/Inbound/GoodsReceiptPostedConsumer.cs
public sealed class GoodsReceiptPostedConsumer : IdempotentConsumer<GoodsReceiptPostedV1>
{
    protected override async Task HandleInTransactionAsync(...)
    {
        var evt = envelope.Payload;

        // For each received line:
        // 1. Reverse the PO commitment
        // 2. Post actual cost

        foreach (var line in evt.LineItems.Where(l => l.CostCodeId.HasValue))
        {
            // Reverse commitment
            await costLedgerService.PostEntryAsync(new PostCostEntryRequest
            {
                TransactionType = CostTransactionType.CommitmentReversal,
                SourceType = "goods_receipt",
                SourceId = evt.GoodsReceiptId,
                SourceLineId = line.LineItemId,
                Amount = -line.LineTotal, // Negative to reverse
                ...
            });

            // Post actual cost
            await costLedgerService.PostEntryAsync(new PostCostEntryRequest
            {
                TransactionType = CostTransactionType.Actual,
                SourceType = "goods_receipt",
                Amount = line.LineTotal,
                ...
            });
        }
    }
}
```

---

### **2.3 SupplierInvoiceMatchedEvent**

**Event Type:** `procurement.supplier_invoice.matched.v1`

**Purpose:** Record accrued cost (liability created but not yet paid).

**Contract:**
```csharp
// Procurement.Contracts/Events/SupplierInvoiceMatchedEvent.cs
public sealed record SupplierInvoiceMatchedV1
{
    public required Guid SupplierInvoiceId { get; init; }
    public required Guid PurchaseOrderId { get; init; }
    public required Guid GoodsReceiptId { get; init; }
    public required Guid ProjectId { get; init; }
    public required string InvoiceNumber { get; init; }
    public required DateTime InvoiceDate { get; init; }
    public required decimal TotalAmount { get; init; }
    public required string Currency { get; init; }
    public required List<InvoiceLineItemV1> LineItems { get; init; }
}
```

**Consumer Implementation:**
```csharp
// Cost.Infrastructure/Integration/Inbound/SupplierInvoiceMatchedConsumer.cs
public sealed class SupplierInvoiceMatchedConsumer : IdempotentConsumer<SupplierInvoiceMatchedV1>
{
    protected override async Task HandleInTransactionAsync(...)
    {
        // Post accrued cost (invoice received but not paid yet)
        foreach (var line in evt.LineItems.Where(l => l.CostCodeId.HasValue))
        {
            await costLedgerService.PostEntryAsync(new PostCostEntryRequest
            {
                TransactionType = CostTransactionType.Accrued,
                SourceType = "supplier_invoice",
                SourceId = evt.SupplierInvoiceId,
                Amount = line.LineTotal,
                ...
            });
        }
    }
}
```

---

### **2.4 PaymentExecutedEvent**

**Event Type:** `procurement.payment.executed.v1`

**Purpose:** Record cash outflow (payment made).

**Contract:**
```csharp
// Procurement.Contracts/Events/PaymentExecutedEvent.cs
public sealed record PaymentExecutedV1
{
    public required Guid PaymentId { get; init; }
    public required Guid SupplierInvoiceId { get; init; }
    public required Guid ProjectId { get; init; }
    public required string PaymentReference { get; init; }
    public required DateTime PaymentDate { get; init; }
    public required decimal PaidAmount { get; init; }
    public required string Currency { get; init; }
}
```

**Consumer Implementation:**
```csharp
// Cost.Infrastructure/Integration/Inbound/PaymentExecutedConsumer.cs
public sealed class PaymentExecutedConsumer : IdempotentConsumer<PaymentExecutedV1>
{
    protected override async Task HandleInTransactionAsync(...)
    {
        // Reverse accrued cost and post cash paid
        // 1. Reverse accrual
        await costLedgerService.PostEntryAsync(new PostCostEntryRequest
        {
            TransactionType = CostTransactionType.AccruedReversal,
            Amount = -evt.PaidAmount,
            ...
        });

        // 2. Post cash paid
        await costLedgerService.PostEntryAsync(new PostCostEntryRequest
        {
            TransactionType = CostTransactionType.Paid,
            Amount = evt.PaidAmount,
            ...
        });
    }
}
```

---

## 3. Cost Transaction Type Enum

```csharp
// Cost.Contracts/CostTransactionType.cs
public enum CostTransactionType
{
    /// <summary>PO issued - future obligation</summary>
    Commitment = 1,

    /// <summary>PO cancelled or GR posted - reverse commitment</summary>
    CommitmentReversal = 2,

    /// <summary>Goods/services received - actual cost incurred</summary>
    Actual = 3,

    /// <summary>Invoice matched - liability created</summary>
    Accrued = 4,

    /// <summary>Invoice paid - reverse accrual</summary>
    AccruedReversal = 5,

    /// <summary>Payment made - cash outflow</summary>
    Paid = 6
}
```

---

## 4. Cost Ledger Entry Schema

```sql
CREATE TABLE cost.ledger_entries (
    id uuid PRIMARY KEY,
    tenant_id uuid NOT NULL,
    project_id uuid NOT NULL,
    cost_code_id uuid NOT NULL,
    
    -- Transaction classification
    transaction_type text NOT NULL 
        CHECK (transaction_type IN ('commitment', 'commitment_reversal', 
                                     'actual', 'accrued', 'accrued_reversal', 'paid')),
    
    -- Source tracing
    source_type text NOT NULL, -- 'purchase_order', 'goods_receipt', 'supplier_invoice', 'payment'
    source_id uuid NOT NULL,
    source_line_id uuid, -- For line-item level tracing
    
    -- Transaction details
    transaction_date date NOT NULL,
    amount numeric(18,4) NOT NULL, -- Can be negative for reversals
    currency text NOT NULL CHECK (LENGTH(currency) = 3),
    description text,
    posted_by uuid NOT NULL,
    posted_at timestamptz NOT NULL DEFAULT now(),
    
    -- Audit
    created_by uuid NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    row_version int NOT NULL DEFAULT 1,
    
    -- Idempotency: prevent duplicate postings from same source
    CONSTRAINT uq_ledger_entries_source 
        UNIQUE (tenant_id, source_type, source_id, source_line_id, transaction_type)
);

CREATE INDEX ix_ledger_entries_project_code_date 
    ON cost.ledger_entries (tenant_id, project_id, cost_code_id, transaction_date);

CREATE INDEX ix_ledger_entries_source 
    ON cost.ledger_entries (tenant_id, source_type, source_id);
```

---

## 5. Acceptance Criteria

### For Each Event Contract:
- [ ] Event contract published in `Procurement.Contracts`
- [ ] JSON schema file exists in `Events/Schemas/`
- [ ] Event registered in `ProcurementOutboxEventTypeRegistration`
- [ ] Producer implementation in Procurement module
- [ ] Integration tests prove event is published to outbox

### For Each Consumer:
- [ ] Consumer extends `IdempotentConsumer<TEvent>`
- [ ] `uq_ledger_entries_source` prevents duplicates
- [ ] Integration tests with live PostgreSQL
- [ ] Consumer registered in `CostInfrastructureRegistration`
- [ ] Transaction type correctly mapped

### Cost Ledger Accuracy:
- [ ] Commitment = sum of issued POs
- [ ] Actual = sum of received goods
- [ ] Accrued = sum of matched invoices
- [ ] Paid = sum of executed payments
- [ ] Commitments reversed when GR posted
- [ ] Accruals reversed when payment executed

---

## 6. Dependencies Matrix

| Consumer | Procurement Event | Procurement Ticket | Status |
|---|---|---|---|
| PurchaseOrderIssuedConsumer | `purchase_order.issued.v1` | PRC-301 | ⏳ Blocked on D4 |
| GoodsReceiptPostedConsumer | `goods_receipt.posted.v1` | PRC-305 | ⏳ Blocked on D4 |
| SupplierInvoiceMatchedConsumer | `supplier_invoice.matched.v1` | PRC-410 | ✅ Available |
| PaymentExecutedConsumer | `payment.executed.v1` | PRC-510 | ⏳ Blocked on D4 |

**Note:** `supplier_invoice.matched.v1` exists, so we can implement `SupplierInvoiceMatchedConsumer` immediately.

---

## 7. Implementation Priority

### **Phase 1 (Immediate):**
1. ✅ **SupplierInvoiceMatchedConsumer** - event exists, can implement now

### **Phase 2 (Coordinate with D4):**
2. **PurchaseOrderIssuedConsumer** - Required for commitment tracking
3. **GoodsReceiptPostedConsumer** - Required for actual cost tracking

### **Phase 3 (Optional for MVP):**
4. **PaymentExecutedConsumer** - Nice-to-have for cash-basis reporting

---

## 8. Coordination Required

**Action Items for D4 (Procurement Team):**
1. Publish `purchase_order.issued.v1` contract in `Procurement.Contracts`
2. Publish `goods_receipt.posted.v1` contract
3. Publish `payment.executed.v1` contract (optional for MVP)
4. Add JSON schemas for each event
5. Register events in `ProcurementOutboxEventTypeRegistration`
6. Implement producers in Procurement workflow

**Action Items for D2 (Cost Team):**
1. ✅ Implement `SupplierInvoiceMatchedConsumer` (ready now)
2. Prepare skeleton consumers for PO/GR/Payment (wait for contracts)
3. Add integration tests for each consumer
4. Document cost transaction flow in Cost module

---

## 9. Alternative Workaround (Manual Entry)

Until Procurement events are available, Cost Ledger entries can be:
- Manually entered via Cost API
- Imported from CSV/Excel
- Generated by scheduled job reading Procurement tables directly (not recommended - breaks module boundaries)

**Recommendation:** Wait for proper event contracts from D4 rather than implementing workarounds.

---

**Next Action:** Coordinate with D4 to prioritize Procurement event contract publication.
