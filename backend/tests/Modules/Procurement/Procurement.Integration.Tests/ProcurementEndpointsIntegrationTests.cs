using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Procurement.Api;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.GoodsReceipts;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

public sealed class ProcurementEndpointsIntegrationTests(ProcurementPostgresFixture fixture)
    : IClassFixture<ProcurementPostgresFixture>
{
    private static readonly Guid ProjectId = Guid.Parse("22222222-3333-4444-5555-000000000001");
    private static readonly Guid SupplierId = Guid.Parse("33333333-4444-5555-6666-000000000001");
    private static readonly Guid ActorId = Guid.Parse("44444444-5555-6666-7777-000000000001");

    [Fact]
    public async Task ReturnNoteEndpoints_CreatePostCancel_AllocateNumberAuditBalancesAndPublishEvents()
    {
        if (!fixture.Enabled) return;

        var tenant = TenantId.New();
        var seed = await SeedOrderAndReceiptAsync(tenant);
        await using var host = await ProcurementTestHost.StartAsync(fixture.AdminConnectionString);
        using var client = host.CreateClient(tenant, ActorId,
            ReturnNotePermissions.Create, ReturnNotePermissions.View, ReturnNotePermissions.Post, ReturnNotePermissions.Cancel);

        var createResponse = await client.PostAsJsonAsync("/api/v1/procurement/return-notes",
            new CreateReturnNoteRequest(ProjectId, seed.ReceiptId, DateOnly.FromDateTime(DateTime.UtcNow), "damaged goods", null,
                [new CreateReturnNoteLine(seed.ReceiptLineId, seed.PoLineId, 1, 3m, "BAG", 100m, "broken")]));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = (await createResponse.Content.ReadFromJsonAsync<ReturnNoteDetails>())!;
        Assert.Equal("draft", created.Status);
        Assert.Equal(300m, created.TotalAmount);
        var noteId = created.Id;

        var getResponse = await client.GetAsync($"/api/v1/procurement/return-notes/{noteId}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var postResponse = await client.PostAsync($"/api/v1/procurement/return-notes/{noteId}/post", null);
        var postBody = await postResponse.Content.ReadAsStringAsync();
        Assert.True(postResponse.StatusCode == HttpStatusCode.OK, postBody);
        var posted = (await postResponse.Content.ReadFromJsonAsync<ReturnNoteDetails>())!;
        Assert.Equal("posted", posted.Status);
        Assert.Equal("RTN-0001", posted.ReturnNumber);

        await using (var admin = await fixture.OpenAdminAsync())
        {
            await using var outbox = admin.CreateCommand();
            outbox.CommandText = """
                SELECT count(*) FROM platform.outbox
                WHERE tenant_id = @tenant AND type = @type AND payload->>'returnNoteId' = @id;
                """;
            outbox.Parameters.AddWithValue("tenant", tenant.Value);
            outbox.Parameters.AddWithValue("type", ReturnNotePostedV1.EventTypeName);
            outbox.Parameters.AddWithValue("id", noteId.ToString("D"));
            Assert.Equal(1L, (long)(await outbox.ExecuteScalarAsync())!);

            await using var balance = admin.CreateCommand();
            balance.CommandText = """
                SELECT received_qty FROM procurement.purchase_order_line_balances
                WHERE tenant_id = @tenant AND purchase_order_id = @po AND line_no = 1;
                """;
            balance.Parameters.AddWithValue("tenant", tenant.Value);
            balance.Parameters.AddWithValue("po", seed.PoId);
            Assert.Equal(7m, (decimal)(await balance.ExecuteScalarAsync())!);
        }

        var cancelResponse = await client.PostAsJsonAsync($"/api/v1/procurement/return-notes/{noteId}/cancel",
            new CancelReturnNoteRequest("entered by mistake"));
        var cancelBody = await cancelResponse.Content.ReadAsStringAsync();
        Assert.True(cancelResponse.StatusCode == HttpStatusCode.OK, cancelBody);
        var cancelled = (await cancelResponse.Content.ReadFromJsonAsync<ReturnNoteDetails>())!;
        Assert.Equal("cancelled", cancelled.Status);

        await using (var admin = await fixture.OpenAdminAsync())
        {
            await using var outbox = admin.CreateCommand();
            outbox.CommandText = """
                SELECT count(*) FROM platform.outbox
                WHERE tenant_id = @tenant AND type = @type AND payload->>'returnNoteId' = @id;
                """;
            outbox.Parameters.AddWithValue("tenant", tenant.Value);
            outbox.Parameters.AddWithValue("type", ReturnNoteCancelledV1.EventTypeName);
            outbox.Parameters.AddWithValue("id", noteId.ToString("D"));
            Assert.Equal(1L, (long)(await outbox.ExecuteScalarAsync())!);

            await using var balance = admin.CreateCommand();
            balance.CommandText = """
                SELECT received_qty FROM procurement.purchase_order_line_balances
                WHERE tenant_id = @tenant AND purchase_order_id = @po AND line_no = 1;
                """;
            balance.Parameters.AddWithValue("tenant", tenant.Value);
            balance.Parameters.AddWithValue("po", seed.PoId);
            Assert.Equal(10m, (decimal)(await balance.ExecuteScalarAsync())!);
        }

        using var noPerm = host.CreateClient(tenant, ActorId);
        var forbidden = await noPerm.PostAsJsonAsync("/api/v1/procurement/return-notes",
            new CreateReturnNoteRequest(ProjectId, seed.ReceiptId, DateOnly.FromDateTime(DateTime.UtcNow), "x", null,
                [new CreateReturnNoteLine(seed.ReceiptLineId, seed.PoLineId, 1, 1m, "BAG", 100m)]));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task SupplierInvoiceEndpoints_AcceptVarianceResolveDisputeAndIssueCreditDebitNotes()
    {
        if (!fixture.Enabled) return;

        var tenant = TenantId.New();
        var seed = await SeedOrderAndReceiptAsync(tenant);
        var varianceInvoiceId = await SeedInvoiceAsync(tenant, seed, "SUP-VAR-1", InvoiceMatchLineResult.PriceVariance);
        var disputedInvoiceId = await SeedInvoiceAsync(tenant, seed, "SUP-DIS-1", InvoiceMatchLineResult.Matched, dispute: true);
        var originalInvoiceId = await SeedInvoiceAsync(tenant, seed, "SUP-ORIG-1", InvoiceMatchLineResult.Matched);

        await using var host = await ProcurementTestHost.StartAsync(fixture.AdminConnectionString);
        using var client = host.CreateClient(tenant, ActorId,
            SupplierInvoicePermissions.View, SupplierInvoicePermissions.Create,
            SupplierInvoicePermissions.AcceptVariance, SupplierInvoicePermissions.ResolveDispute);

        var varianceResponse = await client.PostAsJsonAsync(
            $"/api/v1/procurement/supplier-invoices/{varianceInvoiceId}/accept-variance",
            new AcceptSupplierInvoiceVarianceRequest("supplier price increase approved"));
        Assert.Equal(HttpStatusCode.OK, varianceResponse.StatusCode);
        var accepted = (await varianceResponse.Content.ReadFromJsonAsync<SupplierInvoiceDetails>())!;
        Assert.Equal("matched", accepted.Status);
        Assert.Equal("supplier price increase approved", accepted.VarianceAcceptanceNote);
        Assert.Equal(ActorId, accepted.VarianceAcceptedBy);

        var disputeResponse = await client.PostAsJsonAsync(
            $"/api/v1/procurement/supplier-invoices/{disputedInvoiceId}/resolve-dispute",
            new ResolveSupplierInvoiceDisputeRequest("supplier accepted correction"));
        Assert.Equal(HttpStatusCode.OK, disputeResponse.StatusCode);
        var resolved = (await disputeResponse.Content.ReadFromJsonAsync<SupplierInvoiceDetails>())!;
        Assert.Equal("matched", resolved.Status);
        Assert.Equal("supplier accepted correction", resolved.DisputeResolutionNote);

        var adjustment = new CreateSupplierInvoiceAdjustmentRequest("SUP-CN-1", DateOnly.FromDateTime(DateTime.UtcNow),
            "return credit", [new CreateSupplierInvoiceLine(seed.PoLineId, 1, "Cement", 2m, "BAG", 100m, 14m)],
            PrintedGrossAmount: 228m, WithholdingRatePct: 0m, StampAmount: 0m, TaxCode: "VAT-14");

        var creditResponse = await client.PostAsJsonAsync(
            $"/api/v1/procurement/supplier-invoices/{originalInvoiceId}/credit-notes", adjustment);
        Assert.Equal(HttpStatusCode.Created, creditResponse.StatusCode);
        var credit = (await creditResponse.Content.ReadFromJsonAsync<SupplierInvoiceDetails>())!;
        Assert.Equal("credit_note", credit.DocumentType);
        Assert.Equal(originalInvoiceId, credit.OriginalInvoiceId);
        Assert.Equal(228m, credit.TotalAmount);

        var debitResponse = await client.PostAsJsonAsync(
            $"/api/v1/procurement/supplier-invoices/{originalInvoiceId}/debit-notes",
            adjustment with { SupplierInvoiceNumber = "SUP-DN-1" });
        Assert.Equal(HttpStatusCode.Created, debitResponse.StatusCode);
        var debit = (await debitResponse.Content.ReadFromJsonAsync<SupplierInvoiceDetails>())!;
        Assert.Equal("debit_note", debit.DocumentType);
        Assert.Equal(originalInvoiceId, debit.OriginalInvoiceId);

        using var noPerm = host.CreateClient(tenant, ActorId, SupplierInvoicePermissions.View);
        var forbidden = await noPerm.PostAsJsonAsync(
            $"/api/v1/procurement/supplier-invoices/{varianceInvoiceId}/accept-variance",
            new AcceptSupplierInvoiceVarianceRequest("no permission"));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private sealed record SeededOrder(Guid PoId, Guid PoVersionId, Guid PoLineId, Guid ReceiptId, Guid ReceiptLineId);

    private async Task<SeededOrder> SeedOrderAndReceiptAsync(TenantId tenant)
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var order = PurchaseOrder.Create(Guid.NewGuid(), tenant, $"PO-{Guid.NewGuid():N}"[..12], ProjectId, SupplierId,
            PurchaseOrderOrigin.Manual, null, null, null,
            new PurchaseOrderVersionInput(today, "EGP", 1m, 0m, 0m, 0m,
                [new PurchaseOrderLineInput(null, null, null, "Cement", 10m, "BAG", 100m, 0m, 14m,
                    Guid.NewGuid(), Guid.NewGuid(), today.AddDays(3),
                    [new PurchaseOrderDeliverySlotInput(today, 10m)])]),
            ActorId, now);
        var approvalId = Guid.NewGuid();
        order.SubmitForApproval(approvalId, Guid.NewGuid(), ProcurementBudgetDecision.WithinBudget, null, now);
        order.ApplyApprovalOutcome(approvalId, true, ActorId, null, now.AddMinutes(1));
        order.Issue(ActorId, true, true, now.AddMinutes(2));
        order.DrainIntegrationEvents();
        var poLine = order.CurrentVersion.Lines.Single();

        var receipt = GoodsReceipt.CreateDraft(Guid.NewGuid(), tenant, Guid.NewGuid(), ProjectId, order.Id,
            order.CurrentVersion.Id, SupplierId, today, "DN-1", null, ActorId, null, null, null, ActorId, now,
            [new GoodsReceiptLineInput(poLine.Id, poLine.LineNo, 10m, 10m, 0m, "BAG", "good")]);
        receipt.Post($"GRN-{Guid.NewGuid():N}"[..12], ActorId, now.AddMinutes(3), true, false, false, null,
            new Dictionary<Guid, GoodsReceiptPoLineSnapshot>
            {
                [poLine.Id] = new(poLine.Id, poLine.LineNo, poLine.Quantity, poLine.UnitCode, poLine.UnitPrice,
                    poLine.DiscountPct, 0m)
            },
            new Dictionary<Guid, decimal>());
        var receiptLine = receipt.Lines.Single();

        var options = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", ProcurementDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var db = new ProcurementDbContext(options, new FixedTenantContext(tenant)))
        {
            db.PurchaseOrders.Add(order);
            db.GoodsReceipts.Add(receipt);
            await db.SaveChangesAsync();
            await new PurchaseOrderBalanceUpdater(db).ApplyReceiptAsync(order,
                new Dictionary<Guid, decimal> { [poLine.Id] = receiptLine.AcceptedQty }, now.AddMinutes(3), default);
            await db.SaveChangesAsync();
        }

        return new SeededOrder(order.Id, order.CurrentVersion.Id, poLine.Id, receipt.Id, receiptLine.Id);
    }

    private async Task<Guid> SeedInvoiceAsync(TenantId tenant, SeededOrder seed, string number,
        InvoiceMatchLineResult result, bool dispute = false)
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var invoice = SupplierInvoice.CreateDraft(Guid.NewGuid(), tenant, ProjectId, SupplierId, seed.PoId,
            seed.PoVersionId, number, today, today.AddDays(30), "EGP", 0m, null, ActorId, now,
            [new SupplierInvoiceLineInput(seed.PoLineId, 1, "Cement", 10m, "BAG", 100m, 14m)],
            printedGrossAmount: 1140m);
        var line = invoice.Lines.Single();
        invoice.Match($"INV-{number}", seed.PoVersionId,
            new Dictionary<Guid, ThreeWayMatchResult>
            {
                [line.Id] = new(result, 10m, 0m, result == InvoiceMatchLineResult.PriceVariance ? 10m : 0m,
                    result == InvoiceMatchLineResult.PriceVariance ? 100m : 0m, 1000m)
            },
            ActorId, now.AddMinutes(1));
        if (dispute)
            invoice.Dispute("quantity mismatch", ActorId, now.AddMinutes(2));
        invoice.DrainIntegrationEvents();

        var options = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", ProcurementDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var db = new ProcurementDbContext(options, new FixedTenantContext(tenant));
        db.SupplierInvoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice.Id;
    }

    private sealed class FixedTenantContext(TenantId id) : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => id;
    }

    private sealed class ProcurementTestHost : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private ProcurementTestHost(WebApplication app) => _app = app;

        public static async Task<ProcurementTestHost> StartAsync(string connectionString)
        {
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseTestServer();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddDbContext<ProcurementDbContext>(options => options
                .UseNpgsql(connectionString,
                    n => n.MigrationsHistoryTable("__ef_migrations_history", ProcurementDbContext.Schema))
                .UseSnakeCaseNamingConvention());
            builder.Services.AddScoped<ITenantContext, HeaderTenantContext>();
            builder.Services.AddSingleton<IClock>(new Construction.Kernel.SystemClock());
            builder.Services.AddScoped<IProjectContext, AllowAllProjectContext>();
            builder.Services.AddScoped<IReturnNoteService, ReturnNoteService>();
            builder.Services.AddScoped<ISupplierInvoiceService, SupplierInvoiceService>();
            builder.Services.AddScoped<IProcurementDocumentGateway, FakeDocuments>();

            builder.Services.AddAuthentication("Test")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
            builder.Services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            });
            builder.Services.AddAuthorization(options =>
            {
                foreach (var permission in new[]
                {
                    ReturnNotePermissions.Create, ReturnNotePermissions.View, ReturnNotePermissions.Edit,
                    ReturnNotePermissions.Post, ReturnNotePermissions.Cancel,
                    SupplierInvoicePermissions.Create, SupplierInvoicePermissions.View,
                    SupplierInvoicePermissions.AcceptVariance, SupplierInvoicePermissions.ResolveDispute
                })
                {
                    options.AddPolicy(permission, policy => policy.RequireClaim("perm", permission));
                }
            });

            var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapReturnNoteEndpoints();
            app.MapSupplierInvoiceEndpoints();
            await app.StartAsync();
            return new ProcurementTestHost(app);
        }

        public HttpClient CreateClient(TenantId tenant, Guid userId, params string[] permissions)
        {
            var client = _app.GetTestClient();
            client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString("D"));
            client.DefaultRequestHeaders.Add("X-Test-Tenant", tenant.Value.ToString("D"));
            client.DefaultRequestHeaders.Add("X-Test-Perms", string.Join(",", permissions));
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    private sealed class HeaderTenantContext(IHttpContextAccessor accessor) : ITenantContext
    {
        public bool HasTenant => TryGetTenant(out _);
        public TenantId Current => TryGetTenant(out var tenant) ? tenant : throw new InvalidOperationException("No tenant.");

        private bool TryGetTenant(out TenantId tenant)
        {
            var header = accessor.HttpContext?.Request.Headers["X-Test-Tenant"].ToString();
            if (Guid.TryParse(header, out var id) && id != Guid.Empty)
            {
                tenant = new TenantId(id);
                return true;
            }
            tenant = default;
            return false;
        }
    }

    private sealed class AllowAllProjectContext : IProjectContext
    {
        public Task<Result> EnsureAccessAsync(Guid projectId, bool isWrite, string? requiredPermissionCode = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());
        public Task<VisibleProjectsResult> GetVisibleProjectsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new VisibleProjectsResult(true, new HashSet<Guid>()));
        public Task<ProjectMemberEffectiveScope?> GetMemberScopeAsync(Guid projectId,
            CancellationToken cancellationToken = default) => Task.FromResult<ProjectMemberEffectiveScope?>(null);
    }

    private sealed class FakeDocuments : IProcurementDocumentGateway
    {
        private int _returnNumber;

        public Task<string> AllocateDocumentNumberAsync(DbConnection connection, DbTransaction transaction,
            string seriesCode, Guid recordId, CancellationToken cancellationToken = default) =>
            Task.FromResult(seriesCode == "PRC_RN" ? $"RTN-{++_returnNumber:D4}" : $"{seriesCode}-0001");

        public Task<Result<Guid>> RequestApprovalAsync(DbConnection connection, DbTransaction transaction,
            Guid actorId, string recordType, Guid recordId, Guid projectId, decimal amount, string currency,
            CancellationToken cancellationToken = default) => Task.FromResult(Result.Success(Guid.NewGuid()));
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var userVal))
                return Task.FromResult(AuthenticateResult.NoResult());

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, userVal.ToString()),
                new("sub", userVal.ToString()),
                new("tid", Request.Headers["X-Test-Tenant"].ToString()),
                new("tenant_id", Request.Headers["X-Test-Tenant"].ToString())
            };
            if (Request.Headers.TryGetValue("X-Test-Perms", out var perms))
            {
                foreach (var permission in perms.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries))
                    claims.Add(new Claim("perm", permission));
            }
            var identity = new ClaimsIdentity(claims, "Test");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
        }
    }
}
