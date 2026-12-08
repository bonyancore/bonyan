using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.RequestsForQuotation;

public sealed class Quote : ITenantScopedEntity
{
    private Quote() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid RfqId { get; private set; }
    public Guid SupplierId { get; private set; }
    public string QuoteNumber { get; private set; } = string.Empty;
    public string? SupplierQuoteReference { get; private set; }
    public int RevisionNo { get; private set; }
    public Guid? SupersedesId { get; private set; }
    public bool IsCurrent { get; private set; }
    public QuoteStatus Status { get; private set; }
    public QuoteChannel Channel { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal FxRate { get; private set; }
    public DateOnly ReceivedOn { get; private set; }
    public DateOnly? ValidUntil { get; private set; }
    public int CreditDays { get; private set; }
    public decimal AdvancePct { get; private set; }
    public decimal TransportAmount { get; private set; }
    public decimal OtherChargesAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal MinimumOrderAmount { get; private set; }
    public bool VatIncluded { get; private set; }
    public bool IsLate { get; private set; }
    public string? Detail { get; private set; }
    public Guid? FileId { get; private set; }
    public string? RejectionReason { get; private set; }
    public List<QuoteLine> Lines { get; private set; } = [];

    public static Quote Capture(
        Guid id,
        TenantId tenantId,
        string quoteNumber,
        Guid rfqId,
        Guid supplierId,
        string? supplierQuoteReference,
        QuoteChannel channel,
        string currency,
        decimal fxRate,
        DateOnly receivedOn,
        DateOnly? validUntil,
        int creditDays,
        decimal advancePct,
        decimal transportAmount,
        decimal otherChargesAmount,
        decimal discountAmount,
        decimal minimumOrderAmount,
        bool vatIncluded,
        string? detail,
        Guid? fileId,
        IEnumerable<QuoteLineInput> lines,
        int revisionNo = 1,
        Guid? supersedesId = null)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || supplierId == Guid.Empty)
            throw new DomainRuleViolation("procurement.quote_identity_invalid", "Quote identity, tenant and supplier are required.");
        if (rfqId == Guid.Empty)
            throw new DomainRuleViolation("procurement.quote_identity_invalid", "An RFQ identity cannot be empty.");
        if (string.IsNullOrWhiteSpace(quoteNumber) || currency is not { Length: 3 } ||
            !currency.All(char.IsAsciiLetter) || !Enum.IsDefined(channel))
            throw new DomainRuleViolation("procurement.quote_values_invalid", "Quote number and currency are required.");
        if (fxRate <= 0 || creditDays < 0 || advancePct is < 0 or > 100 ||
            transportAmount < 0 || otherChargesAmount < 0 || discountAmount < 0 || minimumOrderAmount < 0)
            throw new DomainRuleViolation("procurement.quote_values_invalid", "Quote financial values are outside their valid range.");
        if (validUntil.HasValue && validUntil.Value < receivedOn)
            throw new DomainRuleViolation("procurement.quote_validity_invalid", "A quote cannot expire before it is received.");
        if (revisionNo < 1 || (revisionNo == 1 && supersedesId.HasValue) || (revisionNo > 1 && !supersedesId.HasValue))
            throw new DomainRuleViolation("procurement.quote_revision_invalid", "Quote revision metadata is inconsistent.");

        var quote = new Quote
        {
            Id = id,
            TenantId = tenantId,
            RfqId = rfqId,
            SupplierId = supplierId,
            QuoteNumber = quoteNumber.Trim(),
            SupplierQuoteReference = NormalizeOptional(supplierQuoteReference),
            RevisionNo = revisionNo,
            SupersedesId = supersedesId,
            IsCurrent = true,
            Status = QuoteStatus.Received,
            Channel = channel,
            Currency = currency.Trim().ToUpperInvariant(),
            FxRate = fxRate,
            ReceivedOn = receivedOn,
            ValidUntil = validUntil,
            CreditDays = creditDays,
            AdvancePct = advancePct,
            TransportAmount = transportAmount,
            OtherChargesAmount = otherChargesAmount,
            DiscountAmount = discountAmount,
            MinimumOrderAmount = minimumOrderAmount,
            VatIncluded = vatIncluded,
            Detail = NormalizeOptional(detail),
            FileId = fileId
        };

        foreach (var line in lines)
            quote.AddLine(line);

        if (quote.Lines.Count == 0)
            throw new DomainRuleViolation("procurement.quote_lines_required", "A quote must contain at least one line.");
        var lineAmount = quote.Lines.Sum(line => line.Quantity * line.UnitPrice * (1m - line.DiscountPct / 100m));
        if (quote.DiscountAmount > lineAmount + quote.TransportAmount + quote.OtherChargesAmount)
            throw new DomainRuleViolation("procurement.quote_values_invalid", "A quote discount cannot exceed the quoted line and charge amount.");

        return quote;
    }

    public void AddLine(QuoteLineInput input)
    {
        if (!IsCurrent || Status != QuoteStatus.Received)
            throw new DomainRuleViolation("procurement.quote_not_editable", "Only a current received quote can be edited.");
        if (input.RfqLineId == Guid.Empty || input.Quantity <= 0 || input.UnitPrice < 0 ||
            input.DiscountPct is < 0 or > 100 || input.VatRatePct is < 0 or > 100 || input.LeadTimeDays < 0 ||
            !Enum.IsDefined(input.SpecMatch))
            throw new DomainRuleViolation("procurement.quote_line_invalid", "Quote line values are outside their valid range.");
        if (Lines.Any(line => line.RfqLineId == input.RfqLineId))
            throw new DomainRuleViolation("procurement.quote_line_duplicate", "A quote can contain each RFQ line only once.");

        Lines.Add(new QuoteLine(Guid.CreateVersion7(), Id, TenantId, RfqId, input));
    }

    internal void MarkLate() => IsLate = true;

    internal void MarkSuperseded(Guid newQuoteId)
    {
        if (!IsCurrent || newQuoteId == Guid.Empty)
            throw new DomainRuleViolation("procurement.quote_revision_invalid", "Only the current quote can be superseded.");
        IsCurrent = false;
        Status = QuoteStatus.Superseded;
    }

    internal void MarkRejected(string reason)
    {
        if (Status is QuoteStatus.Selected or QuoteStatus.Superseded)
            throw new DomainRuleViolation("procurement.quote_not_editable", "A selected or superseded quote cannot be rejected.");
        Status = QuoteStatus.Rejected;
        RejectionReason = NormalizeOptional(reason);
    }

    internal void MarkSelected()
    {
        if (!IsCurrent || Status is QuoteStatus.Rejected or QuoteStatus.Superseded)
            throw new DomainRuleViolation("procurement.quote_excluded", "Only a current eligible quote can be selected.");
        Status = QuoteStatus.Selected;
    }

    private static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record QuoteLineInput(
    Guid RfqLineId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal VatRatePct,
    QuoteSpecMatch SpecMatch,
    int LeadTimeDays);

public sealed class QuoteLine : ITenantScopedEntity
{
    private QuoteLine() { }

    internal QuoteLine(Guid id, Guid quoteId, TenantId tenantId, Guid rfqId, QuoteLineInput input)
    {
        Id = id;
        QuoteId = quoteId;
        TenantId = tenantId;
        RfqId = rfqId;
        RfqLineId = input.RfqLineId;
        Quantity = input.Quantity;
        UnitPrice = input.UnitPrice;
        DiscountPct = input.DiscountPct;
        VatRatePct = input.VatRatePct;
        SpecMatch = input.SpecMatch;
        LeadTimeDays = input.LeadTimeDays;
    }

    public Guid Id { get; private set; }
    public Guid QuoteId { get; private set; }
    public Guid RfqId { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid RfqLineId { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPct { get; private set; }
    public decimal VatRatePct { get; private set; }
    public QuoteSpecMatch SpecMatch { get; private set; }
    public int LeadTimeDays { get; private set; }
}
