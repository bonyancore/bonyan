using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

/// <summary>
/// Filters and keyset position of the project list. <c>VisibleProjectIds</c> is the caller's project
/// membership scope (BR-PLT-13); null means every project of the tenant.
/// </summary>
public sealed record ProjectListQuery(
    string? Status = null,
    string? ProjectType = null,
    Guid? ClientPartyId = null,
    string? Q = null,
    IReadOnlySet<Guid>? VisibleProjectIds = null,
    string? Cursor = null,
    int Limit = 50);

public interface IProjectService
{
    Task<Result<ProjectPage>> ListAsync(ProjectListQuery query, CancellationToken ct = default);

    /// <summary>Full project record. The contract value is omitted when <paramref name="includeContractValue"/> is false.</summary>
    Task<Result<ProjectDetail>> GetDetailAsync(
        Guid id, bool includeContractValue, CancellationToken ct = default);

    Task<Result<ProjectDetail>> UpdateAsync(
        Guid id, Guid actorId, UpdateProjectRequest request,
        uint? expectedRowVersion = null,
        bool includeContractValue = true,
        CancellationToken ct = default);

    /// <summary>draft -> setup. Needs a client and planned dates (BR-COR-11).</summary>
    Task<Result<ProjectSummary>> StartSetupAsync(
        Guid id, Guid actorId,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> CreateAsync(
        Guid actorId, CreateProjectRequest request,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<ProjectSummary>> ActivateAsync(
        Guid id, Guid actorId, ActivateProjectRequest request,
        uint? expectedRowVersion = null,
        bool mayOverrideBlockers = false,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> HoldAsync(
        Guid id, Guid actorId, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> ResumeAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> BeginClosingAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> CloseAsync(
        Guid id, Guid actorId, DateOnly actualEndDate, string? reason,
        uint? expectedRowVersion = null,
        bool overrideBlockers = false,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> ReopenAsync(
        Guid id, Guid actorId, string reason,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);

    Task<Result<ProjectSummary>> CancelAsync(
        Guid id,
        uint? expectedRowVersion = null,
        CancellationToken ct = default);
}