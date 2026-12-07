namespace Construction.Cost.Contracts.Queries;

/// <summary>Internal cross-module read for progress roll-ups. Amounts must not be returned in Planning's public responses.</summary>
public interface IApprovedBudgetWeights
{
    Task<IReadOnlyDictionary<Guid, decimal>?> GetAsync(Guid projectId, CancellationToken ct = default);
}

public sealed class InMemoryApprovedBudgetWeights : IApprovedBudgetWeights
{
    private readonly Dictionary<Guid, IReadOnlyDictionary<Guid, decimal>> _values = [];
    public void Set(Guid projectId, IReadOnlyDictionary<Guid, decimal> weights) => _values[projectId] = weights;
    public Task<IReadOnlyDictionary<Guid, decimal>?> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(_values.GetValueOrDefault(projectId));
    }
}
