using Construction.Core.Core.Domain.Projects;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Trades;

/// <summary>A set of trades a new project is built from (Spec 02 §4.3.5: core.trade_templates).</summary>
public sealed class TradeTemplate : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private TradeTemplate() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;

    /// <summary>The project type this template suits; null means any.</summary>
    public ProjectType? ProjectType { get; private set; }

    public string? DescriptionAr { get; private set; }
    public string? DescriptionEn { get; private set; }
    public bool IsSystem { get; private set; }
    public bool IsActive { get; private set; }
    public string? SeedKey { get; private set; }
    public bool IsCustomized { get; private set; }

    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static TradeTemplate Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        ProjectType? projectType = null,
        string? descriptionAr = null,
        string? descriptionEn = null,
        bool isSystem = false,
        string? seedKey = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("TemplateId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Template code is required.", nameof(code));
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.template_name_required");

        return new TradeTemplate
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            ProjectType = projectType,
            DescriptionAr = descriptionAr,
            DescriptionEn = descriptionEn,
            IsSystem = isSystem,
            IsActive = true,
            SeedKey = seedKey
        };
    }

    /// <summary>BR-COR-30: a re-run of the seed refreshes rows the tenant has not customised.</summary>
    public bool ApplySeed(string nameAr, string nameEn, ProjectType? projectType)
    {
        if (IsCustomized || (NameAr == nameAr && NameEn == nameEn && ProjectType == projectType))
        {
            return false;
        }

        (NameAr, NameEn, ProjectType) = (nameAr, nameEn, projectType);
        return true;
    }

    /// <summary>Edits the template header. The code stays fixed so applied projects keep their link.</summary>
    public void UpdateDetails(
        string nameAr,
        string nameEn,
        ProjectType? projectType = null,
        string? descriptionAr = null,
        string? descriptionEn = null)
    {
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.template_name_required");

        NameAr = nameAr.Trim();
        NameEn = nameEn.Trim();
        ProjectType = projectType;
        DescriptionAr = descriptionAr;
        DescriptionEn = descriptionEn;
        // A tenant edit wins over a later seed refresh (BR-COR-30).
        IsCustomized = true;
    }

    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;
}
