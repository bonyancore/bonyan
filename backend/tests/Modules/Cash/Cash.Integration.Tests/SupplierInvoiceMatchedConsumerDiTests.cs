using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Infrastructure;
using Construction.Cash.Infrastructure.Integration.Inbound;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Cash.Integration.Tests;

public sealed class SupplierInvoiceMatchedConsumerDiTests
{
    [Fact]
    public void AddCashInfrastructure_Passes_StrictScopeValidation_AndRegistersInvoiceConsumers()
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

        var posted = Assert.Single(services, d => d.ServiceType == typeof(IEventHandler<SupplierInvoicePostedV1>));
        Assert.Equal(ServiceLifetime.Singleton, posted.Lifetime);
        var matched = Assert.Single(services, d => d.ServiceType == typeof(IEventHandler<SupplierInvoiceMatchedV1>));
        Assert.Equal(ServiceLifetime.Singleton, matched.Lifetime);
        var disputed = Assert.Single(services, d => d.ServiceType == typeof(IEventHandler<SupplierInvoiceDisputedV1>));
        Assert.Equal(ServiceLifetime.Singleton, disputed.Lifetime);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true
        });

        Assert.Contains(provider.GetServices<IEventHandler<SupplierInvoicePostedV1>>(),
            h => h is SupplierInvoicePostedConsumer);
        Assert.Contains(provider.GetServices<IEventHandler<SupplierInvoiceMatchedV1>>(),
            h => h is SupplierInvoiceMatchedConsumer);
        Assert.Contains(provider.GetServices<IEventHandler<SupplierInvoiceDisputedV1>>(),
            h => h is SupplierInvoiceDisputedConsumer);
    }

    [Fact]
    public void MatchedConsumer_Has_NonEmpty_SystemActorId()
    {
        Assert.NotEqual(Guid.Empty, SupplierInvoiceMatchedConsumer.SystemActorId);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }
}
