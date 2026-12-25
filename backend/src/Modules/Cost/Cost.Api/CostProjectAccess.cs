using Construction.Kernel;
using Construction.Platform.Contracts.Identity;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Http;

namespace Construction.Cost.Api;

/// <summary>
/// Shared <see cref="IProjectContext"/> enforcement helpers for Cost endpoints (CST-207 / CST-222),
/// matching Procurement's project-access pattern (404 when not a member / foreign tenant, 403 when
/// project role narrowing denies the required permission).
/// </summary>
internal static class CostProjectAccess
{
    public static async Task<IResult?> EnsureProjectAsync(
        IProjectContext projects,
        Guid projectId,
        bool isWrite,
        string permission,
        CancellationToken cancellationToken)
    {
        if (projectId == Guid.Empty)
        {
            return null;
        }

        var access = await projects
            .EnsureAccessAsync(projectId, isWrite, permission, cancellationToken)
            .ConfigureAwait(false);
        return access.IsFailure ? FromError(access.Error) : null;
    }

    public static async Task<IResult?> EnsureResourceAsync(
        IProjectContext projects,
        Func<CancellationToken, Task<Guid?>> lookupProjectId,
        bool isWrite,
        string permission,
        CancellationToken cancellationToken)
    {
        var projectId = await lookupProjectId(cancellationToken).ConfigureAwait(false);
        if (projectId is not { } pid)
        {
            return FromError(Error.NotFound("platform.not_found", "platform.error.not_found"));
        }

        var access = await projects
            .EnsureAccessAsync(pid, isWrite, permission, cancellationToken)
            .ConfigureAwait(false);
        return access.IsFailure ? FromError(access.Error) : null;
    }

    private static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
