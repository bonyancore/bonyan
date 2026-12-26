using Construction.Platform.Contracts.Search;

namespace Construction.Platform.Infrastructure.Search;

/// <summary>
/// Aggregates tenant-scoped search results across registered <see cref="ISearchProvider"/> modules (PLT-217 / PLT-223).
/// </summary>
public sealed class GlobalSearchService(IEnumerable<ISearchProvider> providers) : IGlobalSearchService
{
    private readonly ISearchProvider[] _providers = providers?.ToArray() ?? throw new ArgumentNullException(nameof(providers));

    public async Task<GlobalSearchResult> SearchAsync(
        Guid tenantId,
        Guid actorId,
        SearchQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return Empty(string.Empty);
        }

        var normalizedQuery = NormalizeQuery(query.Query);
        if (normalizedQuery.Length < SearchQueryLimits.MinQueryLength)
        {
            return Empty(normalizedQuery);
        }

        var perProviderLimit = Math.Clamp(
            query.PerProviderLimit,
            1,
            SearchQueryLimits.MaxPerProviderLimit);

        var moduleFilter = string.IsNullOrWhiteSpace(query.Module)
            ? null
            : query.Module.Trim().ToLowerInvariant();

        var boundedQuery = query with
        {
            Query = normalizedQuery,
            PerProviderLimit = perProviderLimit,
            Module = moduleFilter
        };

        var matchingProviders = moduleFilter is null
            ? _providers
            : _providers.Where(p => string.Equals(p.Module, moduleFilter, StringComparison.OrdinalIgnoreCase)).ToArray();

        if (matchingProviders.Length == 0)
        {
            return Empty(normalizedQuery);
        }

        var collected = new List<SearchHit>();
        var seen = new HashSet<(string EntityType, Guid EntityId)>();
        var countsByModule = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var truncated = false;

        foreach (var provider in matchingProviders)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var hits = await provider
                .SearchAsync(tenantId, actorId, boundedQuery, cancellationToken)
                .ConfigureAwait(false);

            if (hits.Count == 0)
            {
                continue;
            }

            if (hits.Count > perProviderLimit)
            {
                truncated = true;
            }

            var addedForProvider = 0;
            foreach (var hit in hits.Take(perProviderLimit))
            {
                if (!seen.Add((hit.EntityType, hit.EntityId)))
                {
                    continue;
                }

                collected.Add(hit);
                addedForProvider++;
            }

            if (addedForProvider > 0)
            {
                var moduleKey = provider.Module.ToLowerInvariant();
                countsByModule[moduleKey] = countsByModule.GetValueOrDefault(moduleKey) + addedForProvider;
            }
        }

        collected.Sort(CompareHits);

        if (collected.Count > SearchQueryLimits.MaxTotalResults)
        {
            truncated = true;
            var capped = collected.Take(SearchQueryLimits.MaxTotalResults).ToArray();
            var cappedCounts = capped
                .GroupBy(h => h.Module.ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            return new GlobalSearchResult(
                normalizedQuery,
                capped,
                cappedCounts,
                capped.Length,
                truncated);
        }

        return new GlobalSearchResult(
            normalizedQuery,
            collected,
            countsByModule,
            collected.Count,
            truncated);
    }

    public static string NormalizeQuery(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var trimmed = raw.Trim();
        return trimmed.Length > SearchQueryLimits.MaxQueryLength
            ? trimmed[..SearchQueryLimits.MaxQueryLength]
            : trimmed;
    }

    /// <summary>
    /// Escapes PostgreSQL LIKE/ILIKE wildcard characters (<c>\</c>, <c>%</c>, <c>_</c>) so user
    /// input is matched literally.
    /// </summary>
    public static string EscapeLikePattern(string term)
    {
        if (string.IsNullOrEmpty(term))
        {
            return string.Empty;
        }

        return term
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
    }

    private static int CompareHits(SearchHit left, SearchHit right)
    {
        var timeCmp = Nullable.Compare(right.UpdatedAt, left.UpdatedAt);
        if (timeCmp != 0)
        {
            return timeCmp;
        }

        var titleCmp = StringComparer.OrdinalIgnoreCase.Compare(left.Title, right.Title);
        if (titleCmp != 0)
        {
            return titleCmp;
        }

        return left.EntityId.CompareTo(right.EntityId);
    }

    private static GlobalSearchResult Empty(string query) =>
        new(query, [], new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase), 0, false);
}
