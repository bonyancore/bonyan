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

public class WorkPackageServiceTests
{
    private readonly Mock<CoreDbContext> _dbContextMock;
    private readonly Mock<IOutbox> _outboxMock;
    private readonly Mock<IClock> _clockMock;
    private readonly Mock<ITenantContext> _tenantContextMock;
    private readonly WorkPackageService _service;

    public WorkPackageServiceTests()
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
    public async Task CreateAsync_WithValidRequest_ReturnsSuccess()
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
            ProgressMethod: "units",
            IsTimeRelated: true,
            ZoneId: Guid.NewGuid(),
            ParentId: null,
            DefaultUnitCode: "M2",
            ResponsibleUserId: Guid.NewGuid());

        // Setup project exists check
        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        var projects = new List<Project> { project };
        var projectsDbSetMock = TestHelpers.CreateMockDbSet(projects);
        
        var workPackages = new List<WorkPackage>();
        var workPackagesDbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.Projects).Returns(projectsDbSetMock.Object);
        _dbContextMock.Setup(x => x.WorkPackages).Returns(workPackagesDbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Setup CountAsync
        _dbContextMock.Setup(x => x.WorkPackages.CountAsync(
                It.IsAny<System.Linq.Expressions.Expression<Func<WorkPackage, bool>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("بند أعمال تجريبي", result.Value.NameAr);
        Assert.Equal("Test Work Package", result.Value.NameEn);
        Assert.Equal("units", result.Value.ProgressMethod);
        Assert.True(result.Value.IsTimeRelated);
        
        // Verify outbox event was published
        _outboxMock.Verify(x => x.PublishAsync(
            It.IsAny<Construction.Core.Contracts.Events.WorkPackageCreatedV1>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WithoutTenant_ReturnsForbidden()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("platform.tenant_context_required", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithNonExistentProject_ReturnsNotFound()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true);

        var projects = new List<Project>();
        var projectsDbSetMock = TestHelpers.CreateMockDbSet(projects);

        _dbContextMock.Setup(x => x.Projects).Returns(projectsDbSetMock.Object);
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.project_not_found", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyNameAr_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "",
            NameEn: "Test Work Package",
            ProgressMethod: "units",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_name_required", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyNameEn_ReturnsValidationError()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "",
            ProgressMethod: "units",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.CreateAsync(actorId, request);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_name_en_required", result.Error?.Code);
    }

    [Fact]
    public async Task GetAsync_WithExistingWorkPackage_ReturnsWorkPackage()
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

        var workPackages = new List<WorkPackage> { workPackage };
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.GetAsync(workPackageId);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(workPackageId, result.Value.Id);
        Assert.Equal("بند أعمال تجريبي", result.Value.NameAr);
        Assert.Equal("Test Work Package", result.Value.NameEn);
    }

    [Fact]
    public async Task GetAsync_WithNonExistentWorkPackage_ReturnsNotFound()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        var workPackages = new List<WorkPackage>();
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.GetAsync(workPackageId);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_not_found", result.Error.Code);
    }

    [Fact]
    public async Task ActivateAsync_ActivatesWorkPackage()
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

        var workPackages = new List<WorkPackage> { workPackage };
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.ActivateAsync(workPackageId);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("active", result.Value.Status);
    }

    [Fact]
    public async Task HoldAsync_WithReason_HoldsWorkPackage()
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

        var workPackages = new List<WorkPackage> { workPackage };
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Act
        var result = await _service.HoldAsync(workPackageId, "توقيف مؤقت");

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("on_hold", result.Value.Status);
    }

    [Fact]
    public async Task HoldAsync_WithoutReason_ReturnsValidationError()
    {
        // Arrange
        var workPackageId = Guid.NewGuid();
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        // Act
        var result = await _service.HoldAsync(workPackageId, "");

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_reason_required", result.Error.Code);
    }

    [Fact]
    public async Task CompleteAsync_CompletesWorkPackage()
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

        var workPackages = new List<WorkPackage> { workPackage };
        var dbSetMock = TestHelpers.CreateMockDbSet(workPackages);

        _dbContextMock.Setup(x => x.WorkPackages).Returns(dbSetMock.Object);
        _dbContextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        // Activate first
        workPackage.Activate();

        // Act
        var result = await _service.CompleteAsync(workPackageId);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("completed", result.Value.Status);
    }
}