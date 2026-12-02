using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Moq;
using Xunit;

namespace Construction.Core.Domain.Tests;

public sealed class ProjectServiceAdditionalTests : IDisposable
{
    private readonly CoreDbContext _dbContext;
    private readonly Mock<IOutbox> _outboxMock;
    private readonly Mock<ICorePlatformGateway> _platformMock;
    private readonly Mock<IClock> _clockMock;
    private readonly Mock<ITenantContext> _tenantContextMock;
    private readonly ProjectService _service;

    public ProjectServiceAdditionalTests()
    {
        _outboxMock = new Mock<IOutbox>();
        _platformMock = new Mock<ICorePlatformGateway>();
        _clockMock = new Mock<IClock>();
        _tenantContextMock = new Mock<ITenantContext>();
        _dbContext = TestHelpers.CreateInMemoryContext(_tenantContextMock.Object);

        _service = new ProjectService(
            _dbContext,
            _outboxMock.Object,
            _platformMock.Object,
            _clockMock.Object,
            _tenantContextMock.Object);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task CreateAsync_WithEmptyCurrency_ReturnsValidationError()
    {
        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.currency_unknown", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyActorId_ReturnsValidationError()
    {
        var actorId = Guid.Empty;
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.actor_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task ActivateAsync_WithoutClientAndDates_ReturnsDomainError()
    {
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

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.Projects.Add(project);
        await _dbContext.SaveChangesAsync();

        var result = await _service.ActivateAsync(projectId, actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_client_required", result.Error.Code);
    }

    [Fact]
    public async Task CloseAsync_WithValidParameters_ClosesProject()
    {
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
            "USD",
            clientPartyId: Guid.NewGuid(),
            plannedStartDate: DateOnly.FromDateTime(DateTime.Today.AddDays(-10)),
            plannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(10)));
        project.Activate(DateOnly.FromDateTime(DateTime.Today.AddDays(-10)), DateTimeOffset.UtcNow);
        project.BeginClosing();

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.Projects.Add(project);
        await _dbContext.SaveChangesAsync();

        var result = await _service.CloseAsync(projectId, actorId, actualEndDate, reason);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("closed", result.Value.Status);
    }

    [Fact]
    public async Task ReopenAsync_WithReason_ReopensProject()
    {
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
            "USD",
            clientPartyId: Guid.NewGuid(),
            plannedStartDate: DateOnly.FromDateTime(DateTime.Today.AddDays(-30)),
            plannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(-1)));
        project.Activate(DateOnly.FromDateTime(DateTime.Today.AddDays(-30)), DateTimeOffset.UtcNow);
        project.BeginClosing();
        project.Close(DateOnly.FromDateTime(DateTime.Today.AddDays(-1)), DateTimeOffset.UtcNow, "إغلاق");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.Projects.Add(project);
        await _dbContext.SaveChangesAsync();

        var result = await _service.ReopenAsync(projectId, actorId, reason);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("closing", result.Value.Status);
    }

    [Fact]
    public async Task CancelAsync_CancelsProject()
    {
        var projectId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());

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
        await _dbContext.SaveChangesAsync();

        var result = await _service.CancelAsync(projectId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("cancelled", result.Value.Status);
    }

    [Fact]
    public async Task CreateAsync_InvalidProjectType_FailsWithoutPersisting()
    {
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "invalid_type",
            ContractCurrency: "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);

        _platformMock.Setup(x => x.AllocateProjectNumberAsync(
                It.IsAny<System.Data.Common.DbConnection>(),
                It.IsAny<System.Data.Common.DbTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("PRJ-001");

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Empty(_dbContext.Projects);
    }

    [Fact]
    public async Task GetAsync_WithoutTenant_ReturnsForbidden()
    {
        var projectId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        var result = await _service.GetAsync(projectId);

        Assert.True(result.IsFailure);
        Assert.Equal("platform.tenant_context_required", result.Error.Code);
    }

    [Fact]
    public async Task GetAsync_WithEmptyProjectId_ReturnsValidationError()
    {
        var projectId = Guid.Empty;
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.GetAsync(projectId);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_id_invalid", result.Error.Code);
    }

    [Fact]
    public async Task LifecycleActions_WithoutTenant_ReturnForbidden()
    {
        var projectId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        var holdResult = await _service.HoldAsync(projectId, actorId, "reason");
        var activateResult = await _service.ActivateAsync(projectId, actorId,
            new ActivateProjectRequest(DateOnly.FromDateTime(DateTime.Today)));
        var closeResult = await _service.CloseAsync(projectId, actorId,
            DateOnly.FromDateTime(DateTime.Today), "reason");

        Assert.True(holdResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", holdResult.Error.Code);

        Assert.True(activateResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", activateResult.Error.Code);

        Assert.True(closeResult.IsFailure);
        Assert.Equal("platform.tenant_context_required", closeResult.Error.Code);
    }

    [Fact]
    public async Task ActivateAndCancel_WithStaleRowVersion_ReturnPreconditionFailed()
    {
        var projectId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());

        var project = Project.Create(
            projectId,
            tenantId,
            "PRJ-001",
            "مشروع تجريبي",
            ProjectType.Infrastructure,
            "USD",
            clientPartyId: Guid.NewGuid(),
            plannedStartDate: DateOnly.FromDateTime(DateTime.Today),
            plannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)));
        project.RowVersion = 10;

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.Projects.Add(project);
        await _dbContext.SaveChangesAsync();

        var activateResult = await _service.ActivateAsync(
            projectId,
            actorId,
            new ActivateProjectRequest(DateOnly.FromDateTime(DateTime.Today)),
            expectedRowVersion: 9);

        Assert.True(activateResult.IsFailure);
        Assert.Equal(ErrorType.PreconditionFailed, activateResult.Error.Type);
        Assert.Equal("concurrency.precondition_failed", activateResult.Error.Code);

        var cancelResult = await _service.CancelAsync(projectId, expectedRowVersion: 9);
        Assert.True(cancelResult.IsFailure);
        Assert.Equal(ErrorType.PreconditionFailed, cancelResult.Error.Type);
        Assert.Equal("concurrency.precondition_failed", cancelResult.Error.Code);
    }
}
