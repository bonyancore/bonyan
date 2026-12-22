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

internal static class PayrollPlanEndpoints
{
    public static void MapPayrollPlanEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/payroll-plans")
            .WithTags("Cash Payroll Plans")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx,
            ITenantSetter tenantSetter,
            Guid? projectId,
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

            var query = db.PayrollPlans.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (projectId.HasValue) query = query.Where(x => x.ProjectId == projectId.Value);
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
            if (from.HasValue) query = query.Where(x => x.PayDate >= from.Value);
            if (to.HasValue) query = query.Where(x => x.PayDate <= to.Value);

            var rows = await query
                .OrderBy(x => x.PayDate)
                .ThenBy(x => x.Category)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            return Results.Ok(new { items = rows.Select(ToDto).ToArray() });
        })
        .RequireAuthorization(CashPermissions.PayrollView)
        .WithName("ListCashPayrollPlans")
        .WithSummary("List payroll plan category totals");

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

            var row = await db.PayrollPlans.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            return row is null ? Results.NotFound() : Results.Ok(ToDto(row));
        })
        .RequireAuthorization(CashPermissions.PayrollView)
        .WithName("GetCashPayrollPlan")
        .WithSummary("Get a single payroll plan entry");

        group.MapPost("", async (
            CreatePayrollPlanRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            PayrollPlan plan;
            try
            {
                plan = PayrollPlan.Create(
                    tenantId, req.ProjectId, req.Category, req.Label, req.PayDate,
                    req.Amount, req.Currency, req.Headcount, req.Notes, actorId, clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.payroll_plan_invalid", message = ex.Message });
            }

            db.PayrollPlans.Add(plan);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Created($"/api/v1/cash/payroll-plans/{plan.Id}", ToDto(plan));
        })
        .RequireAuthorization(CashPermissions.PayrollManage)
        .WithName("CreateCashPayrollPlan")
        .WithSummary("Create a planned payroll category total");

        group.MapPatch("{id:guid}", async (
            Guid id,
            UpdatePayrollPlanRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var plan = await db.PayrollPlans
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (plan is null) return Results.NotFound();

            try
            {
                plan.UpdatePlanned(req.Label, req.PayDate, req.Amount, req.Headcount, req.Notes, actorId, clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.payroll_plan_invalid", message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.payroll_plan_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(plan));
        })
        .RequireAuthorization(CashPermissions.PayrollManage)
        .WithName("UpdateCashPayrollPlan")
        .WithSummary("Update a planned payroll entry");

        MapTransition(group, "approve", "ApproveCashPayrollPlan", "Approve a planned payroll entry",
            (p, a, c) => p.Approve(a, c));
        MapTransition(group, "mark-paid", "MarkCashPayrollPlanPaid", "Mark an approved payroll entry as paid",
            (p, a, c) => p.MarkPaid(a, c));
        MapTransition(group, "cancel", "CancelCashPayrollPlan", "Cancel a planned or approved payroll entry",
            (p, a, c) => p.Cancel(a, c));
    }

    private static void MapTransition(
        RouteGroupBuilder group,
        string action,
        string name,
        string summary,
        Action<PayrollPlan, Guid, IClock> apply)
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

            var plan = await db.PayrollPlans
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (plan is null) return Results.NotFound();

            try
            {
                apply(plan, actorId, clock);
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { code = "cash.payroll_plan_invalid_transition", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(plan));
        })
        .RequireAuthorization(CashPermissions.PayrollManage)
        .WithName(name)
        .WithSummary(summary);
    }

    private static PayrollPlanDto ToDto(PayrollPlan p) => new(
        p.Id,
        p.ProjectId,
        p.Category,
        p.Label,
        p.PayDate,
        p.Amount,
        p.Currency,
        p.Headcount,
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
