namespace Construction.Closeout.Contracts.Dtos;

public sealed record PunchItemDto(
    Guid Id,
    string PunchNo,
    Guid ProjectId,
    Guid? WorkPackageId,
    string Title,
    string? Description,
    string Severity,
    bool IsCritical,
    string Phase,
    string Status,
    string? ClosureKind,
    DateTimeOffset? ClosedAt,
    Guid? ClosedBy,
    DateTimeOffset CreatedAt,
    uint RowVersion);

public sealed record RaisePunchItemRequest(
    Guid ProjectId,
    Guid? WorkPackageId,
    string Title,
    string? Description,
    string Severity,
    bool IsCritical,
    string Phase);

public sealed record ClosePunchItemRequest(string? ClosureKind);

public sealed record CompleteHandoverRequest(
    Guid ProjectId,
    Guid? ContractId,
    string HandoverType,
    DateOnly HandoverCompletedOn,
    int OpenCriticalCount,
    int OpenCount);

public sealed record HandoverPackageDto(
    Guid Id,
    string PackageNo,
    Guid ProjectId,
    Guid? ContractId,
    string HandoverType,
    DateOnly HandoverCompletedOn,
    int OpenCriticalCount,
    int OpenCount,
    DateTimeOffset CreatedAt);
