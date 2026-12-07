using Construction.Core.Contracts.Dtos;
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

public sealed class WorkPackageServiceAdditionalTests : IDisposable
{
    private readonly CoreDbContext _dbContext;
    private readonly Mock<IOutbox> _outboxMock;
    private readonly Mock<IClock> _clockMock;
    private readonly Mock<ITenantContext> _tenantContextMock;
    private readonly WorkPackageService _service;

    public WorkPackageServiceAdditionalTests()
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
    public async Task CreateAsync_WithEmptyProjectId_ReturnsValidationError()
    {
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.Empty,
            TradeId: Guid.NewGuid(),
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyTradeId_ReturnsValidationError()
    {
        var actorId = Guid.NewGuid();
        var request = new CreateWorkPackageRequest(
            ProjectId: Guid.NewGuid(),
            TradeId: Guid.Empty,
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.trade_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithInvalidProgressMethod_ReturnsValidationError()
    {
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();

        var request = new CreateWorkPackageRequest(
            ProjectId: projectId,
            TradeId: tradeId,
            NameAr: "بند أعمال تجريبي",
            NameEn: "Test Work Package",
            ProgressMethod: "invalid_method",
            IsTimeRelated: true);

        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _dbContext.Projects.Add(project);
        TestHelpers.AddTrade(_dbContext, tenantId, tradeId);
        await _dbContext.SaveChangesAsync();

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.progress_method_invalid", result.Error.Code);
    }

    [Fact]
    public async Task ResumeAsync_ResumesWorkPackage()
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
        workPackage.Hold("توقيف مؤقت");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.WorkPackages.Add(workPackage);
        await _dbContext.SaveChangesAsync();

        var result = await _service.ResumeAsync(workPackageId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("active", result.Value.Status);
    }

    [Fact]
    public async Task ArchiveAsync_ArchivesWorkPackage()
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
        workPackage.Complete();

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.WorkPackages.Add(workPackage);
        await _dbContext.SaveChangesAsync();

        var result = await _service.ArchiveAsync(workPackageId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("archived", result.Value.Status);
    }

    [Fact]
    public async Task UnarchiveAsync_UnarchivesWorkPackage()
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
        workPackage.Complete();
        workPackage.Archive();

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.WorkPackages.Add(workPackage);
        await _dbContext.SaveChangesAsync();

        var result = await _service.UnarchiveAsync(workPackageId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("planned", result.Value.Status);
    }

    [Fact]
    public async Task InvalidTransition_ReturnsDomainError()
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

        var result = await _service.CompleteAsync(workPackageId);

        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_invalid_transition", result.Error.Code);
    }

    [Fact]
    public async Task GetAsync_WithoutTenant_ReturnsForbidden()
    {
        var workPackageId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        var result = await _service.GetAsync(workPackageId);

        Assert.True(result.IsFailure);
        Assert.Equal("platform.tenant_context_required", result.Error.Code);
    }

    [Fact]
    public async Task GetAsync_WithEmptyWorkPackageId_ReturnsValidationError()
    {
        var workPackageId = Guid.Empty;
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.GetAsync(workPackageId);

        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task LifecycleActions_WithoutTenant_ReturnForbidden()
    {
        var workPackageId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        var activateResult = await _service.ActivateAsync(workPackageId);
        var holdResult = await _service.HoldAsync(workPackageId, "reason");
        var completeResult = await _service.CompleteAsync(workPackageId);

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
        var workPackageId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.HoldAsync(workPackageId, null!);

        Assert.True(result.IsFailure);
        Assert.Equal("core.work_package_reason_required", result.Error.Code);
    }

    [Fact]
    public async Task WorkPackageCode_Generation_IncrementsCorrectly()
    {
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var tradeId = Guid.NewGuid();

        var request = new CreateWorkPackageRequest(
            ProjectId: projectId,
            TradeId: tradeId,
            NameAr: "بند أعمال جديد",
            NameEn: "New Work Package",
            ProgressMethod: "quantity",
            IsTimeRelated: true);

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
        TestHelpers.AddTrade(_dbContext, tenantId, tradeId);
        _dbContext.WorkPackages.AddRange(
            WorkPackage.Create(
                Guid.NewGuid(),
                tenantId,
                projectId,
                ProjectStatus.Setup,
                tradeId,
                "07",
                "بند أعمال 1",
                "Work Package 1",
                ProgressMethod.Quantity,
                true),
            WorkPackage.Create(
                Guid.NewGuid(),
                tenantId,
                projectId,
                ProjectStatus.Setup,
                tradeId,
                "PRJ-001-WP-002",
                "بند أعمال 2",
                "Work Package 2",
                ProgressMethod.Quantity,
                true));
        await _dbContext.SaveChangesAsync();

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsSuccess);
        // "07" is taken, so the next package of the trade gets a suffix.
        Assert.Equal("07-2", result.Value.Code);
    }

    [Fact]
    public async Task Activate_WithStaleRowVersion_ReturnsPreconditionFailed()
    {
        var workPackageId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var workPackage = WorkPackage.Create(
            workPackageId,
            tenantId,
            Guid.NewGuid(),
            ProjectStatus.Active,
            Guid.NewGuid(),
            "PRJ-001-WP-001",
            "بند أعمال 1",
            "Work Package 1",
            ProgressMethod.Quantity,
            true);
        workPackage.RowVersion = 5;

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.WorkPackages.Add(workPackage);
        await _dbContext.SaveChangesAsync();

        var result = await _service.ActivateAsync(workPackageId, expectedRowVersion: 4);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.PreconditionFailed, result.Error.Type);
        Assert.Equal("concurrency.precondition_failed", result.Error.Code);
    }
}
