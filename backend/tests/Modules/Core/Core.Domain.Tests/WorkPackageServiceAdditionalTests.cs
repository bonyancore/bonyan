using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Construction.Core.Domain.Tests;

public class WorkPackageServiceAdditionalTests
{
    private readonly Mock<CoreDbContext> _dbContextMock;
    private readonly Mock<IOutbox> _outboxMock;
    private readonly Mock<IClock> _clockMock;
    private readonly Mock<ITenantContext> _tenantContextMock;
    private readonly WorkPackageService _service;

    public WorkPackageServiceAdditionalTests()
    {
        _dbContextMock = new Mock<CoreDbContext>(new DbContextOptions<CoreDbContext>());
        _outboxMock = new Mock<IOutbox>();
        _clockMock = new Mock<IClock>();
        _tenantContextMock = new Mock<ITenantContext>();

        _service = new WorkPackageService(
            _dbContextMock.Object,
            _outboxMock.Object,
            _clockMock.Object,
            _tenantContextMock.Object);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyProjectId_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.Empty, // Empty project ID
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.project_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyTradeId_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.Empty, // Empty trade ID
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.trade_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithInvalidProgressMethod_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();
        
        var request = new CreateWorkPackageRequest(
            ProjectId: projectId,
            TradeId: tradeId,
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "invalid_method", // Invalid progress method
            IsTimeRelated: true);

        // Setup project exists
        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        var projects = new List<Project> { project };
        var projectsDbSetMock = TestHelpers.CreateMockDbSet(projects);
        
        _dbContextMock.Setup(x => x.Projects).Returns(projectsDbSetMock.Object);
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.progress_method_invalid", result.Error.Code);
    }

    [Fact]
    public async Task ResumeAsync_ResumesWorkPackage()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();
        
        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            projectId,
            tradeId,
            "PRJ-001-WP-001",
            "بند أعمال تجريبي",
            "Test Work Package",
            ProgressMethod.Units,
            true);

        // Put work package on hold first
        workPackage.Hold("توقيف مؤقت");

        var workPackages = new List<WorkPackage> { workPackage };
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.ResumeAsync(workPackageId);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("active", result.Value.Status);
    }

    [Fact]
    public async Task ArchiveAsync_ArchivesWorkPackage()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();
        
        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            projectId,
            tradeId,
            "PRJ-001-WP-001",
            "بند أعمال تجريبي",
            "Test Work Package",
            ProgressMethod.Units,
            true);

        // Complete work package first (must be completed to archive)
        workPackage.Activate();
        workPackage.Complete();

        var workPackages = new List<WorkPackage> { workPackage };
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.ArchiveAsync(workPackageId);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("archived", result.Value.Status);
    }

    [Fact]
    public async Task UnarchiveAsync_UnarchivesWorkPackage()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();
        
        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            projectId,
            tradeId,
            "PRJ-001-WP-001",
            "بند أعمال تجريبي",
            "Test Work Package",
            ProgressMethod.Units,
            true);

        // Archive work package first
        workPackage.Activate();
        workPackage.Complete();
        workPackage.Archive();

        var workPackages = new List<WorkPackage> { workPackage };
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.UnarchiveAsync(workPackageId);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("completed", result.Value.Status); // Returns to completed state
    }

    [Fact]
    public async Task InvalidTransition_ReturnsDomainError()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();
        
        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            projectId,
            tradeId,
            "PRJ-001-WP-001",
            "بند أعمال تجريبي",
            "Test Work Package",
            ProgressMethod.Units,
            true);

        // Work package is in draft state - cannot be completed directly
        var workPackages = new List<WorkPackage> { workPackage };
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act - Try to complete from draft (invalid transition)
        var result = await _service.CompleteAsync(workPackageId);

        // Assert - Should fail with domain error
        Assert.True(result.IsFailure);
        // DomainRuleViolation should be thrown
    }

    [Fact]
    public async Task GetAsync_WithoutTenant_ReturnsForbidden()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        // Act
        var result = await _service.GetAsync(workPackageId);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("platform.tenant_context_required", result.Error.Code);
    }

    [Fact]
    public async Task GetAsync_WithEmptyWorkPackageId_ReturnsValidationError()
    {
        // Arrange
        var workPackageId = Guid.Empty;
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.GetAsync(workPackageId);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task LifecycleActions_WithoutTenant_ReturnForbidden()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        // Act - Test multiple lifecycle actions
        var activateResult = await _service.ActivateAsync(workPackageId);
        var holdResult = await _service.HoldAsync(workPackageId, "reason");
        var completeResult = await _service.CompleteAsync(workPackageId);

        // Assert - All should fail with tenant context error
        Assert.True(activateResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", activateResult.Error.Code);
        
        Assert.True(holdResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", holdResult.Error.Code);
        
        Assert.True(completeResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", completeResult.Error.Code);
    }

    [Fact]
    public async Task HoldAsync_WithNullReason_ReturnsValidationError()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.HoldAsync(workPackageId, null!);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_reason_required", result.Error.Code);
    }

    [Fact]
    public async Task WorkPackageCode_Generation_IncrementsCorrectly()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();
        
        var request = new CreateWorkPackageRequest(
            ProjectId: projectId,
            TradeId: tradeId,
            NameAr: "بند أعمال جديد",
            NameEn: "New Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true);

        // Setup project
        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        var projects = new List<Project> { project };
        var projectsDbSetMock = TestHelpers.CreateMockDbSet(projects);
        
        var existingWorkPackages = new List<WorkPackage>
        {
            WorkPackage.Create(
                Guid.NewGuid(),
                tenantId,
                projectId,
                tradeId,
                "PRJ-001-WP-001",
                "بند أعمال 1",
                "Work Package 1",
                ProgressMethod.Units,
                true),
            WorkPackage.Create(
                Guid.NewGuid(),
                tenantId,
                projectId,
                tradeId,
                "PRJ-001-WP-002",
                "بند أعمال 2",
                "Work Package 2",
                ProgressMethod.Units,
                true)
        };
        var workPackagesDbSetMock = TestHelpers.CreateMockDbSet(existingWorkPackages);

        _dbContextMock.Setup(x => x.Projects).Returns(projectsDbSetMock.Object);
        _dbContextMock.Setup(x => x.WorkPackages).Returns(workPackagesDbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Setup CountAsync to return 2 existing work packages
        _dbContextMock.Setup(x => x.WorkPackages.CountAsync(
                It.IsAny<System.Linq.Expressions.Expression<Func<WorkPackage, bool>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsSuccess);
        // Should generate PRJ-001-WP-003 (third work package)
        Assert.Equal("PRJ-001-WP-003", result.Value.Code);
    }
}