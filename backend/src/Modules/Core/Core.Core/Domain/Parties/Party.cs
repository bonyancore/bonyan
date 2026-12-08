using Construction.Core.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

public sealed class Party : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Party() { }

    public Guid         Id             { get; private set; }
    public TenantId     TenantId       { get; set; }
    public string       PartyNo        { get; private set; } = default!;
    public string?      NameAr         { get; private set; }
    public string?      NameEn         { get; private set; }
    public string?      LegalName      { get; private set; }
    public string       NormalizedName { get; private set; } = default!;
    public PartyKind    PartyKind      { get; private set; }
    public PartyStatus  Status         { get; private set; }
    public Guid?        MergedIntoId   { get; private set; }
    public string       CountryCode    { get; private set; } = default!;
    public string?      City           { get; private set; }
    public string?      Governorate    { get; private set; }
    public string?      Address        { get; private set; }
    public string?      Website        { get; private set; }
    public string?      DefaultCurrency { get; private set; }
    public int?         PaymentTermsDays { get; private set; }
    public decimal?     CreditLimitAmount { get; private set; }
    public BlockScope?  BlockScopeValue { get; private set; }
    public BlockReasonCode? BlockReasonCodeValue { get; private set; }
    public DateTimeOffset? BlockedAt   { get; private set; }
    public Guid?        BlockedBy      { get; private set; }
    public decimal?     RatingScore    { get; private set; }
    public DateTimeOffset? RatingAsOf  { get; private set; }
    public string?      Notes          { get; private set; }

    /// <summary>00 §3.2: how the row was created ("ui" unless an import wrote it).</summary>
    public string Source { get; private set; } = RecordSources.Ui;

    /// <summary>The platform import batch that created the row; null until Platform passes it to handlers.</summary>
    public Guid? ImportBatchId { get; private set; }

    public void MarkImported(Guid? importBatchId = null)
    {
        Source = RecordSources.Import;
        ImportBatchId = importBatchId;
    }

    public uint         RowVersion     { get; set; }
    public DateTime     CreatedAt      { get; set; }
    public Guid?        CreatedBy      { get; set; }
    public DateTime     UpdatedAt      { get; set; }
    public Guid?        UpdatedBy      { get; set; }

    // Navigation properties (plan §9 note 3): the Service and the IPartyDirectory adapter read them with Include.
    public ICollection<PartyRole>       Roles       { get; private set; } = new List<PartyRole>();
    public ICollection<PartyIdentifier> Identifiers { get; private set; } = new List<PartyIdentifier>();
    public ICollection<PartyContact>    Contacts    { get; private set; } = new List<PartyContact>();

    /// <summary>
    /// Creates a party. normalizedName is computed by the caller (Service) using §3.5 rules.
    /// Status is pending_review or active depending on tenant config (passed in by caller).
    /// </summary>
    public static Party Create(
        Guid id, TenantId tenantId, string partyNo,
        PartyKind partyKind, string normalizedName, string countryCode,
        bool requiresReview,
        string? nameAr = null, string? nameEn = null, string? legalName = null,
        string? city = null, string? governorate = null, string? address = null,
        string? website = null, string? defaultCurrency = null,
        int? paymentTermsDays = null, decimal? creditLimitAmount = null,
        string? notes = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("PartyId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(partyNo))
            throw new ArgumentException("PartyNo is required.", nameof(partyNo));
        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.party_name_required");
        if (paymentTermsDays.HasValue && paymentTermsDays.Value < 0)
            throw new DomainRuleViolation("core.party_payment_terms_invalid");

        return new Party {
            Id               = id,
            TenantId         = tenantId,
            PartyNo          = partyNo,
            NameAr           = nameAr?.Trim(),
            NameEn           = nameEn?.Trim(),
            LegalName        = legalName?.Trim(),
            NormalizedName   = normalizedName,
            PartyKind        = partyKind,
            Status           = requiresReview ? PartyStatus.PendingReview : PartyStatus.Active,
            CountryCode      = countryCode,
            City             = city?.Trim(),
            Governorate      = governorate?.Trim(),
            Address          = address?.Trim(),
            Website          = website?.Trim(),
            DefaultCurrency  = defaultCurrency?.Trim(),
            PaymentTermsDays = paymentTermsDays,
            CreditLimitAmount = creditLimitAmount,
            Notes            = notes?.Trim()
        };
    }

    public void Approve(Guid approverId)
    {
        if (Status != PartyStatus.PendingReview)
            throw new DomainRuleViolation("core.party_invalid_transition");
        if (approverId == CreatedBy)
            throw new DomainRuleViolation("core.party_review_same_user");
        Status = PartyStatus.Active;
    }

    public void Reject(string reason)
    {
        if (Status != PartyStatus.PendingReview)
            throw new DomainRuleViolation("core.party_invalid_transition");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("core.party_block_reason_required");
        Status = PartyStatus.Inactive;
        Notes  = reason.Trim();
    }

    public void Block(BlockScope scope, BlockReasonCode reasonCode,
        Guid actorId, DateTimeOffset now)
    {
        if (Status != PartyStatus.Active)
            throw new DomainRuleViolation("core.party_invalid_transition");
        Status               = PartyStatus.Blocked;
        BlockScopeValue      = scope;
        BlockReasonCodeValue = reasonCode;
        BlockedAt            = now;
        BlockedBy            = actorId;
    }

    /// <summary>
    /// A block with reason <c>fraud_suspected</c> can only be lifted by an owner_executive
    /// (state machine §5): the caller passes <paramref name="actorIsOwnerExecutive"/> after checking the role.
    /// Anyone else gets <c>core.party_unblock_forbidden</c>.
    /// </summary>
    public void Unblock(Guid actorId, bool actorIsOwnerExecutive = false)
    {
        if (Status != PartyStatus.Blocked)
            throw new DomainRuleViolation("core.party_invalid_transition");
        if (BlockReasonCodeValue == BlockReasonCode.FraudSuspected && !actorIsOwnerExecutive)
            throw new DomainRuleViolation("core.party_unblock_forbidden");
        Status               = PartyStatus.Active;
        BlockScopeValue      = null;
        BlockReasonCodeValue = null;
        BlockedAt            = null;
        BlockedBy            = null;
    }

    public void Deactivate()
    {
        if (Status != PartyStatus.Active)
            throw new DomainRuleViolation("core.party_invalid_transition");
        Status = PartyStatus.Inactive;
    }

    public void Reactivate()
    {
        if (Status != PartyStatus.Inactive)
            throw new DomainRuleViolation("core.party_invalid_transition");
        Status = PartyStatus.Active;
    }

    public void UpdateDetails(string? nameAr, string? nameEn, string? legalName,
        string normalizedName, string? city, string? governorate, string? address,
        string? website, string? defaultCurrency, int? paymentTermsDays,
        decimal? creditLimitAmount, string? notes)
    {
        if (string.IsNullOrWhiteSpace(nameAr) && string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.party_name_required");
        if (paymentTermsDays.HasValue && paymentTermsDays.Value < 0)
            throw new DomainRuleViolation("core.party_payment_terms_invalid");

        NameAr            = nameAr?.Trim();
        NameEn            = nameEn?.Trim();
        LegalName         = legalName?.Trim();
        NormalizedName    = normalizedName;
        City              = city?.Trim();
        Governorate       = governorate?.Trim();
        Address           = address?.Trim();
        Website           = website?.Trim();
        DefaultCurrency   = defaultCurrency?.Trim();
        PaymentTermsDays  = paymentTermsDays;
        CreditLimitAmount = creditLimitAmount;
        Notes             = notes?.Trim();
    }

    // 107-C (§ Domain: Party.cs)
    public void MarkAsMerged(Guid mergedIntoId)
    {
        if (Status == PartyStatus.Merged)
            throw new DomainRuleViolation("core.party_already_merged");
        if (mergedIntoId == Id)
            throw new DomainRuleViolation("core.party_merge_self");
        Status       = PartyStatus.Merged;
        MergedIntoId = mergedIntoId;
    }

    /// <summary>Returns a merged party to the status it had before the merge (BR-COR-28 undo).</summary>
    public void UndoMerge(PartyStatus previous)
    {
        if (Status != PartyStatus.Merged || previous is not (PartyStatus.Active or PartyStatus.Inactive))
            throw new DomainRuleViolation("core.party_invalid_transition");
        Status       = previous;
        MergedIntoId = null;
    }
}
