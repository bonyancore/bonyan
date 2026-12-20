using System.Security.Claims;
using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Api;

internal static class BankAccountEndpoints
{
    public static void MapBankAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cash/bank-accounts")
            .WithTags("Cash Bank Accounts")
            .WithMetadata(new ModuleCodeEndpointMetadata("cash"));

        group.MapGet("", async (
            HttpContext ctx,
            IAuthorizationService auth,
            ITenantSetter tenantSetter,
            bool activeOnly = true,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var unmasked = (await auth.AuthorizeAsync(ctx.User, CashPermissions.BankAccountManage).ConfigureAwait(false)).Succeeded;
            var query = db.BankAccounts.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (activeOnly) query = query.Where(x => x.IsActive);

            var rows = await query
                .OrderByDescending(x => x.IsDefault)
                .ThenBy(x => x.AccountName)
                .ToListAsync(ct)
                .ConfigureAwait(false);

            return Results.Ok(new { items = rows.Select(r => ToDto(r, unmasked)).ToArray() });
        })
        .RequireAuthorization(CashPermissions.BankAccountView)
        .WithName("ListCashBankAccounts")
        .WithSummary("List company bank accounts (account numbers masked unless manage permission is granted)");

        group.MapGet("{id:guid}", async (
            Guid id,
            HttpContext ctx,
            IAuthorizationService auth,
            ITenantSetter tenantSetter,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenant(ctx.User, out var tenantId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var row = await db.BankAccounts.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (row is null) return Results.NotFound();

            var unmasked = (await auth.AuthorizeAsync(ctx.User, CashPermissions.BankAccountManage).ConfigureAwait(false)).Succeeded;
            return Results.Ok(ToDto(row, unmasked));
        })
        .RequireAuthorization(CashPermissions.BankAccountView)
        .WithName("GetCashBankAccount")
        .WithSummary("Get a single company bank account");

        group.MapPost("", async (
            CreateBankAccountRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var duplicate = await db.BankAccounts
                .AnyAsync(x => x.TenantId == tenantId && x.AccountNumber == req.AccountNumber.Trim(), ct)
                .ConfigureAwait(false);
            if (duplicate)
                return Results.Conflict(new { code = "cash.bank_account_duplicate", message = "A bank account with this number already exists." });

            BankAccount account;
            try
            {
                account = BankAccount.Create(
                    tenantId,
                    req.AccountName,
                    req.BankName,
                    req.Currency,
                    req.AccountNumber,
                    req.Iban,
                    req.Branch,
                    req.OpeningBalance,
                    req.OpeningBalanceDate,
                    req.IsDefault,
                    req.Notes,
                    actorId,
                    clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.bank_account_invalid", message = ex.Message });
            }

            db.BankAccounts.Add(account);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Created($"/api/v1/cash/bank-accounts/{account.Id}", ToDto(account, unmasked: true));
        })
        .RequireAuthorization(CashPermissions.BankAccountManage)
        .WithName("CreateCashBankAccount")
        .WithSummary("Register a company bank account");

        group.MapPatch("{id:guid}", async (
            Guid id,
            UpdateBankAccountRequest req,
            HttpContext ctx,
            ITenantSetter tenantSetter,
            IClock clock,
            CancellationToken ct = default) =>
        {
            if (!TryGetTenantAndActor(ctx.User, out var tenantId, out var actorId)) return Results.Forbid();
            using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
            var db = ctx.RequestServices.GetService<CashDbContext>();
            if (db is null) return Results.Problem("Database not available.", statusCode: 503);

            var account = await db.BankAccounts
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (account is null) return Results.NotFound();

            try
            {
                account.Update(
                    req.AccountName,
                    req.BankName,
                    req.Branch,
                    req.OpeningBalance,
                    req.OpeningBalanceDate,
                    req.IsDefault,
                    req.Notes,
                    actorId,
                    clock);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "cash.bank_account_invalid", message = ex.Message });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(account, unmasked: true));
        })
        .RequireAuthorization(CashPermissions.BankAccountManage)
        .WithName("UpdateCashBankAccount")
        .WithSummary("Update company bank account metadata or opening balance");

        group.MapPost("{id:guid}/deactivate", async (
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

            var account = await db.BankAccounts
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)
                .ConfigureAwait(false);
            if (account is null) return Results.NotFound();

            account.Deactivate(actorId, clock);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Results.Ok(ToDto(account, unmasked: true));
        })
        .RequireAuthorization(CashPermissions.BankAccountManage)
        .WithName("DeactivateCashBankAccount")
        .WithSummary("Deactivate a company bank account");
    }

    private static BankAccountDto ToDto(BankAccount a, bool unmasked) => new(
        a.Id,
        a.AccountName,
        a.BankName,
        a.Currency,
        a.FormatAccountNumber(unmasked),
        a.Branch,
        a.OpeningBalance,
        a.OpeningBalanceDate,
        a.IsDefault,
        a.IsActive,
        a.Notes,
        a.CreatedAt,
        a.UpdatedAt);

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
