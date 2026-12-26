using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.RequestsForQuotation;

public sealed class Rfq : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Rfq() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string RfqNumber { get; private set; } = string.Empty;
    public Guid ProjectId { get; private set; }
    public Guid? SourcePurchaseRequestId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public RfqStatus Status { get; private set; }
    public DateTimeOffset DeadlineAt { get; private set; }
    public DateOnly? NeedByDate { get; private set; }
    public string? Instructions { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public Guid? SentBy { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public DateTimeOffset? AwardedAt { get; private set; }
    public Guid? AwardedBy { get; private set; }
    public string? AwardReason { get; private set; }
    public string? AwardOverrideReason { get; private set; }
    public string? CancelReason { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }
    public QuoteComparisonSnapshot? ComparisonSnapshot { get; private set; }

    public List<RfqLine> Lines { get; private set; } = [];
    public List<RfqInvitation> Invitations { get; private set; } = [];
    public List<Quote> Quotes { get; private set; } = [];

    public static Rfq Create(
        Guid id,
        TenantId tenantId,
        string rfqNumber,
        Guid projectId,
        string title,
        DateTimeOffset deadlineAt,
        DateOnly? needByDate,
        string? instructions,
        Guid actorId,
        DateTimeOffset now,
        IEnumerable<RfqLineInput> lines,
        Guid? sourcePurchaseRequestId = null)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || projectId == Guid.Empty || actorId == Guid.Empty)
            throw new DomainRuleViolation("procurement.rfq_identity_invalid", "RFQ identity, tenant, project and actor are required.");
        if (string.IsNullOrWhiteSpace(rfqNumber))
            throw new DomainRuleViolation("procurement.rfq_number_required", "An RFQ number is required.");
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainRuleViolation("procurement.rfq_title_required", "An RFQ title is required.");
        if (deadlineAt < now.AddHours(1))
            throw new DomainRuleViolation("procurement.deadline_in_past", "The RFQ deadline must be at least one hour in the future.");
        if (needByDate < DateOnly.FromDateTime(now.UtcDateTime))
            throw new DomainRuleViolation("procurement.rfq_need_by_date_invalid", "The required delivery date cannot be in the past.");

        var rfq = new Rfq
        {
            Id = id,
            TenantId = tenantId,
            RfqNumber = rfqNumber.Trim(),
            ProjectId = projectId,
            SourcePurchaseRequestId = sourcePurchaseRequestId,
            Title = title.Trim(),
            Status = RfqStatus.Draft,
            DeadlineAt = deadlineAt,
            NeedByDate = needByDate,
            Instructions = NormalizeOptional(instructions),
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId
        };

        foreach (var line in lines)
            rfq.AddLine(line);

        return rfq;
    }

    public void AddLine(RfqLineInput input)
    {
        EnsureDraft();
        if (input.PurchaseRequestLineId == Guid.Empty || input.WorkPackageId == Guid.Empty || input.CostCodeId == Guid.Empty)
            throw new DomainRuleViolation("procurement.rfq_line_reference_invalid", "Request line, work package and cost code are required.");
        if (input.Quantity <= 0 || string.IsNullOrWhiteSpace(input.UnitCode) || string.IsNullOrWhiteSpace(input.Description))
            throw new DomainRuleViolation("procurement.rfq_line_invalid", "RFQ lines require a description, positive quantity and unit.");
        if (Lines.Any(line => line.PurchaseRequestLineId == input.PurchaseRequestLineId))
            throw new DomainRuleViolation("procurement.rfq_duplicate_request_line", "A purchase request line may appear only once in an RFQ.");

        Lines.Add(new RfqLine(Guid.CreateVersion7(), Id, TenantId, input));
    }

    public void AddInvitation(Guid supplierId, string channel)
    {
        EnsureDraft();
        if (supplierId == Guid.Empty)
            throw new DomainRuleViolation("procurement.supplier_not_found", "A supplier is required.");
        if (Invitations.Any(invitation => invitation.SupplierId == supplierId))
            throw new DomainRuleViolation("procurement.rfq_supplier_already_invited", "The supplier is already invited to this RFQ.");
        if (string.IsNullOrWhiteSpace(channel))
            throw new DomainRuleViolation("procurement.rfq_invitation_channel_invalid", "An invitation channel is required.");

        Invitations.Add(new RfqInvitation(Guid.CreateVersion7(), Id, TenantId, supplierId, channel.Trim().ToLowerInvariant()));
    }

    public void RecordSupplierViewed(Guid supplierId, DateTimeOffset now)
    {
        EnsureStatus(RfqStatus.Sent);
        GetInvitation(supplierId).MarkViewed(now);
    }

    public void Send(Guid actorId, DateTimeOffset now)
    {
        EnsureDraft();
        if (actorId == Guid.Empty)
            throw new DomainRuleViolation("procurement.rfq_identity_invalid", "An actor is required to send an RFQ.");
        if (Lines.Count == 0 || Invitations.Count == 0)
            throw new DomainRuleViolation("procurement.rfq_invalid", "An RFQ needs at least one line and one supplier invitation.");
        if (DeadlineAt < now.AddHours(1))
            throw new DomainRuleViolation("procurement.deadline_in_past", "The RFQ deadline must be at least one hour in the future.");
        if (NeedByDate < DateOnly.FromDateTime(now.UtcDateTime))
            throw new DomainRuleViolation("procurement.rfq_need_by_date_invalid", "The required delivery date cannot be in the past.");

        Status = RfqStatus.Sent;
        SentAt = now;
        SentBy = actorId;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        foreach (var invitation in Invitations)
            invitation.MarkInvited();
    }

    public void AddQuote(Quote quote, DateTimeOffset now, bool mayCaptureLate)
    {
        EnsureComparisonNotFrozen();
        if (Status is not (RfqStatus.Sent or RfqStatus.Closed))
            throw new DomainRuleViolation("procurement.rfq_not_open", "Quotes can be captured only while the RFQ is sent or closed.");
        if (quote.RfqId != Id || quote.TenantId != TenantId)
            throw new DomainRuleViolation("procurement.rfq_quote_scope_invalid", "The quote must belong to this RFQ and tenant.");
        var invitation = GetInvitation(quote.SupplierId);
        if (Quotes.Any(existing => existing.SupplierId == quote.SupplierId && existing.IsCurrent))
            throw new DomainRuleViolation("procurement.quote_exists_use_revise", "A quote already exists for this supplier; create a revision instead.");
        EnsureQuoteMatchesRfq(quote);
        if (now > DeadlineAt && !mayCaptureLate)
            throw new DomainRuleViolation("procurement.rfq_closed_late_capture_denied", "The deadline passed and late capture is not permitted.");
        if (now > DeadlineAt)
            quote.MarkLate();

        Quotes.Add(quote);
        invitation.MarkQuoted(now);
    }

    public void AddQuoteRevision(Quote revised, Guid supersedesQuoteId, DateTimeOffset now, bool mayCaptureLate)
    {
        EnsureComparisonNotFrozen();
        EnsureStatus(RfqStatus.Sent, RfqStatus.Closed);
        var previous = Quotes.SingleOrDefault(quote => quote.Id == supersedesQuoteId);
        if (previous is null || previous.RfqId != Id || previous.SupplierId != revised.SupplierId ||
            !previous.IsCurrent || previous.Status != QuoteStatus.Received)
            throw new DomainRuleViolation("procurement.quote_revision_invalid", "The quote being revised must be the current quote from the same supplier.");
        if (revised.Id == previous.Id || Quotes.Any(quote => quote.Id == revised.Id) ||
            revised.RfqId != Id || revised.TenantId != TenantId || revised.RevisionNo != previous.RevisionNo + 1 ||
            revised.SupersedesId != previous.Id)
            throw new DomainRuleViolation("procurement.quote_revision_invalid", "A quote revision must belong to this RFQ and increment the revision number.");
        EnsureQuoteMatchesRfq(revised);
        if (now > DeadlineAt && !mayCaptureLate)
            throw new DomainRuleViolation("procurement.rfq_closed_late_capture_denied", "The deadline passed and late capture is not permitted.");

        if (now > DeadlineAt)
            revised.MarkLate();
        previous.MarkSuperseded(revised.Id);
        Quotes.Add(revised);
    }

    public void ExtendDeadline(DateTimeOffset newDeadline, Guid actorId, DateTimeOffset now)
    {
        EnsureComparisonNotFrozen();
        EnsureStatus(RfqStatus.Sent);
        if (actorId == Guid.Empty || newDeadline <= DeadlineAt || newDeadline < now.AddHours(1))
            throw new DomainRuleViolation("procurement.deadline_in_past", "The new deadline must be later than the current deadline and now.");
        DeadlineAt = newDeadline;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
    }

    public void Close(DateTimeOffset now)
    {
        EnsureComparisonNotFrozen();
        EnsureStatus(RfqStatus.Sent);
        if (now < DeadlineAt && Invitations.Any(invitation => invitation.Status is RfqInvitationStatus.Invited or RfqInvitationStatus.Viewed))
            throw new DomainRuleViolation("procurement.rfq_not_ready_to_close", "The RFQ cannot close before its deadline while suppliers have not responded.");
        foreach (var invitation in Invitations.Where(invitation => invitation.Status is RfqInvitationStatus.Invited or RfqInvitationStatus.Viewed))
            invitation.MarkNoResponse();
        Status = RfqStatus.Closed;
        ClosedAt = now;
    }

    public void Reopen(DateTimeOffset newDeadline, Guid actorId, DateTimeOffset now)
    {
        EnsureComparisonNotFrozen();
        EnsureStatus(RfqStatus.Closed);
        if (actorId == Guid.Empty)
            throw new DomainRuleViolation("procurement.rfq_identity_invalid", "An actor is required to reopen an RFQ.");
        if (Quotes.Any(quote => quote.Status == QuoteStatus.Selected))
            throw new DomainRuleViolation("procurement.rfq_not_open", "An RFQ with an awarded quote cannot be reopened.");
        if (newDeadline < now.AddHours(1))
            throw new DomainRuleViolation("procurement.deadline_in_past", "A reopened RFQ needs a future deadline.");
        DeadlineAt = newDeadline;
        Status = RfqStatus.Sent;
        ClosedAt = null;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        foreach (var invitation in Invitations.Where(invitation => invitation.Status == RfqInvitationStatus.NoResponse))
            invitation.MarkInvited();
    }

    public void FreezeComparison(QuoteComparisonResult comparison, DateTimeOffset now)
    {
        EnsureStatus(RfqStatus.Closed);
        if (ComparisonSnapshot is not null)
            throw new DomainRuleViolation("procurement.comparison_already_frozen", "The quote comparison has already been frozen.");
        var currentQuoteIds = Quotes.Where(quote => quote.IsCurrent).Select(quote => quote.Id).ToHashSet();
        if (comparison.RfqId != Id || comparison.Lines.Select(line => line.QuoteId).Distinct().Count() != comparison.Lines.Count ||
            !currentQuoteIds.SetEquals(comparison.Lines.Select(line => line.QuoteId)))
            throw new DomainRuleViolation("procurement.comparison_scope_invalid", "The comparison must contain quotes from this RFQ only.");
        ComparisonSnapshot = QuoteComparisonSnapshot.Freeze(Guid.CreateVersion7(), TenantId, comparison, now);
    }

    public void Award(
        Guid actorId,
        Guid selectedQuoteId,
        string awardReason,
        string? overrideReason,
        DateTimeOffset now)
    {
        EnsureStatus(RfqStatus.Closed);
        if (actorId == Guid.Empty)
            throw new DomainRuleViolation("procurement.rfq_identity_invalid", "An actor is required to award an RFQ.");
        var rankOneQuoteId = ComparisonSnapshot?.Lines.SingleOrDefault(line => line.Rank == 1)?.QuoteId
            ?? throw new DomainRuleViolation("procurement.comparison_required", "Freeze the quote comparison before awarding an RFQ.");
        var selected = Quotes.SingleOrDefault(quote => quote.Id == selectedQuoteId && quote.IsCurrent);
        if (selected is null || selected.Status is QuoteStatus.Rejected or QuoteStatus.Superseded)
            throw new DomainRuleViolation("procurement.quote_excluded", "The selected quote is not eligible for award.");
        if (ComparisonSnapshot!.Lines.SingleOrDefault(line => line.QuoteId == selectedQuoteId)?.Rank is null)
            throw new DomainRuleViolation("procurement.quote_excluded", "The selected quote is excluded from the frozen comparison.");
        if (selected.ValidUntil < DateOnly.FromDateTime(now.UtcDateTime))
            throw new DomainRuleViolation("procurement.quote_expired", "An expired quote cannot be awarded.");
        if (string.IsNullOrWhiteSpace(awardReason))
            throw new DomainRuleViolation("procurement.award_reason_required", "An award reason is required.");
        if (selectedQuoteId != rankOneQuoteId && string.IsNullOrWhiteSpace(overrideReason))
            throw new DomainRuleViolation("procurement.award_override_reason_required", "A reason is required when selecting a quote other than rank one.");

        selected.MarkSelected();
        foreach (var quote in Quotes.Where(quote => quote.IsCurrent && quote.Id != selectedQuoteId))
            quote.MarkRejected("not_awarded");

        Status = RfqStatus.Awarded;
        AwardedBy = actorId;
        AwardedAt = now;
        AwardReason = awardReason.Trim();
        AwardOverrideReason = NormalizeOptional(overrideReason);
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
    }

    public void Cancel(string reason, DateTimeOffset now)
    {
        EnsureStatus(RfqStatus.Draft, RfqStatus.Sent, RfqStatus.Closed);
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("procurement.rfq_cancel_reason_required", "An RFQ cancellation reason is required.");
        Status = RfqStatus.Cancelled;
        CancelReason = reason.Trim();
        ClosedAt = now;
        UpdatedAt = now.UtcDateTime;
    }

    private RfqInvitation GetInvitation(Guid supplierId) => Invitations.SingleOrDefault(invitation => invitation.SupplierId == supplierId)
        ?? throw new DomainRuleViolation("procurement.rfq_supplier_not_invited", "The supplier was not invited to this RFQ.");

    private void EnsureQuoteMatchesRfq(Quote quote)
    {
        var lines = Lines.ToDictionary(line => line.Id);
        foreach (var line in quote.Lines)
        {
            if (!lines.TryGetValue(line.RfqLineId, out var rfqLine))
                throw new DomainRuleViolation("procurement.quote_line_rfq_mismatch", "A quote line must reference an RFQ line.");
            if (line.Quantity <= 0m || line.Quantity > rfqLine.Quantity)
                throw new DomainRuleViolation("procurement.quote_line_exceeds_rfq", "A quote line quantity cannot exceed its RFQ line quantity.");
        }
    }

    private void EnsureDraft()
    {
        if (Status != RfqStatus.Draft)
            throw new DomainRuleViolation("procurement.rfq_not_editable", "Only a draft RFQ can be edited.");
    }

    private void EnsureComparisonNotFrozen()
    {
        if (ComparisonSnapshot is not null)
            throw new DomainRuleViolation("procurement.comparison_frozen", "The frozen quote comparison cannot be changed.");
    }

    private void EnsureStatus(params RfqStatus[] allowed)
    {
        if (!allowed.Contains(Status))
            throw new DomainRuleViolation("procurement.rfq_not_open", "The requested action is not valid for the RFQ's current status.");
    }

    private static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record RfqLineInput(
    Guid PurchaseRequestLineId,
    Guid WorkPackageId,
    Guid CostCodeId,
    Guid? MaterialId,
    string Description,
    decimal Quantity,
    string UnitCode);

public sealed class RfqLine : ITenantScopedEntity
{
    private RfqLine() { }

    internal RfqLine(Guid id, Guid rfqId, TenantId tenantId, RfqLineInput input)
    {
        Id = id;
        RfqId = rfqId;
        TenantId = tenantId;
        PurchaseRequestLineId = input.PurchaseRequestLineId;
        WorkPackageId = input.WorkPackageId;
        CostCodeId = input.CostCodeId;
        MaterialId = input.MaterialId;
        Description = input.Description.Trim();
        Quantity = input.Quantity;
        UnitCode = input.UnitCode.Trim().ToUpperInvariant();
    }

    public Guid Id { get; private set; }
    public Guid RfqId { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid PurchaseRequestLineId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public Guid CostCodeId { get; private set; }
    public Guid? MaterialId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
}

public sealed class RfqInvitation : ITenantScopedEntity
{
    private RfqInvitation() { }

    internal RfqInvitation(Guid id, Guid rfqId, TenantId tenantId, Guid supplierId, string channel)
    {
        Id = id;
        RfqId = rfqId;
        TenantId = tenantId;
        SupplierId = supplierId;
        Channel = channel;
        Status = RfqInvitationStatus.Invited;
    }

    public Guid Id { get; private set; }
    public Guid RfqId { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid SupplierId { get; private set; }
    public string Channel { get; private set; } = string.Empty;
    public RfqInvitationStatus Status { get; private set; }
    public DateTimeOffset? ViewedAt { get; private set; }
    public DateTimeOffset? RespondedAt { get; private set; }

    internal void MarkInvited() => Status = RfqInvitationStatus.Invited;

    internal void MarkViewed(DateTimeOffset now)
    {
        if (Status == RfqInvitationStatus.Invited)
            Status = RfqInvitationStatus.Viewed;
        ViewedAt ??= now;
    }

    internal void MarkQuoted(DateTimeOffset now)
    {
        Status = RfqInvitationStatus.Quoted;
        RespondedAt = now;
    }

    internal void MarkNoResponse() => Status = RfqInvitationStatus.NoResponse;
}
