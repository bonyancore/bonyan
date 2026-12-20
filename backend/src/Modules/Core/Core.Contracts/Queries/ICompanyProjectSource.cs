namespace Construction.Core.Contracts.Queries;

public interface ICompanyProjectSource
{
    Task<string> GetBaseCurrencyAsync(CancellationToken ct = default);

    Task<IReadOnlyList<CompanyProjectRecord>> ListProjectsAsync(
        IReadOnlyCollection<Guid>? visibleProjectIds,
        string? status,
        string? search,
        CancellationToken ct = default);
}

public sealed record CompanyProjectRecord(
    Guid Id,
    string Code,
    string NameAr,
    string? NameEn,
    string Status,
    string ProjectType,
    string ContractCurrency,
    decimal? ContractValueAmount,
    string? ClientNameAr,
    string? ClientNameEn,
    string? City,
    string? Governorate,
    DateOnly? PlannedStartDate,
    DateOnly? PlannedEndDate,
    DateTimeOffset? UpdatedAt);