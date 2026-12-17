using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Settings;

public sealed class Holiday : ITenantScopedEntity, IAuditableEntity
{
    public static readonly string[] ValidScopes = ["company", "project"];
    public static readonly string[] ValidKinds = ["holiday", "working_day"];

    private Holiday() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Scope { get; private set; } = "company";
    public Guid? ProjectId { get; private set; }
    public DateOnly HolidayDate { get; private set; }
    public string Kind { get; private set; } = "holiday";
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Holiday Create(
        Guid id,
        TenantId tenantId,
        string scope,
        DateOnly holidayDate,
        string kind,
        string nameAr,
        string nameEn,
        Guid? projectId = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id cannot be empty.", nameof(id));
        }
        tenantId.EnsureValid();

        var normScope = scope.Trim().ToLowerInvariant();
        if (!ValidScopes.Contains(normScope, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Invalid scope '{scope}'.", nameof(scope));
        }
        if (normScope == "project" && projectId is null)
        {
            throw new ArgumentException("ProjectId is required for project-scoped holidays.", nameof(projectId));
        }
        if (normScope == "company")
        {
            projectId = null;
        }

        var normKind = kind.Trim().ToLowerInvariant();
        if (!ValidKinds.Contains(normKind, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Invalid kind '{kind}'.", nameof(kind));
        }
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
        {
            throw new ArgumentException("Arabic and English names are required.", nameof(nameAr));
        }

        return new Holiday
        {
            Id = id,
            TenantId = tenantId,
            Scope = normScope,
            ProjectId = projectId,
            HolidayDate = holidayDate,
            Kind = normKind,
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim()
        };
    }

    public void Update(string? kind, string? nameAr, string? nameEn)
    {
        if (!string.IsNullOrWhiteSpace(kind))
        {
            var normKind = kind.Trim().ToLowerInvariant();
            if (!ValidKinds.Contains(normKind, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Invalid kind '{kind}'.", nameof(kind));
            }
            Kind = normKind;
        }
        if (!string.IsNullOrWhiteSpace(nameAr))
        {
            NameAr = nameAr.Trim();
        }
        if (!string.IsNullOrWhiteSpace(nameEn))
        {
            NameEn = nameEn.Trim();
        }
    }
}
