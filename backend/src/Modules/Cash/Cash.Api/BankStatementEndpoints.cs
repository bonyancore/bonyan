using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Application.Ports;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cash.Api;

internal static class BankStatementEndpoints
{
    public static void MapBankStatementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/bank-statements")
            .WithTags("Cash Bank Statements")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx,
            IBankStatementService service,
            ITenantSetter tenantSetter,
            Guid? bankAccountId,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var items = await service.ListAsync(tenantId, bankAccountId, ct);
            return Results.Ok(new { items });
        })
        .RequireAuthorization(CashPermissions.BankAccountView)
        .WithName("ListCashBankStatements")
        .WithSummary("List imported bank statements with reconciliation variance");

        group.MapGet("{id:guid}", async (
            Guid id,
            HttpContext ctx,
            IBankStatementService service,
            ITenantSetter tenantSetter,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var statement = await service.GetAsync(tenantId, id, ct);
            return statement is null ? Results.NotFound() : Results.Ok(statement);
        })
        .RequireAuthorization(CashPermissions.BankAccountView)
        .WithName("GetCashBankStatement")
        .WithSummary("Get an imported bank statement, its lines and closing-balance variance");

        group.MapPost("import", async (
            ImportBankStatementRequest req,
            HttpContext ctx,
            IBankStatementService service,
            ITenantSetter tenantSetter,
            IUserContext userContext,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            if (userContext.UserId is not { } actorId) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var result = await service.ImportAsync(tenantId, req, actorId, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/cash/bank-statements/{result.Value.Id}", result.Value)
                : CashEndpointErrors.FromError(result.Error);
        })
        .RequireAuthorization(CashPermissions.BankAccountManage)
        .WithName("ImportCashBankStatement")
        .WithSummary("Import a bank statement CSV and auto-match executed payables/receivables");

        group.MapPost("{id:guid}/auto-match", async (
            Guid id,
            HttpContext ctx,
            IBankStatementService service,
            ITenantSetter tenantSetter,
            IUserContext userContext,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            if (userContext.UserId is not { } actorId) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var result = await service.AutoMatchAsync(tenantId, id, actorId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : CashEndpointErrors.FromError(result.Error);
        })
        .RequireAuthorization(CashPermissions.BankAccountManage)
        .WithName("AutoMatchCashBankStatement")
        .WithSummary("Re-run automatic matching of unmatched statement lines");

        group.MapPost("{id:guid}/lines/{lineId:guid}/match", async (
            Guid id,
            Guid lineId,
            ManualMatchBankStatementLineRequest req,
            HttpContext ctx,
            IBankStatementService service,
            ITenantSetter tenantSetter,
            IUserContext userContext,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            if (userContext.UserId is not { } actorId) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var result = await service.ManualMatchAsync(tenantId, id, lineId, req, actorId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : CashEndpointErrors.FromError(result.Error);
        })
        .RequireAuthorization(CashPermissions.BankAccountManage)
        .WithName("ManualMatchCashBankStatementLine")
        .WithSummary("Manually match an unmatched statement line to one executed payable or receivable");

        group.MapGet("{id:guid}/export", async (
            Guid id,
            HttpContext ctx,
            IBankStatementService service,
            ITenantSetter tenantSetter,
            string? format,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var requested = format;
            if (string.IsNullOrWhiteSpace(requested))
            {
                var accept = ctx.Request.Headers.Accept.ToString();
                requested = accept.Contains("application/pdf", StringComparison.OrdinalIgnoreCase)
                    ? "pdf"
                    : "csv";
            }

            var result = await service.ExportAsync(tenantId, id, requested, ct);
            return result.IsSuccess
                ? Results.File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
                : CashEndpointErrors.FromError(result.Error);
        })
        .RequireAuthorization(CashPermissions.BankAccountView)
        .WithName("ExportCashBankStatement")
        .WithSummary("Export a bank statement as CSV or PDF");
    }

    private static bool TryGetTenant(HttpContext ctx, out Guid tenantId)
    {
        tenantId = Guid.Empty;
        return Guid.TryParse(ctx.User.FindFirst("tid")?.Value, out tenantId) && tenantId != Guid.Empty;
    }
}
