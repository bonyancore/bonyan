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

    Task<Result<PurchaseRequestListPage>> ListAsync(
        Guid projectId,
        string? status,
        string? priority,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? search,
        int page,
        int pageSize,
        bool includePrices,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseRequestDetails>> SubmitAsync(
        Guid requestId,
        Guid actorId,
        bool includePrices,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseRequestDetails>> UpdateAsync(
        Guid requestId,
        Guid actorId,
        UpdatePurchaseRequest request,
        bool includePrices,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseRequestDetails>> CancelAsync(
        Guid requestId,
        Guid actorId,
        CancelPurchaseRequest request,
        bool includePrices,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseRequestDetails>> ClearDuplicateAsync(
        Guid requestId,
        Guid itemId,
        Guid actorId,
        ClearPurchaseRequestDuplicate request,
        bool includePrices,
        CancellationToken cancellationToken = default);
}
