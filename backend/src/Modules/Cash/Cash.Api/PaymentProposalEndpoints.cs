using System.Security.Claims;
using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Api;

internal static class PaymentProposalEndpoints
{
    public static void MapPaymentProposalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/payment-proposals")
            .WithTags("Cash Payment Proposals")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            Guid? projectId,
            string? status,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var query = db.PaymentProposals.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (projectId.HasValue)
            {
                var access = await projects.EnsureAccessAsync(projectId.Value, isWrite: false, CashPermissions.PaymentProposalView, ct).ConfigureAwait(false);
                if (access.IsFailure) return Results.Forbid();
                query = query.Where(x => x.ProjectId == projectId.Value);
            }
            else
            {
                var visible = await projects.GetVisibleProjectsAsync(ct).ConfigureAwait(false);
                if (!visible.HasViewAll)
                    query = query.Where(x => visible.ProjectIds.Contains(x.ProjectId));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var st = status.Trim().ToLowerInvariant();
                query = query.Where(x => x.Status == st);
            }

            var rows = await query
                .OrderByDescending(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            return Results.Ok(new { items = rows.Select(ToDto).ToArray() });
        })
        .RequireAuthorization(CashPermissions.PaymentProposalView)
        .WithName("ListCashPaymentProposals")
        .WithSummary("List payment proposals");

        group.MapGet("{id:guid}", async (
            Guid id,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var row = await db.PaymentProposals.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (row is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(row.ProjectId, isWrite: false, CashPermissions.PaymentProposalView, ct).ConfigureAwait(false);
            return access.IsFailure ? Results.Forbid() : Results.Ok(ToDto(row));
        })
        .RequireAuthorization(CashPermissions.PaymentProposalView)
        .WithName("GetCashPaymentProposal")
        .WithSummary("Get a single payment proposal");

        group.MapPost("", async (
            CreatePaymentProposalRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var access = await projects.EnsureAccessAsync(req.ProjectId, isWrite: true, CashPermissions.PaymentProposalManage, ct).ConfigureAwait(false);
            if (access.IsFailure) return Results.Forbid();

            PaymentProposal proposal;
            try
            {
                proposal = PaymentProposal.Create(
                    tenantId, req.ProjectId, req.Label, req.Currency,
                    req.ProposedDate, req.Items, req.Notes, actorId, clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.payment_proposal_invalid", message = ex.Message });
            }

            db.PaymentProposals.Add(proposal);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Created($"/api/v1/cash/payment-proposals/{proposal.Id}", ToDto(proposal));
        })
        .RequireAuthorization(CashPermissions.PaymentProposalManage)
        .WithName("CreateCashPaymentProposal")
        .WithSummary("Create a draft payment proposal from unpaid payables");

        group.MapPost("{id:guid}/accept", async (
            Guid id,
            PaymentProposalDecisionRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var proposal = await db.PaymentProposals
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (proposal is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(proposal.ProjectId, isWrite: true, CashPermissions.PaymentProposalManage, ct).ConfigureAwait(false);
            if (access.IsFailure) return Results.Forbid();

            try
            {
                proposal.Accept(req.Reason, actorId, clock);
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.payment_proposal_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(proposal));
        })
        .RequireAuthorization(CashPermissions.PaymentProposalManage)
        .WithName("AcceptCashPaymentProposal")
        .WithSummary("Accept a draft payment proposal (segregation of duties enforced)");

        group.MapPost("{id:guid}/reject", async (
            Guid id,
            PaymentProposalDecisionRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var proposal = await db.PaymentProposals
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (proposal is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(proposal.ProjectId, isWrite: true, CashPermissions.PaymentProposalManage, ct).ConfigureAwait(false);
            if (access.IsFailure) return Results.Forbid();

            try
            {
                proposal.Reject(req.Reason ?? string.Empty, actorId, clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.payment_proposal_reason_required", message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.payment_proposal_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(proposal));
        })
        .RequireAuthorization(CashPermissions.PaymentProposalManage)
        .WithName("RejectCashPaymentProposal")
        .WithSummary("Reject a draft payment proposal with a mandatory reason");

        group.MapPost("{id:guid}/cancel", async (
            Guid id,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var proposal = await db.PaymentProposals
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (proposal is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(proposal.ProjectId, isWrite: true, CashPermissions.PaymentProposalManage, ct).ConfigureAwait(false);
            if (access.IsFailure) return Results.Forbid();

            try
            {
                proposal.Cancel(actorId, clock);
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.payment_proposal_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(proposal));
        })
        .RequireAuthorization(CashPermissions.PaymentProposalManage)
        .WithName("CancelCashPaymentProposal")
        .WithSummary("Cancel a draft payment proposal");
    }

    private static PaymentProposalDto ToDto(PaymentProposal p) => new(
        p.Id,
        p.ProjectId,
        p.Label,
        p.Currency,
        p.ProposedDate,
        p.TotalAmount,
        p.Status,
        p.Notes,
        p.DecidedBy,
        p.DecidedAt,
        p.DecisionReason,
        p.GetItems(),
        p.CreatedAt,
        p.UpdatedAt);

    private static bool TryGetTenant(ClaimsPrincipal user, out Guid tenantId)
    {
        var claim = user.FindFirst("tid") ?? user.FindFirst("tenant_id");
        return Guid.TryParse(claim?.Value, out tenantId) && tenantId != Guid.Empty;
    }

    private static bool TryGetTenantAndActor(ClaimsPrincipal user, out Guid tenantId, out Guid actorId)
    {
        actorId = Guid.Empty;
        if (!TryGetTenant(user, out tenantId)) return false;
        var sub = user.FindFirst(ClaimTypes.NameIdentifier) ?? user.FindFirst("sub");
        return Guid.TryParse(sub?.Value, out actorId) && actorId != Guid.Empty;
    }
}
