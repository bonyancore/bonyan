namespace Construction.Core.Contracts.Queries;

public interface IZoneDirectory
{
    /// <summary>
    /// Returns true if the zone exists, belongs to the given project, and is active.
    /// Used by PLN-203 and WP create to validate zone_id at write time.
    /// </summary>
    Task<bool> IsActiveAsync(Guid projectId, Guid zoneId, CancellationToken ct = default);
}
