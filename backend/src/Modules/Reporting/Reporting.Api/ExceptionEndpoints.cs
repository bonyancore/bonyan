using System.Security.Claims;
using Construction.Modules;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Construction.Reporting.Core.Application;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

namespace Construction.Reporting.Api;

public static class ExceptionEndpoints
{
    public static IEndpointRouteBuilder MapExceptionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/reporting")
            .WithTags("Reporting")
            .WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.EntitlementCode));

        group.MapGet("/exceptions", async (
                HttpContext http,
                IAuthorizationService authorization,
                IExceptionService service,
                Guid? projectId,
                string? state,
                string? severity,
                string? category,
                int? limit,
                CancellationToken ct) =>
            {
                var includeCost = await DashboardEndpoints.SeesCostAsync(http, authorization).ConfigureAwait(false);
                var result = await service
                    .ListAsync(new ExceptionFilter(projectId, state, severity, category, limit), includeCost, ct)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : DashboardEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.ExceptionView)
            .Produces<IReadOnlyList<ExceptionDto>>()
            .WithName("ListReportingExceptions")
            .WithSummary("List reporting exceptions within accessible projects");

        group.MapGet("/exceptions/summary", async (
                HttpContext http,
                IAuthorizationService authorization,
                IExceptionService service,
                Guid? projectId,
                CancellationToken ct) =>
            {
                var includeCost = await DashboardEndpoints.SeesCostAsync(http, authorization).ConfigureAwait(false);
                var result = await service.GetSummaryAsync(projectId, includeCost, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : DashboardEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.ExceptionView)
            .Produces<IReadOnlyList<ExceptionSummaryDto>>()
            .WithName("GetReportingExceptionSummary")
            .WithSummary("Active exception counts grouped by severity and category");

        group.MapGet("/exceptions/{id:guid}", async (
                HttpContext http,
                IAuthorizationService authorization,
                IExceptionService service,
                Guid id,
                CancellationToken ct) =>
            {
                var includeCost = await DashboardEndpoints.SeesCostAsync(http, authorization).ConfigureAwait(false);
                var result = await service.GetByIdAsync(id, includeCost, ct).ConfigureAwait(false);
                return RespondWithETag(http, result);
            })
            .RequireAuthorization(ReportingPermissions.ExceptionView)
            .Produces<ExceptionDto>()
            .WithName("GetReportingException")
            .WithSummary("Read one reporting exception by id");

        group.MapPost("/exceptions/{id:guid}/acknowledge", async (
                HttpContext http,
                IAuthorizationService authorization,
                IExceptionService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken ct) =>
            {
                if (!TryGetActorId(http.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetActorId(http.User, out _))
                {
                    return Results.Forbid();
                }

                if (!TryReadIfMatch(ifMatch, out var version, out var error))
                {
                    return error!;
                }

                var includeCost = await DashboardEndpoints.SeesCostAsync(http, authorization).ConfigureAwait(false);
                var result = await service
                    .AcknowledgeAsync(id, actorId, version, includeCost, ct)
                    .ConfigureAwait(false);
                return RespondWithETag(http, result);
            })
            .RequireAuthorization(ReportingPermissions.ExceptionAcknowledge)
            .Produces<ExceptionDto>()
            .WithName("AcknowledgeReportingException")
            .WithSummary("Acknowledge an open or snoozed exception");

        group.MapPost("/exceptions/{id:guid}/snooze", async (
                HttpContext http,
                IAuthorizationService authorization,
                IExceptionService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SnoozeExceptionRequest? request,
                CancellationToken ct) =>
            {
                if (!TryGetActorId(http.User, out _))
                {
                    return Results.Forbid();
                }

                if (!TryReadIfMatch(ifMatch, out var version, out var error))
                {
                    return error!;
                }

                var includeCost = await DashboardEndpoints.SeesCostAsync(http, authorization).ConfigureAwait(false);
                var body = request ?? new SnoozeExceptionRequest(default, null);
                var result = await service
                    .SnoozeAsync(id, body, version, includeCost, ct)
                    .ConfigureAwait(false);
                return RespondWithETag(http, result);
            })
            .RequireAuthorization(ReportingPermissions.ExceptionAcknowledge)
            .Produces<ExceptionDto>()
            .WithName("SnoozeReportingException")
            .WithSummary("Snooze an exception until a future date with a mandatory reason");

        group.MapPost("/exceptions/{id:guid}/dismiss", async (
                HttpContext http,
                IAuthorizationService authorization,
                IExceptionService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DismissExceptionRequest? request,
                CancellationToken ct) =>
            {
                if (!TryGetActorId(http.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetActorId(http.User, out _))
                {
                    return Results.Forbid();
                }

                if (!TryReadIfMatch(ifMatch, out var version, out var error))
                {
                    return error!;
                }

                var includeCost = await DashboardEndpoints.SeesCostAsync(http, authorization).ConfigureAwait(false);
                var body = request ?? new DismissExceptionRequest(null);
                var result = await service
                    .DismissAsync(id, actorId, body, version, includeCost, ct)
                    .ConfigureAwait(false);
                return RespondWithETag(http, result);
            })
            .RequireAuthorization(ReportingPermissions.ExceptionDismiss)
            .Produces<ExceptionDto>()
            .WithName("DismissReportingException")
            .WithSummary("Dismiss a false-positive exception with a mandatory reason");

        group.MapGet("/projects/{projectId:guid}/exception-rules", async (
                IExceptionService service,
                Guid projectId,
                CancellationToken ct) =>
            {
                var result = await service.GetProjectRulesAsync(projectId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : DashboardEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.ExceptionRuleView)
            .Produces<IReadOnlyList<ExceptionRuleDto>>()
            .WithName("GetProjectExceptionRules")
            .WithSummary("Effective exception rules and overrides for a project");

        group.MapPut("/projects/{projectId:guid}/exception-rules", async (
                IExceptionService service,
                Guid projectId,
                UpdateProjectExceptionRulesRequest request,
                CancellationToken ct) =>
            {
                var result = await service.UpdateProjectRulesAsync(projectId, request, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : DashboardEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.ExceptionRuleManage)
            .Produces<IReadOnlyList<ExceptionRuleDto>>()
            .WithName("UpdateProjectExceptionRules")
            .WithSummary("Set or clear project-level exception rule overrides");

        group.MapGet("/approval-backlog", async (
                HttpContext http,
                IAuthorizationService authorization,
                IExceptionService service,
                Guid? projectId,
                string? recordType,
                Guid? approverUserId,
                bool? isOverdue,
                Guid? requestedBy,
                CancellationToken ct) =>
            {
                var includeCost = await DashboardEndpoints.SeesCostAsync(http, authorization).ConfigureAwait(false);
                TryGetActorId(http.User, out var viewerId);
                var result = await service
                    .GetApprovalBacklogAsync(
                        new ApprovalBacklogFilter(projectId, recordType, approverUserId, isOverdue, requestedBy),
                        viewerId == Guid.Empty ? null : viewerId,
                        includeCost,
                        ct)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : DashboardEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.ApprovalBacklogView)
            .Produces<IReadOnlyList<ApprovalBacklogRowDto>>()
            .WithName("GetApprovalBacklog")
            .WithSummary("List pending approval instances and their waiting time");

        group.MapGet("/approval-backlog/summary", async (
                HttpContext http,
                IExceptionService service,
                string? groupBy,
                Guid? projectId,
                CancellationToken ct) =>
            {
                TryGetActorId(http.User, out var viewerId);
                var result = await service
                    .GetApprovalBacklogSummaryAsync(
                        groupBy,
                        projectId,
                        viewerId == Guid.Empty ? null : viewerId,
                        ct)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : DashboardEndpoints.FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.ApprovalBacklogView)
            .Produces<IReadOnlyList<BacklogSummaryRowDto>>()
            .WithName("GetApprovalBacklogSummary")
            .WithSummary("Pending approval counts and wait hours grouped by approver, recordType or project");

        return app;
    }

    private static IResult RespondWithETag(
        HttpContext http,
        Construction.Kernel.Result<ExceptionDto> result)
    {
        if (result.IsFailure)
        {
            return DashboardEndpoints.FromError(result.Error);
        }

        http.Response.Headers.ETag = ETagHelper.ToETag(unchecked((uint)result.Value.RowVersion));
        return Results.Ok(result.Value);
    }

    private static bool TryReadIfMatch(
        IIfMatchAccessor accessor,
        out int? rowVersion,
        out IResult? error)
    {
        rowVersion = null;
        error = null;
        var condition = accessor.Condition;

        if (condition.IsMissing)
        {
            error = DashboardEndpoints.FromError(
                Construction.Kernel.Error.PreconditionRequired(
                    "platform.precondition_required",
                    "The If-Match header is required for this operation."));
            return false;
        }

        if (condition.IsMalformed)
        {
            error = DashboardEndpoints.FromError(
                Construction.Kernel.Error.BadRequest(
                    "platform.precondition_failed",
                    condition.MalformedReason ?? "Malformed If-Match header value."));
            return false;
        }

        if (condition.IsWildcard)
        {
            return true;
        }

        foreach (var tag in condition.EntityTags)
        {
            if (ETagHelper.TryParseETag(tag, out var parsed) && parsed is > 0 and <= int.MaxValue)
            {
                rowVersion = (int)parsed;
                return true;
            }
        }

        error = DashboardEndpoints.FromError(
            Construction.Kernel.Error.PreconditionFailed(
                "concurrency.precondition_failed",
                "The resource current version does not match the supplied If-Match precondition."));
        return false;
    }

    private static bool TryGetActorId(ClaimsPrincipal user, out Guid actorId) =>
        Guid.TryParse(
            user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier),
            out actorId)
        && actorId != Guid.Empty;
}
