using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Contracts.Core.Application;

public interface IContractService
{
    Task<Result<IReadOnlyList<ContractSummaryDto>>> ListAsync(
        Guid actorId,
        Guid? projectId,
        string? status,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> GetAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<IReadOnlyList<ContractVersionDto>>> ListVersionsAsync(
        Guid actorId,
        Guid contractId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> CreateAsync(
        Guid actorId,
        CreateContractRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> UpdateHeaderAsync(
        Guid contractId,
        Guid actorId,
        UpdateContractHeaderRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractVersionDto>> UpdateVersionAsync(
        Guid contractId,
        Guid versionId,
        Guid actorId,
        UpdateContractVersionRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> SignAsync(
        Guid contractId,
        Guid actorId,
        SignContractRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> SignAmendmentAsync(
        Guid contractId,
        Guid versionId,
        Guid actorId,
        SignContractRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> StartAmendmentAsync(
        Guid contractId,
        Guid actorId,
        StartAmendmentRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> ActivateAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> StartAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> ResumeAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> SuspendAsync(
        Guid contractId,
        Guid actorId,
        ContractActionRequest? request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> CompleteAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> TerminateAsync(
        Guid contractId,
        Guid actorId,
        ContractActionRequest request,
        bool includeAmounts,
        CancellationToken ct = default);

    Task<Result<ContractDetailDto>> CloseAsync(
        Guid contractId,
        Guid actorId,
        bool includeAmounts,
        CancellationToken ct = default);
}
