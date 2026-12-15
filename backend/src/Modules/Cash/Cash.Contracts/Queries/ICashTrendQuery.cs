namespace Construction.Cash.Contracts.Queries;

/// <summary>
/// Balance of received receivables minus paid payables at weekly dates. An empty list means
/// chronicle has no settled cash records yet.
/// </summary>
public interface ICashTrendQuery
{
    Task<IReadOnlyList<decimal>> GetBalanceAsync(
        Guid projectId, IReadOnlyList<DateOnly> asOfDates, CancellationToken cancellationToken = default);
}
