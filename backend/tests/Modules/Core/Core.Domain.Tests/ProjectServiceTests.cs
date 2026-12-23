using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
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

public sealed class ProjectServiceTests : IDisposable
{
    private readonly CoreDbContext _dbContext;
    private readonly Mock<IOutbox> _outboxMock;
    private readonly Mock<ICorePlatformGateway> _platformMock;
    private readonly Mock<IClock> _clockMock;
    private readonly Mock<ITenantContext> _tenantContextMock;
    private readonly ProjectService _service;

    public ProjectServiceTests()
    {
        _outboxMock = new Mock<IOutbox>();
        _platformMock = new Mock<ICorePlatformGateway>();
        _clockMock = new Mock<IClock>();
        _tenantContextMock = new Mock<ITenantContext>();
        _dbContext = TestHelpers.CreateInMemoryContext(_tenantContextMock.Object);

        // The party directory is its own unit (covered by the party tests); here every party is active.
        var parties = new Mock<Construction.Core.Contracts.Queries.IPartyDirectory>();
        parties.Setup(x => x.ValidateActiveAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, string? _, CancellationToken _) =>
                Result.Success(new Construction.Core.Contracts.Queries.PartyInfo(id, "PTY-1", "عميل", null, "active", [])));

        _service = new ProjectService(
            _dbContext,
            _outboxMock.Object,
            _platformMock.Object,
            _clockMock.Object,
            _tenantContextMock.Object,
            parties.Object);
    }

    public void Dispose() => _dbContext.Dispose();

    [Fact]
    public async Task CreateAsync_WithValidRequest_ReturnsSuccess()
    {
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

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);

        _platformMock.Setup(x => x.AllocateProjectNumberAsync(
                It.IsAny<System.Data.Common.DbConnection>(),
                It.IsAny<System.Data.Common.DbTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(projectCode);

        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(projectCode, result.Value.Code);
        Assert.Equal("مشروع تجريبي", result.Value.NameAr);
        Assert.Equal("infrastructure", result.Value.ProjectType);

        _platformMock.Verify(x => x.AllocateProjectNumberAsync(
            It.IsAny<System.Data.Common.DbConnection>(),
            It.IsAny<System.Data.Common.DbTransaction>(),
            It.IsAny<Guid>(),
            It.IsAny<CancellationToken>()), Times.Once);

        _outboxMock.Verify(x => x.PublishAsync(
            It.IsAny<ProjectCreatedV1>(),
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
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(false);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("platform.tenant_context_required", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyNameAr_ReturnsValidationError()
    {
        var actorId = Guid.NewGuid();
        var request = new CreateProjectRequest(
            NameAr: "",
            ProjectType: "infrastructure",
            ContractCurrency: "USD");

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_name_required", result.Error.Code);
    }

    [Fact]
    public async Task CreateAsync_WithInvalidDates_ReturnsValidationError()
    {
        var actorId = Guid.NewGuid();
        var tenantId = new TenantId(Guid.NewGuid());
        var request = new CreateProjectRequest(
            NameAr: "مشروع تجريبي",
            ProjectType: "infrastructure",
            ContractCurrency: "USD",
            PlannedStartDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)),
            PlannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(1)));

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);

        var result = await _service.CreateAsync(actorId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_dates_invalid", result.Error.Code);
    }

    [Fact]
    public async Task GetAsync_WithExistingProject_ReturnsProject()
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
        _dbContext.Projects.Add(project);
        await _dbContext.SaveChangesAsync();

        var result = await _service.GetAsync(projectId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(projectId, result.Value.Id);
        Assert.Equal("PRJ-001", result.Value.Code);
    }

    [Fact]
    public async Task GetAsync_WithNonExistentProject_ReturnsNotFound()
    {
        var projectId = Guid.NewGuid();
        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(TenantId.New());

        var result = await _service.GetAsync(projectId);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_not_found", result.Error.Code);
    }

    [Fact]
    public async Task ActivateAsync_WithValidRequest_ActivatesProject()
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
            "USD",
            clientPartyId: Guid.NewGuid(),
            plannedStartDate: DateOnly.FromDateTime(DateTime.Today),
            plannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)));

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.Projects.Add(project);
        // Readiness (COR-109) needs at least one work package.
        var workPackage = Construction.Core.Core.Domain.WorkPackages.WorkPackage.Create(
            Guid.NewGuid(), tenantId, projectId, project.Status, Guid.NewGuid(), "WP-1", "بند", "Item",
            Construction.Core.Core.Domain.WorkPackages.ProgressMethod.Quantity, isTimeRelated: false);
        workPackage.CreatedAt = workPackage.UpdatedAt = DateTime.UtcNow;
        _dbContext.WorkPackages.Add(workPackage);
        // ... and the client has to be an active party.
        var client = Construction.Core.Core.Domain.Parties.Party.Create(
            project.ClientPartyId!.Value, tenantId, "PTY-1", Construction.Core.Core.Domain.Parties.PartyKind.Company,
            normalizedName: "client", countryCode: "EG", requiresReview: false, nameEn: "Client");
        client.CreatedAt = client.UpdatedAt = DateTime.UtcNow;
        _dbContext.Parties.Add(client);
        var fy = Construction.Core.Core.Domain.Settings.FiscalYear.Create(
            Guid.NewGuid(), tenantId, DateTime.Today.Year,
            DateOnly.FromDateTime(DateTime.Today.AddDays(-1)),
            DateOnly.FromDateTime(DateTime.Today.AddDays(60)),
            DateOnly.FromDateTime(DateTime.Today));
        fy.CreatedAt = fy.UpdatedAt = DateTime.UtcNow;
        var fp = Construction.Core.Core.Domain.Settings.FiscalPeriod.Create(
            Guid.NewGuid(), tenantId, fy.Id, 1,
            DateOnly.FromDateTime(DateTime.Today.AddDays(-1)),
            DateOnly.FromDateTime(DateTime.Today.AddDays(60)),
            "الفترة 1", "Period 1");
        fp.CreatedAt = fp.UpdatedAt = DateTime.UtcNow;
        var fx = Construction.Core.Core.Domain.Settings.ExchangeRate.Create(
            Guid.NewGuid(), tenantId, "USD", "EGP", "spot", 48.5m,
            DateOnly.FromDateTime(DateTime.Today));
        fx.CreatedAt = fx.UpdatedAt = DateTime.UtcNow;
        _dbContext.FiscalYears.Add(fy);
        _dbContext.FiscalPeriods.Add(fp);
        _dbContext.ExchangeRates.Add(fx);
        await _dbContext.SaveChangesAsync();

        var result = await _service.ActivateAsync(projectId, actorId, request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("active", result.Value.Status);
    }

    [Fact]
    public async Task HoldAsync_WithReason_HoldsProject()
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
        project.Activate(DateOnly.FromDateTime(DateTime.Today), DateTimeOffset.UtcNow);

        _tenantContextMock.Setup(x => x.HasTenant).Returns(true);
        _tenantContextMock.Setup(x => x.Current).Returns(tenantId);
        _clockMock.Setup(x => x.UtcNow).Returns(DateTimeOffset.UtcNow);
        _dbContext.Projects.Add(project);
        await _dbContext.SaveChangesAsync();

        var result = await _service.HoldAsync(projectId, actorId, "توقيف مؤقت");

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("on_hold", result.Value.Status);
    }
}
