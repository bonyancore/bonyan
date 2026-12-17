namespace Construction.Core.Contracts.Queries;

/// <summary>The names a report shows, read from Core to fill a read model that missed the events.</summary>
public interface IProjectReportSource
{
    Task<ProjectReportInfo?> GetAsync(Guid projectId, CancellationToken ct = default);
}

public sealed record ProjectReportInfo(
    string Code, string NameAr, string Status, string ContractCurrency,
    IReadOnlyList<WorkPackageReportInfo> WorkPackages,
    IReadOnlyList<CostCodeReportInfo> CostCodes,
    IReadOnlyList<ZoneReportInfo> Zones,
    IReadOnlyList<string> Units);

public sealed record WorkPackageReportInfo(Guid Id, string Code, string NameAr, bool IsArchived, Guid? ZoneId, string? DefaultUnitCode);

public sealed record CostCodeReportInfo(Guid Id, string Code, string NameAr, string? Category, bool IsPostable);

public sealed record ZoneReportInfo(Guid Id, string Code, string NameAr, string ZoneType);
