namespace Construction.Planning.Contracts;

/// <summary>
/// Read-only link from a Planning site request to the Procurement purchase request created
/// from it (via the <c>planning.site_request.confirmed.v1</c> integration event).
/// Planning never queries Procurement tables directly; Procurement implements this port.
/// </summary>
public interface ISiteRequestPurchaseRequestQuery
{
    Task<Guid?> GetPurchaseRequestIdAsync(Guid siteRequestId, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, Guid>> GetPurchaseRequestIdsAsync(
        IReadOnlyCollection<Guid> siteRequestIds, CancellationToken ct = default);
}

public sealed class NullSiteRequestPurchaseRequestQuery : ISiteRequestPurchaseRequestQuery
{
    public Task<Guid?> GetPurchaseRequestIdAsync(Guid siteRequestId, CancellationToken ct = default) =>
        Task.FromResult<Guid?>(null);

    public Task<IReadOnlyDictionary<Guid, Guid>> GetPurchaseRequestIdsAsync(
        IReadOnlyCollection<Guid> siteRequestIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(new Dictionary<Guid, Guid>());
}