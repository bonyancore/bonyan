# CSH-201 — Workflow Additions & Missing Integrations

**Ticket:** CSH-201 (Cash Receivables & Payables)  
**Status:** DONE (with gaps)  
**Last Updated:** 2026-12-21  

---

## 1. Missing Event Consumer

### **PaymentCertificateIssuedConsumer** (CON-105)

**Purpose:** Auto-create `Receivable` when Contracts module issues a payment certificate.

**Event Contract:**
```csharp
// contracts.payment_certificate.issued.v1
{
  "certificateId": "uuid",
  "projectId": "uuid",
  "certifiedAmount": "decimal",
  "currency": "string",
  "expectedPaymentDate": "date",
  "retentionPercent": "decimal"
}
```

**Implementation:**
```csharp
// Cash.Infrastructure/Integration/Inbound/PaymentCertificateIssuedConsumer.cs
public sealed class PaymentCertificateIssuedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<PaymentCertificateIssuedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<PaymentCertificateIssuedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;

        await using var scope = scopeFactory.CreateAsyncScope();
        using var scopedTenant = scope.ServiceProvider
            .GetRequiredService<ITenantSetter>()
            .BeginScope(new TenantId(envelope.TenantId));

        var repository = scope.ServiceProvider.GetRequiredService<IReceivableRepository>();

        // Skip if receivable already exists
        var existing = await repository.FindBySourceAsync(
            envelope.TenantId, 
            evt.CertificateId, 
            "payment_certificate", 
            cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            return;

        // Calculate probability based on project payment history
        // Default: high confidence (90%) for certified amounts
        var probabilityPct = 90;

        var receivable = Receivable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "payment_certificate",
            sourceId: evt.CertificateId,
            sourceVersion: 1,
            expectedDate: DateOnly.FromDateTime(evt.ExpectedPaymentDate),
            amountBase: evt.CertifiedAmount * (1 - evt.RetentionPercent / 100),
            currency: evt.Currency,
            probabilityPct: probabilityPct,
            createdBy: Guid.Empty,
            clock: clock,
            notes: $"Payment Cert {evt.CertificateNumber}");

        await repository.AddAsync(receivable, cancellationToken).ConfigureAwait(false);
    }
}
```

**Registration:**
```csharp
// Cash.Infrastructure/CashInfrastructureRegistration.cs
services.AddTransient<PaymentCertificateIssuedConsumer>();
```

**Testing:**
```csharp
// Cash.Integration.Tests/PaymentCertificateConsumerTests.cs
[Collection("CashPostgres")]
public class PaymentCertificateConsumerTests
{
    [Fact]
    public async Task PaymentCertificateIssued_CreatesReceivable()
    {
        // Arrange: event with certificate
        // Act: consume event
        // Assert: receivable exists with correct amount
    }

    [Fact]
    public async Task PaymentCertificateIssued_Idempotent()
    {
        // Arrange: consume same event twice
        // Assert: only one receivable created
    }

    [Fact]
    public async Task RetentionAmount_DeductedFromReceivable()
    {
        // Arrange: certificate with 10% retention
        // Assert: receivable = certified × 0.9
    }
}
```

---

## 2. Missing Workflow: Retention Release

**Purpose:** Create receivable for retention release after project completion.

**Event:**
```csharp
// contracts.retention.released.v1
{
  "retentionReleaseId": "uuid",
  "projectId": "uuid",
  "releasedAmount": "decimal",
  "currency": "string",
  "expectedPaymentDate": "date"
}
```

**Consumer:**
```csharp
// Cash.Infrastructure/Integration/Inbound/RetentionReleasedConsumer.cs
public sealed class RetentionReleasedConsumer : IdempotentConsumer<RetentionReleasedV1>
{
    protected override async Task HandleInTransactionAsync(...)
    {
        // Create receivable with source_type = "retention_release"
        // Probability: 95% (retention is contractually due)
    }
}
```

---

## 3. Missing Workflow: Subcontract Payables

**Purpose:** Create payables for subcontractor invoices.

**Event:**
```csharp
// subcontracts.invoice.approved.v1
{
  "invoiceId": "uuid",
  "subcontractId": "uuid",
  "projectId": "uuid",
  "invoiceAmount": "decimal",
  "currency": "string",
  "dueDate": "date"
}
```

**Consumer:**
```csharp
// Cash.Infrastructure/Integration/Inbound/SubcontractInvoiceApprovedConsumer.cs
public sealed class SubcontractInvoiceApprovedConsumer : IdempotentConsumer<SubcontractInvoiceApprovedV1>
{
    protected override async Task HandleInTransactionAsync(...)
    {
        // Create payable with source_type = "subcontract_invoice"
        // Priority: auto-calculated from dueDate
    }
}
```

---

## 4. Missing Workflow: Payroll Payables

**Purpose:** Create payables for monthly payroll.

**Event:**
```csharp
// hr.payroll.approved.v1
{
  "payrollId": "uuid",
  "projectId": "uuid",
  "totalAmount": "decimal",
  "currency": "string",
  "paymentDate": "date"
}
```

**Consumer:**
```csharp
// Cash.Infrastructure/Integration/Inbound/PayrollApprovedConsumer.cs
public sealed class PayrollApprovedConsumer : IdempotentConsumer<PayrollApprovedV1>
{
    protected override async Task HandleInTransactionAsync(...)
    {
        // Create payable with source_type = "payroll"
        // Priority: 1 (urgent - employee payments)
    }
}
```

---

## 5. Acceptance Criteria

### For Each Consumer:

- [ ] Event contract exists in source module
- [ ] Consumer extends `IdempotentConsumer<TEvent>`
- [ ] `FindBySourceAsync` check prevents duplicates
- [ ] DB unique constraint `uq_{table}_tenant_source` enforced
- [ ] Integration tests pass with live PostgreSQL
- [ ] Consumer registered in `CashInfrastructureRegistration`
- [ ] Event type registered in `CashOutboxEventTypeRegistration`

---

## 6. Dependencies

| Consumer | Depends On | Status |
|---|---|---|
| PaymentCertificateIssuedConsumer | CON-105 event contract | ⏳ Contracts module pending |
| RetentionReleasedConsumer | CON-108 event contract | ⏳ Contracts module pending |
| SubcontractInvoiceApprovedConsumer | SCT-205 event contract | ⏳ Subcontracts module pending |
| PayrollApprovedConsumer | HR-301 event contract | ⏳ HR module pending |

---

## 7. Implementation Order

1. **Priority 1:** `PaymentCertificateIssuedConsumer` (CON-105)  
   → Required for receivables from main revenue source

2. **Priority 2:** `SubcontractInvoiceApprovedConsumer` (SCT-205)  
   → Required for major outflow category

3. **Priority 3:** `RetentionReleasedConsumer` (CON-108)  
   → Less frequent, but high value

4. **Priority 4:** `PayrollApprovedConsumer` (HR-301)  
   → Predictable, can be entered manually until automated

---

**Next Action:** Coordinate with Contracts/Subcontracts/HR modules to confirm event contracts.
