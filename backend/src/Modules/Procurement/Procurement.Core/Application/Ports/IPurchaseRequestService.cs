using Construction.Kernel;
using Construction.Procurement.Contracts;

namespace Construction.Procurement.Core.Application.Ports;

public interface IPurchaseRequestService
{
    Task<Result<PurchaseRequestDetails>> CreateAsync(
        Guid actorId,
        CreatePurchaseRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseRequestDetails>> GetAsync(
        Guid requestId,
        bool includePrices,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseRequestDetails>> SubmitAsync(
        Guid requestId,
        Guid actorId,
        bool includePrices,
        CancellationToken cancellationToken = default);
}
