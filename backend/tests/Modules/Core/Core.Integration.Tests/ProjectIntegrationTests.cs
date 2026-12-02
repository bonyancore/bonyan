using Construction.Core.Contracts.Dtos;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Core.Integration.Tests;

[Trait("Category", "Integration")]
public class ProjectIntegrationTests : IAsyncLifetime
{
    private readonly ServiceProvider _serviceProvider;
    private readonly CoreDbContext _dbContext;
    private readonly IOutbox _outbox;
    private readonly ICorePlatformGateway _platformGateway;
    private readonly IClock _clock;
    private readonly ITenantContext _tenantContext;

    public ProjectIntegrationTests()
    {
        var services = new ServiceCollection();
        
        // Configure in-memory database for testing
        services.AddDbContext<CoreDbContext>(options =>
            options.UseNpgsql("Host=localhost;Database=test_core;Username=postgres;Password=postgres")
                   .UseSnakeCaseNamingConvention());

        // Register test services
        services.AddScoped<ICorePlatformGateway, TestCorePlatformGateway>();
        services.AddScoped<IOutbox, TestOutbox>();
        services.AddScoped<IClock, TestClock>();
        services.AddScoped<ITenantContext, TestTenantContext>();

        _serviceProvider = services.BuildServiceProvider();
        _dbContext = _serviceProvider.GetRequiredService<CoreDbContext>();
        _outbox = _serviceProvider.GetRequiredService<IOutbox>();
        _platformGateway = _serviceProvider.GetRequiredService<ICorePlatformGateway>();
        _clock = _serviceProvider.GetRequiredService<IClock>();
        _tenantContext = _serviceProvider.GetRequiredService<ITenantContext>();
    }

    public async Task InitializeAsync()
    {
        // Ensure database is created
        await _dbContext.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        // Cleanup
        await _dbContext.Database.EnsureDeletedAsync();
        await _serviceProvider.DisposeAsync();
    }

    [DockerFact]
    public async Task CreateProject_IntegrationTest()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "مشروع تكامل تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD",
            NameEn: "Integration Test Project",
            ClientPartyId: Guid.NewGuid(),
            PlannedStartDate: DateOnly.FromDateTime(DateTime.Today.AddDays(1)),
            PlannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)));

        // Note: In real integration test, we would call the API endpoint
        // For now, we'll test the service layer directly
        var service = new Construction.Core.Infrastructure.Application.ProjectService(
            _dbContext,
            _outbox,
            _platformGateway,
            _clock,
            _tenantContext);

        // Act
        var result = await service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("مشروع تكامل تجريبي", result.Value.NameAr);
        Assert.Equal("Integration Test Project", result.Value.NameEn);
        Assert.Equal("infrastructure", result.Value.ProjectType);
        Assert.Equal("USD", result.Value.ContractCurrency);

        // Verify project was saved to database
        var savedProject = await _dbContext.Projects
            .FirstOrDefaultAsync(p => p.Id == result.Value.Id);
        
        Assert.NotNull(savedProject);
        Assert.Equal(result.Value.Code, savedProject.Code);
        Assert.Equal(result.Value.NameAr, savedProject.NameAr);

        // Verify outbox event was recorded
        var testOutbox = (TestOutbox)_outbox;
        Assert.Single(testOutbox.PublishedEvents);
        var publishedEvent = testOutbox.PublishedEvents[0];
        Assert.IsType<Construction.Core.Contracts.Events.ProjectCreatedV1>(publishedEvent);
    }

    [DockerFact]
    public async Task GetProject_IntegrationTest()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var createRequest = new CreateProjectRequest(
            NameAr: "مشروع للاسترجاع",
            ProjectType: "building",
            ContractCurrency: "EUR");

        var service = new Construction.Core.Infrastructure.Application.ProjectService(
            _dbContext,
            _outbox,
            _platformGateway,
            _clock,
            _tenantContext);

        var createResult = await service.CreateAsync(actorId, createRequest);
        Assert.True(createResult.IsSuccess);

        // Act
        var getResult = await service.GetAsync(createResult.Value.Id);

        // Assert
        Assert.True(getResult.IsSuccess);
        Assert.NotNull(getResult.Value);
        Assert.Equal(createResult.Value.Id, getResult.Value.Id);
        Assert.Equal(createResult.Value.Code, getResult.Value.Code);
        Assert.Equal("مشروع للاسترجاع", getResult.Value.NameAr);
        Assert.Equal("building", getResult.Value.ProjectType);
        Assert.Equal("EUR", getResult.Value.ContractCurrency);
    }

    [DockerFact]
    public async Task CreateProject_InvalidRequest_ReturnsError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "", // Empty name - should fail validation
            ProjectType: "infrastructure",
            ContractCurrency: "USD");

        var service = new Construction.Core.Infrastructure.Application.ProjectService(
            _dbContext,
            _outbox,
            _platformGateway,
            _clock,
            _tenantContext);

        // Act
        var result = await service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.project_name_required", result.Error.Code);
    }
}

// Test implementations for integration testing
public class TestCorePlatformGateway : ICorePlatformGateway
{
    private int _counter = 1;

    public Task<string> AllocateProjectNumberAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        var number = $"PRJ-{_counter:D3}";
        _counter++;
        return Task.FromResult(number);
    }
}

public class TestOutbox : IOutbox
{
    public List<object> PublishedEvents { get; } = new();

    public Task PublishAsync<T>(T @event, CancellationToken cancellationToken = default) where T : class, IIntegrationEvent
    {
        PublishedEvents.Add(@event);
        return Task.CompletedTask;
    }
}

public class TestClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

public class TestTenantContext : ITenantContext
{
    public bool HasTenant => true;
    public TenantId Current => new TenantId(Guid.NewGuid());
    public void SetTenant(TenantId tenantId) { }
    public void Clear() { }
}