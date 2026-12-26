using System.Data.Common;
using Construction.Core.Contracts.Events;
using Construction.Cost.Contracts.Periods;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Core.Domain.Suppliers;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.ReadModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

/// <summary>PRC-412: sourcing routes stay on their path and over-ordering is blocked across open POs.</summary>
public sealed class PurchaseRequestGuardIntegrationTests(ProcurementPostgresFixture fixture)
    : IClassFixture<ProcurementPostgresFixture>
{
    private static readonly Guid ActorId = Guid.Parse("44444444-5555-6666-7777-000000000101");
    private static readonly Guid ApproverId = Guid.Parse("44444444-5555-6666-7777-000000000102");
    private static readonly DateOnly NeededBy = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));

    [Fact]
    public async Task PurchaseRequestCreate_PersistsSelectedSourcingRouteAndRejectsUnknownRoute()
    {
        if (!fixture.Enabled) return;
        var tenant = TenantId.New();
        var tenantContext = new FixedTenantContext(tenant);
        await using var db = NewDb(tenantContext);
        var projectId = Guid.NewGuid();
        var workPackageId = Guid.NewGuid();
        await SeedWorkPackageAsync(db, tenant, projectId, workPackageId);
        var service = new PurchaseRequestService(db, new FakePlatform(), new FakeFiles(), tenantContext);
        var line = new CreatePurchaseRequestLine(
            workPackageId, Guid.NewGuid(), Guid.NewGuid(), "Cement", 5m, "EA", NeededBy, 100m, null, "direct_po");

        var created = await service.CreateAsync(ActorId,
            new CreatePurchaseRequest(projectId, "EGP", [line]));
        Assert.True(created.IsSuccess, created.IsFailure ? $"{created.Error.Code}: {created.Error.Message}" : "ok");
        Assert.Equal("direct_po", Assert.Single(created.Value.Lines).SourcingRoute);

        var invalid = await service.CreateAsync(ActorId,
            new CreatePurchaseRequest(projectId, "EGP", [line with { SourcingRoute = "telepathic" }]));
        Assert.True(invalid.IsFailure);
        Assert.Equal("procurement.sourcing_route_invalid", invalid.Error.Code);
    }

    [Fact]
    public async Task PurchaseOrderCreate_BlocksOverOrderAcrossOpenOrdersAndRejectsWrongRoute()
    {
        if (!fixture.Enabled) return;
        var tenant = TenantId.New();
        var tenantContext = new FixedTenantContext(tenant);
        await using var db = NewDb(tenantContext);
        var projectId = Guid.NewGuid();
        var workPackageId = Guid.NewGuid();
        var costCodeId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        await SeedWorkPackageAsync(db, tenant, projectId, workPackageId);

        var directRequest = CreateApprovedRequest(tenant, projectId, workPackageId, costCodeId, SourcingRoute.DirectPo);
        var manualRequest = CreateApprovedRequest(tenant, projectId, workPackageId, costCodeId, SourcingRoute.ManualRfq);
        db.PurchaseRequests.AddRange(directRequest, manualRequest);
        await db.SaveChangesAsync();

        var service = new PurchaseOrderService(db, new FakePlatform(), new FakePeriods(), tenantContext, new SystemClock());
        var directLine = directRequest.Items.Single();
        var first = await service.CreateAsync(ActorId, new CreatePurchaseOrderRequest(
            projectId, supplierId, "purchase_request", directRequest.Id, null, null,
            Version(directLine.Id, directLine.MaterialId!.Value, workPackageId, costCodeId, 6m)));
        Assert.True(first.IsSuccess, first.IsFailure ? $"{first.Error.Code}: {first.Error.Message}" : "ok");

        var submitted = await service.SubmitAsync(ActorId, first.Value.Id);
        Assert.True(submitted.IsSuccess, submitted.IsFailure ? $"{submitted.Error.Code}: {submitted.Error.Message}" : "ok");
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await service.ApplyApprovalOutcomeAsync(
                first.Value.Id, submitted.Value.ApprovalInstanceId!.Value, approved: true, ApproverId, null);
            await transaction.CommitAsync();
        }

        Assert.Equal(6m, directLine.OrderedQuantity.Amount);

        // 6 already ordered + 5 new exceeds the requested 10.
        var overOrder = await service.CreateAsync(ActorId, new CreatePurchaseOrderRequest(
            projectId, supplierId, "purchase_request", directRequest.Id, null, null,
            Version(directLine.Id, directLine.MaterialId.Value, workPackageId, costCodeId, 5m)));
        Assert.True(overOrder.IsFailure);
        Assert.Equal("procurement.purchase_order_exceeds_request", overOrder.Error.Code);

        // A manual-RFQ line still in sourcing cannot skip review through a direct PO.
        var manualLine = manualRequest.Items.Single();
        var wrongRoute = await service.CreateAsync(ActorId, new CreatePurchaseOrderRequest(
            projectId, supplierId, "purchase_request", manualRequest.Id, null, null,
            Version(manualLine.Id, manualLine.MaterialId!.Value, workPackageId, costCodeId, 3m)));
        Assert.True(wrongRoute.IsFailure);
        Assert.Equal("procurement.purchase_order_sourcing_route_mismatch", wrongRoute.Error.Code);
    }

    [Fact]
    public async Task RfqCreate_RejectsDirectPoRouteAndAcceptsManualRfqRoute()
    {
        if (!fixture.Enabled) return;
        var tenant = TenantId.New();
        var tenantContext = new FixedTenantContext(tenant);
        await using var db = NewDb(tenantContext);
        var projectId = Guid.NewGuid();
        var workPackageId = Guid.NewGuid();
        var costCodeId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        await SeedWorkPackageAsync(db, tenant, projectId, workPackageId);

        var manualRequest = CreateApprovedRequest(tenant, projectId, workPackageId, costCodeId, SourcingRoute.ManualRfq);
        var directRequest = CreateApprovedRequest(tenant, projectId, workPackageId, costCodeId, SourcingRoute.DirectPo);
        var supplier = SupplierProfile.CreateFromCoreParty(
            tenant, supplierId, "SUP-0001", "مورد", "Supplier", "supplier", "active");
        supplier.Approve();
        db.PurchaseRequests.AddRange(manualRequest, directRequest);
        db.SupplierProfiles.Add(supplier);
        await db.SaveChangesAsync();

        var service = new RfqService(db, new FakePlatform(), tenantContext, new SystemClock(), new FakeDocuments());
        var deadline = DateTimeOffset.UtcNow.AddDays(2);
        var manualLine = manualRequest.Items.Single();
        var directLine = directRequest.Items.Single();
        CreateRfqRequest RequestFor(PurchaseRequest request, Guid lineId) => new(
            projectId, request.Id, "Cement RFQ", deadline, NeededBy, null,
            [new CreateRfqLineRequest(lineId, 5m, "EA")],
            [new CreateRfqInvitationRequest(supplierId, "email")]);

        var wrongRoute = await service.CreateAsync(ActorId, RequestFor(directRequest, directLine.Id));
        Assert.True(wrongRoute.IsFailure);
        Assert.Equal("procurement.rfq_sourcing_route_mismatch", wrongRoute.Error.Code);

        var accepted = await service.CreateAsync(ActorId, RequestFor(manualRequest, manualLine.Id));
        Assert.True(accepted.IsSuccess, accepted.IsFailure ? $"{accepted.Error.Code}: {accepted.Error.Message}" : "ok");
        Assert.Single(accepted.Value.Lines);
    }

    private static PurchaseRequest CreateApprovedRequest(
        TenantId tenant, Guid projectId, Guid workPackageId, Guid costCodeId, SourcingRoute route)
    {
        var request = PurchaseRequest.CreateManual(
            Guid.NewGuid(), tenant, projectId, $"PR-{Guid.NewGuid().ToString("N")[..8]}", ActorId, "EGP");
        request.AddItem(PurchaseRequestItem.CreateManual(
            Guid.NewGuid(), Guid.NewGuid(), "Cement", new Quantity(10m, "EA"),
            workPackageId, costCodeId, NeededBy, 100m, sourcingRoute: route));
        request.Submit();
        request.Approve(BudgetReviewResult.WithinBudget);
        return request;
    }

    private static PurchaseOrderVersionRequest Version(
        Guid requestLineId, Guid materialId, Guid workPackageId, Guid costCodeId, decimal quantity)
    {
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5));
        return new PurchaseOrderVersionRequest(
            DateOnly.FromDateTime(DateTime.UtcNow), "EGP", 1m, 0m, 0m, 0m,
            [new PurchaseOrderLineRequest(
                requestLineId, null, materialId, "Cement", quantity, "EA", 100m, 0m, 14m,
                workPackageId, costCodeId, date,
                [new PurchaseOrderDeliverySlotRequest(date, quantity)])]);
    }

    private static async Task SeedWorkPackageAsync(
        ProcurementDbContext db, TenantId tenant, Guid projectId, Guid workPackageId)
    {
        db.WorkPackages.Add(WorkPackageReadModel.FromCreatedEvent(tenant, new WorkPackageCreatedV1(
            workPackageId, projectId, Guid.NewGuid(), null, "WP-01", "Structure", "active", "quantity", false)));
        await db.SaveChangesAsync();
    }

    private ProcurementDbContext NewDb(ITenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", ProcurementDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ProcurementDbContext(options, tenantContext);
    }

    private sealed class FixedTenantContext(TenantId tenant) : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => tenant;
    }

    private sealed class FakePlatform : IProcurementPlatformGateway
    {
        private int _sequence;

        public Task<string> AllocatePurchaseRequestNumberAsync(
            DbConnection connection, DbTransaction transaction, Guid recordId, CancellationToken cancellationToken = default) =>
            Task.FromResult($"PR-{++_sequence:D4}");

        public Task<Result<Guid>> RequestPurchaseApprovalAsync(
            DbConnection connection, DbTransaction transaction, Guid actorId, Guid requestId,
            Guid projectId, decimal amount, string currency, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(Guid.NewGuid()));

        public Task<string> AllocateDocumentNumberAsync(
            DbConnection connection, DbTransaction transaction, string seriesCode, string recordType,
            Guid recordId, CancellationToken cancellationToken = default) =>
            Task.FromResult($"{seriesCode}-{++_sequence:D4}");

        public Task<Result<Guid>> RequestDocumentApprovalAsync(
            DbConnection connection, DbTransaction transaction, string recordType, Guid actorId,
            Guid recordId, Guid projectId, decimal amount, string currency,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(Guid.Parse("99999999-9999-9999-9999-999999999999")));
    }

    private sealed class FakeDocuments : IProcurementDocumentGateway
    {
        private int _sequence;

        public Task<string> AllocateDocumentNumberAsync(
            DbConnection connection, DbTransaction transaction, string seriesCode, Guid recordId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult($"{seriesCode}-{++_sequence:D4}");

        public Task<Result<Guid>> RequestApprovalAsync(
            DbConnection connection, DbTransaction transaction, Guid actorId, string recordType,
            Guid recordId, Guid projectId, decimal amount, string currency,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(Guid.NewGuid()));
    }

    private sealed class FakeFiles : IRecordFileQuery
    {
        public Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(
            string entityType, Guid entityId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FileMetadataDto>>([]);
    }

    private sealed class FakePeriods : ICostPeriodGuard
    {
        public Task<bool> IsOpenAsync(Guid projectId, DateOnly postingDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<PostingPeriodResolution> ResolvePostingPeriodAsync(
            Guid projectId, DateOnly postingDate, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
