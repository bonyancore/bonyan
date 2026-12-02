using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Modules;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class WorkPackageEndpoints
{
    public static IEndpointRouteBuilder MapWorkPackageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core/work-packages")
            .WithTags("Core Work Packages")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // POST /api/v1/core/work-packages - Create Work Package
        group.MapPost("", async (
                HttpContext httpContext,
                IWorkPackageService service,
                CreateWorkPackageRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);
                
                return result.IsSuccess 
                    ? Results.Created($"/api/v1/core/work-packages/{result.Value.Id}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("CreateWorkPackage")
            .WithSummary("Create a new work package")
            .WithDescription("Creates a new work package under a project. Requires core.work_package.manage permission.");

        // GET /api/v1/core/work-packages/{id} - Get Work Package
        group.MapGet("/{id:guid}", async (
                IWorkPackageService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageView)
            .WithName("GetWorkPackage")
            .WithSummary("Get work package details")
            .WithDescription("Retrieves work package details by ID. Requires core.work_package.view permission.");

        // POST /api/v1/core/work-packages/{id}/activate - Activate Work Package
        group.MapPost("/{id:guid}/activate", async (
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!ifMatch.TryGetRowVersion(out var expectedVersion))
                {
                    return Results.BadRequest(new { error = "If-Match header with RowVersion is required." });
                }

                var result = await service.ActivateAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("ActivateWorkPackage")
            .WithSummary("Activate a work package")
            .WithDescription("Activates a work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/hold - Hold Work Package
        group.MapPost("/{id:guid}/hold", async (
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                WorkPackageStateActionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!ifMatch.TryGetRowVersion(out var expectedVersion))
                {
                    return Results.BadRequest(new { error = "If-Match header with RowVersion is required." });
                }

                var result = await service.HoldAsync(id, request.Reason ?? string.Empty, cancellationToken)
                    .ConfigureAwait(false);
                
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("HoldWorkPackage")
            .WithSummary("Put work package on hold")
            .WithDescription("Puts a work package on hold. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/resume - Resume Work Package
        group.MapPost("/{id:guid}/resume", async (
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!ifMatch.TryGetRowVersion(out var expectedVersion))
                {
                    return Results.BadRequest(new { error = "If-Match header with RowVersion is required." });
                }

                var result = await service.ResumeAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("ResumeWorkPackage")
            .WithSummary("Resume a work package from hold")
            .WithDescription("Resumes a work package from hold status. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/complete - Complete Work Package
        group.MapPost("/{id:guid}/complete", async (
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!ifMatch.TryGetRowVersion(out var expectedVersion))
                {
                    return Results.BadRequest(new { error = "If-Match header with RowVersion is required." });
                }

                var result = await service.CompleteAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("CompleteWorkPackage")
            .WithSummary("Complete a work package")
            .WithDescription("Completes a work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/reopen - Reopen Work Package
        group.MapPost("/{id:guid}/reopen", async (
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!ifMatch.TryGetRowVersion(out var expectedVersion))
                {
                    return Results.BadRequest(new { error = "If-Match header with RowVersion is required." });
                }

                var result = await service.ReopenAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("ReopenWorkPackage")
            .WithSummary("Reopen a completed work package")
            .WithDescription("Reopens a completed work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/archive - Archive Work Package
        group.MapPost("/{id:guid}/archive", async (
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!ifMatch.TryGetRowVersion(out var expectedVersion))
                {
                    return Results.BadRequest(new { error = "If-Match header with RowVersion is required." });
                }

                var result = await service.ArchiveAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("ArchiveWorkPackage")
            .WithSummary("Archive a work package")
            .WithDescription("Archives a work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/unarchive - Unarchive Work Package
        group.MapPost("/{id:guid}/unarchive", async (
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!ifMatch.TryGetRowVersion(out var expectedVersion))
                {
                    return Results.BadRequest(new { error = "If-Match header with RowVersion is required." });
                }

                var result = await service.UnarchiveAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("UnarchiveWorkPackage")
            .WithSummary("Unarchive a work package")
            .WithDescription("Unarchives a work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        return endpoints;
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}