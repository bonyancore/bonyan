using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Construction.Core.Domain.Tests;

public class ProjectServiceTests
{
    private readonly Mock<CoreDbContext> _dbContextMock;
    private readonly Mock<IOutbox> _outboxMock;
    private readonly Mock<ICorePlatformGateway> _platformMock;
    private readonly Mock<IClock> _clockMock;
    private readonly Mock<ITenantContext> _tenantContextMock;
    private readonly ProjectService _service;

    public ProjectServiceTests()
    {
        _dbContextMock = new Mock<CoreDbContext>(new DbContextOptions<CoreDbContext>());
        _outboxMock = new Mock<IOutbox>();
        _platformMock = new Mock<ICorePlatformGateway>();
        _clockMock = new Mock<IClock>();
        _tenantContextMock = new Mock<ITenantContext>();

        _service = new ProjectService(
            _dbContextMock.Object,
            _outboxMock.Object,
            _platformMock.Object,
            _clockMock.Object,
            _tenantContextMock.Object);
    }

    [Fact]
    public async Task CreateAsync_WithValidRequest_ReturnsSuccess()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD",
            NameEn: "Test Project",
            ClientPartyId: Guid.NewGuid(),
            PlannedStartDate: DateOnly.FromDateTime(DateTime.Today.AddDays(1)),
            PlannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)));

        var projectCode = "PRJ-001";
        var projectId = Guid.NewGuid();

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        
        var dbSetMock = new Mock<DbSet<Project>>();
        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _platformMock.Setup(x => x.AllocateProjectNumberAsync(
                It.IsAny<System.Data.Common.DbConnection>(),
                It.IsAny<System.Data.Common.DbTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(projectCode);

        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(projectCode, result.Value.Code);
        Assert.Equal("مشروع تجريبي", result.Value.NameAr);
        Assert.Equal("infrastructure", result.Value.ProjectType);
        
        // Verify interactions
        _platformMock.Verify(x => x.AllocateProjectNumberAsync(
            It.IsAny<System.Data.Common.DbConnection>(),
            It.IsAny<System.Data.Common.DbTransaction>(),
            It.IsAny<Guid>(),
            It.IsAny<CancellationToken>()), Times.Once);
        
        _outboxMock.Verify(x => x.PublishAsync(
            It.IsAny<Construction.Core.Contracts.Events.ProjectCreatedV1>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WithoutTenant_ReturnsForbidden()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("platform.tenant_context_required", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyNameAr_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "",
            ProjectType: "infrastructure",
            ContractCurrency: "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.project_name_required", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithInvalidDates_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD",
            PlannedStartDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)),
            PlannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(1))); // End before start

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.project_dates_invalid", result.Error.Code);
    }

    [Fact]
    public async Task GetAsync_WithExistingProject_ReturnsProject()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        var dbSetMock = new Mock<DbSet<Project>>();
        var queryable = new List<Project> { project }.AsQueryable();
        
        dbSetMock.As<IQueryable<Project>>().Setup(m => m.Provider).Returns(queryable.Provider);
        dbSetMock.As<IQueryable<Project>>().Setup(m => m.Expression).Returns(queryable.Expression);
        dbSetMock.As<IQueryable<Project>>().Setup(m => m.ElementType).Returns(queryable.ElementType);
        dbSetMock.As<IQueryable<Project>>().Setup(m => m.GetEnumerator()).Returns(queryable.GetEnumerator());

        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.GetAsync(projectId);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(projectId, result.Value.Id);
        Assert.Equal("PRJ-001", result.Value.Code);
    }

    [Fact]
    public async Task GetAsync_WithNonExistentProject_ReturnsNotFound()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        var dbSetMock = new Mock<DbSet<Project>>();
        var queryable = new List<Project>().AsQueryable();
        
        dbSetMock.As<IQueryable<Project>>().Setup(m => m.Provider).Returns(queryable.Provider);
        dbSetMock.As<IQueryable<Project>>().Setup(m => m.Expression).Returns(queryable.Expression);
        dbSetMock.As<IQueryable<Project>>().Setup(m => m.ElementType).Returns(queryable.ElementType);
        dbSetMock.As<IQueryable<Project>>().Setup(m => m.GetEnumerator()).Returns(queryable.GetEnumerator());

        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.GetAsync(projectId);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.project_not_found", result.Error.Code);
    }

    [Fact]
    public async Task ActivateAsync_WithValidRequest_ActivatesProject()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new ActivateProjectRequest(
            ActualStartDate: DateOnly.FromDateTime(DateTime.Today),
            Reason: "بدء التنفيذ");

        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        project.ClientPartyId = Guid.NewGuid();
        project.PlannedStartDate = DateOnly.FromDateTime(DateTime.Today);
        project.PlannedEndDate = DateOnly.FromDateTime(DateTime.Today.AddDays(30));

        var projects = new List<Project> { project };
        var dbSetMock = TestHelpers.CreateMockDbSet(projects);

        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.ActivateAsync(projectId, actorId, request);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("active", result.Value.Status);
    }

    [Fact]
    public async Task HoldAsync_WithReason_HoldsProject()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        
        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        var projects = new List<Project> { project };
        var dbSetMock = TestHelpers.CreateMockDbSet(projects);

        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.HoldAsync(projectId, actorId, "توقيف مؤقت");

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("on_hold", result.Value.Status);
    }
}