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

public class ProjectServiceAdditionalTests
{
    private readonly Mock<CoreDbContext> _dbContextMock;
    private readonly Mock<IOutbox> _outboxMock;
    private readonly Mock<ICorePlatformGateway> _platformMock;
    private readonly Mock<IClock> _clockMock;
    private readonly Mock<ITenantContext> _tenantContextMock;
    private readonly ProjectService _service;

    public ProjectServiceAdditionalTests()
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
    public async Task CreateAsync_WithEmptyCurrency_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: ""); // Empty currency

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.currency_unknown", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyActorId_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.Empty; // Empty actor ID
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.actor_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task ActivateAsync_WithoutClientAndDates_ReturnsDomainError()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new ActivateProjectRequest(
            ActualStartDate: DateOnly.FromDateTime(DateTime.Today),
            Reason: "بدء التنفيذ");

        // Create project WITHOUT client and dates (should fail activation)
        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");
        // Note: No ClientPartyId, PlannedStartDate, or PlannedEndDate set

        var projects = new List<Project> { project };
        var dbSetMock = TestHelpers.CreateMockDbSet(projects);

        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.ActivateAsync(projectId, actorId, request);

        // Assert - Should fail because project needs client and dates
        Assert.True(result.IsFailure);
        // DomainRuleViolation should be thrown
    }

    [Fact]
    public async Task CloseAsync_WithValidParameters_ClosesProject()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var actualEndDate = DateOnly.FromDateTime(DateTime.Today);
        var reason = "إنجاز المشروع";

        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        // Project must be in closing state to be closed
        project.BeginClosing();

        var projects = new List<Project> { project };
        var dbSetMock = TestHelpers.CreateMockDbSet(projects);

        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.CloseAsync(projectId, actorId, actualEndDate, reason);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("closed", result.Value.Status);
    }

    [Fact]
    public async Task ReopenAsync_WithReason_ReopensProject()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var reason = "استئناف العمل";

        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        // Project must be closed to be reopened
        project.ClientPartyId = Guid.NewGuid();
        project.PlannedStartDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-30));
        project.PlannedEndDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-1));
        project.Activate(DateOnly.FromDateTime(DateTime.Today.AddDays(-30)), "بدء");
        project.BeginClosing();
        project.Close(DateOnly.FromDateTime(DateTime.Today.AddDays(-1)), "إغلاق");

        var projects = new List<Project> { project };
        var dbSetMock = TestHelpers.CreateMockDbSet(projects);

        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.ReopenAsync(projectId, actorId, reason);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("active", result.Value.Status);
    }

    [Fact]
    public async Task CancelAsync_CancelsProject()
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

        var projects = new List<Project> { project };
        var dbSetMock = TestHelpers.CreateMockDbSet(projects);

        _dbContextMock.Setup(x => x.Projects).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.CancelAsync(projectId);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("cancelled", result.Value.Status);
    }

    [Fact]
    public async Task Transaction_Rollback_OnDomainViolation()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "invalid_type", // Invalid project type
            ContractCurrency: "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);

        _platformMock.Setup(x => x.AllocateProjectNumberAsync(
                It.IsAny<System.Data.Common.DbConnection>(),
                It.IsAny<System.Data.Common.DbTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("PRJ-001");

        // Mock transaction to verify rollback
        var transactionMock = new Mock<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction>();
        transactionMock.Setup(x => x.CommitAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        transactionMock.Setup(x => x.RollbackAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var databaseMock = new Mock<Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade>(_dbContextMock.Object);
        databaseMock.Setup(x => x.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactionMock.Object);

        _dbContextMock.Setup(x => x.Database).Returns(databaseMock.Object);
        _dbContextMock.Setup(x => x.Projects).Returns(new Mock<DbSet<Project>>().Object);

        // Act & Assert
        // Should fail due to invalid project type parsing
        var result = await _service.CreateAsync(actorId, request);
        
        // Verify rollback was called
        transactionMock.Verify(x => x.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        transactionMock.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAsync_WithoutTenant_ReturnsForbidden()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        // Act
        var result = await _service.GetAsync(projectId);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("platform.tenant_context_required", result.Error.Code);
    }

    [Fact]
    public async Task GetAsync_WithEmptyProjectId_ReturnsValidationError()
    {
        // Arrange
        var projectId = Guid.Empty;
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.GetAsync(projectId);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.project_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task LifecycleActions_WithoutTenant_ReturnForbidden()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        // Act - Test multiple lifecycle actions
        var holdResult = await _service.HoldAsync(projectId, actorId, "reason");
        var activateResult = await _service.ActivateAsync(projectId, actorId, 
            new ActivateProjectRequest(DateOnly.FromDateTime(DateTime.Today)));
        var closeResult = await _service.CloseAsync(projectId, actorId, 
            DateOnly.FromDateTime(DateTime.Today), "reason");

        // Assert - All should fail with tenant context error
        Assert.True(holdResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", holdResult.Error.Code);
        
        Assert.True(activateResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", activateResult.Error.Code);
        
        Assert.True(closeResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", closeResult.Error.Code);
    }
}