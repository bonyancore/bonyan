namespace Construction.Contracts.Contracts;

/// <summary>
/// Read port implemented by Cash so Contracts can show the receivable and collection
/// state for a certified payment application without querying Cash tables directly (G14).
/// </summary>
public interface IPaymentApplicationReceivableQuery
{
    Task<IReadOnlyDictionary<Guid, PaymentApplicationReceivableInfo>> GetByApplicationIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> applicationIds,
        CancellationToken ct = default);
}

public sealed record PaymentApplicationReceivableInfo(
    Guid ReceivableId,
    Guid ApplicationId,
    bool Received,
    DateOnly? ReceivedDate,
    decimal? ReceivedAmountBase);

/// <summary>Fallback used when the Cash module is not registered.</summary>
public sealed class NullPaymentApplicationReceivableQuery : IPaymentApplicationReceivableQuery
{
    private static readonly IReadOnlyDictionary<Guid, PaymentApplicationReceivableInfo> Empty =
        new Dictionary<Guid, PaymentApplicationReceivableInfo>();

    public Task<IReadOnlyDictionary<Guid, PaymentApplicationReceivableInfo>> GetByApplicationIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> applicationIds,
        CancellationToken ct = default) => Task.FromResult(Empty);
}
