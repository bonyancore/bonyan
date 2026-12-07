using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Parties;

public sealed class PartyRole : ITenantScopedEntity, IAuditableEntity
{
    private PartyRole() { }

    public Guid                Id                   { get; private set; }
    public TenantId            TenantId             { get; set; }
    public Guid                PartyId              { get; private set; }
    public PartyRoleType       Role                 { get; private set; }
    public QualificationStatus QualificationStatus  { get; private set; }
    public DateOnly?           QualifiedUntil       { get; private set; }
    public DateTimeOffset?     QualifiedAt          { get; private set; }
    public Guid?               QualifiedBy          { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy    { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy    { get; set; }

    public void MoveTo(Guid partyId) => PartyId = partyId;

    public void SetQualification(
        QualificationStatus status, DateOnly? until, DateTimeOffset? qualifiedAt, Guid? qualifiedBy)
    {
        QualificationStatus = status;
        QualifiedUntil      = until;
        QualifiedAt         = qualifiedAt;
        QualifiedBy         = qualifiedBy;
    }

    public static PartyRole Create(
        Guid id, TenantId tenantId, Guid partyId,
        PartyRoleType role, bool qualificationEnabled)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Id cannot be empty.", nameof(id));

        var qualStatus = (role == PartyRoleType.Supplier || role == PartyRoleType.Subcontractor) && qualificationEnabled
            ? QualificationStatus.Pending
            : QualificationStatus.NotRequired;

        return new PartyRole {
            Id                  = id,
            TenantId            = tenantId,
            PartyId             = partyId,
            Role                = role,
            QualificationStatus = qualStatus
        };
    }
}
