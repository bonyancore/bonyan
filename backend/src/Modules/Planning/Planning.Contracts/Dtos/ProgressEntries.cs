namespace Construction.Planning.Contracts.Dtos;

public sealed record CreateProgressEntryInput(Guid ActivityId, DateOnly EntryDate, decimal? QuantityDone,
    string? UnitCode, bool? MilestoneDone, IReadOnlyList<StageProgressInput>? Stages = null,
    IReadOnlyList<Guid>? PhotoFileIds = null, string? Reason = null);
public sealed record CorrectProgressEntryInput(DateOnly? EntryDate, decimal? QuantityDone, string? UnitCode,
    bool? MilestoneDone, IReadOnlyList<StageProgressInput>? Stages, string Reason);
public sealed record BulkVerifyProgressInput(IReadOnlyList<Guid> Ids);
public sealed record StageProgressInput(Guid StageId, decimal PctDone);
public sealed record StageProgressDto(Guid StageId, decimal WeightPct, decimal PctDone);
public sealed record VerifyProgressEntryInput(decimal? VerifiedQty);
public sealed record RejectProgressEntryInput(string Reason);
public sealed record ProgressEntryDto(Guid Id, string EntryNo, Guid ProjectId, Guid WorkPackageId,
    Guid ActivityId, Guid? ZoneId, DateOnly EntryDate, string Method, decimal? QuantityDone,
    decimal? CumulativeQuantity, string? UnitCode, decimal ReportedPct, decimal? VerifiedQty,
    decimal? VerifiedPct, string Status, Guid EnteredBy, Guid? VerifiedBy, string? Reason,
    int Version, uint RowVersion, IReadOnlyList<StageProgressDto>? Stages = null,
    Guid? SupersedesProgressRecordId = null, bool AutoVerified = false,
    IReadOnlyList<Guid>? PhotoFileIds = null);
