namespace Construction.Platform.Core.Application.Identity;

/// <summary>
/// Minimal owner identifiers used only to choose the PLT-233 refresh rate-limit partition.
/// This lookup never decides token validity, expiry, revocation, rotation, or reuse.
/// </summary>
public sealed record RefreshTokenOwner(Guid TenantId, Guid UserId);

/// <summary>
/// Read-only, narrowly scoped refresh-token owner lookup (PLT-233).
/// Returns the owner for any matching token record, regardless of token state.
/// </summary>
public interface IRefreshTokenOwnerLookup
{
    Task<RefreshTokenOwner?> FindOwnerAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);
}
