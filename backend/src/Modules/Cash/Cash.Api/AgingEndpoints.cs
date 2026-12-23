using System.Security.Claims;
using Construction.Cash.Contracts;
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

internal static class AgingEndpoints
{
    public static void MapAgingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/aging")
            .WithTags("Cash Aging")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("/receivables", async (
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IClock clock,
            Guid? projectId,
            DateOnly? asOf,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var query = db.Receivables.AsNoTracking().Where(x => x.TenantId == tenantId && !x.Received);
            if (projectId.HasValue)
            {
                var access = await projects.EnsureAccessAsync(projectId.Value, isWrite: false, CashPermissions.ReceivableView, ct).ConfigureAwait(false);
                if (access.IsFailure) return Results.Forbid();
                query = query.Where(x => x.ProjectId == projectId.Value);
            }
            else
            {
                var visible = await projects.GetVisibleProjectsAsync(ct).ConfigureAwait(false);
                if (!visible.HasViewAll)
                    query = query.Where(x => visible.ProjectIds.Contains(x.ProjectId));
            }

            var items = await query
                .Select(x => new ValueTuple<string, DateOnly, decimal>(x.Currency, x.ExpectedDate, x.AmountBase))
                .ToListAsync(ct)
                .ConfigureAwait(false);

            var asOfDate = asOf ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
            return Results.Ok(AgingCalculator.Build("receivables", asOfDate, projectId, items));
        })
        .RequireAuthorization(CashPermissions.ReceivableView)
        .WithName("GetReceivablesAging")
        .WithSummary("Get receivable aging buckets grouped by currency");

        group.MapGet("/payables", async (
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IClock clock,
            Guid? projectId,
            DateOnly? asOf,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var query = db.Payables.AsNoTracking().Where(x => x.TenantId == tenantId && !x.Paid && x.Status != PayableStatuses.Disputed);
            if (projectId.HasValue)
            {
                var access = await projects.EnsureAccessAsync(projectId.Value, isWrite: false, CashPermissions.PayableView, ct).ConfigureAwait(false);
                if (access.IsFailure) return Results.Forbid();
                query = query.Where(x => x.ProjectId == projectId.Value);
            }
            else
            {
                var visible = await projects.GetVisibleProjectsAsync(ct).ConfigureAwait(false);
                if (!visible.HasViewAll)
                    query = query.Where(x => visible.ProjectIds.Contains(x.ProjectId));
            }

            var items = await query
                .Select(x => new ValueTuple<string, DateOnly, decimal>(x.Currency, x.DueDate, x.AmountBase))
                .ToListAsync(ct)
                .ConfigureAwait(false);

            var asOfDate = asOf ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
            return Results.Ok(AgingCalculator.Build("payables", asOfDate, projectId, items));
        })
        .RequireAuthorization(CashPermissions.PayableView)
        .WithName("GetPayablesAging")
        .WithSummary("Get payable aging buckets grouped by currency (excludes disputed payables)");
    }

    private static bool TryGetTenant(ClaimsPrincipal user, out Guid tenantId)
    {
        var claim = user.FindFirst("tid") ?? user.FindFirst("tenant_id");
        return Guid.TryParse(claim?.Value, out tenantId) && tenantId != Guid.Empty;
    }
}
