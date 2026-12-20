using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

public enum VariationOrderStatus
{
    Draft,
    Submitted,
    Approved,
    Rejected
}

public enum VariationOrderType
{
    Addition,
    Omission,
    Substitution
}

public static class VariationOrderEnumExtensions
{
    public static string ToDbString(this VariationOrderStatus status) => status switch
    {
        VariationOrderStatus.Draft => "draft",
        VariationOrderStatus.Submitted => "submitted",
        VariationOrderStatus.Approved => "approved",
        VariationOrderStatus.Rejected => "rejected",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static VariationOrderStatus ParseStatus(string value) => value.Trim().ToLowerInvariant() switch
    {
        "draft" => VariationOrderStatus.Draft,
        "submitted" => VariationOrderStatus.Submitted,
        "approved" => VariationOrderStatus.Approved,
        "rejected" => VariationOrderStatus.Rejected,
        _ => throw new DomainRuleViolation("contracts.variation_invalid_status", "Unknown variation status.")
    };

    public static string ToDbString(this VariationOrderType type) => type switch
    {
        VariationOrderType.Addition => "addition",
        VariationOrderType.Omission => "omission",
        VariationOrderType.Substitution => "substitution",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    public static VariationOrderType ParseType(string value) => value.Trim().ToLowerInvariant() switch
    {
        "addition" => VariationOrderType.Addition,
        "omission" => VariationOrderType.Omission,
        "substitution" => VariationOrderType.Substitution,
        _ => throw new DomainRuleViolation("contracts.variation_invalid_type", "Unknown variation type.")
    };
}

/// <summary>
/// Thin R1 contract variation order (Phase 5.2). Drafts can be edited; submitted and decided
/// records are immutable. Pending variations are tracked as exposure, never certified revenue.
/// </summary>
public sealed class VariationOrder : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string VariationNumber { get; private set; } = string.Empty;
    public Guid ContractId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public VariationOrderType VariationType { get; private set; }
    public VariationOrderStatus Status { get; private set; }
    public decimal EstimatedAmount { get; private set; }
    public decimal? ApprovedAmount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public int? TimeImpactDays { get; private set; }
    public Guid? BoqItemId { get; private set; }
    public string? ReferenceDoc { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? DecisionReason { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    private VariationOrder() { }

    public static VariationOrder Create(
        Guid id,
        TenantId tenantId,
        string variationNumber,
        Guid contractId,
        Guid projectId,
        string title,
        string? description,
        VariationOrderType variationType,
        decimal estimatedAmount,
        string currency,
        int? timeImpactDays,
        Guid? boqItemId,
        string? referenceDoc,
        Guid actorId,
        DateTime utcNow)
    {
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(variationNumber)) throw new DomainRuleViolation("contracts.variation_number_required", "Variation number is required.");
        if (string.IsNullOrWhiteSpace(title)) throw new DomainRuleViolation("contracts.variation_title_required", "Variation title is required.");
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3) throw new DomainRuleViolation("contracts.variation_currency_invalid", "A 3-letter currency code is required.");
        ValidateAmount(variationType, estimatedAmount);

        return new VariationOrder
        {
            Id = id == Guid.Empty ? Guid.CreateVersion7() : id,
            TenantId = tenantId,
            VariationNumber = variationNumber.Trim(),
            ContractId = contractId,
            ProjectId = projectId,
            Title = title.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            VariationType = variationType,
            Status = VariationOrderStatus.Draft,
            EstimatedAmount = decimal.Round(estimatedAmount, 4, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            TimeImpactDays = timeImpactDays,
            BoqItemId = boqItemId,
            ReferenceDoc = string.IsNullOrWhiteSpace(referenceDoc) ? null : referenceDoc.Trim(),
            CreatedAt = utcNow,
            CreatedBy = actorId,
            UpdatedAt = utcNow,
            UpdatedBy = actorId
        };
    }

    public void UpdateDraft(
        string? title,
        string? description,
        VariationOrderType? variationType,
        decimal? estimatedAmount,
        int? timeImpactDays,
        Guid? boqItemId,
        string? referenceDoc,
        Guid actorId,
        DateTime utcNow)
    {
        if (Status != VariationOrderStatus.Draft)
            throw new DomainRuleViolation("contracts.variation_not_draft", "Only draft variations can be edited.");

        var nextType = variationType ?? VariationType;
        var nextAmount = estimatedAmount ?? EstimatedAmount;
        ValidateAmount(nextType, nextAmount);

        if (title is not null)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new DomainRuleViolation("contracts.variation_title_required", "Variation title is required.");
            Title = title.Trim();
        }

        if (description is not null)
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        VariationType = nextType;
        EstimatedAmount = decimal.Round(nextAmount, 4, MidpointRounding.AwayFromZero);
        if (timeImpactDays.HasValue) TimeImpactDays = timeImpactDays.Value;
        if (boqItemId.HasValue) BoqItemId = boqItemId.Value;
        if (referenceDoc is not null)
            ReferenceDoc = string.IsNullOrWhiteSpace(referenceDoc) ? null : referenceDoc.Trim();
        UpdatedAt = utcNow;
        UpdatedBy = actorId;
    }

    public void Submit(Guid actorId, DateTimeOffset now)
    {
        if (Status != VariationOrderStatus.Draft)
            throw new DomainRuleViolation("contracts.variation_invalid_transition", "Only draft variations can be submitted.");

        Status = VariationOrderStatus.Submitted;
        SubmittedBy = actorId;
        SubmittedAt = now;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
    }

    public void Approve(decimal? approvedAmount, string? reason, Guid actorId, DateTimeOffset now)
    {
        if (Status != VariationOrderStatus.Submitted)
            throw new DomainRuleViolation("contracts.variation_invalid_transition", "Only submitted variations can be approved.");

        if (SubmittedBy == actorId)
            throw new DomainRuleViolation("contracts.variation_sod_violation", "The submitter cannot approve their own variation.");

        var finalAmount = approvedAmount ?? EstimatedAmount;
        ValidateAmount(VariationType, finalAmount);

        Status = VariationOrderStatus.Approved;
        ApprovedAmount = decimal.Round(finalAmount, 4, MidpointRounding.AwayFromZero);
        DecidedBy = actorId;
        DecidedAt = now;
        DecisionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
    }

    public void Reject(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status != VariationOrderStatus.Submitted)
            throw new DomainRuleViolation("contracts.variation_invalid_transition", "Only submitted variations can be rejected.");

        if (SubmittedBy == actorId)
            throw new DomainRuleViolation("contracts.variation_sod_violation", "The submitter cannot reject their own variation.");

        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainRuleViolation("contracts.variation_reason_required", "A rejection reason is required.");

        Status = VariationOrderStatus.Rejected;
        DecidedBy = actorId;
        DecidedAt = now;
        DecisionReason = reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
    }

    private static void ValidateAmount(VariationOrderType type, decimal amount)
    {
        if (type == VariationOrderType.Addition && amount <= 0)
            throw new DomainRuleViolation("contracts.variation_amount_invalid", "Addition variation amount must be positive.");
        if (type == VariationOrderType.Omission && amount >= 0)
            throw new DomainRuleViolation("contracts.variation_amount_invalid", "Omission variation amount must be negative.");
    }
}
