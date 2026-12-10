using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Core.Domain.Seeding;

/// <summary>Append-only record of one seed pass (Spec 02 BR-COR-30: core.seed_runs).</summary>
public sealed class SeedRun : ITenantScopedEntity
{
    private SeedRun() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string SeedName { get; private set; } = default!;
    public int SeedVersion { get; private set; }
    public DateTimeOffset AppliedAt { get; private set; }
    public Guid? AppliedBy { get; private set; }
    public int AppliedRows { get; private set; }
    public int SkippedCustomized { get; private set; }

    /// <summary>JSON object with the counts.</summary>
    public string Summary { get; private set; } = "{}";

    public static SeedRun Create(
        Guid id, TenantId tenantId, string seedName, int seedVersion, DateTimeOffset appliedAt,
        Guid appliedBy, int inserted, int updated, int skippedCustomized)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("SeedRunId cannot be empty.", nameof(id));
        tenantId.EnsureValid();
        ArgumentException.ThrowIfNullOrWhiteSpace(seedName);

        return new SeedRun
        {
            Id = id,
            TenantId = tenantId,
            SeedName = seedName,
            SeedVersion = seedVersion,
            AppliedAt = appliedAt,
            AppliedBy = appliedBy,
            AppliedRows = inserted + updated,
            SkippedCustomized = skippedCustomized,
            Summary = $"{{\"inserted\":{inserted},\"updated\":{updated},\"skippedCustomized\":{skippedCustomized}}}"
        };
    }
}
