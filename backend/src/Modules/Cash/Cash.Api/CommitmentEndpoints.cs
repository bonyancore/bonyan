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

internal static class CommitmentEndpoints
{
    public static void MapCommitmentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/commitments")
            .WithTags("Cash Commitments")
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

            var query = db.Commitments.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (projectId.HasValue)
            {
                var access = await projects.EnsureAccessAsync(projectId.Value, isWrite: false, CashPermissions.CommitmentView, ct).ConfigureAwait(false);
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
                .OrderBy(x => x.ExpectedDate)
                .ThenBy(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            return Results.Ok(new { items = rows.Select(ToDto).ToArray() });
        })
        .RequireAuthorization(CashPermissions.CommitmentView)
        .WithName("ListCashCommitments")
        .WithSummary("List cash commitments (distinct from due payables)");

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

            var row = await db.Commitments.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (row is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(row.ProjectId, isWrite: false, CashPermissions.CommitmentView, ct).ConfigureAwait(false);
            return access.IsFailure ? Results.Forbid() : Results.Ok(ToDto(row));
        })
        .RequireAuthorization(CashPermissions.CommitmentView)
        .WithName("GetCashCommitment")
        .WithSummary("Get a single cash commitment by ID");

        group.MapPost("", async (
            CreateCommitmentRequest req,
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

            var access = await projects.EnsureAccessAsync(req.ProjectId, isWrite: true, CashPermissions.CommitmentManage, ct).ConfigureAwait(false);
            if (access.IsFailure) return Results.Forbid();

            Commitment commitment;
            try
            {
                commitment = Commitment.Create(
                    tenantId,
                    req.ProjectId,
                    req.SourceType ?? "manual",
                    req.SourceId,
                    req.ReferenceNumber,
                    req.CounterpartyName,
                    req.CounterpartyPartyId,
                    req.Amount,
                    req.Currency,
                    req.ExpectedDate,
                    req.Notes,
                    actorId,
                    clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.commitment_invalid", message = ex.Message });
            }

            if (commitment.SourceId.HasValue)
            {
                var duplicate = await db.Commitments
                    .AnyAsync(x => x.TenantId == tenantId
                        && x.SourceType == commitment.SourceType
                        && x.SourceId == commitment.SourceId, ct)
                    .ConfigureAwait(false);
                if (duplicate)
                    return Results.Conflict(new { code = "cash.commitment_duplicate", message = "A commitment for this source already exists." });
            }

            db.Commitments.Add(commitment);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Created($"/api/v1/cash/commitments/{commitment.Id}", ToDto(commitment));
        })
        .RequireAuthorization(CashPermissions.CommitmentManage)
        .WithName("CreateCashCommitment")
        .WithSummary("Register a cash commitment");

        group.MapPost("{id:guid}/settle", async (
            Guid id,
            SettleCommitmentRequest req,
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

            var commitment = await db.Commitments
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (commitment is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(commitment.ProjectId, isWrite: true, CashPermissions.CommitmentManage, ct).ConfigureAwait(false);
            if (access.IsFailure) return Results.Forbid();

            try
            {
                commitment.ApplySettlement(req.Amount, req.Notes, actorId, clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.commitment_invalid", message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.commitment_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(commitment));
        })
        .RequireAuthorization(CashPermissions.CommitmentManage)
        .WithName("SettleCashCommitment")
        .WithSummary("Apply partial or full settlement against a cash commitment");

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

            var commitment = await db.Commitments
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (commitment is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(commitment.ProjectId, isWrite: true, CashPermissions.CommitmentManage, ct).ConfigureAwait(false);
            if (access.IsFailure) return Results.Forbid();

            try
            {
                commitment.Cancel(null, actorId, clock);
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.commitment_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(commitment));
        })
        .RequireAuthorization(CashPermissions.CommitmentManage)
        .WithName("CancelCashCommitment")
        .WithSummary("Cancel an open or partially settled cash commitment");
    }

    private static CommitmentDto ToDto(Commitment c) => new(
        c.Id,
        c.ProjectId,
        c.SourceType,
        c.SourceId,
        c.ReferenceNumber,
        c.CounterpartyName,
        c.CounterpartyPartyId,
        c.OriginalAmount,
        c.RemainingAmount,
        c.Currency,
        c.ExpectedDate,
        c.Status,
        c.Notes,
        c.CreatedAt,
        c.UpdatedAt);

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
