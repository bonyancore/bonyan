using Construction.Cash.Infrastructure.Persistence;
using Construction.Contracts.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Portfolio;

/// <summary>
/// Implements the Contracts read port so a payment application DTO can expose its receivable
/// and collection state without querying Cash tables directly (G14).
/// </summary>
internal sealed class PaymentApplicationReceivableQuery(CashDbContext db) : IPaymentApplicationReceivableQuery
{
    private const string PaymentApplicationSourceType = "payment_application";

    public async Task<IReadOnlyDictionary<Guid, PaymentApplicationReceivableInfo>> GetByApplicationIdsAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> applicationIds,
        CancellationToken ct = default)
    {
        if (applicationIds.Count == 0)
            return new Dictionary<Guid, PaymentApplicationReceivableInfo>();

        var idSet = applicationIds.ToHashSet();
        var rows = await db.Receivables
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId
                && r.SourceType == PaymentApplicationSourceType
                && idSet.Contains(r.SourceId))
            .Select(r => new PaymentApplicationReceivableInfo(
                r.Id,
                r.SourceId,
                r.Received,
                r.ReceivedDate,
                r.ReceivedAmountBase))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows
            .GroupBy(r => r.ApplicationId)
            .ToDictionary(g => g.Key, g => g.First());
    }
}
