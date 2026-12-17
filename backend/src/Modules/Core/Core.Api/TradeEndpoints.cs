using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class TradeEndpoints
{
    public static IEndpointRouteBuilder MapTradeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var library = endpoints.MapGroup("/api/v1/core")
            .WithTags("Core Trades")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        library.MapGet("/trades", async (ITradeService service, bool? isEnabled, CancellationToken ct) =>
            {
                var result = await service.ListTradesAsync(isEnabled, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TradeView)
            .WithName("ListTrades")
            .WithSummary("List trades")
            .WithDescription("Lists the tenant's trade library. Filter: isEnabled. Requires core.trade.view permission.");

        library.MapPost("/trades", async (
                HttpContext http, ITradeService service, CreateTradeRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.CreateTradeAsync(actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(http, $"/api/v1/core/trades/{result.Value.Id}",
                        result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TradeManage)
            .WithName("CreateTrade")
            .WithSummary("Create a trade")
            .WithDescription("Adds a trade to the tenant's library. The code must be unique. Requires core.trade.manage.");

        library.MapPatch("/trades/{id:guid}", async (
                HttpContext http, ITradeService service, IIfMatchAccessor ifMatch,
                Guid id, UpdateTradeRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.UpdateTradeAsync(id, actorId, request, expectedRowVersion, ct)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TradeManage)
            .WithIfMatchRequired()
            .WithName("UpdateTrade")
            .WithSummary("Update a trade")
            .WithDescription("Edits names, units, progress method, flags and sort order, and switches the trade on or off. The code cannot change. Requires core.trade.manage and If-Match.");

        library.MapGet("/trade-templates", async (ITradeService service, string? projectType, CancellationToken ct) =>
            {
                var result = await service.ListTemplatesAsync(projectType, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TemplateView)
            .WithName("ListTradeTemplates")
            .WithSummary("List trade templates")
            .WithDescription("Lists trade templates. Filter: projectType. Requires core.template.view permission.");

        library.MapGet("/trade-templates/{id:guid}", async (ITradeService service, Guid id, CancellationToken ct) =>
            {
                var result = await service.GetTemplateAsync(id, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TemplateView)
            .WithName("GetTradeTemplate")
            .WithSummary("Get a trade template with its items")
            .WithDescription("Requires core.template.view permission.");

        library.MapPost("/trade-templates", async (
                HttpContext http, ITradeService service, CreateTradeTemplateRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                var result = await service.CreateTemplateAsync(actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(http, $"/api/v1/core/trade-templates/{result.Value.Id}",
                        result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TemplateManage)
            .WithName("CreateTradeTemplate")
            .WithSummary("Create a trade template")
            .WithDescription("Adds a template with its items. The code must be unique. Requires core.template.manage.");

        library.MapPatch("/trade-templates/{id:guid}", async (
                HttpContext http, ITradeService service, IIfMatchAccessor ifMatch,
                Guid id, UpdateTradeTemplateRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.UpdateTemplateAsync(id, actorId, request, expectedRowVersion, ct)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(http, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TemplateManage)
            .WithIfMatchRequired()
            .WithName("UpdateTradeTemplate")
            .WithSummary("Update a trade template")
            .WithDescription("Edits the header and switches the template on or off. The code cannot change. Requires core.template.manage and If-Match.");

        library.MapPut("/trade-templates/{id:guid}/items", async (
                HttpContext http, ITradeService service, IIfMatchAccessor ifMatch,
                Guid id, ReplaceTemplateItemsRequest request, CancellationToken ct) =>
            {
                if (!TryGetActor(http.User, out var actorId)) return Results.Forbid();

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.ReplaceTemplateItemsAsync(id, actorId, request, expectedRowVersion, ct)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TemplateManage)
            .WithIfMatchRequired()
            .WithName("ReplaceTradeTemplateItems")
            .WithSummary("Replace a trade template's items")
            .WithDescription("Replaces every item in one call. An item that already created work packages cannot be removed. Requires core.template.manage and If-Match.");

        library.MapPost("/projects/{id:guid}/apply-template", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                ITradeService service,
                Guid id,
                ApplyTemplateRequest request,
                CancellationToken ct) =>
            {
                var claim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier) ?? httpContext.User.FindFirst("sub");
                if (!Guid.TryParse(claim?.Value, out var actorId) || actorId == Guid.Empty)
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.TemplateApply, ct).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.ApplyTemplateAsync(id, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.TemplateApply)
            .WithName("ApplyTradeTemplate")
            .WithSummary("Apply a trade template to a project")
            .WithDescription("Creates the template's work packages. Applying again skips the ones that already exist. Requires core.template.apply permission.");

        library.MapGet("/projects/{id:guid}/setup", async (
                IProjectContext projectContext, ITradeService service, Guid id, CancellationToken ct) =>
            {
                var access = await projectContext.EnsureAccessAsync(id, isWrite: false, CorePermissions.ProjectView, ct).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.GetSetupStepsAsync(id, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectView)
            .WithName("GetProjectSetup")
            .WithSummary("Get the project's setup wizard");

        foreach (var action in new[] { "complete", "reopen" })
        {
            library.MapPost($"/projects/{{id:guid}}/setup/{{step}}/{action}", async (
                    HttpContext http, IProjectContext projectContext, ITradeService service,
                    Guid id, string step, CancellationToken ct) =>
                    await ChangeStep(http, projectContext, service, id, step, action, null, ct).ConfigureAwait(false))
                .RequireAuthorization(CorePermissions.ProjectManage)
                .WithName($"ProjectSetupStep_{action}");
        }

        library.MapPost("/projects/{id:guid}/setup/{step}/skip", async (
                HttpContext http, IProjectContext projectContext, ITradeService service,
                Guid id, string step, SkipSetupStepRequest request, CancellationToken ct) =>
                await ChangeStep(http, projectContext, service, id, step, "skip", request.Reason, ct).ConfigureAwait(false))
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithName("ProjectSetupStep_skip");

        library.MapGet("/projects/{id:guid}/setup-steps", async (
                IProjectContext projectContext, ITradeService service, Guid id, CancellationToken ct) =>
            {
                var access = await projectContext.EnsureAccessAsync(id, isWrite: false, CorePermissions.ProjectView, ct).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.GetSetupStepsAsync(id, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectView)
            .WithName("GetProjectSetupSteps")
            .WithSummary("Get the project's setup steps")
            .WithDescription("Returns the six wizard steps in order. Requires core.project.view permission.");

        library.MapGet("/projects/{id:guid}/readiness", async (
                IProjectContext projectContext, ITradeService service, Guid id, CancellationToken ct) =>
            {
                var access = await projectContext.EnsureAccessAsync(id, isWrite: false, CorePermissions.ProjectView, ct).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.GetReadinessAsync(id, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectView)
            .WithName("GetProjectReadiness")
            .WithSummary("Get the project's activation readiness")
            .WithDescription("Returns the cached checks. Requires core.project.view permission.");

        library.MapPost("/projects/{id:guid}/readiness:evaluate", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                ITradeService service,
                Guid id,
                CancellationToken ct) =>
            {
                var claim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier) ?? httpContext.User.FindFirst("sub");
                if (!Guid.TryParse(claim?.Value, out var actorId) || actorId == Guid.Empty)
                {
                    return Results.Forbid();
                }

                var access = await projectContext.EnsureAccessAsync(id, isWrite: true, CorePermissions.ProjectManage, ct).ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.EvaluateReadinessAsync(id, actorId, ct).ConfigureAwait(false);
                if (result.IsFailure && result.Error.Code == CoreErrorCodes.ReadinessProviderUnavailable)
                {
                    return Results.Problem(
                        title: result.Error.Code,
                        detail: result.Error.Message,
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.ProjectManage)
            .WithName("EvaluateProjectReadiness")
            .WithSummary("Evaluate the project's activation readiness")
            .WithDescription("Runs every module's checks and refreshes the cache. Requires core.project.manage permission.");

        library.MapPost("/seed:run", async (
                HttpContext httpContext, ISeedService service, RunSeedRequest? request, CancellationToken ct) =>
            {
                var claim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier) ?? httpContext.User.FindFirst("sub");
                if (!Guid.TryParse(claim?.Value, out var actorId) || actorId == Guid.Empty)
                {
                    return Results.Forbid();
                }

                var result = await service.RunAsync(actorId, request?.SeedName, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.SeedRun)
            .WithName("RunCoreSeed")
            .WithSummary("Seed units, trades, cost codes and trade templates")
            .WithDescription("Safe to run again. Requires core.seed.run permission.");

        return endpoints;
    }

    private static async Task<IResult> ChangeStep(
        HttpContext http, IProjectContext projectContext, ITradeService service,
        Guid projectId, string step, string action, string? reason, CancellationToken ct)
    {
        var claim = http.User.FindFirst(ClaimTypes.NameIdentifier) ?? http.User.FindFirst("sub");
        if (!Guid.TryParse(claim?.Value, out var actorId) || actorId == Guid.Empty)
        {
            return Results.Forbid();
        }

        var access = await projectContext.EnsureAccessAsync(projectId, isWrite: true, CorePermissions.ProjectManage, ct).ConfigureAwait(false);
        if (access.IsFailure)
        {
            return FromError(access.Error);
        }

        var result = await service.ChangeSetupStepAsync(projectId, actorId, step, action, reason, ct).ConfigureAwait(false);
        return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
    }

    private static bool TryGetActor(ClaimsPrincipal user, out Guid actorId)
    {
        var claim = user.FindFirst(ClaimTypes.NameIdentifier) ?? user.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
