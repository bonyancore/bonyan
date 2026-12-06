using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Integration.Tests.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Core.Integration.Tests;

[Trait("Category", "Integration")]
public sealed class ProjectIntegrationTests(CorePostgresFixture fixture)
    : IClassFixture<CorePostgresFixture>
{
    private CoreDbContext CreateDbContext(ITenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(
                fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CoreDbContext(options, tenantContext);
    }

    [DockerFact]
    public async Task CreateProject_IntegrationTest()
    {
        var tenantContext = new TestTenantContext();
        await using var dbContext = CreateDbContext(tenantContext);
        var outbox = new TestOutbox();
        var platformGateway = new TestCorePlatformGateway();
        var clock = new TestClock();

        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "مشروع تكامل تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD",
            NameEn: "Integration Test Project",
            ClientPartyId: Guid.NewGuid(),
            PlannedStartDate: DateOnly.FromDateTime(DateTime.Today.AddDays(1)),
            PlannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)));

        var service = new ProjectService(dbContext, outbox, platformGateway, clock, tenantContext);

        var result = await service.CreateAsync(actorId, request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("مشروع تكامل تجريبي", result.Value.NameAr);
        Assert.Equal("Integration Test Project", result.Value.NameEn);
        Assert.Equal("infrastructure", result.Value.ProjectType);
        Assert.Equal("USD", result.Value.ContractCurrency);

        var savedProject = await dbContext.Projects
            .FirstOrDefaultAsync(p => p.Id == result.Value.Id);

        Assert.NotNull(savedProject);
        Assert.Equal(result.Value.Code, savedProject.Code);
        Assert.Equal(result.Value.NameAr, savedProject.NameAr);

        Assert.Single(outbox.PublishedEvents);
        Assert.IsType<ProjectCreatedV1>(outbox.PublishedEvents[0]);
    }

    [DockerFact]
    public async Task GetProject_IntegrationTest()
    {
        var tenantContext = new TestTenantContext();
        await using var dbContext = CreateDbContext(tenantContext);
        var outbox = new TestOutbox();
        var platformGateway = new TestCorePlatformGateway();
        var clock = new TestClock();

        var actorId = Guid.NewGuid();
        var createRequest = new CreateProjectRequest(
            NameAr: "مشروع للاسترجاع",
            ProjectType: "commercial",
            ContractCurrency: "EUR");

        var service = new ProjectService(dbContext, outbox, platformGateway, clock, tenantContext);

        var createResult = await service.CreateAsync(actorId, createRequest);
        Assert.True(createResult.IsSuccess);

        var getResult = await service.GetAsync(createResult.Value.Id);

        Assert.True(getResult.IsSuccess);
        Assert.NotNull(getResult.Value);
        Assert.Equal(createResult.Value.Id, getResult.Value.Id);
        Assert.Equal(createResult.Value.Code, getResult.Value.Code);
        Assert.Equal("مشروع للاسترجاع", getResult.Value.NameAr);
        Assert.Equal("commercial", getResult.Value.ProjectType);
        Assert.Equal("EUR", getResult.Value.ContractCurrency);
    }

    [DockerFact]
    public async Task CreateProject_InvalidRequest_ReturnsError()
    {
        var tenantContext = new TestTenantContext();
        await using var dbContext = CreateDbContext(tenantContext);
        var outbox = new TestOutbox();
        var platformGateway = new TestCorePlatformGateway();
        var clock = new TestClock();

        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "",
            ProjectType: "infrastructure",
            ContractCurrency: "USD");

        var service = new ProjectService(dbContext, outbox, platformGateway, clock, tenantContext);

        var result = await service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_name_required", result.Error.Code);
    }
}

public sealed class TestCorePlatformGateway : ICorePlatformGateway
{
    public Task<string> AllocatePartyNumberAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        var number = $"PTY-{Guid.NewGuid():N}"[..12];
        return Task.FromResult(number);
    }

    public Task<string> AllocateMaterialNumberAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        var number = $"MAT-{Guid.NewGuid():N}"[..12];
        return Task.FromResult(number);
    }

    public Task<string> AllocateProjectNumberAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        var number = $"PRJ-{Guid.NewGuid():N}"[..12];
        return Task.FromResult(number);
    }
}

public sealed class TestOutbox : IOutbox
{
    public List<object> PublishedEvents { get; } = [];

    public void Publish<TEvent>(
        TEvent evt,
        Guid? projectId = null,
        Guid? actorId = null,
        Guid? correlationId = null,
        Guid? causationId = null)
    {
        if (evt is not null)
        {
            PublishedEvents.Add(evt);
        }
    }

    public void Publish<TEvent>(EventEnvelope<TEvent> envelope)
    {
        if (envelope.Payload is not null)
        {
            PublishedEvents.Add(envelope.Payload);
        }
    }

    public Task PublishAsync<TEvent>(
        TEvent evt,
        Guid? projectId = null,
        Guid? actorId = null,
        Guid? correlationId = null,
        Guid? causationId = null,
        CancellationToken cancellationToken = default)
    {
        Publish(evt, projectId, actorId, correlationId, causationId);
        return Task.CompletedTask;
    }

    public Task PublishAsync<TEvent>(
        EventEnvelope<TEvent> envelope,
        CancellationToken cancellationToken = default)
    {
        Publish(envelope);
        return Task.CompletedTask;
    }
}

public sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed class TestTenantContext : ITenantContext
{
    private readonly TenantId _current = TenantId.New();

    public bool HasTenant => true;
    public TenantId Current => _current;
}
