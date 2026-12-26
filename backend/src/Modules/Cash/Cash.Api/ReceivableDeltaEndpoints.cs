using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Api;

internal static class ReceivableDeltaEndpoints
{
    public static void MapReceivableDeltaEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var receivableGroup = endpoints.MapGroup("/api/v1/cash/receivables")
            .WithTags("Cash Receivable Delta")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        receivableGroup.MapGet("{receivableId:guid}/date-overrides", async (
            Guid receivableId,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var receivable = await FindReceivableAsync(db, tenantId, receivableId, ct);
            if (receivable is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: false, CashPermissions.ReceivableView, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            var items = await service.ListDateOverridesAsync(tenantId, receivableId, ct);
            return Results.Ok(new { items = items.Select(ToDto).ToArray() });
        })
        .RequireAuthorization(CashPermissions.ReceivableView)
        .WithName("ListReceivableDateOverrides")
        .WithSummary("List expected-date override history for a receivable");

        receivableGroup.MapPost("{receivableId:guid}/date-overrides", async (
            Guid receivableId,
            CreateReceivableDateOverrideRequest req,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IUserContext userContext,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            if (userContext.UserId is not { } actorId) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var receivable = await FindReceivableAsync(db, tenantId, receivableId, ct);
            if (receivable is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: true, CashPermissions.ReceivableManage, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            try
            {
                var created = await service.OverrideExpectedDateAsync(
                    tenantId, receivableId, req.NewExpectedDate, req.Reason, actorId, ct);
                return Results.Created(
                    $"/api/v1/cash/receivables/{receivableId}/date-overrides/{created.Id}",
                    ToDto(created));
            }
            catch (DomainRuleViolation ex)
            {
                return CashEndpointErrors.FromDomain(ex);
            }
        })
        .RequireAuthorization(CashPermissions.ReceivableManage)
        .WithName("CreateReceivableDateOverride")
        .WithSummary("Override the expected date of a receivable and keep an audit history entry");

        receivableGroup.MapGet("{receivableId:guid}/follow-ups", async (
            Guid receivableId,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var receivable = await FindReceivableAsync(db, tenantId, receivableId, ct);
            if (receivable is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: false, CashPermissions.ReceivableView, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            var items = await service.ListFollowUpsAsync(tenantId, receivableId, ct);
            return Results.Ok(new { items = items.Select(ToDto).ToArray() });
        })
        .RequireAuthorization(CashPermissions.ReceivableView)
        .WithName("ListReceivableFollowUps")
        .WithSummary("List collection follow-up log entries for a receivable");

        receivableGroup.MapPost("{receivableId:guid}/follow-ups", async (
            Guid receivableId,
            CreateReceivableFollowUpRequest req,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IUserContext userContext,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            if (userContext.UserId is not { } actorId) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var receivable = await FindReceivableAsync(db, tenantId, receivableId, ct);
            if (receivable is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: true, CashPermissions.ReceivableManage, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            try
            {
                var created = await service.CreateFollowUpAsync(
                    tenantId, receivableId, req.Status, req.Notes, req.NextFollowUpDate, actorId, ct);
                return Results.Created(
                    $"/api/v1/cash/receivables/{receivableId}/follow-ups/{created.Id}",
                    ToDto(created));
            }
            catch (DomainRuleViolation ex)
            {
                return CashEndpointErrors.FromDomain(ex, StatusCodes.Status422UnprocessableEntity);
            }
        })
        .RequireAuthorization(CashPermissions.ReceivableManage)
        .WithName("CreateReceivableFollowUp")
        .WithSummary("Record a collection follow-up with status and next follow-up date");

        receivableGroup.MapPatch("{receivableId:guid}/follow-ups/{followUpId:guid}", async (
            Guid receivableId,
            Guid followUpId,
            UpdateReceivableFollowUpRequest req,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IUserContext userContext,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            if (userContext.UserId is not { } actorId) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var receivable = await FindReceivableAsync(db, tenantId, receivableId, ct);
            if (receivable is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: true, CashPermissions.ReceivableManage, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            try
            {
                var updated = await service.UpdateFollowUpAsync(
                    tenantId, receivableId, followUpId, req.Status, req.Notes,
                    req.NextFollowUpDate, req.ClearNextFollowUpDate, actorId, ct);
                return Results.Ok(ToDto(updated));
            }
            catch (DomainRuleViolation ex)
            {
                return CashEndpointErrors.FromDomain(ex);
            }
        })
        .RequireAuthorization(CashPermissions.ReceivableManage)
        .WithName("UpdateReceivableFollowUp")
        .WithSummary("Update a collection follow-up status, notes or next follow-up date");

        receivableGroup.MapDelete("{receivableId:guid}/follow-ups/{followUpId:guid}", async (
            Guid receivableId,
            Guid followUpId,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var receivable = await FindReceivableAsync(db, tenantId, receivableId, ct);
            if (receivable is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: true, CashPermissions.ReceivableManage, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            try
            {
                await service.DeleteFollowUpAsync(tenantId, receivableId, followUpId, ct);
                return Results.NoContent();
            }
            catch (DomainRuleViolation ex)
            {
                return CashEndpointErrors.FromDomain(ex, StatusCodes.Status404NotFound);
            }
        })
        .RequireAuthorization(CashPermissions.ReceivableManage)
        .WithName("DeleteReceivableFollowUp")
        .WithSummary("Delete a collection follow-up log entry");

        receivableGroup.MapGet("{receivableId:guid}/write-offs", async (
            Guid receivableId,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var receivable = await FindReceivableAsync(db, tenantId, receivableId, ct);
            if (receivable is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: false, CashPermissions.ReceivableView, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            var items = await service.ListWriteOffsAsync(tenantId, receivableId, ct);
            return Results.Ok(new { items = items.Select(ToDto).ToArray() });
        })
        .RequireAuthorization(CashPermissions.ReceivableView)
        .WithName("ListReceivableWriteOffs")
        .WithSummary("List write-off requests for a receivable");

        receivableGroup.MapPost("{receivableId:guid}/write-offs", async (
            Guid receivableId,
            CreateReceivableWriteOffRequest req,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IUserContext userContext,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            if (userContext.UserId is not { } actorId) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var receivable = await FindReceivableAsync(db, tenantId, receivableId, ct);
            if (receivable is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: true, CashPermissions.ReceivableManage, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            var result = await service.CreateWriteOffRequestAsync(
                tenantId, receivableId, req.AmountBase, req.Reason, req.Context, actorId, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/cash/write-offs/{result.Value.Id}", ToDto(result.Value))
                : CashEndpointErrors.FromError(result.Error);
        })
        .RequireAuthorization(CashPermissions.ReceivableManage)
        .WithName("CreateReceivableWriteOff")
        .WithSummary("Submit a receivable write-off request to the shared approval workflow");

        var writeOffGroup = endpoints.MapGroup("/api/v1/cash/write-offs")
            .WithTags("Cash Receivable Delta")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        writeOffGroup.MapPost("{id:guid}/execute", async (
            Guid id,
            HttpContext ctx,
            CashDbContext db,
            IReceivableDeltaService service,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IUserContext userContext,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            if (userContext.UserId is not { } actorId) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var writeOff = await db.ReceivableWriteOffs
                .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct);
            if (writeOff is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                writeOff.ProjectId, isWrite: true, CashPermissions.ReceivableManage, ct);
            if (access.IsFailure) return CashEndpointErrors.FromError(access.Error);

            try
            {
                var executed = await service.ExecuteWriteOffAsync(tenantId, id, actorId, ct);
                return Results.Ok(ToDto(executed));
            }
            catch (DomainRuleViolation ex)
            {
                var status = ex.Code == CashErrorCodes.ReceivableWriteOffNotFound
                    ? StatusCodes.Status404NotFound
                    : StatusCodes.Status409Conflict;
                return CashEndpointErrors.FromDomain(ex, status);
            }
        })
        .RequireAuthorization(CashPermissions.ReceivableManage)
        .WithName("ExecuteReceivableWriteOff")
        .WithSummary("Execute an approved write-off request (unapproved requests are rejected)");
    }

    private static Task<Receivable?> FindReceivableAsync(
        CashDbContext db,
        Guid tenantId,
        Guid receivableId,
        CancellationToken ct) =>
        db.Receivables.FirstOrDefaultAsync(
            x => x.TenantId == tenantId && x.Id == receivableId, ct);

    private static bool TryGetTenant(HttpContext ctx, out Guid tenantId)
    {
        tenantId = Guid.Empty;
        return Guid.TryParse(ctx.User.FindFirst("tid")?.Value, out tenantId) && tenantId != Guid.Empty;
    }

    private static ReceivableDateOverrideDto ToDto(ReceivableDateOverride item) =>
        new(item.Id, item.ProjectId, item.ReceivableId, item.OldExpectedDate,
            item.NewExpectedDate, item.Reason, item.ActorId, item.CreatedAt);

    private static ReceivableFollowUpDto ToDto(ReceivableFollowUp item) =>
        new(item.Id, item.ProjectId, item.ReceivableId, item.Status, item.Notes,
            item.NextFollowUpDate, item.CreatedBy, item.CreatedAt, item.UpdatedBy,
            item.UpdatedAt, item.RowVersion);

    private static ReceivableWriteOffDto ToDto(ReceivableWriteOff item) =>
        new(item.Id, item.ProjectId, item.ReceivableId, item.AmountBase, item.Currency,
            item.Reason, item.Status, item.ApprovalInstanceId, item.RequestedBy,
            item.RequestedAt, item.DecidedBy, item.DecidedAt, item.DecisionComment,
            item.ExecutedBy, item.ExecutedAt);
}
