using Construction.Platform.Contracts.Tasks;

namespace Construction.Platform.Infrastructure.Tasks;

/// <summary>
/// Runs every registered module provider for the source types it owns and merges the results.
/// Unknown entity types are left unresolved and fall back to the task title.
/// </summary>
public sealed class CompositeTaskSourceTitleLookup(
    IEnumerable<ITaskSourceTitleProvider> providers) : ITaskSourceTitleLookup
{
    public async Task<IReadOnlyDictionary<TaskSourceRef, TaskSourceTitle>> GetAsync(
        Guid tenantId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<TaskSourceRef, TaskSourceTitle>();
        if (tenantId == Guid.Empty || refs.Count == 0)
        {
            return result;
        }

        foreach (var provider in providers)
        {
            var subset = refs
                .Where(r => provider.CanHandle(r.EntityType))
                .Distinct()
                .ToArray();
            if (subset.Length == 0)
            {
                continue;
            }

            var titles = await provider.GetAsync(tenantId, subset, cancellationToken).ConfigureAwait(false);
            foreach (var (key, value) in titles)
            {
                result[key] = value;
            }
        }

        return result;
    }
}
