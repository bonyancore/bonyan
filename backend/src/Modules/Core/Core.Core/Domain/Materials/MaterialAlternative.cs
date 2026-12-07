using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Materials;

/// <summary>
/// Typical substitute of a material (Spec 02 §4.5: core.material_alternatives).
/// The pair is symmetric and stored once, with <see cref="MaterialId"/> the smaller id.
/// </summary>
public sealed class MaterialAlternative : ITenantScopedEntity, IAuditableEntity
{
    private MaterialAlternative() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid MaterialId { get; private set; }
    public Guid AlternativeMaterialId { get; private set; }
    public string? Note { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static (Guid First, Guid Second) Order(Guid a, Guid b) => a.CompareTo(b) < 0 ? (a, b) : (b, a);

    public static MaterialAlternative Create(Guid id, TenantId tenantId, Guid materialId, Guid otherId, string? note)
    {
        tenantId.EnsureValid();

        if (materialId == otherId || materialId == Guid.Empty || otherId == Guid.Empty)
            throw new DomainRuleViolation("core.material_alternative_invalid");

        var (first, second) = Order(materialId, otherId);
        return new MaterialAlternative
        {
            Id = id,
            TenantId = tenantId,
            MaterialId = first,
            AlternativeMaterialId = second,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        };
    }
}
