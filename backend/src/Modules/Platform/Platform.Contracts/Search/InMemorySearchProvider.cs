using System.Collections.Concurrent;

namespace Construction.Platform.Contracts.Search;

/// <summary>
/// In-memory <see cref="ISearchProvider"/> fake for module and contract testing without a database.
/// </summary>
public sealed class InMemorySearchProvider : ISearchProvider
{
    private readonly ConcurrentBag<(Guid TenantId, SearchHit Hit)> _items = [];

    public InMemorySearchProvider(string module = "platform")
    {
        if (string.IsNullOrWhiteSpace(module))
        {
            throw new ArgumentException("Module code is required.", nameof(module));
        }

        Module = module.Trim().ToLowerInvariant();
    }

    public string Module { get; }

    public void Add(Guid tenantId, SearchHit hit)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        }

        ArgumentNullException.ThrowIfNull(hit);
        _items.Add((tenantId, hit));
    }

    public Task<IReadOnlyList<SearchHit>> SearchAsync(
        Guid tenantId,
        Guid actorId,
        SearchQuery query,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);

        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return Task.FromResult<IReadOnlyList<SearchHit>>([]);
        }

        var term = query.Query?.Trim() ?? string.Empty;
        if (term.Length < SearchQueryLimits.MinQueryLength)
        {
            return Task.FromResult<IReadOnlyList<SearchHit>>([]);
        }

        var cap = Math.Clamp(query.PerProviderLimit, 1, SearchQueryLimits.MaxPerProviderLimit);
        var matches = _items
            .Where(x => x.TenantId == tenantId)
            .Select(x => x.Hit)
            .Where(h => string.Equals(h.Module, Module, StringComparison.OrdinalIgnoreCase))
            .Where(h => query.ProjectId is null || h.ProjectId == query.ProjectId)
            .Where(h =>
                h.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (h.Subtitle?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                || (h.Code?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderByDescending(h => h.UpdatedAt ?? DateTimeOffset.MinValue)
            .ThenBy(h => h.Title, StringComparer.OrdinalIgnoreCase)
            .Take(cap)
            .ToArray();

        return Task.FromResult<IReadOnlyList<SearchHit>>(matches);
    }
}
