namespace Construction.Core.Contracts;

/// <summary>Which of the requested references really exist in the tenant's Core catalogue.</summary>
public sealed record BudgetReferenceSnapshot(
    IReadOnlySet<Guid> WorkPackageIds,
    IReadOnlySet<Guid> CostCodeIds);

/// <summary>
/// Read-only reference check another module performs before it commits a document that points at Core
/// work packages and cost codes (CST-201, BR-CST-03). Declared by Core so the owner of the data
/// answers the question; a caller never reads the Core schema directly.
/// </summary>
public interface IBudgetReferenceReader
{
    Task<BudgetReferenceSnapshot> ReadAsync(
        IReadOnlyCollection<Guid> workPackageIds,
        IReadOnlyCollection<Guid> costCodeIds,
        CancellationToken cancellationToken = default);
}
