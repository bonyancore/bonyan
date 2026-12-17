using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Web.Errors;
using Construction.Web.ETag;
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

        // POST /api/v1/core/work-packages:bulk - Create up to 500 work packages, one result per item
        endpoints.MapPost("/api/v1/core/work-packages:bulk", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                BulkCreateWorkPackagesRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (request.Items is null || request.Items.Count is 0 or > 500 || request.Items.Any(i => i is null))
                {
                    return FromError(Construction.Kernel.Error.Validation(
                        "core.bulk_size_invalid", "Send between 1 and 500 work packages."));
                }

                var results = new BulkWorkPackageResult[request.Items.Count];
                var access = new Dictionary<Guid, Construction.Kernel.Error?>();
                var allowed = new List<int>();
                for (var index = 0; index < request.Items.Count; index++)
                {
                    var projectId = request.Items[index].ProjectId;
                    if (!access.TryGetValue(projectId, out var denied))
                    {
                        var check = await projectContext.EnsureAccessAsync(projectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                        access[projectId] = denied = check.IsFailure ? check.Error : null;
                    }

                    if (denied is null)
                    {
                        allowed.Add(index);
                    }
                    else
                    {
                        results[index] = new BulkWorkPackageResult(index, null, denied.Code, denied.Message);
                    }
                }

                var created = await service
                    .CreateBulkAsync(actorId, allowed.Select(i => request.Items[i]).ToList(), cancellationToken)
                    .ConfigureAwait(false);
                foreach (var result in created)
                {
                    var index = allowed[result.Index];
                    results[index] = result with { Index = index };
                }

                return Results.Ok(new BulkWorkPackagesResponse(results));
            })
            .WithTags("Core Work Packages")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("CreateWorkPackagesBulk")
            .WithSummary("Create work packages in bulk")
            .WithDescription("Creates up to 500 work packages and returns one result per item. Requires core.work_package.manage.");

        // GET /api/v1/core/work-packages/validate - any authenticated user of the tenant
        group.MapGet("/validate", async (
                IWorkPackageCostCodeValidator validator,
                Guid projectId,
                Guid workPackageId,
                Guid costCodeId,
                CancellationToken cancellationToken) =>
                Results.Ok(await validator
                    .ValidateAsync(projectId, workPackageId, costCodeId, cancellationToken)
                    .ConfigureAwait(false)))
            .RequireAuthorization()
            .WithName("ValidateWorkPackageCostCode")
            .WithSummary("Validate a project, work package and cost code combination")
            .WithDescription("Returns {valid, reasonCode}; a valid result may carry a warning.");

        // PUT /api/v1/core/work-packages/{id}/cost-codes
        group.MapPut("/{id:guid}/cost-codes", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                Guid id,
                SetWorkPackageCostCodesRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var workPackage = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (workPackage.IsFailure)
                {
                    return FromError(workPackage.Error);
                }

                var access = await projectContext.EnsureAccessAsync(workPackage.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.SetCostCodesAsync(id, actorId, request, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("SetWorkPackageCostCodes")
            .WithSummary("Set a work package's cost codes")
            .WithDescription("Replaces the allowed cost codes and the default one. Requires core.work_package.manage.");

        // POST /api/v1/core/work-packages - Create Work Package
        group.MapPost("", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                CreateWorkPackageRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(request.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/core/work-packages/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("CreateWorkPackage")
            .WithSummary("Create a new work package")
            .WithDescription("Creates a new work package under a project. Requires core.work_package.manage permission.");

        // GET /api/v1/core/work-packages/{id} - Get Work Package
        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                var access = await projectContext.EnsureAccessAsync(result.Value.ProjectId, isWrite: false, CorePermissions.WorkPackageView, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                return CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion);
            })
            .RequireAuthorization(CorePermissions.WorkPackageView)
            .WithName("GetWorkPackage")
            .WithSummary("Get work package details")
            .WithDescription("Retrieves work package details by ID. Requires core.work_package.view permission.");

        // GET /api/v1/core/work-packages - List Work Packages (keyset pagination)
        group.MapGet("", async (
                IProjectContext projectContext,
                IWorkPackageService service,
                Guid? projectId,
                string? status,
                Guid? tradeId,
                string? cursor,
                int? limit,
                CancellationToken cancellationToken) =>
            {
                if (projectId is { } scoped)
                {
                    var access = await projectContext.EnsureAccessAsync(scoped, isWrite: false, CorePermissions.WorkPackageView, cancellationToken).ConfigureAwait(false);
                    if (access.IsFailure)
                    {
                        return FromError(access.Error);
                    }
                }

                var visible = await projectContext.GetVisibleProjectsAsync(cancellationToken).ConfigureAwait(false);

                var result = await service.ListAsync(
                        new WorkPackageListQuery(
                            projectId, status, tradeId,
                            visible.HasViewAll ? null : visible.ProjectIds,
                            cursor, limit ?? 50),
                        cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageView)
            .WithName("ListWorkPackages")
            .WithSummary("List work packages")
            .WithDescription("Lists the work packages of the projects the caller can see, newest first, with keyset pagination (cursor, limit). Filters: projectId, status, tradeId. Requires core.work_package.view permission.");

        // Spec 02 §7.3 project-scoped aliases: GET/POST /api/v1/core/projects/{projectId}/work-packages
        endpoints.MapGet("/api/v1/core/projects/{projectId:guid}/work-packages", async (
                IProjectContext projectContext,
                IWorkPackageService service,
                Guid projectId,
                string? status,
                Guid? tradeId,
                string? cursor,
                int? limit,
                CancellationToken cancellationToken) =>
            {
                var access = await projectContext.EnsureAccessAsync(projectId, isWrite: false, CorePermissions.WorkPackageView, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.ListAsync(
                        new WorkPackageListQuery(projectId, status, tradeId, null, cursor, limit ?? 50),
                        cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .WithTags("Core Work Packages")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .RequireAuthorization(CorePermissions.WorkPackageView)
            .WithName("ListProjectWorkPackages");

        endpoints.MapPost("/api/v1/core/projects/{projectId:guid}/work-packages", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                Guid projectId,
                CreateWorkPackageRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var scopedRequest = request with { ProjectId = projectId };
                var access = await projectContext.EnsureAccessAsync(projectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.CreateAsync(actorId, scopedRequest, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/core/work-packages/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .WithTags("Core Work Packages")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"))
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithName("CreateProjectWorkPackage");

        // PATCH /api/v1/core/work-packages/{id} - Edit Work Package
        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                UpdateWorkPackageRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.UpdateAsync(id, actorId, request, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithIfMatchRequired()
            .WithName("UpdateWorkPackage")
            .WithSummary("Edit work package details")
            .WithDescription("Partial update of the names, default unit and responsible user. Archived work packages are read-only. Requires core.work_package.manage permission and If-Match header.");

        // POST /api/v1/core/work-packages/{id}/activate - Activate Work Package
        group.MapPost("/{id:guid}/activate", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.ActivateAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithIfMatchRequired()
            .WithName("ActivateWorkPackage")
            .WithSummary("Activate a work package")
            .WithDescription("Activates a work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/hold - Hold Work Package
        group.MapPost("/{id:guid}/hold", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                WorkPackageStateActionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.HoldAsync(
                    id, request.Reason ?? string.Empty, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithIfMatchRequired()
            .WithName("HoldWorkPackage")
            .WithSummary("Put work package on hold")
            .WithDescription("Puts a work package on hold. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/resume - Resume Work Package
        group.MapPost("/{id:guid}/resume", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.ResumeAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithIfMatchRequired()
            .WithName("ResumeWorkPackage")
            .WithSummary("Resume a work package from hold")
            .WithDescription("Resumes a work package from hold status. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/complete - Complete Work Package
        group.MapPost("/{id:guid}/complete", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.CompleteAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithIfMatchRequired()
            .WithName("CompleteWorkPackage")
            .WithSummary("Complete a work package")
            .WithDescription("Completes a work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/reopen - Reopen Work Package
        group.MapPost("/{id:guid}/reopen", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.ReopenAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithIfMatchRequired()
            .WithName("ReopenWorkPackage")
            .WithSummary("Reopen a completed work package")
            .WithDescription("Reopens a completed work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/archive - Archive Work Package
        group.MapPost("/{id:guid}/archive", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.ArchiveAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithIfMatchRequired()
            .WithName("ArchiveWorkPackage")
            .WithSummary("Archive a work package")
            .WithDescription("Archives a work package. Requires core.work_package.manage permission and If-Match header for concurrency.");

        // POST /api/v1/core/work-packages/{id}/unarchive - Unarchive Work Package
        group.MapPost("/{id:guid}/unarchive", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IWorkPackageService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext.EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, CorePermissions.WorkPackageManage, cancellationToken).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.UnarchiveAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.WorkPackageManage)
            .WithIfMatchRequired()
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
