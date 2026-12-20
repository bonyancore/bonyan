namespace Construction.Contracts.Contracts.Dtos;

public sealed record MeasurementLineDto(
    Guid Id,
    Guid SheetId,
    Guid BoqItemId,
    string ItemNo,
    string? DescriptionAr,
    string? DescriptionEn,
    string UnitCode,
    decimal PreviousQty,
    decimal CurrentQty,
    decimal CumulativeQty,
    decimal? SuggestedQty,
    IReadOnlyList<Guid>? SourceFactIds,
    bool IsCorrection,
    string? CorrectionReason,
    bool IsVerified,
    bool OverBoq,
    string? Notes,
    uint RowVersion);

public sealed record MeasurementSheetDto(
    Guid Id,
    Guid TenantId,
    Guid ContractId,
    string SheetNumber,
    int PeriodNo,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string Status,
    Guid? VerifiedBy,
    DateTimeOffset? VerifiedAt,
    Guid? LockedByApplicationId,
    uint RowVersion,
    IReadOnlyList<MeasurementLineDto>? Lines = null);

public sealed record MeasurementSheetRevisionDto(
    Guid Id,
    Guid SheetId,
    string Action,
    Guid? ActorId,
    DateTimeOffset OccurredAt,
    string? PreviousStatus,
    string? NewStatus,
    string? Details);

public sealed record CreateMeasurementSheetRequest(DateOnly PeriodEnd);

public sealed record UpdateMeasurementLineRequest(
    decimal CurrentQty,
    bool IsCorrection = false,
    string? CorrectionReason = null,
    string? Notes = null);

public sealed record VerifyMeasurementSheetRequest(IReadOnlyList<Guid>? VerifiedLineIds = null);

public sealed record ApplySuggestionsRequest(IReadOnlyList<Guid>? LineIds = null);
