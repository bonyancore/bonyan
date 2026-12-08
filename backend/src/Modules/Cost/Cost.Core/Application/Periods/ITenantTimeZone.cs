namespace Construction.Cost.Core.Application.Periods;

/// <summary>
/// The tenant's time zone, as the period logic needs it. Declared here so the domain and the
/// infrastructure do not reach into Platform's tenancy model directly; the implementation reads the
/// real <c>Tenant.TimeZone</c>.
/// </summary>
public interface ITenantTimeZone
{
    /// <summary>
    /// The IANA time-zone id of the active tenant (for example <c>Africa/Cairo</c>). Falls back to
    /// <c>Africa/Cairo</c> when the tenant has no value, which is the platform default.
    /// </summary>
    Task<string> GetTimeZoneIdAsync(CancellationToken cancellationToken = default);
}
