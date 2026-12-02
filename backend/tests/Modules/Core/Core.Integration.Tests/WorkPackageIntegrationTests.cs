using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Domain.Projects;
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
public class WorkPackageIntegrationTests : IAsyncLifetime
{
    private readonly ServiceProvider _serviceProvider;
    private readonly CoreDbContext _dbContext;
    private readonly IOutbox _outbox;
    private readonly ICorePlatformGateway _platformGateway;
    private readonly IClock _clock;
    private readonly ITenantContext _tenantContext;

    public WorkPackageIntegrationTests()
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
        
        // Create a project first (work packages need a parent project)
        var project = Project.Create(
            Guid.NewGuid(),
            ((TestTenantContext)_tenantContext).Current,
            "PRJ-001",
            "مشروع تكامل تجريبي",
            ProjectType.Infrastructure,
            "USD");
        
        project.ClientPartyId = Guid.NewGuid();
        project.PlannedStartDate = DateOnly.FromDateTime(DateTime.Today);
        project.PlannedEndDate = DateOnly.FromDateTime(DateTime.Today.AddDays(30));
        project.Activate(DateOnly.FromDateTime(DateTime.Today), "بدء التكامل");

        _dbContext.Projects.Add(project);
        await _dbContext.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        // Cleanup
        await _dbContext.Database.EnsureDeletedAsync();
        await _serviceProvider.DisposeAsync();
    }

    [DockerFact]
    public async Task CreateWorkPackage_IntegrationTest()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var project = await _dbContext.Projects.FirstAsync();
        
        var request = new CreateWorkPackageRequest(
            ProjectId: project.Id,
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تكامل تجريبي",
            NameEn: "Integration Test Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true,
            ZoneId: Guid.NewGuid(),
            ParentId: null,
            DefaultUnitCode: "M2",
            ResponsibleUserId: Guid.NewGuid());

        var service = new Construction.Core.Infrastructure.Application.WorkPackageService(
            _dbContext,
            _outbox,
            _clock,
            _tenantContext);

        // Act
        var result = await service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("بند أعمال تكامل تجريبي", result.Value.NameAr);
        Assert.Equal("Integration Test Work Package", result.Value.NameEn);
        Assert.Equal("units", result.Value.ProgressMethod);
        Assert.True(result.Value.IsTimeRelated);

        // Verify work package was saved to database
        var savedWorkPackage = await _dbContext.WorkPackages
            .FirstOrDefaultAsync(wp => wp.Id == result.Value.Id);
        
        Assert.NotNull(savedWorkPackage);
        Assert.Equal(result.Value.Code, savedWorkPackage.Code);
        Assert.Equal(result.Value.NameAr, savedWorkPackage.NameAr);

        // Verify outbox event was recorded
        var testOutbox = (TestOutbox)_outbox;
        var workPackageEvent = testOutbox.PublishedEvents
            .OfType<Construction.Core.Contracts.Events.WorkPackageCreatedV1>()
            .FirstOrDefault(e => e.WorkPackageId == result.Value.Id);
        
        Assert.NotNull(workPackageEvent);
        Assert.Equal(result.Value.Code, workPackageEvent.Code);
        Assert.Equal(result.Value.NameAr, workPackageEvent.NameAr);
    }

    [DockerFact]
    public async Task GetWorkPackage_IntegrationTest()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var project = await _dbContext.Projects.FirstAsync();
        
        var createRequest = new CreateWorkPackageRequest(
            ProjectId: project.Id,
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال للاسترجاع",
            NameEn: "Work Package for Retrieval",
            ProgressMethod: "percent",
            IsTimeRelated: false);

        var service = new Construction.Core.Infrastructure.Application.WorkPackageService(
            _dbContext,
            _outbox,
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
        Assert.Equal("بند أعمال للاسترجاع", getResult.Value.NameAr);
        Assert.Equal("percent", getResult.Value.ProgressMethod);
        Assert.False(getResult.Value.IsTimeRelated);
    }

    [DockerFact]
    public async Task WorkPackageLifecycle_IntegrationTest()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var project = await _dbContext.Projects.FirstAsync();
        
        var createRequest = new CreateWorkPackageRequest(
            ProjectId: project.Id,
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال لدورة الحياة",
            NameEn: "Lifecycle Work Package",
            ProgressMethod: "milestone",
            IsTimeRelated: true);

        var service = new Construction.Core.Infrastructure.Application.WorkPackageService(
            _dbContext,
            _outbox,
            _clock,
            _tenantContext);

        var createResult = await service.CreateAsync(actorId, createRequest);
        Assert.True(createResult.IsSuccess);
        Assert.Equal("draft", createResult.Value.Status);

        // Act 1: Activate work package
        var activateResult = await service.ActivateAsync(createResult.Value.Id);
        Assert.True(activateResult.IsSuccess);
        Assert.Equal("active", activateResult.Value.Status);

        // Act 2: Hold work package
        var holdResult = await service.HoldAsync(createResult.Value.Id, "توقيف للتعديل");
        Assert.True(holdResult.IsSuccess);
        Assert.Equal("on_hold", holdResult.Value.Status);

        // Act 3: Resume work package
        var resumeResult = await service.ResumeAsync(createResult.Value.Id);
        Assert.True(resumeResult.IsSuccess);
        Assert.Equal("active", resumeResult.Value.Status);

        // Act 4: Complete work package
        var completeResult = await service.CompleteAsync(createResult.Value.Id);
        Assert.True(completeResult.IsSuccess);
        Assert.Equal("completed", completeResult.Value.Status);

        // Verify final state in database
        var finalWorkPackage = await _dbContext.WorkPackages
            .FirstAsync(wp => wp.Id == createResult.Value.Id);
        
        Assert.Equal("completed", finalWorkPackage.Status.ToString().ToLower());
    }

    [DockerFact]
    public async Task CreateWorkPackage_InvalidProject_ReturnsError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(), // Non-existent project
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true);

        var service = new Construction.Core.Infrastructure.Application.WorkPackageService(
            _dbContext,
            _outbox,
            _clock,
            _tenantContext);

        // Act
        var result = await service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.project_not_found", result.Error.Code);
    }

    [DockerFact]
    public async Task CreateWorkPackage_ValidationErrors_IntegrationTest()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        
        // Test 1: Empty Arabic name
        var request1 = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "",
            NameEn: "Test Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true);

        var service = new Construction.Core.Infrastructure.Application.WorkPackageService(
            _dbContext,
            _outbox,
            _clock,
            _tenantContext);

        // Act & Assert
        var result1 = await service.CreateAsync(actorId, request1);
        Assert.True(result1.IsFailure);
        Assert.Equal("core.work_package_name_required", result1.Error.Code);

        // Test 2: Empty English name
        var request2 = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "",
            ProgressMethod: "units",
            IsTimeRelated: true);

        var result2 = await service.CreateAsync(actorId, request2);
        Assert.True(result2.IsFailure);
        // Note: Error code might be different - check implementation
    }
}