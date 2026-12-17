using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Projects;

public sealed class ProjectDetailsTests
{
    private readonly TenantId _tenantId = TenantId.From(Guid.NewGuid());

    private Project NewProject() =>
        Project.Create(Guid.NewGuid(), _tenantId, "PRJ-0001", "برج النخيل", ProjectType.Residential, "EGP",
            plannedStartDate: new DateOnly(2027, 1, 1), plannedEndDate: new DateOnly(2027, 12, 31));

    [Fact]
    public void Create_UsesSpecDefaultsForTheNewColumns()
    {
        var p = NewProject();

        Assert.Equal("EG", p.CountryCode);
        Assert.Equal("Africa/Cairo", p.SiteTimezone);
        Assert.Equal(SetupSteps.Details, p.CurrentSetupStep);
        Assert.False(p.ContractValueIncludesVat);
        Assert.False(p.SiteRolesSeeCosts);
        Assert.Null(p.ContractValueAmount);
        Assert.Null(p.TradeTemplateId);
    }

    [Fact]
    public void UpdateDetails_ChangesOnlyTheValuesThatArePassed()
    {
        var p = NewProject();
        var client = Guid.NewGuid();

        p.UpdateDetails(new ProjectDetailsUpdate
        {
            NameEn = " Palm Tower ",
            ClientPartyId = client,
            ContractType = ContractType.LumpSum,
            ContractValueAmount = 1_500_000.5m,
            ContractValueIncludesVat = true,
            City = "Cairo",
            GrossFloorAreaM2 = 12_000m,
            SiteTimezone = "Africa/Cairo",
        });

        Assert.Equal("برج النخيل", p.NameAr);
        Assert.Equal("Palm Tower", p.NameEn);
        Assert.Equal(client, p.ClientPartyId);
        Assert.Equal(ContractType.LumpSum, p.ContractType);
        Assert.Equal(1_500_000.5m, p.ContractValueAmount);
        Assert.True(p.ContractValueIncludesVat);
        Assert.Equal("Cairo", p.City);
        Assert.Equal(12_000m, p.GrossFloorAreaM2);
        Assert.Equal(new DateOnly(2027, 1, 1), p.PlannedStartDate);
    }

    [Fact]
    public void UpdateDetails_BlankNameAr_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            NewProject().UpdateDetails(new ProjectDetailsUpdate { NameAr = "  " }));

        Assert.Equal("core.project_name_required", ex.Code);
    }

    [Fact]
    public void UpdateDetails_EndBeforeExistingStart_Throws()
    {
        var p = NewProject();

        var ex = Assert.Throws<DomainRuleViolation>(() =>
            p.UpdateDetails(new ProjectDetailsUpdate { PlannedEndDate = new DateOnly(2026, 6, 1) }));

        Assert.Equal("core.project_dates_invalid", ex.Code);
        Assert.Equal(new DateOnly(2027, 12, 31), p.PlannedEndDate);
    }

    [Theory]
    [InlineData(-1, null, null, "core.project_contract_value_invalid")]
    [InlineData(null, -5, null, "core.project_area_invalid")]
    [InlineData(null, null, 91, "core.project_coordinates_invalid")]
    public void UpdateDetails_InvalidNumbers_Throw(
        int? contractValue, int? area, int? latitude, string code)
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            NewProject().UpdateDetails(new ProjectDetailsUpdate
            {
                ContractValueAmount = contractValue,
                GrossFloorAreaM2 = area,
                Latitude = latitude,
            }));

        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public void UpdateDetails_FailureLeavesProjectUnchanged()
    {
        var p = NewProject();

        Assert.Throws<DomainRuleViolation>(() =>
            p.UpdateDetails(new ProjectDetailsUpdate { City = "Giza", ContractValueAmount = -1 }));

        Assert.Null(p.City);
        Assert.Null(p.ContractValueAmount);
    }

    [Fact]
    public void UpdateDetails_OnCancelledProject_ThrowsProjectClosed()
    {
        var p = NewProject();
        p.Cancel();

        var ex = Assert.Throws<DomainRuleViolation>(() =>
            p.UpdateDetails(new ProjectDetailsUpdate { City = "Giza" }));

        Assert.Equal("core.project_closed", ex.Code);
    }

    [Fact]
    public void SetCurrentSetupStep_AcceptsOnlyTheSixWizardSteps()
    {
        var p = NewProject();

        p.SetCurrentSetupStep(SetupSteps.Schedule);
        Assert.Equal("schedule", p.CurrentSetupStep);

        var ex = Assert.Throws<DomainRuleViolation>(() => p.SetCurrentSetupStep("nope"));
        Assert.Equal("core.setup_step_invalid", ex.Code);
        Assert.Equal("schedule", p.CurrentSetupStep);
    }

    [Fact]
    public void RecordGoLiveOverride_RequiresReason()
    {
        var p = NewProject();
        var by = Guid.NewGuid();

        var blankEx = Assert.Throws<DomainRuleViolation>(() => p.RecordGoLiveOverride(" ", by));
        Assert.Equal("core.activation_override_reason_required", blankEx.Code);

        var shortEx = Assert.Throws<DomainRuleViolation>(() => p.RecordGoLiveOverride("too short", by));
        Assert.Equal("core.activation_override_reason_required", shortEx.Code);

        p.RecordGoLiveOverride(" client approved ", by);
        Assert.Equal("client approved", p.GoLiveOverrideReason);
        Assert.Equal(by, p.GoLiveOverrideBy);
    }

    [Fact]
    public void LockContractValueFromContract_PreventsSubsequentContractValueEdits()
    {
        var p = NewProject();
        p.UpdateDetails(new ProjectDetailsUpdate { ContractValueAmount = 1_000_000m });
        Assert.Equal("wizard", p.ContractValueSource);

        p.LockContractValueFromContract();
        Assert.Equal("contract", p.ContractValueSource);

        var ex = Assert.Throws<DomainRuleViolation>(() =>
            p.UpdateDetails(new ProjectDetailsUpdate { ContractValueAmount = 2_000_000m }));
        Assert.Equal("core.project_contract_value_locked", ex.Code);
        Assert.Equal(1_000_000m, p.ContractValueAmount);
    }

    [Fact]
    public void RecordAppliedTemplate_RejectsEmptyId_AndStoresTheLastOne()
    {
        var p = NewProject();
        Assert.Throws<ArgumentException>(() => p.RecordAppliedTemplate(Guid.Empty));

        var id = Guid.NewGuid();
        p.RecordAppliedTemplate(id);
        Assert.Equal(id, p.TradeTemplateId);
    }

    [Fact]
    public void SetupSteps_ListTheSixSpecSteps()
    {
        Assert.Equal(
            ["details", "template", "boq_budget", "schedule", "team", "review"],
            SetupSteps.All);
    }
}

public sealed class WorkPackageUpdateDetailsTests
{
    private static WorkPackage NewWorkPackage(ProjectStatus projectStatus = ProjectStatus.Active) =>
        WorkPackage.Create(
            Guid.NewGuid(), TenantId.From(Guid.NewGuid()), Guid.NewGuid(), projectStatus,
            Guid.NewGuid(), "PLB-001", "سباكة", "Plumbing", ProgressMethod.Quantity, false);

    [Fact]
    public void UpdateDetails_ChangesOnlyPassedValues()
    {
        var wp = NewWorkPackage();
        var user = Guid.NewGuid();

        wp.UpdateDetails(nameEn: " Plumbing works ", defaultUnitCode: " m ", responsibleUserId: user);

        Assert.Equal("سباكة", wp.NameAr);
        Assert.Equal("Plumbing works", wp.NameEn);
        Assert.Equal("m", wp.DefaultUnitCode);
        Assert.Equal(user, wp.ResponsibleUserId);
    }

    [Fact]
    public void UpdateDetails_BlankName_Throws_AndKeepsOldValue()
    {
        var wp = NewWorkPackage();

        var ex = Assert.Throws<DomainRuleViolation>(() => wp.UpdateDetails(nameAr: " "));

        Assert.Equal("core.work_package_name_required", ex.Code);
        Assert.Equal("سباكة", wp.NameAr);
    }

    [Fact]
    public void UpdateDetails_BlankUnit_ClearsTheUnit()
    {
        var wp = NewWorkPackage();
        wp.UpdateDetails(defaultUnitCode: "m");

        wp.UpdateDetails(defaultUnitCode: "");

        Assert.Null(wp.DefaultUnitCode);
    }

    [Fact]
    public void UpdateDetails_OnArchivedWorkPackage_Throws()
    {
        var wp = NewWorkPackage(ProjectStatus.Setup);
        wp.Archive();

        var ex = Assert.Throws<DomainRuleViolation>(() => wp.UpdateDetails(nameEn: "x"));

        Assert.Equal("core.work_package_invalid_transition", ex.Code);
    }
}
