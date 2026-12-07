using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

public sealed class PartyIdentifier : ITenantScopedEntity, IAuditableEntity
{
    private PartyIdentifier() { }

    public Guid           Id              { get; private set; }
    public TenantId       TenantId        { get; set; }
    public Guid           PartyId         { get; private set; }
    public IdentifierType IdType          { get; private set; }
    public string         Value           { get; private set; } = default!;
    public string         NormalizedValue { get; private set; } = default!;
    public string?        IssuedBy        { get; private set; }
    public DateOnly?      ValidTo         { get; private set; }
    public Guid?          FileId          { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy    { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy    { get; set; }

    public void MoveTo(Guid partyId) => PartyId = partyId;

    public static PartyIdentifier Create(
        Guid id, TenantId tenantId, Guid partyId,
        IdentifierType idType, string value, string normalizedValue,
        string? issuedBy = null, DateOnly? validTo = null, Guid? fileId = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainRuleViolation("core.party_identifier_invalid");

        return new PartyIdentifier {
            Id              = id,
            TenantId        = tenantId,
            PartyId         = partyId,
            IdType          = idType,
            Value           = value.Trim(),
            NormalizedValue = normalizedValue,
            IssuedBy        = issuedBy?.Trim(),
            ValidTo         = validTo,
            FileId          = fileId
        };
    }

    /// <summary>Needed by <c>PATCH /parties/{id}/identifiers/{iid}</c>.</summary>
    public void Update(IdentifierType idType, string value, string normalizedValue,
        string? issuedBy, DateOnly? validTo)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainRuleViolation("core.party_identifier_invalid");

        IdType          = idType;
        Value           = value.Trim();
        NormalizedValue = normalizedValue;
        IssuedBy        = issuedBy?.Trim();
        ValidTo         = validTo;
    }
}
