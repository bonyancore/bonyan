using Construction.Kernel;
using Construction.Procurement.Contracts;

namespace Construction.Procurement.Core.Application.Ports;

public interface ISupplierProfileService
{
    Task<Result<IReadOnlyList<SupplierProfileSummary>>> ListAsync(
        string? status,
        string? query,
        CancellationToken cancellationToken = default);

    Task<Result<SupplierProfileDetails>> GetAsync(
        Guid partyId,
        CancellationToken cancellationToken = default);

    Task<Result<SupplierProfileDetails>> UpdateAsync(
        Guid partyId,
        UpdateSupplierProfile? request,
        CancellationToken cancellationToken = default);

    Task<Result<SupplierProfileDetails>> ChangeStatusAsync(
        Guid partyId,
        ChangeSupplierStatus? request,
        CancellationToken cancellationToken = default);
}
