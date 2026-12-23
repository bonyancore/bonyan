using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Contracts.Core.Application;

public interface IGuaranteeService
{
    Task<Result<GuaranteeDto>> GetAsync(
        Guid id,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<GuaranteeListResponse>> ListAsync(
        Guid actorId,
        Guid? contractId,
        string? status,
        string? guaranteeType,
        DateOnly? expiryDateLte,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<GuaranteeDto>> CreateAsync(
        Guid actorId,
        CreateGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<GuaranteeDto>> UpdateAsync(
        Guid id,
        Guid actorId,
        uint expectedRowVersion,
        UpdateGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<GuaranteeDto>> RenewAsync(
        Guid id,
        Guid actorId,
        RenewGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<GuaranteeDto>> ReleaseAsync(
        Guid id,
        Guid actorId,
        ReleaseGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<GuaranteeDto>> CallAsync(
        Guid id,
        Guid actorId,
        CallGuaranteeRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<uint?> GetRowVersionAsync(Guid id, CancellationToken ct = default);
}
