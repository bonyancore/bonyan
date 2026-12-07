namespace Construction.Core.Core.Domain.Projects;

/// <summary>The six steps of the project setup wizard (Spec 02 §4.2.3).</summary>
public static class SetupSteps
{
    public const string Details = "details";
    public const string Template = "template";
    public const string BoqBudget = "boq_budget";
    public const string Schedule = "schedule";
    public const string Team = "team";
    public const string Review = "review";

    public static readonly IReadOnlyList<string> All =
        [Details, Template, BoqBudget, Schedule, Team, Review];
}

/// <summary>
/// Values for <see cref="Project.UpdateDetails"/>. A null property means "leave unchanged".
/// </summary>
public sealed record ProjectDetailsUpdate
{
    public string? NameAr { get; init; }
    public string? NameEn { get; init; }
    public Guid? ClientPartyId { get; init; }
    public Guid? ConsultantPartyId { get; init; }
    public ContractType? ContractType { get; init; }
    public decimal? ContractValueAmount { get; init; }
    public bool? ContractValueIncludesVat { get; init; }
    public Guid? VatTaxCodeId { get; init; }
    public string? Address { get; init; }
    public string? City { get; init; }
    public string? Governorate { get; init; }
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
    public DateOnly? PlannedStartDate { get; init; }
    public DateOnly? PlannedEndDate { get; init; }
    public decimal? GrossFloorAreaM2 { get; init; }
    public string? SiteTimezone { get; init; }
    public bool? SiteRolesSeeCosts { get; init; }
}
