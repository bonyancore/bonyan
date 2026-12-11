using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure;
using Construction.Cash.Infrastructure.Integration.Inbound;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Tenancy;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Cash.Integration.Tests;

public sealed class SupplierInvoiceMatchedConsumerDiTests
{
    [Fact]
    public void AddCashInfrastructure_Passes_StrictScopeValidation_And_Registers_Consumer_As_Singleton()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Port=5432;Database=construction;Username=app;Password=app"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClock>(new FixedClock(new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero)));
        services.AddSingleton<IProcessedEventStore, InMemoryProcessedEventStore>();
        services.AddSingleton<SettableTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddCashInfrastructure(config);

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IEventHandler<SupplierInvoiceMatchedV1>));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);

        // If SupplierInvoiceMatchedConsumer captured scoped IPayableRepository, resolving it from root with ValidateScopes throws.
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true
        });

        var handlers = provider.GetServices<IEventHandler<SupplierInvoiceMatchedV1>>().ToList();
        Assert.Contains(handlers, h => h is SupplierInvoiceMatchedConsumer);
    }

    [Fact]
    public async Task HandleAsync_Resolves_Scoped_PayableRepository_Propagates_Tenant_And_Is_Idempotent()
    {
        var sharedItems = new List<Payable>();
        var createdRepositories = new List<InMemoryPayableRepository>();
        var eventStore = new InMemoryProcessedEventStore();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero));

        var services = new ServiceCollection();
        services.AddSingleton<IClock>(clock);
        services.AddSingleton<IProcessedEventStore>(eventStore);
        services.AddSingleton<SettableTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IPayableRepository>(sp =>
        {
            var scopedRepo = new InMemoryPayableRepository(sharedItems, sp.GetRequiredService<ITenantContext>());
            createdRepositories.Add(scopedRepo);
            return scopedRepo;
        });
        services.AddSingleton<IEventHandler<SupplierInvoiceMatchedV1>, SupplierInvoiceMatchedConsumer>();

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        var handler = provider.GetRequiredService<IEventHandler<SupplierInvoiceMatchedV1>>();
        var tenantContext = provider.GetRequiredService<ITenantContext>();

        var tenant1Id = Guid.CreateVersion7();
        var invoice1Id = Guid.CreateVersion7();
        var envelope1 = CreateEnvelope(tenant1Id, invoice1Id, "INV-1001", 1500.50m, clock.UtcNow);

        await handler.HandleAsync(envelope1);
        Assert.False(tenantContext.HasTenant);

        var tenant2Id = Guid.CreateVersion7();
        var invoice2Id = Guid.CreateVersion7();
        var envelope2 = CreateEnvelope(tenant2Id, invoice2Id, "INV-1002", 2750.00m, clock.UtcNow);

        await handler.HandleAsync(envelope2);
        Assert.False(tenantContext.HasTenant);

        Assert.Equal(2, createdRepositories.Count);
        Assert.NotSame(createdRepositories[0], createdRepositories[1]);
        Assert.Equal(tenant1Id, createdRepositories[0].CapturedTenantIdDuringAdd);
        Assert.Equal(tenant2Id, createdRepositories[1].CapturedTenantIdDuringAdd);

        Assert.Equal(2, sharedItems.Count);
        Assert.Equal(invoice1Id, sharedItems[0].SourceId);
        Assert.Equal(1500.50m, sharedItems[0].AmountBase);
        Assert.Equal(invoice2Id, sharedItems[1].SourceId);
        Assert.Equal(2750.00m, sharedItems[1].AmountBase);

        // Duplicate delivery of the same EventId must be ignored idempotently without creating a new payable.
        await handler.HandleAsync(envelope1);
        Assert.False(tenantContext.HasTenant);
        Assert.Equal(2, sharedItems.Count);
    }

    private static EventEnvelope<SupplierInvoiceMatchedV1> CreateEnvelope(
        Guid tenantId,
        Guid invoiceId,
        string invoiceNumber,
        decimal totalAmount,
        DateTimeOffset occurredAt) =>
        new(
            EventId: Guid.CreateVersion7(),
            Type: SupplierInvoiceMatchedV1.EventTypeName,
            OccurredAt: occurredAt,
            TenantId: tenantId,
            ProjectId: Guid.CreateVersion7(),
            ActorId: Guid.Empty,
            CorrelationId: Guid.CreateVersion7(),
            CausationId: null,
            Payload: new SupplierInvoiceMatchedV1(
                SupplierInvoiceId: invoiceId,
                InvoiceNumber: invoiceNumber,
                SupplierInvoiceNumber: $"SUP-{invoiceNumber}",
                ProjectId: Guid.CreateVersion7(),
                SupplierId: Guid.CreateVersion7(),
                PurchaseOrderId: Guid.CreateVersion7(),
                TotalAmount: totalAmount,
                Currency: "SAR",
                Status: "Matched",
                Lines: []));

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class InMemoryPayableRepository(
        List<Payable> items,
        ITenantContext tenantContext) : IPayableRepository
    {
        public Guid? CapturedTenantIdDuringAdd { get; private set; }

        public Task<Payable?> GetAsync(Guid tenantId, Guid id, CancellationToken ct = default) =>
            Task.FromResult(items.FirstOrDefault(p => p.TenantId == tenantId && p.Id == id));

        public Task<Payable?> FindBySourceAsync(Guid tenantId, Guid sourceId, string sourceType, CancellationToken ct = default) =>
            Task.FromResult(items.FirstOrDefault(p => p.TenantId == tenantId && p.SourceId == sourceId && p.SourceType == sourceType));

        public Task AddAsync(Payable payable, CancellationToken ct = default)
        {
            if (tenantContext is { HasTenant: true })
            {
                CapturedTenantIdDuringAdd = tenantContext.Current.Value;
            }

            items.Add(payable);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(Payable payable, CancellationToken ct = default) => Task.CompletedTask;
    }
}
