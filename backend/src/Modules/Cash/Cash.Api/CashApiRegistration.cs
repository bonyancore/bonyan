using System.Security.Claims;
using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Web.Errors;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Api;

public static class CashApiRegistration
{
    public static IEndpointRouteBuilder MapCashEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapReceivableEndpoints(endpoints);
        MapPayableEndpoints(endpoints);
        MapForecastEndpoints(endpoints);
        endpoints.MapBankAccountEndpoints();
        endpoints.MapChequeEndpoints();
        endpoints.MapCommitmentEndpoints();
        endpoints.MapPayrollPlanEndpoints();
        endpoints.MapPlannedCashItemEndpoints();
        endpoints.MapAgingEndpoints();
        endpoints.MapPaymentProposalEndpoints();
        endpoints.MapReceivableDeltaEndpoints();
        endpoints.MapBankStatementEndpoints();
        return endpoints;
    }

    private static void MapReceivableEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/receivables")
            .WithTags("Cash Receivables")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx,
            IReceivableRepository repo,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            Guid? projectId,
            bool? receivedOnly,
            int pageSize = 50,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            if (pageSize is < 1 or > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                { ["pageSize"] = ["pageSize must be between 1 and 100."] });

            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = GetDb(ctx);
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var query = db.Receivables.Where(r => r.TenantId == tenantId);
            if (projectId.HasValue)
            {
                var access = await projects.EnsureAccessAsync(
                    projectId.Value, isWrite: false, CashPermissions.ReceivableView, ct);
                if (access.IsFailure) return FromAccessError(access.Error);
                query = query.Where(r => r.ProjectId == projectId.Value);
            }
            else
            {
                var visible = await projects.GetVisibleProjectsAsync(ct);
                if (!visible.HasViewAll)
                    query = query.Where(r => visible.ProjectIds.Contains(r.ProjectId));
            }

            if (receivedOnly == true) query = query.Where(r => r.Received);
            if (receivedOnly == false) query = query.Where(r => !r.Received);

            var items = await query
                .OrderBy(r => r.ExpectedDate).ThenBy(r => r.Id)
                .Take(pageSize + 1)
                .Select(r => ToDto(r))
                .ToListAsync(ct);

            var hasMore = items.Count > pageSize;
            return Results.Ok(new { items = items.Take(pageSize), hasMore });
        })
        .RequireAuthorization(CashPermissions.ReceivableView)
        .WithName("ListReceivables");

        group.MapGet("{id:guid}", async (
            Guid id, HttpContext ctx, ITenantSetter tenantSetter,
            IProjectContext projects, CancellationToken ct) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = GetDb(ctx);
            if (db is null) return Results.Problem(statusCode: 503);

            var r = await db.Receivables.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (r is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                r.ProjectId, isWrite: false, CashPermissions.ReceivableView, ct);
            return access.IsFailure ? FromAccessError(access.Error) : Results.Ok(ToDto(r));
        })
        .RequireAuthorization(CashPermissions.ReceivableView)
        .WithName("GetReceivable");

        group.MapPost("", async (
            CreateReceivableRequest req, HttpContext ctx,
            IReceivableRepository repo, ITenantSetter tenantSetter,
            IProjectContext projects, IForecastDirtyTracker dirty, IClock clock, CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

            var access = await projects.EnsureAccessAsync(
                req.ProjectId, isWrite: true, CashPermissions.ReceivableManage, ct);
            if (access.IsFailure) return FromAccessError(access.Error);

            var existing = await repo.FindBySourceAsync(tenantId, req.SourceId, req.SourceType, ct);
            if (existing is not null)
                return Results.Conflict(new { error = CashErrorCodes.DuplicateSource });

            var receivable = Receivable.Create(
                tenantId, req.ProjectId, req.SourceType, req.SourceId, req.SourceVersion,
                req.ExpectedDate, req.AmountBase, req.Currency, req.ProbabilityPct,
                actorId, clock, req.Notes, req.SourceParentId);

            await dirty.MarkDirtyAsync(tenantId, receivable.ProjectId,
                ForecastDirtyReasons.ReceivableCreated, clock.UtcNow, ct);
            await repo.AddAsync(receivable, ct);
            return Results.Created($"/api/v1/cash/receivables/{receivable.Id}", ToDto(receivable));
        })
        .RequireAuthorization(CashPermissions.ReceivableManage)
        .WithMetadata(IdempotencyMetadata.Required)
        .WithName("CreateReceivable");

        group.MapPatch("{id:guid}/mark-received", async (
            Guid id, MarkReceivedRequest req, HttpContext ctx,
            IReceivableRepository repo, IReceivableReceiptRepository receipts,
            ITenantSetter tenantSetter, IProjectContext projects,
            IForecastDirtyTracker dirty, IClock clock, CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

            var receivable = await repo.GetAsync(tenantId, id, ct);
            if (receivable is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: true, CashPermissions.ReceivableManage, ct);
            if (access.IsFailure) return FromAccessError(access.Error);

            // G16: partial and multiple receipts are recorded as separate collection entries.
            receivable.RecordReceipt(req.ReceivedDate, req.ReceivedAmountBase, actorId, clock);
            var receipt = ReceivableReceipt.Create(
                tenantId, receivable.ProjectId, receivable.Id,
                req.ReceivedDate, req.ReceivedAmountBase, actorId, clock.UtcNow, req.Notes);
            await dirty.MarkDirtyAsync(tenantId, receivable.ProjectId,
                ForecastDirtyReasons.ReceivableReceived, clock.UtcNow, ct);
            await repo.UpdateAsync(receivable, ct);
            await receipts.AddAsync(receipt, ct);
            return Results.NoContent();
        })
        .RequireAuthorization(CashPermissions.ReceivableManage)
        .WithName("MarkReceivableReceived");

        // G16: collection history for a receivable (all partial receipts in time order).
        group.MapGet("{id:guid}/history", async (
            Guid id, HttpContext ctx,
            IReceivableRepository repo, IReceivableReceiptRepository receipts,
            ITenantSetter tenantSetter, IProjectContext projects, CancellationToken ct) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

            var receivable = await repo.GetAsync(tenantId, id, ct);
            if (receivable is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(
                receivable.ProjectId, isWrite: false, CashPermissions.ReceivableView, ct);
            if (access.IsFailure) return FromAccessError(access.Error);

            var entries = await receipts.ListAsync(tenantId, id, ct);
            return Results.Ok(entries.Select(ToReceiptDto));
        })
        .RequireAuthorization(CashPermissions.ReceivableView)
        .WithName("GetReceivableHistory")
        .WithSummary("List collection history for a receivable");
    }

    private static void MapPayableEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/payables")
            .WithTags("Cash Payables")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx, ITenantSetter tenantSetter, IProjectContext projects,
            Guid? projectId, bool? paidOnly,
            int pageSize = 50, CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            if (pageSize is < 1 or > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                { ["pageSize"] = ["pageSize must be between 1 and 100."] });

            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = GetDb(ctx);
            if (db is null) return Results.Problem(statusCode: 503);

            var query = db.Payables.Where(p => p.TenantId == tenantId);
            if (projectId.HasValue)
            {
                var access = await projects.EnsureAccessAsync(
                    projectId.Value, isWrite: false, CashPermissions.PayableView, ct);
                if (access.IsFailure) return FromAccessError(access.Error);
                query = query.Where(p => p.ProjectId == projectId.Value);
            }
            else
            {
                var visible = await projects.GetVisibleProjectsAsync(ct);
                if (!visible.HasViewAll)
                    query = query.Where(p => visible.ProjectIds.Contains(p.ProjectId));
            }

            if (paidOnly == true) query = query.Where(p => p.Paid);
            if (paidOnly == false) query = query.Where(p => !p.Paid);

            var items = await query
                .OrderBy(p => p.DueDate).ThenBy(p => p.Priority).ThenBy(p => p.Id)
                .Take(pageSize + 1)
                .Select(p => ToPayableDto(p))
                .ToListAsync(ct);

            var hasMore = items.Count > pageSize;
            return Results.Ok(new { items = items.Take(pageSize), hasMore });
        })
        .RequireAuthorization(CashPermissions.PayableView)
        .WithName("ListPayables");

        group.MapGet("{id:guid}", async (
            Guid id, HttpContext ctx, ITenantSetter tenantSetter,
            IProjectContext projects, CancellationToken ct) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = GetDb(ctx);
            if (db is null) return Results.Problem(statusCode: 503);

            var p = await db.Payables.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
            if (p is null) return Results.NotFound();
            var access = await projects.EnsureAccessAsync(
                p.ProjectId, isWrite: false, CashPermissions.PayableView, ct);
            return access.IsFailure ? FromAccessError(access.Error) : Results.Ok(ToPayableDto(p));
        })
        .RequireAuthorization(CashPermissions.PayableView)
        .WithName("GetPayable");

        group.MapPatch("{id:guid}/mark-paid", async (
            Guid id, MarkPaidRequest req, HttpContext ctx,
            IPayableRepository repo, ITenantSetter tenantSetter,
            IProjectContext projects, IForecastDirtyTracker dirty, IClock clock, CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

            var payable = await repo.GetAsync(tenantId, id, ct);
            if (payable is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(
                payable.ProjectId, isWrite: true, CashPermissions.PayablePlan, ct);
            if (access.IsFailure) return FromAccessError(access.Error);

            payable.MarkPaid(req.PaidDate, req.PaidAmountBase, actorId, clock);
            await dirty.MarkDirtyAsync(tenantId, payable.ProjectId,
                ForecastDirtyReasons.PayablePaid, clock.UtcNow, ct);
            await repo.UpdateAsync(payable, ct);
            return Results.NoContent();
        })
        .RequireAuthorization(CashPermissions.PayablePlan)
        .WithName("MarkPayablePaid");

        group.MapPatch("{id:guid}/propose", async (
            Guid id, PlanPayableRequest req, HttpContext ctx,
            IPayableRepository repo, IPayablePlanAuditRepository audit,
            ITenantSetter tenantSetter, IProjectContext projects, IForecastDirtyTracker dirty,
            IClock clock, CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

            var payable = await repo.GetAsync(tenantId, id, ct);
            if (payable is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(
                payable.ProjectId, isWrite: true, CashPermissions.PayablePropose, ct);
            if (access.IsFailure) return FromAccessError(access.Error);

            var changed = payable.ProposePlan(req.Priority, req.ProposedPayDate, req.PlannedPayReason, actorId, clock);
            if (changed)
            {
                await audit.RecordAsync(PayablePlanAudit.Create(
                    tenantId, payable.ProjectId, payable.Id, PayablePlanActions.Proposed,
                    payable.Priority, payable.ProposedPayDate, payable.PlannedPayDate,
                    payable.ProposedPayReason, actorId, clock.UtcNow), ct);
                await dirty.MarkDirtyAsync(tenantId, payable.ProjectId,
                    ForecastDirtyReasons.PayablePlanned, clock.UtcNow, ct);
                await repo.UpdateAsync(payable, ct);
            }
            return Results.Ok(ToPayableDto(payable));
        })
        .RequireAuthorization(CashPermissions.PayablePropose)
        .WithName("ProposePayablePlan");

        group.MapPatch("{id:guid}/plan", async (
            Guid id, PlanPayableRequest req, HttpContext ctx,
            IPayableRepository repo, IPayablePlanAuditRepository audit,
            ITenantSetter tenantSetter, IProjectContext projects, IForecastDirtyTracker dirty,
            IClock clock, CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

            var payable = await repo.GetAsync(tenantId, id, ct);
            if (payable is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(
                payable.ProjectId, isWrite: true, CashPermissions.PayablePlan, ct);
            if (access.IsFailure) return FromAccessError(access.Error);

            string action;
            bool changed;
            if (req.Reject)
            {
                changed = payable.RejectProposal(actorId, clock);
                action = PayablePlanActions.Rejected;
            }
            else
            {
                changed = payable.Plan(req.Priority, req.PlannedPayDate, req.PlannedPayReason, req.Confirm, actorId, clock);
                action = req.Confirm ? PayablePlanActions.Confirmed : PayablePlanActions.Planned;
            }

            if (changed)
            {
                await audit.RecordAsync(PayablePlanAudit.Create(
                    tenantId, payable.ProjectId, payable.Id, action,
                    payable.Priority, payable.ProposedPayDate, payable.PlannedPayDate,
                    req.PlannedPayReason, actorId, clock.UtcNow), ct);
                await dirty.MarkDirtyAsync(tenantId, payable.ProjectId,
                    ForecastDirtyReasons.PayablePlanned, clock.UtcNow, ct);
                await repo.UpdateAsync(payable, ct);
            }
            return Results.Ok(ToPayableDto(payable));
        })
        .RequireAuthorization(CashPermissions.PayablePlan)
        .WithName("PlanPayable");

        group.MapGet("{id:guid}/history", async (
            Guid id, HttpContext ctx,
            IPayableRepository repo, IPayablePlanAuditRepository audit,
            ITenantSetter tenantSetter, IProjectContext projects, CancellationToken ct) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));

            var payable = await repo.GetAsync(tenantId, id, ct);
            if (payable is null) return Results.NotFound();

            var access = await projects.EnsureAccessAsync(
                payable.ProjectId, isWrite: false, CashPermissions.PayableView, ct);
            if (access.IsFailure) return FromAccessError(access.Error);

            var entries = await audit.ListAsync(tenantId, id, ct);
            return Results.Ok(entries.Select(ToAuditDto));
        })
        .RequireAuthorization(CashPermissions.PayableView)
        .WithName("GetPayablePlanHistory");
    }

    private static void MapForecastEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/forecast")
            .WithTags("Cash Forecast")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx,
            ICashForecastService svc,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IClock clock,
            Guid projectId,
            DateOnly? startWeek,
            int weeks = 13,
            decimal floorAmount = 0,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            if (weeks is < 1 or > 52)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                { ["weeks"] = ["weeks must be between 1 and 52."] });

            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var access = await projects.EnsureAccessAsync(
                projectId, isWrite: false, CashPermissions.ForecastView, ct);
            if (access.IsFailure) return FromAccessError(access.Error);

            var start = startWeek ?? GetCurrentWeekStart(clock.UtcNow.UtcDateTime);
            var forecast = await svc.GetForecastAsync(tenantId, projectId, start, weeks, floorAmount, ct);
            return Results.Ok(forecast);
        })
        .RequireAuthorization(CashPermissions.ForecastView)
        .WithName("GetCashForecast");

        group.MapGet("consolidated", async (
            HttpContext ctx,
            ICashForecastService svc,
            ITenantSetter tenantSetter,
            IProjectContext projects,
            IClock clock,
            [Microsoft.AspNetCore.Mvc.FromQuery] Guid[] projectIds,
            DateOnly? startWeek,
            int weeks = 13,
            decimal floorAmount = 0,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            if (weeks is < 1 or > 52)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                { ["weeks"] = ["weeks must be between 1 and 52."] });
            if (projectIds.Length == 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                { ["projectIds"] = ["At least one projectId is required."] });

            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            foreach (var id in projectIds.Distinct())
            {
                var access = await projects.EnsureAccessAsync(
                    id, isWrite: false, CashPermissions.ForecastView, ct);
                if (access.IsFailure) return FromAccessError(access.Error);
            }

            var start = startWeek ?? GetCurrentWeekStart(clock.UtcNow.UtcDateTime);
            var forecast = await svc.GetConsolidatedForecastAsync(tenantId, projectIds, start, weeks, floorAmount, ct);
            return Results.Ok(forecast);
        })
        .RequireAuthorization(CashPermissions.ForecastView)
        .WithName("GetConsolidatedCashForecast");

        // BR-CSH-06: per-project forecast settings (opening balance).
        group.MapGet("settings", async (
            HttpContext ctx,
                        IForecastSettingsRepository repo, ITenantSetter tenantSetter,
            IProjectContext projects, IClock clock,
            Guid projectId,
            CancellationToken ct) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var access = await projects.EnsureAccessAsync(
                projectId, isWrite: false, CashPermissions.ForecastView, ct);
            if (access.IsFailure) return FromAccessError(access.Error);
            var setting = await repo.GetAsync(tenantId, projectId, ct);
            var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
            return Results.Ok(new ForecastSettingsDto(
                projectId, setting?.OpeningBalanceAmount ?? 0m,
                setting?.Currency ?? "SAR", setting?.OpeningBalanceDate ?? today,
                setting is not null));
        })
        .RequireAuthorization(CashPermissions.ForecastView)
        .WithName("GetForecastSettings");

        group.MapPut("settings", async (
            UpdateForecastSettingsRequest req, HttpContext ctx,
            IForecastSettingsRepository repo, ITenantSetter tenantSetter,
            IProjectContext projects, IForecastDirtyTracker dirty,
            IClock clock, Guid projectId, CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var access = await projects.EnsureAccessAsync(
                projectId, isWrite: true, CashPermissions.PayablePlan, ct);
            if (access.IsFailure) return FromAccessError(access.Error);
            var currency = string.IsNullOrWhiteSpace(req.Currency) ? "SAR" : req.Currency;
            var openingDate = req.OpeningBalanceDate ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
            var setting = await repo.UpsertAsync(
                tenantId, projectId, req.OpeningBalanceAmount, currency, openingDate,
                actorId, clock, saveChanges: false, ct);
            await dirty.MarkDirtyAsync(tenantId, projectId,
                ForecastDirtyReasons.ForecastSettingsUpdated, clock.UtcNow, ct);
            var db = GetDb(ctx);
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new ForecastSettingsDto(
                projectId, setting.OpeningBalanceAmount, setting.Currency,
                setting.OpeningBalanceDate, true));
        })
        // Spec 10: finance-only write uses the unified cash.payable.plan permission.
        .RequireAuthorization(CashPermissions.PayablePlan)
        .WithName("UpdateForecastSettings");
    }

    private static DateOnly GetCurrentWeekStart(DateTime utcNow)
    {
        // Spec 10: week starts on Saturday by default (locale.week_start, 01 BR-PLT-153).
        var today = DateOnly.FromDateTime(utcNow);
        var daysSinceSaturday = ((int)today.DayOfWeek + 1) % 7;
        return today.AddDays(-daysSinceSaturday);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static IResult FromAccessError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static Construction.Cash.Infrastructure.Persistence.CashDbContext? GetDb(HttpContext ctx) =>
        ctx.RequestServices.GetService(typeof(Construction.Cash.Infrastructure.Persistence.CashDbContext))
            as Construction.Cash.Infrastructure.Persistence.CashDbContext;

    private static bool TryGetTenant(ClaimsPrincipal principal, out Guid tenantId)
    {
        tenantId = Guid.Empty;
        return Guid.TryParse(principal.FindFirstValue("tid"), out tenantId) && tenantId != Guid.Empty;
    }

    private static bool TryGetTenantAndActor(ClaimsPrincipal principal, out Guid tenantId, out Guid actorId)
    {
        actorId = Guid.Empty;
        if (!TryGetTenant(principal, out tenantId)) return false;
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(sub, out actorId) && actorId != Guid.Empty;
    }

    private static ReceivableDto ToDto(Receivable r) => new(
        r.Id, r.ProjectId, r.SourceType, r.SourceId, r.SourceVersion, r.SourceParentId,
        r.ExpectedDate, r.AmountBase, r.Currency, r.ProbabilityPct, r.Confidence,
        r.Received, r.ReceivedDate, r.ReceivedAmountBase, r.Notes,
        r.CreatedAt, r.UpdatedAt, r.RowVersion);

    private static ReceivableReceiptDto ToReceiptDto(ReceivableReceipt r) => new(
        r.Id, r.ReceivableId, r.ReceivedDate, r.AmountBase, r.ActorId, r.Notes, r.OccurredAt);

    private static PayablePlanAuditDto ToAuditDto(PayablePlanAudit a) => new(
        a.Id, a.PayableId, a.Action, a.Priority, a.ProposedPayDate, a.PlannedPayDate,
        a.Reason, a.ActorId, a.OccurredAt);

    private static PayableDto ToPayableDto(Payable p) => new(
        p.Id, p.ProjectId, p.SourceType, p.SourceId, p.SourceVersion,
        p.DueDate, p.AmountBase, p.Currency, p.Priority, p.PaymentTerms,
        p.Status, p.PreviousStatus, p.DisputedReason,
        p.PlannedPayDate, p.ProposedPayDate, p.ProposedPayReason, p.PlannedPayReason,
        p.Paid, p.PaidDate, p.PaidAmountBase, p.Notes,
        p.CreatedAt, p.UpdatedAt, p.RowVersion);
}
