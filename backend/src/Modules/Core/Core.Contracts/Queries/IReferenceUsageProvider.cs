namespace Construction.Core.Contracts.Queries;

/// <summary>
/// Implemented by every module that stores references to Core master data (Spec 02, BR-COR-39).
/// Core asks all registered providers before it cancels, closes, archives, moves or merges a record.
/// A provider returns zero counts for entity types it never references.
/// </summary>
public interface IReferenceUsageProvider
{
    string Module { get; }

    Task<ReferenceUsage> GetUsageAsync(string entityType, Guid entityId, CancellationToken ct = default);
}

/// <summary>How often a module references a record; <c>OpenCount</c> counts the references still in progress.</summary>
public sealed record ReferenceUsage(string Module, long UsageCount, long OpenCount);

public static class ReferenceEntityTypes
{
    public const string Project = "project";
    public const string WorkPackage = "work_package";
    public const string Zone = "zone";
    public const string CostCode = "cost_code";
    public const string Party = "party";
    public const string Material = "material";
}
