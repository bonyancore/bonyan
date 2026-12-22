namespace Construction.Contracts.Contracts;

/// <summary>
/// Read port implemented by Cash so Contracts can show the receivable and collection
/// state for an approved retention release without querying Cash tables directly (G15).
/// </summary>
public interface IRetentionReleaseReceivableQuery
{
    Task<IReadOnlyDictionary<Guid, RetentionReleaseReceivableInfo>> GetByReleaseIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> releaseIds,
        CancellationToken ct = default);
}

public sealed record RetentionReleaseReceivableInfo(
    Guid ReceivableId,
    Guid ReleaseId,
    bool Received,
    DateOnly? ReceivedDate,
    decimal? ReceivedAmountBase);

/// <summary>Fallback used when the Cash module is not registered.</summary>
public sealed class NullRetentionReleaseReceivableQuery : IRetentionReleaseReceivableQuery
{
    private static readonly IReadOnlyDictionary<Guid, RetentionReleaseReceivableInfo> Empty =
        new Dictionary<Guid, RetentionReleaseReceivableInfo>();

    public Task<IReadOnlyDictionary<Guid, RetentionReleaseReceivableInfo>> GetByReleaseIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> releaseIds,
        CancellationToken ct = default) => Task.FromResult(Empty);
}
