namespace Construction.Core.Contracts.Dtos;

public sealed record CreateProjectRequest(
    string NameAr, string ProjectType, string ContractCurrency,
    string? NameEn = null, Guid? ClientPartyId = null,
    DateOnly? PlannedStartDate = null, DateOnly? PlannedEndDate = null);

public sealed record ProjectSummary(
    Guid Id, string Code, string NameAr, string? NameEn,
    string Status, string ProjectType, string ContractCurrency,
    Guid? ClientPartyId, DateOnly? PlannedStartDate, DateOnly? PlannedEndDate,
    string OriginType, uint RowVersion);

public sealed record ProjectStateActionRequest(string? Reason = null);

public sealed record ActivateProjectRequest(
    DateOnly ActualStartDate, string? Reason = null);

public sealed record CloseProjectRequest(
    DateOnly ActualEndDate, string? Reason = null);