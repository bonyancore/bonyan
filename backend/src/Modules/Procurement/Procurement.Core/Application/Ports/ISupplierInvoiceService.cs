using Construction.Kernel;
using Construction.Procurement.Contracts.Dtos;

namespace Construction.Procurement.Core.Application.Ports;

public interface ISupplierInvoiceService
{
    Task<Result<SupplierInvoiceDetails>> CreateAsync(Guid actorId, CreateSupplierInvoiceRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> UpdateAsync(Guid id, Guid actorId, UpdateSupplierInvoiceRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceListPage>> ListAsync(Guid projectId, Guid? purchaseOrderId, string? status,
        int page, int pageSize, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> GetAsync(Guid id, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> MatchAsync(Guid id, Guid actorId, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> DisputeAsync(Guid id, Guid actorId, DisputeSupplierInvoiceRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> PlaceOnHoldAsync(Guid id, Guid actorId, SupplierInvoiceReasonRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> ReleaseHoldAsync(Guid id, Guid actorId, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> RejectAsync(Guid id, Guid actorId, SupplierInvoiceReasonRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> CancelAsync(Guid id, Guid actorId, SupplierInvoiceReasonRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> SubmitAsync(Guid id, Guid actorId, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> ApplyApprovalOutcomeAsync(Guid id, Guid approvalInstanceId, bool approved,
        Guid actorId, string? reason, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> PostAsync(Guid id, Guid actorId, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> AcceptVarianceAsync(Guid id, Guid actorId,
        AcceptSupplierInvoiceVarianceRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> ResolveDisputeAsync(Guid id, Guid actorId,
        ResolveSupplierInvoiceDisputeRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> CreateCreditNoteAsync(Guid actorId, Guid originalInvoiceId,
        CreateSupplierInvoiceAdjustmentRequest request, CancellationToken ct = default);
    Task<Result<SupplierInvoiceDetails>> CreateDebitNoteAsync(Guid actorId, Guid originalInvoiceId,
        CreateSupplierInvoiceAdjustmentRequest request, CancellationToken ct = default);
}
