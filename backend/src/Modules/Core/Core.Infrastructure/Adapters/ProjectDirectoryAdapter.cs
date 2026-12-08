using Construction.Core.Contracts;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class ProjectDirectoryAdapter(CoreDbContext db) : IProjectDirectory
{
    public async Task<Result<ProjectInfo>> ValidateActiveAsync(Guid projectId, CancellationToken ct = default)
    {
        var project = await db.Projects.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == projectId, ct).ConfigureAwait(false);

        if (project is null)
            return Result.Failure<ProjectInfo>(Error.NotFound(
                CoreErrorCodes.ProjectNotFound, "Project not found."));

        // New work (requests, costs, schedules) is accepted while the project is being set up or running.
        // Closed and cancelled projects are final; draft, on-hold and closing ones are not taking new work.
        return project.Status switch
        {
            ProjectStatus.Setup or ProjectStatus.Active => Result.Success(ToInfo(project)),
            ProjectStatus.Closed or ProjectStatus.Cancelled => Result.Failure<ProjectInfo>(Error.Validation(
                CoreErrorCodes.ProjectClosed, "The project is closed or cancelled.")),
            _ => Result.Failure<ProjectInfo>(Error.Validation(
                CoreErrorCodes.ProjectNotActive, "The project is not accepting new work in its current status.")),
        };
    }

    public async Task<bool> ExistsAsync(Guid projectId, CancellationToken ct = default)
        => await db.Projects.AnyAsync(p => p.Id == projectId, ct).ConfigureAwait(false);

    private static ProjectInfo ToInfo(Project p) =>
        new(p.Id, p.Code, p.Status.ToDbValue(), p.ContractCurrency);
}
