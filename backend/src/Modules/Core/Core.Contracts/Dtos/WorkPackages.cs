namespace Construction.Core.Contracts.Dtos;

public sealed record CreateWorkPackageRequest(
    Guid ProjectId, Guid TradeId, string NameAr, string NameEn,
    string ProgressMethod, bool IsTimeRelated,
    Guid? ZoneId = null, Guid? ParentId = null,
    string? DefaultUnitCode = null, Guid? ResponsibleUserId = null);

public sealed record WorkPackageSummary(
    Guid Id, Guid ProjectId, Guid TradeId, Guid? ZoneId, Guid? ParentId,
    string Code, string NameAr, string NameEn, string Status,
    string ProgressMethod, bool IsTimeRelated, uint RowVersion);

public sealed record WorkPackageStateActionRequest(string? Reason = null);