using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

public sealed class PartyContact : ITenantScopedEntity, IAuditableEntity
{
    private PartyContact() { }

    public Guid        Id            { get; private set; }
    public TenantId    TenantId      { get; set; }
    public Guid        PartyId       { get; private set; }
    public string      FullName      { get; private set; } = default!;
    public string?     JobTitle      { get; private set; }
    public ContactType ContactType   { get; private set; }
    public string?     Email         { get; private set; }
    public string?     Phone         { get; private set; }
    public string?     WhatsappPhone { get; private set; }
    public string      Language      { get; private set; } = "ar";
    public bool        IsPrimary     { get; private set; }
    public bool        IsActive      { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy    { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy    { get; set; }

    public static PartyContact Create(
        Guid id, TenantId tenantId, Guid partyId,
        string fullName, ContactType contactType, bool isPrimary,
        string? jobTitle = null, string? email = null,
        string? phone = null, string? whatsappPhone = null,
        string language = "ar")
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainRuleViolation("core.party_contact_name_required");

        return new PartyContact {
            Id            = id,
            TenantId      = tenantId,
            PartyId       = partyId,
            FullName      = fullName.Trim(),
            JobTitle      = jobTitle?.Trim(),
            ContactType   = contactType,
            Email         = email?.Trim().ToLowerInvariant(),
            Phone         = phone?.Trim(),
            WhatsappPhone = whatsappPhone?.Trim(),
            Language      = language,
            IsPrimary     = isPrimary,
            IsActive      = true
        };
    }

    /// <summary>Needed by <c>PATCH /parties/{id}/contacts/{cid}</c>.</summary>
    public void Update(string fullName, ContactType contactType, string? jobTitle,
        string? email, string? phone, string? whatsappPhone, string language)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainRuleViolation("core.party_contact_name_required");

        FullName      = fullName.Trim();
        ContactType   = contactType;
        JobTitle      = jobTitle?.Trim();
        Email         = email?.Trim().ToLowerInvariant();
        Phone         = phone?.Trim();
        WhatsappPhone = whatsappPhone?.Trim();
        Language      = language;
    }

    public void MoveTo(Guid partyId) => PartyId = partyId;
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;

    /// <summary>Switches off a contact that a merge found to be a duplicate of one the target already has.</summary>
    public void DeactivateAsDuplicate() => IsActive = false;
    public void SetPrimary()  => IsPrimary = true;
    public void ClearPrimary() => IsPrimary = false;
}
