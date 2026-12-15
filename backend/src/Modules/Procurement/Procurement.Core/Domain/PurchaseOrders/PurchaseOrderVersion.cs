using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.PurchaseOrders;

public sealed class PurchaseOrderVersion : ITenantScopedEntity
{
    private PurchaseOrderVersion() { }

    public Guid Id { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public TenantId TenantId { get; set; }
    public int VersionNo { get; private set; }
    public PurchaseOrderVersionStatus Status { get; private set; }
    public DateOnly OrderDate { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string? PaymentTermsCode { get; private set; }
    public int CreditDays { get; private set; }
    public decimal FxRate { get; private set; }
    public decimal HeaderDiscountAmount { get; private set; }
    public decimal TransportAmount { get; private set; }
    public decimal OtherChargesAmount { get; private set; }
    public decimal TransportVatRatePct { get; private set; }
    public decimal SubtotalAmount { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal BaseTotalAmount { get; private set; }
    public ProcurementBudgetDecision BudgetDecision { get; private set; }
    public string? BudgetReason { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? ChangeReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public List<PurchaseOrderLine> Lines { get; private set; } = [];

    internal static PurchaseOrderVersion Create(
        Guid id,
        Guid purchaseOrderId,
        TenantId tenantId,
        int versionNo,
        PurchaseOrderVersionInput input,
        DateTimeOffset now,
        string? changeReason = null)
    {
        var version = new PurchaseOrderVersion
        {
            Id = id,
            PurchaseOrderId = purchaseOrderId,
            TenantId = tenantId,
            VersionNo = versionNo,
            Status = PurchaseOrderVersionStatus.Draft,
            ChangeReason = changeReason,
            CreatedAt = now
        };
        version.Replace(input);
        return version;
    }

    internal PurchaseOrderVersion CloneAsDraft(Guid id, int versionNo, string changeReason, DateTimeOffset now)
    {
        var version = new PurchaseOrderVersion
        {
            Id = id,
            PurchaseOrderId = PurchaseOrderId,
            TenantId = TenantId,
            VersionNo = versionNo,
            Status = PurchaseOrderVersionStatus.Draft,
            OrderDate = OrderDate,
            Currency = Currency,
            PaymentTermsCode = PaymentTermsCode,
            CreditDays = CreditDays,
            FxRate = FxRate,
            HeaderDiscountAmount = HeaderDiscountAmount,
            TransportAmount = TransportAmount,
            OtherChargesAmount = OtherChargesAmount,
            TransportVatRatePct = TransportVatRatePct,
            ChangeReason = changeReason,
            CreatedAt = now
        };
        version.Lines = Lines.Select(line => line.Clone(Guid.CreateVersion7(), version.Id)).ToList();
        version.RecalculateTotals();
        return version;
    }

    internal void Replace(PurchaseOrderVersionInput input)
    {
        if (Status != PurchaseOrderVersionStatus.Draft)
            throw new DomainRuleViolation("procurement.po_version_frozen", "Only a draft PO version can be changed.");
        if (input is null || input.Lines is null || input.Lines.Count == 0)
            throw new DomainRuleViolation("procurement.po_lines_required", "A PO must have at least one line.");
        if (string.IsNullOrWhiteSpace(input.Currency) || input.FxRate <= 0 || input.HeaderDiscountAmount < 0 ||
            input.TransportAmount < 0 || input.OtherChargesAmount < 0 ||
            input.TransportVatRatePct is < 0 or > 100 || input.CreditDays < 0)
            throw new DomainRuleViolation("procurement.po_values_invalid", "PO currency, exchange rate, discount or transport values are invalid.");
        if (input.Lines.Any(line => line is null || line.Schedule is null))
            throw new DomainRuleViolation("procurement.po_line_invalid", "PO lines and delivery schedules are required.");

        var createdLines = input.Lines.Select((line, index) =>
        {
            var created = PurchaseOrderLine.Create(Guid.CreateVersion7(), Id, TenantId, line);
            created.SetLineNo(index + 1);
            return created;
        }).ToList();
        ValidateSchedule(input.OrderDate, createdLines);
        var subtotal = createdLines.Sum(line => line.LineAmount);
        if (input.HeaderDiscountAmount > subtotal)
            throw new DomainRuleViolation("procurement.po_discount_invalid", "Header discount cannot exceed the PO subtotal.");

        OrderDate = input.OrderDate;
        Currency = input.Currency.Trim().ToUpperInvariant();
        PaymentTermsCode = string.IsNullOrWhiteSpace(input.PaymentTermsCode) ? null : input.PaymentTermsCode.Trim();
        CreditDays = input.CreditDays;
        FxRate = input.FxRate;
        HeaderDiscountAmount = input.HeaderDiscountAmount;
        TransportAmount = input.TransportAmount;
        OtherChargesAmount = input.OtherChargesAmount;
        TransportVatRatePct = input.TransportVatRatePct;
        Lines = createdLines;
        RecalculateTotals();
    }

    public void ValidateSchedule()
    {
        ValidateSchedule(OrderDate, Lines);
    }

    internal decimal GetLandedUnitPrice(PurchaseOrderLine line)
    {
        var allocation = SubtotalAmount > 0m
            ? line.LineAmount / SubtotalAmount
            : 1m / Lines.Count;
        var amount = line.LineAmount - HeaderDiscountAmount * allocation +
            (TransportAmount + OtherChargesAmount) * allocation;
        return Round(amount / line.Quantity);
    }

    internal decimal GetBaseLandedAmount(PurchaseOrderLine line) =>
        Round(GetLandedUnitPrice(line) * line.Quantity * FxRate);

    private static void ValidateSchedule(DateOnly orderDate, IReadOnlyCollection<PurchaseOrderLine> lines)
    {
        foreach (var line in lines)
        {
            if (line.Schedule.Count == 0 || line.Schedule.Any(slot => slot.PlannedDate < orderDate || slot.PlannedQuantity <= 0) ||
                line.Schedule.Sum(slot => slot.PlannedQuantity) != line.Quantity)
                throw new DomainRuleViolation("procurement.po_schedule_mismatch", "Every delivery schedule must have positive quantities that add up to the PO line quantity.");
        }
    }

    internal void MarkPendingApproval(ProcurementBudgetDecision budgetDecision, string? reason)
    {
        if (Status != PurchaseOrderVersionStatus.Draft)
            throw new DomainRuleViolation("procurement.po_version_frozen", "Only a draft version can be submitted.");
        BudgetDecision = budgetDecision;
        BudgetReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Status = PurchaseOrderVersionStatus.PendingApproval;
    }

    internal void MarkRejected(string reason)
    {
        if (Status != PurchaseOrderVersionStatus.PendingApproval)
            throw new DomainRuleViolation("procurement.approval_instance_invalid", "The PO version is not awaiting approval.");
        BudgetReason = reason.Trim();
        Status = PurchaseOrderVersionStatus.Draft;
    }

    internal void MarkApproved(Guid actorId, DateTimeOffset now)
    {
        if (Status != PurchaseOrderVersionStatus.PendingApproval)
            throw new DomainRuleViolation("procurement.approval_instance_invalid", "The PO version is not awaiting approval.");
        Status = PurchaseOrderVersionStatus.Approved;
        ApprovedBy = actorId;
        ApprovedAt = now;
    }

    internal void MarkAmendmentApproved(Guid actorId, DateTimeOffset now)
    {
        ApprovedBy = actorId;
        ApprovedAt = now;
        Status = PurchaseOrderVersionStatus.Issued;
    }

    internal void MarkIssued()
    {
        if (Status != PurchaseOrderVersionStatus.Approved)
            throw new DomainRuleViolation("procurement.po_not_approved", "Only an approved version can be issued.");
        Status = PurchaseOrderVersionStatus.Issued;
    }

    internal void MarkSuperseded() => Status = PurchaseOrderVersionStatus.Superseded;

    internal void MarkCancelled() => Status = PurchaseOrderVersionStatus.Cancelled;

    private void RecalculateTotals()
    {
        SubtotalAmount = Round(Lines.Sum(line => line.LineAmount));
        if (HeaderDiscountAmount > SubtotalAmount)
            throw new DomainRuleViolation("procurement.po_discount_invalid", "Header discount cannot exceed the PO subtotal.");
        var discountFactor = SubtotalAmount == 0 ? 1m : 1m - HeaderDiscountAmount / SubtotalAmount;
        VatAmount = Round(Lines.Sum(line => line.LineVatAmount) * discountFactor + TransportAmount * TransportVatRatePct / 100m);
        TotalAmount = Round(SubtotalAmount - HeaderDiscountAmount + TransportAmount + OtherChargesAmount + VatAmount);
        BaseTotalAmount = Round((SubtotalAmount - HeaderDiscountAmount + TransportAmount + OtherChargesAmount) * FxRate);
    }

    private static decimal Round(decimal amount) => Math.Round(amount, 4, MidpointRounding.AwayFromZero);
}

public sealed class PurchaseOrderLine : ITenantScopedEntity
{
    private PurchaseOrderLine() { }

    public Guid Id { get; private set; }
    public Guid PurchaseOrderVersionId { get; private set; }
    public int LineNo { get; private set; }
    public Guid? PurchaseRequestLineId { get; private set; }
    public Guid? QuoteLineId { get; private set; }
    public Guid? MaterialId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public TenantId TenantId { get; set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPct { get; private set; }
    public decimal VatRatePct { get; private set; }
    public decimal LineAmount { get; private set; }
    public decimal LineVatAmount { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid CostCodeId { get; private set; }
    public DateOnly NeededByDate { get; private set; }
    public int LeadTimeDays { get; private set; }
    public bool ReceiptRequired { get; private set; }
    public List<PurchaseOrderDeliverySlot> Schedule { get; private set; } = [];

    internal static PurchaseOrderLine Create(Guid id, Guid versionId, TenantId tenantId, PurchaseOrderLineInput input)
    {
        if (input.Quantity <= 0 || input.UnitPrice < 0 || input.DiscountPct is < 0 or > 100 ||
            input.VatRatePct is < 0 or > 100 || input.LeadTimeDays < 0 || input.WorkPackageId == Guid.Empty || input.CostCodeId == Guid.Empty ||
            string.IsNullOrWhiteSpace(input.Description) || string.IsNullOrWhiteSpace(input.UnitCode) ||
            input.NeededByDate == default)
            throw new DomainRuleViolation("procurement.po_line_invalid", "PO line values are outside their valid range.");

        var lineAmount = Round(input.Quantity * input.UnitPrice * (1m - input.DiscountPct / 100m));
        var line = new PurchaseOrderLine
        {
            Id = id,
            PurchaseOrderVersionId = versionId,
            TenantId = tenantId,
            LineNo = 0,
            PurchaseRequestLineId = input.PurchaseRequestLineId,
            QuoteLineId = input.QuoteLineId,
            MaterialId = input.MaterialId,
            Description = input.Description.Trim(),
            Quantity = input.Quantity,
            UnitCode = input.UnitCode.Trim().ToUpperInvariant(),
            UnitPrice = input.UnitPrice,
            DiscountPct = input.DiscountPct,
            VatRatePct = input.VatRatePct,
            LineAmount = lineAmount,
            LineVatAmount = Round(lineAmount * input.VatRatePct / 100m),
            WorkPackageId = input.WorkPackageId,
            CostCodeId = input.CostCodeId,
            NeededByDate = input.NeededByDate,
            LeadTimeDays = input.LeadTimeDays,
            ReceiptRequired = input.ReceiptRequired,
            Schedule = input.Schedule.Select(slot => new PurchaseOrderDeliverySlot(
                Guid.CreateVersion7(), id, tenantId, slot.PlannedDate, slot.PlannedQuantity)).ToList()
        };
        if (line.PurchaseRequestLineId == Guid.Empty || line.QuoteLineId == Guid.Empty || line.MaterialId == Guid.Empty)
            throw new DomainRuleViolation("procurement.po_line_reference_invalid", "Line reference identifiers cannot be empty.");
        return line;
    }

    internal PurchaseOrderLine Clone(Guid id, Guid versionId)
    {
        var clone = new PurchaseOrderLine
        {
            Id = id,
            PurchaseOrderVersionId = versionId,
            TenantId = TenantId,
            LineNo = LineNo,
            PurchaseRequestLineId = PurchaseRequestLineId,
            QuoteLineId = QuoteLineId,
            MaterialId = MaterialId,
            Description = Description,
            Quantity = Quantity,
            UnitCode = UnitCode,
            UnitPrice = UnitPrice,
            DiscountPct = DiscountPct,
            VatRatePct = VatRatePct,
            LineAmount = LineAmount,
            LineVatAmount = LineVatAmount,
            WorkPackageId = WorkPackageId,
            CostCodeId = CostCodeId,
            NeededByDate = NeededByDate,
            LeadTimeDays = LeadTimeDays,
            ReceiptRequired = ReceiptRequired,
            Schedule = Schedule.Select(slot => slot.Clone(Guid.CreateVersion7(), id)).ToList()
        };
        return clone;
    }

    internal void SetLineNo(int lineNo) => LineNo = lineNo;

    private static decimal Round(decimal amount) => Math.Round(amount, 4, MidpointRounding.AwayFromZero);
}

public sealed class PurchaseOrderDeliverySlot : ITenantScopedEntity
{
    private PurchaseOrderDeliverySlot() { }

    internal PurchaseOrderDeliverySlot(Guid id, Guid lineId, TenantId tenantId, DateOnly plannedDate, decimal plannedQuantity)
    {
        Id = id;
        PurchaseOrderLineId = lineId;
        TenantId = tenantId;
        PlannedDate = plannedDate;
        PlannedQuantity = plannedQuantity;
    }

    public Guid Id { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public TenantId TenantId { get; set; }
    public DateOnly PlannedDate { get; private set; }
    public decimal PlannedQuantity { get; private set; }

    internal PurchaseOrderDeliverySlot Clone(Guid id, Guid lineId) =>
        new(id, lineId, TenantId, PlannedDate, PlannedQuantity);
}
