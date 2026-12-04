namespace Construction.Core.Contracts;

/// <summary>
/// Which of the requested references really exist in the tenant's Core catalogue, and which work
/// package belongs to which project. CST-201 needs the project answer because a budget line may only
/// point at a work package of the budget's own project (BR-CST-03).
/// </summary>
public sealed record BudgetReferenceSnapshot(
    IReadOnlySet<Guid> WorkPackageIds,
    IReadOnlySet<Guid> CostCodeIds,
    IReadOnlyDictionary<Guid, Guid> WorkPackageProjects)
{
    /// <summary>
    /// True when the work package exists, is active, and belongs to <paramref name="projectId"/>.
    /// A work package from another project is treated as missing, so a line can never borrow one.
    /// </summary>
    public bool WorkPackageBelongsTo(Guid workPackageId, Guid projectId) =>
        WorkPackageIds.Contains(workPackageId)
        && WorkPackageProjects.TryGetValue(workPackageId, out var owner)
        && owner == projectId;
}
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
