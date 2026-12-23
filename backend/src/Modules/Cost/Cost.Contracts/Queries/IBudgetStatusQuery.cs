namespace Construction.Cost.Contracts.Queries;

/// <summary>
/// Cost budget snapshot used by Planning when confirming a site request. Amounts are internal to
/// the caller; public Planning responses never return them.
/// </summary>
public sealed record BudgetStatusSnapshot(
    string Status,
    decimal? Budget,
    decimal? Committed,
    decimal? Accrued,
    decimal? Available);

/// <summary>
/// Evaluates a proposed amount against the current approved budget for one work package. Status is
/// <c>unknown</c> when no approved budget line or currency match exists, <c>ok</c> when the request
/// fits with 10% headroom, <c>warning</c> when it consumes 90% or more of the budget, and <c>over</c>
/// when it exceeds the available budget.
/// </summary>
public interface IBudgetStatusQuery
{
    Task<BudgetStatusSnapshot> GetAsync(Guid projectId, Guid workPackageId, decimal requestedAmount,
        string currency, CancellationToken ct = default);
}

public sealed class InMemoryBudgetStatusQuery : IBudgetStatusQuery
{
    private readonly Dictionary<Guid, BudgetStatusSnapshot> _values = [];

    public void Set(Guid projectId, BudgetStatusSnapshot snapshot) => _values[projectId] = snapshot;

    public Task<BudgetStatusSnapshot> GetAsync(Guid projectId, Guid workPackageId, decimal requestedAmount,
        string currency, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(_values.GetValueOrDefault(projectId)
            ?? new BudgetStatusSnapshot("unknown", null, null, null, null));
    }
}
