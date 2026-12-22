using Construction.Platform.Contracts.Tasks;

namespace Construction.Platform.Infrastructure.Tasks;

/// <summary>
/// Runs every registered module access provider for the source types it owns and merges denied refs.
/// Entity types without a provider keep module-permission visibility only.
/// </summary>
public sealed class CompositeTaskSourceAccessLookup(
    IEnumerable<ITaskSourceAccessProvider> providers) : ITaskSourceAccessLookup
{
    public async Task<IReadOnlySet<TaskSourceRef>> GetInaccessibleAsync(
        Guid tenantId,
        Guid actorId,
        IReadOnlyCollection<TaskSourceRef> refs,
        CancellationToken cancellationToken = default)
    {
        var denied = new HashSet<TaskSourceRef>();
        if (tenantId == Guid.Empty || actorId == Guid.Empty || refs.Count == 0)
        {
            return denied;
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

            var inaccessible = await provider
                .GetInaccessibleAsync(tenantId, actorId, subset, cancellationToken)
                .ConfigureAwait(false);
            foreach (var item in inaccessible)
            {
                denied.Add(item);
            }
        }

        return denied;
    }
}
