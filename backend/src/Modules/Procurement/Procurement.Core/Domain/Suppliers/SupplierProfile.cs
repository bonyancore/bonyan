using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Procurement.Core.Domain.Suppliers;

/// <summary>
/// Procurement-owned fields for a Core supplier party. Core remains the source of truth for
/// party identity and blocking; this profile keeps a tenant-scoped projection of that identity.
/// </summary>
public sealed class SupplierProfile : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private SupplierProfile() { }

    public TenantId TenantId { get; set; }
    public Guid PartyId { get; private set; }
    public string PartyNo { get; private set; } = default!;
    public string? NameAr { get; private set; }
    public string? NameEn { get; private set; }
    public string PartyKind { get; private set; } = default!;
    public string CoreStatus { get; private set; } = default!;
    public SupplierProfileStatus Status { get; private set; }
    public SupplierProfileStatus? StatusBeforeCoreBlock { get; private set; }
    public string? StatusReason { get; private set; }
    public string? PaymentTermsCode { get; private set; }
    public int? CreditDays { get; private set; }
    public decimal? CreditLimitAmount { get; private set; }
    public bool DeliversToSites { get; private set; }
    public int? LeadTimeDaysTypical { get; private set; }
    public DateOnly? TaxRegistrationCheckedOn { get; private set; }
    public DateTimeOffset? BlockedAt { get; private set; }
    public Guid? BlockedBy { get; private set; }
    public string? Notes { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    public static SupplierProfile CreateFromCoreParty(
        TenantId tenantId,
        Guid partyId,
        string partyNo,
        string? nameAr,
        string? nameEn,
        string partyKind,
        string coreStatus)
    {
        tenantId.EnsureValid();
        if (partyId == Guid.Empty || string.IsNullOrWhiteSpace(partyNo)
            || string.IsNullOrWhiteSpace(partyKind) || string.IsNullOrWhiteSpace(coreStatus))
        {
            throw new DomainRuleViolation("procurement.supplier_party_identity_invalid");
        }

        return new SupplierProfile
        {
            TenantId = tenantId,
            PartyId = partyId,
            PartyNo = partyNo.Trim(),
            NameAr = Normalize(nameAr),
            NameEn = Normalize(nameEn),
            PartyKind = partyKind.Trim().ToLowerInvariant(),
            CoreStatus = coreStatus.Trim().ToLowerInvariant(),
            Status = SupplierProfileStatus.Candidate
        };
    }

    public void ApplyCorePartyUpdate(string partyNo, string coreStatus)
    {
        if (string.IsNullOrWhiteSpace(partyNo) || string.IsNullOrWhiteSpace(coreStatus))
            throw new DomainRuleViolation("procurement.supplier_party_identity_invalid");

        PartyNo = partyNo.Trim();
        CoreStatus = coreStatus.Trim().ToLowerInvariant();
    }

    public void ApplyCoreBlock(
        string scope,
        string reasonCode,
        DateTimeOffset blockedAt,
        Guid? blockedBy,
        string? reasonText = null)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new DomainRuleViolation("procurement.supplier_status_reason_required");

        var nextStatus = scope.Trim().ToLowerInvariant() switch
        {
            "new_orders" => SupplierProfileStatus.OnHold,
            "all" => SupplierProfileStatus.Blocked,
            _ => throw new DomainRuleViolation("procurement.supplier_core_block_scope_invalid")
        };

        var alreadyBlocked = Status is SupplierProfileStatus.OnHold or SupplierProfileStatus.Blocked;
        if (!alreadyBlocked)
            StatusBeforeCoreBlock = Status;

        Status = nextStatus;
        if (!alreadyBlocked || StatusReason is null)
            StatusReason = string.IsNullOrWhiteSpace(reasonText) ? reasonCode.Trim() : reasonText.Trim();
        BlockedAt = blockedAt;
        BlockedBy = blockedBy;
        CoreStatus = "blocked";
    }

    public void ApplyCoreUnblock(string coreStatus)
    {
        if (Status is SupplierProfileStatus.OnHold or SupplierProfileStatus.Blocked)
            Status = StatusBeforeCoreBlock ?? SupplierProfileStatus.Candidate;

        StatusBeforeCoreBlock = null;
        StatusReason = null;
        BlockedAt = null;
        BlockedBy = null;
        CoreStatus = string.IsNullOrWhiteSpace(coreStatus) ? "active" : coreStatus.Trim().ToLowerInvariant();
    }

    public void UpdateProfile(
        string? paymentTermsCode,
        int? creditDays,
        decimal? creditLimitAmount,
        bool? deliversToSites,
        int? leadTimeDaysTypical,
        DateOnly? taxRegistrationCheckedOn,
        string? notes)
    {
        if (creditDays is < 0 || leadTimeDaysTypical is < 0 || creditLimitAmount is < 0)
            throw new DomainRuleViolation("procurement.supplier_profile_values_invalid");

        if (paymentTermsCode is not null)
        {
            var normalized = Normalize(paymentTermsCode);
            if (normalized is { Length: > 64 })
                throw new DomainRuleViolation("procurement.supplier_payment_terms_code_invalid");
            PaymentTermsCode = normalized;
        }

        if (creditDays.HasValue)
            CreditDays = creditDays.Value;
        if (creditLimitAmount.HasValue)
            CreditLimitAmount = creditLimitAmount.Value;
        if (deliversToSites.HasValue)
            DeliversToSites = deliversToSites.Value;
        if (leadTimeDaysTypical.HasValue)
            LeadTimeDaysTypical = leadTimeDaysTypical.Value;
        if (taxRegistrationCheckedOn.HasValue)
            TaxRegistrationCheckedOn = taxRegistrationCheckedOn.Value;
        if (notes is not null)
            Notes = Normalize(notes);
    }

    public void Approve()
    {
        if (CoreStatus != "active")
            throw new DomainRuleViolation("procurement.supplier_party_not_active");
        if (Status != SupplierProfileStatus.Candidate)
            throw new DomainRuleViolation("procurement.supplier_status_invalid_transition");

        Status = SupplierProfileStatus.Approved;
        StatusReason = null;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
