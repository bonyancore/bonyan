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
    DateOnly ActualStartDate, string? Reason = null, bool Override = false);

public sealed record CloseProjectRequest(
    DateOnly ActualEndDate, string? Reason = null, bool Override = false);

public sealed record UpdateProjectRequest(
    string? NameAr = null, string? NameEn = null,
    Guid? ClientPartyId = null, Guid? ConsultantPartyId = null,
    string? ContractType = null, decimal? ContractValueAmount = null,
    bool? ContractValueIncludesVat = null, Guid? VatTaxCodeId = null,
    string? Address = null, string? City = null, string? Governorate = null,
    DateOnly? PlannedStartDate = null, DateOnly? PlannedEndDate = null,
    decimal? GrossFloorAreaM2 = null, string? SiteTimezone = null,
    decimal? Latitude = null, decimal? Longitude = null,
    bool? SiteRolesSeeCosts = null);

/// <summary>
/// Full project record. <c>ContractValueAmount</c> is null for callers that may not see costs
/// (Spec 02 §4.2.1: hidden from site roles).
/// </summary>
public sealed record ProjectDetail(
    Guid Id, string Code, string NameAr, string? NameEn,
    string Status, string ProjectType, string ContractCurrency,
    Guid? ClientPartyId, Guid? ConsultantPartyId,
    string? ContractType, decimal? ContractValueAmount, bool ContractValueIncludesVat,
    string? Address, string? City, string? Governorate,
    DateOnly? PlannedStartDate, DateOnly? PlannedEndDate,
    DateOnly? ActualStartDate, DateOnly? ActualEndDate,
    decimal? GrossFloorAreaM2, string SiteTimezone, string CountryCode,
    string OriginType, string CurrentSetupStep, Guid? TradeTemplateId,
    bool SiteRolesSeeCosts, uint RowVersion);

/// <summary>One page of a keyset-paged list. <c>NextCursor</c> is null on the last page.</summary>
public sealed record ProjectPage(IReadOnlyList<ProjectSummary> Items, string? NextCursor);
