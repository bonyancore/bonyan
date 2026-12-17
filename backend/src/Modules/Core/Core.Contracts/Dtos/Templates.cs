namespace Construction.Core.Contracts.Dtos;

public sealed record ApplyTemplateRequest(Guid TemplateId, ApplyTemplateOptions? Options = null);

/// <param name="ZoneIds">Limits zone-scoped items to these zones and everything beneath them.</param>
/// <param name="TradeIds">When given, exactly these trades of the template are applied.</param>
/// <param name="ZoneTypes">Zone types targeted by <c>per_zone_type_area</c> items; default <c>area</c>.</param>
public sealed record ApplyTemplateOptions(
    bool IncludeOptionalTrades = false,
    List<Guid>? ZoneIds = null,
    List<Guid>? TradeIds = null,
    List<string>? ZoneTypes = null);

public sealed record ApplyTemplateResult(
    Guid ApplyRunId, Guid ProjectId, Guid TemplateId,
    int Created, int Skipped, IReadOnlyList<ApplyTemplateWarning> Warnings);

public sealed record ApplyTemplateWarning(string Code, Guid TradeId, string TradeCode, string Scope);

public sealed record TradeSummary(
    Guid Id, string Code, string NameAr, string NameEn,
    string PrimaryUnitCode, string? SecondaryUnitCode, string? TypicalMeasureText,
    string DefaultProgressMethod, bool IsTimeRelated, bool IsOptional, bool IsEnabled, int SortOrder,
    Guid? DefaultCostCodeId, uint RowVersion);

/// <summary>A tenant trade. The code is the stable key used by cost codes and templates.</summary>
public sealed record CreateTradeRequest(
    string Code, string NameAr, string NameEn, string PrimaryUnitCode, string DefaultProgressMethod,
    string? SecondaryUnitCode = null, string? TypicalMeasureText = null,
    bool IsTimeRelated = false, bool IsOptional = false, int? SortOrder = null, Guid? DefaultCostCodeId = null);

/// <summary>Updates a tenant trade. The code cannot change. Send <c>isEnabled</c> to switch it on or off.</summary>
public sealed record UpdateTradeRequest(
    string NameAr, string NameEn, string PrimaryUnitCode, string DefaultProgressMethod, int SortOrder,
    string? SecondaryUnitCode = null, string? TypicalMeasureText = null,
    bool IsTimeRelated = false, bool IsOptional = false, bool? IsEnabled = null, Guid? DefaultCostCodeId = null);

public sealed record TemplateSummary(
    Guid Id, string Code, string NameAr, string NameEn,
    string? ProjectType, bool IsSystem, bool IsActive, uint RowVersion);

/// <summary>One trade inside a new or replaced template item list.</summary>
public sealed record TemplateItemInput(
    Guid TradeId, string Scope, bool IncludeByDefault = true,
    string? ProgressMethodOverride = null, string? CostCodeMode = null, int? SortOrder = null);

/// <summary>Creates a tenant template, optionally with its items.</summary>
public sealed record CreateTradeTemplateRequest(
    string Code, string NameAr, string NameEn, string? ProjectType = null,
    string? DescriptionAr = null, string? DescriptionEn = null,
    IReadOnlyList<TemplateItemInput>? Items = null);

/// <summary>Edits a template header. The code and the system flag cannot change. Send <c>isActive</c> to switch it on or off.</summary>
public sealed record UpdateTradeTemplateRequest(
    string NameAr, string NameEn, string? ProjectType = null,
    string? DescriptionAr = null, string? DescriptionEn = null, bool? IsActive = null);

/// <summary>Replaces every item of a template in one call.</summary>
public sealed record ReplaceTemplateItemsRequest(IReadOnlyList<TemplateItemInput> Items);

public sealed record TemplateItemSummary(
    Guid Id, Guid TradeId, string TradeCode, string TradeNameAr, string TradeNameEn,
    string Scope, bool IncludeByDefault, bool IsOptionalTrade,
    string? ProgressMethodOverride, string CostCodeMode, int SortOrder);

public sealed record TemplateDetail(
    Guid Id, string Code, string NameAr, string NameEn,
    string? ProjectType, string? DescriptionAr, string? DescriptionEn,
    bool IsSystem, bool IsActive,
    IReadOnlyList<TemplateItemSummary> Items);

public sealed record SetupStepSummary(
    string StepKey, string Status,
    DateTimeOffset? CompletedAt,
    string? SkipReason = null);

public sealed record SkipSetupStepRequest(string Reason);

public sealed record ReadinessSummary(
    bool CanActivate, bool HasBlockers,
    List<ReadinessCheckResult> Checks);

public sealed record ReadinessCheckResult(
    string CheckKey, string StepKey, string Severity, string Result,
    string MessageCode, bool IsBlocker);

/// <param name="SeedName">units, trades, cost_codes or trade_templates; empty runs all of them.</param>
public sealed record RunSeedRequest(string? SeedName = null);

public sealed record SeedRunResult(
    string SeedName, int SeedVersion, int Inserted, int Updated, int SkippedCustomized);
