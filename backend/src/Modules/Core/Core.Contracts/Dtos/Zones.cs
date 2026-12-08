namespace Construction.Core.Contracts.Dtos;

public sealed record CreateZoneRequest(
    Guid ProjectId,
    string Code,
    string NameAr,
    string ZoneType,
    int SortOrder,
    Guid? ParentId = null,
    string? NameEn = null,
    int? LevelNo = null,
    decimal? GrossAreaM2 = null);

public sealed record ZoneSummary(
    Guid Id,
    Guid ProjectId,
    Guid? ParentId,
    string Code,
    string NameAr,
    string? NameEn,
    string ZoneType,
    string Status,
    string Path,
    int Depth,
    int SortOrder,
    int? LevelNo,
    decimal? GrossAreaM2,
    uint RowVersion);

public sealed record RenameZoneRequest(string NameAr, string? NameEn = null);

public sealed record MoveZoneRequest(Guid? NewParentId, int SortOrder);

/// <summary>
/// <c>Floors</c> counts the floors above the ground floor (F0 is always created).
/// <c>{n}</c> in <c>NamePattern</c> is replaced by B1, F0, F1, RF.
/// </summary>
public sealed record GenerateFloorsRequest(
    Guid BuildingZoneId, int Basements, int Floors, bool Roof = false, string? NamePattern = null);
