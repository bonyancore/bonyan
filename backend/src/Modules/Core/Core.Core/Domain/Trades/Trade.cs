using Construction.Core.Core.Domain.WorkPackages;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Trades;

/// <summary>A trade of the tenant's library (Spec 02 §4.3.5: core.trades). Seeded by GLD-201.</summary>
public sealed class Trade : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Trade() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string Code { get; private set; } = default!;
    public string NameAr { get; private set; } = default!;
    public string NameEn { get; private set; } = default!;
    public string PrimaryUnitCode { get; private set; } = default!;
    public string? SecondUnitCode { get; private set; }
    public ProgressMethod DefaultProgressMethod { get; private set; }
    public bool IsOptional { get; private set; }
    public bool IsActive { get; private set; }
    public string? SeedKey { get; private set; }
    public bool IsCustomized { get; private set; }
    public int SortOrder { get; private set; }

    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Trade Create(
        Guid id,
        TenantId tenantId,
        string code,
        string nameAr,
        string nameEn,
        string primaryUnitCode,
        ProgressMethod defaultProgressMethod,
        int sortOrder,
        string? secondUnitCode = null,
        bool isOptional = false,
        string? seedKey = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("TradeId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Trade code is required.", nameof(code));
        if (string.IsNullOrWhiteSpace(nameAr) || string.IsNullOrWhiteSpace(nameEn))
            throw new DomainRuleViolation("core.trade_name_required");
        if (string.IsNullOrWhiteSpace(primaryUnitCode))
            throw new DomainRuleViolation("core.trade_unit_required");

        return new Trade
        {
            Id = id,
            TenantId = tenantId,
            Code = code.Trim(),
            NameAr = nameAr.Trim(),
            NameEn = nameEn.Trim(),
            PrimaryUnitCode = primaryUnitCode.Trim().ToLowerInvariant(),
            SecondUnitCode = string.IsNullOrWhiteSpace(secondUnitCode) ? null : secondUnitCode.Trim().ToLowerInvariant(),
            DefaultProgressMethod = defaultProgressMethod,
            SortOrder = sortOrder,
            IsOptional = isOptional,
            IsActive = true,
            SeedKey = seedKey
        };
    }

    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;
}
