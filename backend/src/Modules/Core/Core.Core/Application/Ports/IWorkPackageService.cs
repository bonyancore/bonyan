using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

/// <summary>
/// Filters and keyset position of the work package list. <c>VisibleProjectIds</c> is the caller's
/// project membership scope; null means every project of the tenant.
/// </summary>
public sealed record WorkPackageListQuery(
    Guid? ProjectId = null,
    string? Status = null,
    Guid? TradeId = null,
    IReadOnlySet<Guid>? VisibleProjectIds = null,
    string? Cursor = null,
    int Limit = 50);

public interface IWorkPackageService
{
    Task<Result<WorkPackageCostCodesResponse>> SetCostCodesAsync(
        Guid id,
        Guid actorId,
        SetWorkPackageCostCodesRequest request,
        CancellationToken ct = default);

    Task<IReadOnlyList<BulkWorkPackageResult>> CreateBulkAsync(
        Guid actorId,
        IReadOnlyList<CreateWorkPackageRequest> requests,
        CancellationToken ct = default);

    Task<Result<WorkPackagePage>> ListAsync(WorkPackageListQuery query, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> UpdateAsync(
        Guid id, Guid actorId, UpdateWorkPackageRequest request,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> CreateAsync(
        Guid actorId, CreateWorkPackageRequest request,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> ActivateAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> HoldAsync(
        Guid id, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> ResumeAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> CompleteAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> ReopenAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> ArchiveAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<WorkPackageSummary>> UnarchiveAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);
}