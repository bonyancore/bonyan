using System.Text.Json.Serialization;

namespace Construction.Reporting.Contracts.Dtos;

/// <summary>Percentages are fractions (0.4 = 40%). A null figure means its source has nothing yet.</summary>
public sealed record ProjectDashboardDto(
    Guid ProjectId,
    string Code,
    string NameAr,
    string Status,
    DateOnly AsOf,
    decimal? PlannedPct,
    decimal? ActualPct,
    int TradesLate,
    int TradesAtRisk,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProjectCostDto? Cost,
    ProcurementPipelineDto? ProcurementPipeline = null);

public sealed record ProcurementPipelineDto(
    int Requested,
    int Ordered,
    int Delivered,
    int Invoiced);

/// <summary>Omitted altogether without <c>reporting.dashboard.view_cost</c> (BR-RPT-07).</summary>
public sealed record ProjectCostDto(
    string Currency, decimal? Budget, decimal? Committed, decimal? Accrued, decimal? Invoiced, decimal? Paid,
    decimal? Cpi, decimal? Spi, decimal? Eac, decimal? Overrun);

public sealed record TradeScorecardRowDto(
    Guid WorkPackageId,
    string? Code,
    string? NameAr,
    string Status,
    IReadOnlyList<string> StatusReasons,
    decimal? PlannedPct,
    decimal? ActualPct,
    Guid? ZoneId = null,
    string? ZoneCode = null,
    string? ZoneName = null,
    string? DefaultUnitCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TradeCostDto? Cost = null);

public sealed record TradeCostDto(
    decimal? Budget, decimal? Committed, decimal? Accrued, decimal? Invoiced, decimal? Paid,
    decimal? Pv, decimal? Ev, decimal? Cpi, decimal? Spi, decimal? Eac, decimal? Overrun);
