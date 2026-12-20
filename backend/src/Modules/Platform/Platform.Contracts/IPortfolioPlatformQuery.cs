using Construction.Platform.Contracts.Audit;

namespace Construction.Platform.Contracts;

public interface IPortfolioPlatformQuery
{
    Task<IReadOnlyList<PortfolioActivityRecord>> ListActivityAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid>? projectIds,
        DateTimeOffset from,
        DateTimeOffset to,
        int limit,
        CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, DateTimeOffset>> GetLastActivityByProjectAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid>? projectIds,
        CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, ProjectManagerRecord>> GetProjectManagersAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> projectIds,
        CancellationToken ct = default);
}

public sealed record PortfolioActivityRecord(
    Guid Id,
    DateTimeOffset At,
    string ModuleCode,
    string EntityType,
    Guid? EntityId,
    Guid? ProjectId,
    string Action,
    Guid? UserId);

public sealed record ProjectManagerRecord(string? NameAr, string? NameEn);