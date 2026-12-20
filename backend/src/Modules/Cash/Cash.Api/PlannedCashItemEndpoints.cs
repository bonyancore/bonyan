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

internal static class PlannedCashItemEndpoints
{
    public static void MapPlannedCashItemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/planned-items")
            .WithTags("Cash Planned Items")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx,
            ITenantSetter tenantSetter,
            Guid? projectId,
            string? direction,
            string? category,
            string? status,
            DateOnly? from,
            DateOnly? to,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var query = db.PlannedItems.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (projectId.HasValue) query = query.Where(x => x.ProjectId == projectId.Value);
            if (!string.IsNullOrWhiteSpace(direction))
            {
                var dir = direction.Trim().ToLowerInvariant();
                query = query.Where(x => x.Direction == dir);
            }
            if (!string.IsNullOrWhiteSpace(category))
            {
                var cat = category.Trim().ToLowerInvariant();
                query = query.Where(x => x.Category == cat);
            }
            if (!string.IsNullOrWhiteSpace(status))
            {
                var st = status.Trim().ToLowerInvariant();
                query = query.Where(x => x.Status == st);
            }
            if (from.HasValue) query = query.Where(x => x.ExpectedDate >= from.Value);
            if (to.HasValue) query = query.Where(x => x.ExpectedDate <= to.Value);

            var rows = await query
                .OrderBy(x => x.ExpectedDate)
                .ThenBy(x => x.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            return Results.Ok(new { items = rows.Select(ToDto).ToArray() });
        })
        .RequireAuthorization(CashPermissions.PlannedItemView)
        .WithName("ListCashPlannedItems")
        .WithSummary("List manual planned cash inflows and outflows");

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

            var row = await db.PlannedItems.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            return row is null ? Results.NotFound() : Results.Ok(ToDto(row));
        })
        .RequireAuthorization(CashPermissions.PlannedItemView)
        .WithName("GetCashPlannedItem")
        .WithSummary("Get a single manual planned cash item");

        group.MapPost("", async (
            CreatePlannedCashItemRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            PlannedCashItem item;
            try
            {
                item = PlannedCashItem.Create(
                    tenantId, req.ProjectId, req.Direction, req.Category, req.Label,
                    req.ExpectedDate, req.Amount, req.Currency, req.Confidence, req.Notes, actorId, clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.planned_item_invalid", message = ex.Message });
            }

            db.PlannedItems.Add(item);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Created($"/api/v1/cash/planned-items/{item.Id}", ToDto(item));
        })
        .RequireAuthorization(CashPermissions.PlannedItemManage)
        .WithName("CreateCashPlannedItem")
        .WithSummary("Create a manual planned cash item");

        group.MapPatch("{id:guid}", async (
            Guid id,
            UpdatePlannedCashItemRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var item = await db.PlannedItems
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (item is null) return Results.NotFound();

            try
            {
                item.UpdatePlanned(req.Label, req.ExpectedDate, req.Amount, req.Confidence, req.Notes, actorId, clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.planned_item_invalid", message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.planned_item_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(item));
        })
        .RequireAuthorization(CashPermissions.PlannedItemManage)
        .WithName("UpdateCashPlannedItem")
        .WithSummary("Update a manual planned cash item");

        MapTransition(group, "realize", "RealizeCashPlannedItem", "Mark a planned cash item as realized",
            (p, a, c) => p.MarkRealized(a, c));
        MapTransition(group, "cancel", "CancelCashPlannedItem", "Cancel a planned cash item",
            (p, a, c) => p.Cancel(a, c));
    }

    private static void MapTransition(
        RouteGroupBuilder group,
        string action,
        string name,
        string summary,
        Action<PlannedCashItem, Guid, IClock> apply)
    {
        group.MapPost($"{{id:guid}}/{action}", async (
            Guid id,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var item = await db.PlannedItems
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (item is null) return Results.NotFound();

            try
            {
                apply(item, actorId, clock);
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.planned_item_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(item));
        })
        .RequireAuthorization(CashPermissions.PlannedItemManage)
        .WithName(name)
        .WithSummary(summary);
    }

    private static PlannedCashItemDto ToDto(PlannedCashItem p) => new(
        p.Id,
        p.ProjectId,
        p.Direction,
        p.Category,
        p.Label,
        p.ExpectedDate,
        p.Amount,
        p.Currency,
        p.Confidence,
        p.Status,
        p.Notes,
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
