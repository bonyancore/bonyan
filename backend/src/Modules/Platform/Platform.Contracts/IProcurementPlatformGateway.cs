using System.Data.Common;
using Construction.Kernel;

namespace Construction.Platform.Contracts;

/// <summary>
/// Enlists Platform numbering and approval writes in the purchase request's open,
/// tenant-scoped transaction. The caller owns commit and rollback.
/// </summary>
public interface IProcurementPlatformGateway
{
    const string RecordType = "procurement.purchase_request";

    Task<string> AllocatePurchaseRequestNumberAsync(
        DbConnection connection, DbTransaction transaction, Guid recordId,
        CancellationToken cancellationToken = default);

    Task<Result<Guid>> RequestPurchaseApprovalAsync(
        DbConnection connection, DbTransaction transaction, Guid actorId, Guid requestId,
        Guid projectId, decimal amount, string currency, CancellationToken cancellationToken = default);
}
