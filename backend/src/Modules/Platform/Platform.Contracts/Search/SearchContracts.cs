namespace Construction.Platform.Contracts.Search;

/// <summary>
/// Bounded query parameters for tenant-scoped global search (PLT-217 / PLT-223).
/// </summary>
public sealed record SearchQuery(
    string Query,
    int PerProviderLimit = SearchQueryLimits.DefaultPerProviderLimit,
    string? Module = null,
    Guid? ProjectId = null);

public static class SearchQueryLimits
{
    public const int MinQueryLength = 2;
    public const int MaxQueryLength = 200;
    public const int DefaultPerProviderLimit = 10;
    public const int MaxPerProviderLimit = 20;
    public const int MaxTotalResults = 50;
}

/// <summary>
/// Normalized search hit returned by a module <see cref="ISearchProvider"/>.
/// </summary>
public sealed record SearchHit(
    string Module,
    string EntityType,
    Guid EntityId,
    string Title,
    string? Subtitle,
    string? Code,
    string Link,
    Guid? ProjectId = null,
    DateTimeOffset? UpdatedAt = null);

/// <summary>
/// Aggregated global search response across visible modules.
/// </summary>
public sealed record GlobalSearchResult(
    string Query,
    IReadOnlyList<SearchHit> Items,
    IReadOnlyDictionary<string, int> CountsByModule,
    int TotalCount,
    bool Truncated);

/// <summary>
/// Module-owned search provider implemented by each module without cross-schema queries.
/// Implementations must enforce tenant, permission, and project visibility scoping.
/// </summary>
public interface ISearchProvider
{
    string Module { get; }

    Task<IReadOnlyList<SearchHit>> SearchAsync(
        Guid tenantId,
        Guid actorId,
        SearchQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Cross-module tenant-scoped global search service.
/// </summary>
public interface IGlobalSearchService
{
    Task<GlobalSearchResult> SearchAsync(
        Guid tenantId,
        Guid actorId,
        SearchQuery query,
        CancellationToken cancellationToken = default);
}
