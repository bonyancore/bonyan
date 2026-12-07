namespace Construction.Core.Contracts.Dtos;

public sealed record ApplyTemplateRequest(
    Guid TemplateId,
    List<Guid>? ZoneIds = null,
    List<Guid>? TradeIds = null,
    bool IncludeOptionalTrades = false);

public sealed record ApplyTemplateResult(
    Guid ProjectId, Guid TemplateId,
    int CreatedWpCount, int SkippedWpCount);

public sealed record TradeSummary(
    Guid Id, string Code, string NameAr, string NameEn,
    string PrimaryUnitCode, string DefaultProgressMethod,
    bool IsOptional, bool IsActive);

public sealed record TemplateSummary(
    Guid Id, string Code, string NameAr, string NameEn,
    string? ProjectType, bool IsSystem, bool IsActive);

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
    DateTimeOffset? CompletedAt);

public sealed record ReadinessSummary(
    bool CanActivate, bool HasBlockers,
    List<ReadinessCheckResult> Checks);

public sealed record ReadinessCheckResult(
    string CheckKey, string Severity, string Result,
    string MessageCode, bool IsBlocker);
