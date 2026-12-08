using Construction.Kernel;

namespace Construction.Core.Contracts.Queries;

/// <summary>
/// Project lookup for the other modules, so they validate a project id without touching CoreDbContext.
/// Work packages have their own lookup, <see cref="IWorkPackageDirectory"/>.
/// </summary>
public interface IProjectDirectory
{
    /// <summary>
    /// Ok when the project exists for the current tenant and accepts new work (not draft, closed or cancelled).
    /// Fails with <c>core.project_not_found</c> or <c>core.project_closed</c> / <c>core.project_not_active</c>.
    /// </summary>
    Task<Result<ProjectInfo>> ValidateActiveAsync(Guid projectId, CancellationToken ct = default);

    Task<bool> ExistsAsync(Guid projectId, CancellationToken ct = default);
}

public sealed record ProjectInfo(Guid Id, string Code, string Status, string ContractCurrency);
