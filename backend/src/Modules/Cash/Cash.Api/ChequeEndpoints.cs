using System.Security.Claims;
using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Api;

internal static class ChequeEndpoints
{
    public static void MapChequeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/cheques")
            .WithTags("Cash Cheques")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx,
            ITenantSetter tenantSetter,
            Guid? projectId,
            string? direction,
            string? status,
            DateOnly? dueTo,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var query = db.Cheques.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (projectId.HasValue) query = query.Where(x => x.ProjectId == projectId.Value);
            if (!string.IsNullOrWhiteSpace(direction))
            {
                var dir = direction.Trim().ToLowerInvariant();
                query = query.Where(x => x.Direction == dir);
            }
            if (!string.IsNullOrWhiteSpace(status))
            {
                var st = status.Trim().ToLowerInvariant();
                query = query.Where(x => x.Status == st);
            }
            if (dueTo.HasValue) query = query.Where(x => x.DueDate <= dueTo.Value);

            var rows = await query
                .OrderBy(x => x.DueDate)
                .ThenBy(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            return Results.Ok(new { items = rows.Select(ToDto).ToArray() });
        })
        .RequireAuthorization(CashPermissions.ChequeView)
        .WithName("ListCashCheques")
        .WithSummary("List issued and received post-dated cheques");

        group.MapGet("{id:guid}", async (
            Guid id,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var row = await db.Cheques.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            return row is null ? Results.NotFound() : Results.Ok(ToDto(row));
        })
        .RequireAuthorization(CashPermissions.ChequeView)
        .WithName("GetCashCheque")
        .WithSummary("Get a single cheque record by ID");

        group.MapPost("", async (
            CreateChequeRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            Cheque cheque;
            try
            {
                cheque = Cheque.Create(
                    tenantId,
                    req.ProjectId,
                    req.BankAccountId,
                    req.Direction,
                    req.ChequeNumber,
                    req.BankName,
                    req.CounterpartyName,
                    req.CounterpartyPartyId,
                    req.Amount,
                    req.Currency,
                    req.IssueDate,
                    req.DueDate,
                    req.SourceType,
                    req.SourceId,
                    req.Notes,
                    actorId,
                    clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.cheque_invalid", message = ex.Message });
            }

            var duplicate = await db.Cheques
                .AnyAsync(x => x.TenantId == tenantId
                    && x.Direction == cheque.Direction
                    && x.BankName == cheque.BankName
                    && x.ChequeNumber == cheque.ChequeNumber, ct)
                .ConfigureAwait(false);
            if (duplicate)
                return Results.Conflict(new { code = "cash.cheque_duplicate", message = "A cheque with this number already exists for this bank and direction." });

            db.Cheques.Add(cheque);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Created($"/api/v1/cash/cheques/{cheque.Id}", ToDto(cheque));
        })
        .RequireAuthorization(CashPermissions.ChequeManage)
        .WithName("CreateCashCheque")
        .WithSummary("Register an issued or received post-dated cheque");

        MapTransition(group, "deposit", "DepositCashCheque", "Mark a pending cheque as deposited",
            (c, d, n, a, clk) => c.MarkDeposited(d, n, a, clk));
        MapTransition(group, "clear", "ClearCashCheque", "Mark a pending or deposited cheque as cleared",
            (c, d, n, a, clk) => c.MarkCleared(d, n, a, clk));
        MapTransition(group, "bounce", "BounceCashCheque", "Mark a pending or deposited cheque as bounced",
            (c, d, n, a, clk) => c.MarkBounced(d, n, a, clk));
        MapTransition(group, "cancel", "CancelCashCheque", "Cancel a pending cheque",
            (c, d, n, a, clk) => c.Cancel(d, n, a, clk));
    }

    private static void MapTransition(
        RouteGroupBuilder group,
        string action,
        string name,
        string summary,
        Action<Cheque, DateOnly, string?, Guid, IClock> apply)
    {
        group.MapPost($"{{id:guid}}/{action}", async (
            Guid id,
            ChequeTransitionRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var cheque = await db.Cheques
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (cheque is null) return Results.NotFound();

            var effectiveDate = req.EffectiveDate ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
            try
            {
                apply(cheque, effectiveDate, req.Notes, actorId, clock);
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.cheque_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(cheque));
        })
        .RequireAuthorization(CashPermissions.ChequeManage)
        .WithName(name)
        .WithSummary(summary);
    }

    private static ChequeDto ToDto(Cheque c) => new(
        c.Id,
        c.ProjectId,
        c.BankAccountId,
        c.Direction,
        c.ChequeNumber,
        c.BankName,
        c.CounterpartyName,
        c.CounterpartyPartyId,
        c.Amount,
        c.Currency,
        c.IssueDate,
        c.DueDate,
        c.Status,
        c.StatusDate,
        c.SourceType,
        c.SourceId,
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
