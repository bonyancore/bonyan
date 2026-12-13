using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Core.Application.Ports;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Procurement.Api;

public static class RfqEndpoints
{
    public static IEndpointRouteBuilder MapRfqEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement/rfqs")
            .WithTags("Procurement RFQs")
            .WithMetadata(new ModuleCodeEndpointMetadata("procurement"));

        group.MapPost("", async (HttpContext context, IProjectContext projects, IRfqService service,
            CreateRfqRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var access = await projects.EnsureAccessAsync(request.ProjectId, true, RfqPermissions.Create, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.CreateAsync(actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Created($"/api/v1/procurement/rfqs/{result.Value.Id}", result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(RfqPermissions.Create)
        .WithName("CreateRfq")
        .WithSummary("Create an RFQ draft from approved purchase-request lines")
        .WithDescription("Allocates a PRC_RFQ number through the Platform document-number service.");

        group.MapGet("", async (IProjectContext projects, IRfqService service, Guid projectId,
            string? status, int? page, int? pageSize, CancellationToken ct) =>
        {
            var access = await projects.EnsureAccessAsync(projectId, false, RfqPermissions.View, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.ListAsync(projectId, status, page ?? 1, pageSize ?? 50, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(RfqPermissions.View)
        .WithName("ListRfqs")
        .WithSummary("List RFQs for a project");

        group.MapGet("/{id:guid}", async (IProjectContext projects, IRfqService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (result.IsFailure) return FromError(result.Error);
            var access = await projects.EnsureAccessAsync(result.Value.ProjectId, false, RfqPermissions.View, ct).ConfigureAwait(false);
            return access.IsSuccess ? Results.Ok(result.Value) : FromError(access.Error);
        })
        .RequireAuthorization(RfqPermissions.View)
        .WithName("GetRfq")
        .WithSummary("Read RFQ lines, supplier invitations, quote revisions and comparison snapshot");

        group.MapPost("/{id:guid}/invitations", async (HttpContext context, IProjectContext projects,
            IRfqService service, Guid id, CreateRfqInvitationRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, RfqPermissions.Invite, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.AddInvitationAsync(id, actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(RfqPermissions.Invite)
        .WithName("AddRfqInvitation")
        .WithSummary("Invite an eligible supplier to an RFQ");

        group.MapPost("/{id:guid}/send", (HttpContext context, IProjectContext projects,
            IRfqService service, Guid id, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, RfqPermissions.Create,
                actor => service.SendAsync(id, actor, ct), ct))
            .RequireAuthorization(RfqPermissions.Create)
            .WithName("SendRfq")
            .WithSummary("Mark the RFQ sent after invitation and supplier checks")
            .WithDescription("Records the Procurement lifecycle transition. Email or portal notifications require their external delivery adapter.");

        group.MapPost("/{id:guid}/suppliers/{supplierId:guid}/quotes", async (HttpContext context,
            IProjectContext projects, IAuthorizationService authorization, IRfqService service,
            Guid id, Guid supplierId, CaptureQuoteRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, RfqPermissions.CaptureQuote, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var mayCaptureLate = (await authorization.AuthorizeAsync(context.User, RfqPermissions.CaptureLateQuote).ConfigureAwait(false)).Succeeded;
            var result = await service.CaptureQuoteAsync(id, supplierId, actor, request, mayCaptureLate, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(RfqPermissions.CaptureQuote)
        .WithName("CaptureRfqQuote")
        .WithSummary("Capture a supplier quote and allocate its PRC_QT number");

        group.MapPost("/{id:guid}/quotes/{quoteId:guid}/revisions", async (HttpContext context,
            IProjectContext projects, IAuthorizationService authorization, IRfqService service,
            Guid id, Guid quoteId, CaptureQuoteRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, RfqPermissions.CaptureQuote, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var mayCaptureLate = (await authorization.AuthorizeAsync(context.User, RfqPermissions.CaptureLateQuote).ConfigureAwait(false)).Succeeded;
            var result = await service.ReviseQuoteAsync(id, quoteId, actor, request, mayCaptureLate, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(RfqPermissions.CaptureQuote)
        .WithName("ReviseRfqQuote")
        .WithSummary("Create an immutable revision of the current supplier quote");

        group.MapPost("/{id:guid}/extend-deadline", (HttpContext context, IProjectContext projects,
            IRfqService service, Guid id, ExtendRfqDeadlineRequest request, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, RfqPermissions.Close,
                actor => service.ExtendDeadlineAsync(id, actor, request, ct), ct))
            .RequireAuthorization(RfqPermissions.Close)
            .WithName("ExtendRfqDeadline")
            .WithSummary("Extend the response deadline for an open RFQ");

        group.MapPost("/{id:guid}/close", (HttpContext context, IProjectContext projects,
            IRfqService service, Guid id, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, RfqPermissions.Close,
                actor => service.CloseAsync(id, actor, ct), ct))
            .RequireAuthorization(RfqPermissions.Close)
            .WithName("CloseRfq")
            .WithSummary("Close an RFQ after its deadline or supplier responses");

        group.MapPost("/{id:guid}/reopen", (HttpContext context, IProjectContext projects,
            IRfqService service, Guid id, ReopenRfqRequest request, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, RfqPermissions.Close,
                actor => service.ReopenAsync(id, actor, request, ct), ct))
            .RequireAuthorization(RfqPermissions.Close)
            .WithName("ReopenRfq")
            .WithSummary("Reopen a closed RFQ with a new future deadline");

        group.MapGet("/{id:guid}/comparison", async (IProjectContext projects, IRfqService service,
            Guid id, CancellationToken ct) =>
        {
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, false, RfqPermissions.View, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.CompareAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(RfqPermissions.View)
        .WithName("CompareRfqQuotes")
        .WithSummary("Calculate the quote comparison using manual-1 scoring");

        group.MapPost("/{id:guid}/comparison/freeze", (HttpContext context, IProjectContext projects,
            IRfqService service, Guid id, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, RfqPermissions.Award,
                _ => service.FreezeComparisonAsync(id, ct), ct))
            .RequireAuthorization(RfqPermissions.Award)
            .WithName("FreezeRfqComparison")
            .WithSummary("Freeze the comparison snapshot before awarding the RFQ");

        group.MapPost("/{id:guid}/award", (HttpContext context, IProjectContext projects,
            IRfqService service, Guid id, AwardRfqRequest request, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, RfqPermissions.Award,
                actor => service.AwardAsync(id, actor, request, ct), ct))
            .RequireAuthorization(RfqPermissions.Award)
            .WithName("AwardRfq")
            .WithSummary("Award an eligible current quote with a reason");

        group.MapPost("/{id:guid}/cancel", (HttpContext context, IProjectContext projects,
            IRfqService service, Guid id, CancelRfqRequest request, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, RfqPermissions.Cancel,
                _ => service.CancelAsync(id, request?.Reason ?? string.Empty, ct), ct))
            .RequireAuthorization(RfqPermissions.Cancel)
            .WithName("CancelRfq")
            .WithSummary("Cancel a draft, sent or closed RFQ with a reason");

        return endpoints;
    }

    private static async Task<IResult> MutateAsync(HttpContext context, IProjectContext projects,
        IRfqService service, Guid id, string permission, Func<Guid, Task<Construction.Kernel.Result<RfqDetails>>> command,
        CancellationToken ct)
    {
        if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
        var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
        if (existing.IsFailure) return FromError(existing.Error);
        var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, permission, ct).ConfigureAwait(false);
        if (access.IsFailure) return FromError(access.Error);
        var result = await command(actor).ConfigureAwait(false);
        return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static bool TryGetActor(ClaimsPrincipal user, out Guid actorId)
    {
        var claim = user.FindFirst(ClaimTypes.NameIdentifier) ?? user.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
