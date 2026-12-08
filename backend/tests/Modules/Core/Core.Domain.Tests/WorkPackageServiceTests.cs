using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Moq;
using Xunit;

namespace Construction.Core.Domain.Tests;

public sealed class WorkPackageServiceTests : IDisposable
{
    private readonly CoreDbContext _dbContext;
    private readonly Mock<IOutbox> _outboxMock;
    private readonly Mock<IClock> _clockMock;
    private readonly Mock<ITenantContext> _tenantContextMock;
    private readonly WorkPackageService _service;

    public WorkPackageServiceTests()
    {
        _outboxMock = new Mock<IOutbox>();
        _clockMock = new Mock<IClock>();
        _tenantContextMock = new Mock<ITenantContext>();
        _dbContext = TestHelpers.CreateInMemoryContext(_tenantContextMock.Object);

        _service = new WorkPackageService(
            _dbContext,
            _outboxMock.Object,
            _clockMock.Object,
            _tenantContextMock.Object);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task CreateAsync_WithValidRequest_ReturnsSuccess()
    {
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var request = new CreateWorkPackageRequest(
            ProjectId: projectId,
            TradeId: tradeId,
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true,
            ZoneId: zoneId,
            ParentId: null,
            DefaultUnitCode: "M2",
            ResponsibleUserId: Guid.NewGuid());

        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.Projects.Add(project);
        _dbContext.Zones.Add(Construction.Core.Core.Domain.Zones.ProjectZone.Create(
            zoneId, tenantId, projectId, "B3", "مبنى 3", Construction.Core.Core.Domain.Zones.ZoneType.Building, "/B3", 1, 1));
        _dbContext.Units.Add(Construction.Core.Core.Domain.Units.Unit.Create(
            Guid.NewGuid(), tenantId, "m2", "متر مربع", "Square metre", "area", 1));
        TestHelpers.AddTrade(_dbContext, tenantId, tradeId);
        await _dbContext.SaveChangesAsync();

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("بند أعمال تجريبي", result.Value.NameAr);
        Assert.Equal("Test Work Package", result.Value.NameEn);
        Assert.Equal("quantity", result.Value.ProgressMethod);
        Assert.True(result.Value.IsTimeRelated);

        _outboxMock.Verify(x => x.PublishAsync(
            It.IsAny<WorkPackageCreatedV1>(),
            It.IsAny<Guid?>(),
            It.IsAny<Guid?>(),
            It.IsAny<Guid?>(),
            It.IsAny<Guid?>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WithoutTenant_ReturnsForbidden()
    {
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("platform.tenant_context_required", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithNonExistentProject_ReturnsNotFound()
    {
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_not_found", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyNameAr_ReturnsValidationError()
    {
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "",
            NameEn: "Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_name_required", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyNameEn_ReturnsValidationError()
    {
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_name_en_required", result.Error.Code);
    }

    [Fact]
    public async Task GetAsync_WithExistingWorkPackage_ReturnsWorkPackage()
    {
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();

        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            projectId,
            ProjectStatus.Setup,
            tradeId,
            "PRJ-001-WP-001",
            "بند أعمال تجريبي",
            "Test Work Package",
            ProgressMethod.Quantity,
            true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _dbContext.WorkPackages.Add(workPackage);
        await _dbContext.SaveChangesAsync();

        var result = await _service.GetAsync(workPackageId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(workPackageId, result.Value.Id);
        Assert.Equal("بند أعمال تجريبي", result.Value.NameAr);
        Assert.Equal("Test Work Package", result.Value.NameEn);
    }

    [Fact]
    public async Task GetAsync_WithNonExistentWorkPackage_ReturnsNotFound()
    {
        var workPackageId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(TenantId.New());

        var result = await _service.GetAsync(workPackageId);

        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_not_found", result.Error.Code);
    }

    [Fact]
    public async Task ActivateAsync_ActivatesWorkPackage()
    {
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();

        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            projectId,
            ProjectStatus.Setup,
            tradeId,
            "PRJ-001-WP-001",
            "بند أعمال تجريبي",
            "Test Work Package",
            ProgressMethod.Quantity,
            true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.WorkPackages.Add(workPackage);
        await _dbContext.SaveChangesAsync();

        var result = await _service.ActivateAsync(workPackageId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("active", result.Value.Status);
    }

    [Fact]
    public async Task HoldAsync_WithReason_HoldsWorkPackage()
    {
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();

        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            projectId,
            ProjectStatus.Active,
            tradeId,
            "PRJ-001-WP-001",
            "بند أعمال تجريبي",
            "Test Work Package",
            ProgressMethod.Quantity,
            true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.WorkPackages.Add(workPackage);
        await _dbContext.SaveChangesAsync();

        var result = await _service.HoldAsync(workPackageId, "توقيف مؤقت");

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("on_hold", result.Value.Status);
    }

    [Fact]
    public async Task HoldAsync_WithoutReason_ReturnsValidationError()
    {
        var workPackageId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.HoldAsync(workPackageId, "");

        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_reason_required", result.Error.Code);
    }

    [Fact]
    public async Task CompleteAsync_CompletesWorkPackage()
    {
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();

        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            projectId,
            ProjectStatus.Active,
            tradeId,
            "PRJ-001-WP-001",
            "بند أعمال تجريبي",
            "Test Work Package",
            ProgressMethod.Quantity,
            true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.WorkPackages.Add(workPackage);
        await _dbContext.SaveChangesAsync();

        var result = await _service.CompleteAsync(workPackageId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("completed", result.Value.Status);
    }
}
