using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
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

/// <summary>
/// COR-103 application behaviour of <see cref="ProjectService"/>: events on every lifecycle step, partial
/// edit, keyset list, party validation. The collaborators that live in other modules are doubles; the
/// persistence is the EF context, and the end-to-end PostgreSQL behaviour is covered by the integration tests.
/// </summary>
public sealed class ProjectApplicationTests : IDisposable
{
    private readonly TenantId _tenantId = TenantId.From(Guid.NewGuid());
    private readonly CoreDbContext _db;
    private readonly Mock<IOutbox> _outbox = new();
    private readonly Mock<IPartyDirectory> _parties = new();
    private readonly Mock<IClock> _clock = new();
    private readonly Mock<ITenantContext> _tenant = new();
    private readonly ProjectService _service;
    private readonly List<object> _published = [];
    private readonly Guid _actor = Guid.NewGuid();

    public ProjectApplicationTests()
    {
        _tenant.Setup(t => t.HasTenant).Returns(true);
        _tenant.Setup(t => t.Current).Returns(_tenantId);
        _clock.Setup(c => c.UtcNow).Returns(new DateTimeOffset(2027, 2, 1, 9, 0, 0, TimeSpan.Zero));
        _db = TestHelpers.CreateInMemoryContext(_tenant.Object);

        _parties.Setup(p => p.ValidateActiveAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, string? _, CancellationToken _) =>
                Result.Success(new PartyInfo(id, "PTY-1", "عميل", null, "active", [])));

        // Record every published event so a test can assert on what the outbox received.
        _outbox.Setup(o => o.PublishAsync(
                It.IsAny<It.IsAnyType>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(),
                It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Callback(new InvocationAction(i => _published.Add(i.Arguments[0])))
            .Returns(Task.CompletedTask);

        _service = new ProjectService(
            _db, _outbox.Object, Mock.Of<ICorePlatformGateway>(), _clock.Object, _tenant.Object, _parties.Object);
    }

    public void Dispose() => _db.Dispose();

    /// <summary>Readiness needs the client to be an active party (Spec 02 §4.2.4).</summary>
    private async Task AddClientAsync(Project p)
    {
        var client = Construction.Core.Core.Domain.Parties.Party.Create(
            p.ClientPartyId!.Value, _tenantId, "PTY-1", Construction.Core.Core.Domain.Parties.PartyKind.Company,
            normalizedName: "client", countryCode: "EG", requiresReview: false, nameEn: "Client");
        client.CreatedAt = client.UpdatedAt = _clock.Object.UtcNow.UtcDateTime;
        _db.Parties.Add(client);
        if (!_db.FiscalYears.Any(y => y.YearLabel == 2027))
        {
            var fy = Construction.Core.Core.Domain.Settings.FiscalYear.Create(
                Guid.NewGuid(), _tenantId, 2027, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31),
                new DateOnly(2027, 2, 1));
            fy.CreatedAt = fy.UpdatedAt = _clock.Object.UtcNow.UtcDateTime;
            var fp = Construction.Core.Core.Domain.Settings.FiscalPeriod.Create(
                Guid.NewGuid(), _tenantId, fy.Id, 1, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31),
                "الفترة 1", "Period 1");
            fp.CreatedAt = fp.UpdatedAt = _clock.Object.UtcNow.UtcDateTime;
            _db.FiscalYears.Add(fy);
            _db.FiscalPeriods.Add(fp);
        }
        await _db.SaveChangesAsync();
    }

    private async Task<Project> SeedAsync(
        string code, ProjectStatus target = ProjectStatus.Setup, DateTime? createdAt = null,
        ProjectType type = ProjectType.Residential, string nameAr = "مشروع")
    {
        var p = Project.Create(
            Guid.NewGuid(), _tenantId, code, nameAr, type, "EGP",
            clientPartyId: Guid.NewGuid(),
            plannedStartDate: new DateOnly(2027, 1, 1), plannedEndDate: new DateOnly(2027, 12, 31));

        if (target >= ProjectStatus.Active) p.Activate(new DateOnly(2027, 1, 5), _clock.Object.UtcNow);
        if (target == ProjectStatus.Closing || target == ProjectStatus.Closed) p.BeginClosing();
        if (target == ProjectStatus.Closed) p.Close(new DateOnly(2027, 11, 1), _clock.Object.UtcNow);
        if (target == ProjectStatus.Cancelled) p.Cancel();

        p.CreatedAt = createdAt ?? new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        p.UpdatedAt = p.CreatedAt;
        _db.Projects.Add(p);
        await _db.SaveChangesAsync();
        return p;
    }

    private async Task AddWorkPackageAsync(Project p)
    {
        var wp = Construction.Core.Core.Domain.WorkPackages.WorkPackage.Create(
            Guid.NewGuid(), _tenantId, p.Id, p.Status, Guid.NewGuid(), $"{p.Code}-WP-001", "بند", "Item",
            Construction.Core.Core.Domain.WorkPackages.ProgressMethod.Quantity, isTimeRelated: false);
        wp.CreatedAt = wp.UpdatedAt = _clock.Object.UtcNow.UtcDateTime;
        _db.WorkPackages.Add(wp);
        await _db.SaveChangesAsync();
    }

    // ---------- readiness and override (COR-109) ----------

    [Fact]
    public async Task Activate_WithOpenBlocker_IsRefused_AndPublishesNothing()
    {
        var p = await SeedAsync("PRJ-R1");

        var result = await _service.ActivateAsync(p.Id, _actor, new ActivateProjectRequest(new DateOnly(2027, 1, 10)));

        Assert.Equal(CoreErrorCodes.ReadinessBlockersOpen, result.Error.Code);
        Assert.Contains("core.work_packages_exist", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_published);
    }

    [Fact]
    public async Task Activate_OverrideWithoutPermissionOrReason_IsRefused()
    {
        var p = await SeedAsync("PRJ-R2");
        var date = new DateOnly(2027, 1, 10);

        var noPermission = await _service.ActivateAsync(
            p.Id, _actor, new ActivateProjectRequest(date, "owner asked", Override: true));
        Assert.Equal(CoreErrorCodes.ProjectOverrideNotAllowed, noPermission.Error.Code);

        _db.ChangeTracker.Clear();
        var noReason = await _service.ActivateAsync(
            p.Id, _actor, new ActivateProjectRequest(date, "too short", Override: true), mayOverrideBlockers: true);
        Assert.Equal(CoreErrorCodes.ActivationOverrideReasonRequired, noReason.Error.Code);
    }

    [Fact]
    public async Task Activate_AllowedOverride_RecordsWhoAndWhy_AndTheEventSaysSo()
    {
        var p = await SeedAsync("PRJ-R3");
        await AddClientAsync(p);

        var result = await _service.ActivateAsync(
            p.Id, _actor, new ActivateProjectRequest(new DateOnly(2027, 1, 10), "owner asked", Override: true),
            mayOverrideBlockers: true);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var evt = Assert.Single(_published.OfType<ProjectActivatedV1>());
        Assert.True(evt.GoLiveOverridden);
        Assert.Equal(["core.work_packages_exist"], evt.OverriddenCheckKeys);
        var stored = _db.Projects.Single(x => x.Id == p.Id);
        Assert.Equal("owner asked", stored.GoLiveOverrideReason);
        Assert.Equal(_actor, stored.GoLiveOverrideBy);
    }

    // ---------- events ----------

    [Fact]
    public async Task Activate_PublishesProjectActivatedV1()
    {
        var p = await SeedAsync("PRJ-A");
        await AddClientAsync(p);
        await AddWorkPackageAsync(p);

        var result = await _service.ActivateAsync(p.Id, _actor, new ActivateProjectRequest(new DateOnly(2027, 1, 10)));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var evt = Assert.Single(_published.OfType<ProjectActivatedV1>());
        Assert.Equal(p.Id, evt.ProjectId);
        Assert.Equal(new DateOnly(2027, 1, 10), evt.ActualStartDate);
        Assert.False(evt.GoLiveOverridden);
        Assert.Empty(evt.OverriddenCheckKeys);
    }

    [Fact]
    public async Task Hold_Resume_BeginClosing_PublishStatusChangedWithFromAndTo()
    {
        var p = await SeedAsync("PRJ-B", ProjectStatus.Active);

        Assert.True((await _service.HoldAsync(p.Id, _actor, "heavy rain")).IsSuccess);
        Assert.True((await _service.ResumeAsync(p.Id)).IsSuccess);
        Assert.True((await _service.BeginClosingAsync(p.Id)).IsSuccess);

        var events = _published.OfType<ProjectStatusChangedV1>().ToList();
        Assert.Equal(3, events.Count);
        Assert.Equal(("active", "on_hold", "heavy rain"), (events[0].From, events[0].To, events[0].Reason));
        Assert.Equal(("on_hold", "active", null), (events[1].From, events[1].To, events[1].Reason));
        Assert.Equal(("active", "closing", null), (events[2].From, events[2].To, events[2].Reason));
        Assert.All(events, e => Assert.Equal(p.Id, e.ProjectId));
    }

    [Fact]
    public async Task Close_PublishesProjectClosedV1_AndReopenPublishesStatusChangedWithReason()
    {
        var p = await SeedAsync("PRJ-C", ProjectStatus.Closing);

        Assert.True((await _service.CloseAsync(p.Id, _actor, new DateOnly(2027, 11, 30), null)).IsSuccess);
        var closed = Assert.Single(_published.OfType<ProjectClosedV1>());
        Assert.Equal(new DateOnly(2027, 11, 30), closed.ActualEndDate);
        Assert.Equal(_clock.Object.UtcNow, closed.ClosedAt);

        Assert.True((await _service.ReopenAsync(p.Id, _actor, " final account dispute ")).IsSuccess);
        var reopened = Assert.Single(_published.OfType<ProjectStatusChangedV1>());
        Assert.Equal(("closed", "closing", "final account dispute"), (reopened.From, reopened.To, reopened.Reason));
    }

    [Fact]
    public async Task FailedTransition_PublishesNothing()
    {
        var p = await SeedAsync("PRJ-D", ProjectStatus.Setup);

        var result = await _service.ResumeAsync(p.Id);

        Assert.True(result.IsFailure);
        Assert.Equal("core.project_invalid_transition", result.Error.Code);
        Assert.Empty(_published);
    }

    [Fact]
    public async Task StartSetup_OnProjectThatIsAlreadyInSetup_IsAnInvalidTransition()
    {
        var p = await SeedAsync("PRJ-E");

        var result = await _service.StartSetupAsync(p.Id, _actor);

        Assert.Equal("core.project_invalid_transition", result.Error.Code);
    }

    [Fact]
    public async Task StartSetup_FromDraft_MovesToSetupAndPublishesStatusChanged()
    {
        var draft = Project.CreateDraft(
            Guid.NewGuid(), _tenantId, "PRJ-F", "من مناقصة", ProjectType.Commercial, "EGP", Guid.NewGuid(),
            clientPartyId: Guid.NewGuid(),
            plannedStartDate: new DateOnly(2027, 1, 1), plannedEndDate: new DateOnly(2027, 6, 1));
        draft.CreatedAt = draft.UpdatedAt = _clock.Object.UtcNow.UtcDateTime;
        _db.Projects.Add(draft);
        await _db.SaveChangesAsync();

        var result = await _service.StartSetupAsync(draft.Id, _actor);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal("setup", result.Value.Status);
        var evt = Assert.Single(_published.OfType<ProjectStatusChangedV1>());
        Assert.Equal(("draft", "setup"), (evt.From, evt.To));
    }

    // ---------- edit ----------

    [Fact]
    public async Task Update_ChangesOnlySentFields_AndReturnsDetail()
    {
        var p = await SeedAsync("PRJ-G");

        var result = await _service.UpdateAsync(p.Id, _actor, new UpdateProjectRequest(
            City: "Alexandria", ContractType: "lump_sum", ContractValueAmount: 5_000_000m,
            GrossFloorAreaM2: 8_000m));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal("Alexandria", result.Value.City);
        Assert.Equal("lump_sum", result.Value.ContractType);
        Assert.Equal(5_000_000m, result.Value.ContractValueAmount);
        Assert.Equal("مشروع", result.Value.NameAr);
        Assert.Equal("EG", result.Value.CountryCode);
        Assert.Equal("Africa/Cairo", result.Value.SiteTimezone);
        Assert.Equal("details", result.Value.CurrentSetupStep);
    }

    [Fact]
    public async Task GetDetail_HidesTheContractValueFromCallersWhoMustNotSeeIt()
    {
        var p = await SeedAsync("PRJ-H");
        await _service.UpdateAsync(p.Id, _actor, new UpdateProjectRequest(ContractValueAmount: 123m));

        var hidden = await _service.GetDetailAsync(p.Id, includeContractValue: false);
        var shown = await _service.GetDetailAsync(p.Id, includeContractValue: true);

        Assert.Null(hidden.Value.ContractValueAmount);
        Assert.Equal(123m, shown.Value.ContractValueAmount);
    }

    [Fact]
    public async Task Update_UnknownContractType_IsRejected()
    {
        var p = await SeedAsync("PRJ-I");

        var result = await _service.UpdateAsync(p.Id, _actor, new UpdateProjectRequest(ContractType: "barter"));

        Assert.Equal(CoreErrorCodes.ProjectContractTypeInvalid, result.Error.Code);
    }

    [Fact]
    public async Task Update_ClientThatIsNotAnActiveParty_IsRejected_AndNothingChanges()
    {
        var p = await SeedAsync("PRJ-J");
        _parties.Setup(x => x.ValidateActiveAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<PartyInfo>(Error.Validation("core.party_blocked", "Party is blocked.")));

        var result = await _service.UpdateAsync(p.Id, _actor, new UpdateProjectRequest(
            ClientPartyId: Guid.NewGuid(), City: "Giza"));

        Assert.Equal("core.party_blocked", result.Error.Code);
        Assert.Null((await _service.GetDetailAsync(p.Id, true)).Value.City);
    }

    [Fact]
    public async Task Create_WithClientThatDoesNotExist_ReturnsPartyNotFound()
    {
        _parties.Setup(x => x.ValidateActiveAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<PartyInfo>(Error.NotFound("core.party_not_found", "Party not found.")));

        var result = await _service.CreateAsync(_actor, new CreateProjectRequest(
            "مشروع", "residential", "EGP", ClientPartyId: Guid.NewGuid()));

        Assert.Equal("core.party_not_found", result.Error.Code);
        Assert.Empty(_published);
    }

    [Fact]
    public async Task Create_WithUnknownProjectType_ReturnsAValidationError()
    {
        var result = await _service.CreateAsync(_actor, new CreateProjectRequest("مشروع", "castle", "EGP"));

        Assert.Equal(CoreErrorCodes.ProjectTypeInvalid, result.Error.Code);
    }

    [Fact]
    public async Task Update_WithStaleVersion_IsPreconditionFailed()
    {
        var p = await SeedAsync("PRJ-K");

        var result = await _service.UpdateAsync(
            p.Id, _actor, new UpdateProjectRequest(City: "Giza"), expectedRowVersion: p.RowVersion + 1);

        Assert.Equal("concurrency.precondition_failed", result.Error.Code);
    }

    [Fact]
    public async Task Update_OfClosedProject_IsRejectedWithProjectClosed()
    {
        var p = await SeedAsync("PRJ-L", ProjectStatus.Closed);

        var result = await _service.UpdateAsync(p.Id, _actor, new UpdateProjectRequest(City: "Giza"));

        Assert.Equal("core.project_closed", result.Error.Code);
    }

    // ---------- list ----------

    [Fact]
    public async Task List_PagesNewestFirst_WithoutRepeatsOrGaps()
    {
        for (var i = 1; i <= 5; i++)
        {
            await SeedAsync($"PRJ-{i}", createdAt: new DateTime(2027, 1, i, 0, 0, 0, DateTimeKind.Utc));
        }

        var first = (await _service.ListAsync(new ProjectListQuery(Limit: 2))).Value;
        var second = (await _service.ListAsync(new ProjectListQuery(Limit: 2, Cursor: first.NextCursor))).Value;
        var third = (await _service.ListAsync(new ProjectListQuery(Limit: 2, Cursor: second.NextCursor))).Value;

        Assert.Equal(["PRJ-5", "PRJ-4"], first.Items.Select(i => i.Code));
        Assert.Equal(["PRJ-3", "PRJ-2"], second.Items.Select(i => i.Code));
        Assert.Equal(["PRJ-1"], third.Items.Select(i => i.Code));
        Assert.NotNull(first.NextCursor);
        Assert.NotNull(second.NextCursor);
        Assert.Null(third.NextCursor);
    }

    [Fact]
    public async Task List_SameCreatedAt_BreaksTiesById_SoNothingIsSkipped()
    {
        var at = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 5; i++)
        {
            await SeedAsync($"TIE-{i}", createdAt: at);
        }

        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var page = (await _service.ListAsync(new ProjectListQuery(Limit: 2, Cursor: cursor))).Value;
            seen.AddRange(page.Items.Select(i => i.Code));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal(5, seen.Count);
        Assert.Equal(5, seen.Distinct().Count());
    }

    [Fact]
    public async Task List_FiltersByStatusTypeAndVisibleProjects()
    {
        var a = await SeedAsync("PRJ-V1", ProjectStatus.Active, type: ProjectType.Commercial);
        await SeedAsync("PRJ-V2", ProjectStatus.Setup, type: ProjectType.Commercial);
        var c = await SeedAsync("PRJ-V3", ProjectStatus.Active, type: ProjectType.Industrial);

        var active = (await _service.ListAsync(new ProjectListQuery(Status: "active"))).Value;
        var commercial = (await _service.ListAsync(new ProjectListQuery(ProjectType: "commercial"))).Value;
        var visible = (await _service.ListAsync(new ProjectListQuery(
            VisibleProjectIds: new HashSet<Guid> { a.Id, c.Id }))).Value;

        Assert.Equal(2, active.Items.Count);
        Assert.Equal(2, commercial.Items.Count);
        Assert.Equal(["PRJ-V1", "PRJ-V3"], visible.Items.Select(i => i.Code).Order());
    }

    [Fact]
    public async Task List_FiltersByClientParty()
    {
        var p = await SeedAsync("PRJ-W1");
        await SeedAsync("PRJ-W2");

        var result = (await _service.ListAsync(new ProjectListQuery(ClientPartyId: p.ClientPartyId))).Value;

        Assert.Equal("PRJ-W1", Assert.Single(result.Items).Code);
    }

    [Fact]
    public async Task List_RejectsUnknownFilterValuesAndBadCursor()
    {
        Assert.Equal("core.project_status_invalid",
            (await _service.ListAsync(new ProjectListQuery(Status: "zombie"))).Error.Code);
        Assert.Equal(CoreErrorCodes.ProjectTypeInvalid,
            (await _service.ListAsync(new ProjectListQuery(ProjectType: "castle"))).Error.Code);
        Assert.Equal("core.cursor_invalid",
            (await _service.ListAsync(new ProjectListQuery(Cursor: "not-a-cursor"))).Error.Code);
    }

    [Fact]
    public async Task List_ClampsTheLimit()
    {
        await SeedAsync("PRJ-X1");
        await SeedAsync("PRJ-X2");

        var zero = (await _service.ListAsync(new ProjectListQuery(Limit: 0))).Value;
        var huge = (await _service.ListAsync(new ProjectListQuery(Limit: 100_000))).Value;

        Assert.Single(zero.Items);
        Assert.Equal(2, huge.Items.Count);
    }
}
