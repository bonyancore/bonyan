namespace Construction.Core.Contracts.Queries;

/// <summary>The names a report shows, read from Core to fill a read model that missed the events.</summary>
public interface IProjectReportSource
{
    Task<ProjectReportInfo?> GetAsync(Guid projectId, CancellationToken ct = default);
}

public sealed record ProjectReportInfo(
    string Code, string NameAr, string Status, string ContractCurrency,
    IReadOnlyList<WorkPackageReportInfo> WorkPackages);

public sealed record WorkPackageReportInfo(Guid Id, string Code, string NameAr, bool IsArchived);
