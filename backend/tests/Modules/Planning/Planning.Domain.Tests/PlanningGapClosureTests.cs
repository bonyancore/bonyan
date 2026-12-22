using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Planning.Core.Domain.Progress;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Core.Domain.Settings;
using Xunit;

namespace Construction.Planning.Domain.Tests;

public sealed class PlanningGapClosureTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));
    private static readonly DateOnly Today = new(2026, 12, 5);
    private static readonly WorkingCalendar Calendar = new([DayOfWeek.Friday, DayOfWeek.Saturday], []);

    [Fact]
    public void Progress_entry_auto_verifies_and_stores_photos()
    {
        var photo = Guid.NewGuid();
        var entry = ProgressEntry.CreateQuantity(Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), null, Today, Today, Guid.NewGuid(), 50m, "m2", "m2", 100m, 0m, "PE-0010",
            photoFileIds: [photo]);
        entry.AutoVerify(50m, 50m);

        Assert.Equal("verified", entry.Status);
        Assert.True(entry.AutoVerified);
        Assert.Null(entry.VerifiedBy);
        Assert.Equal(50m, entry.VerifiedPct);
        Assert.Equal(50m, entry.ReportedPct);
        Assert.Equal([photo], entry.PhotoFileIds);
        Assert.Throws<DomainRuleViolation>(() => entry.AutoVerify(50m, 50m));
        Assert.Equal("planning.progress_photo_invalid", Assert.Throws<DomainRuleViolation>(() =>
            ProgressEntry.CreateMilestone(Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                null, Today, Today, Guid.NewGuid(), true, "PE-0011", photoFileIds: [Guid.Empty])).Code);
    }

    [Fact]
    public void Progress_entry_verifies_with_auto_flag_and_requires_backward_reason()
    {
        var malformed = Guid.NewGuid();
        Assert.Throws<DomainRuleViolation>(() => ProgressEntry.CreateStage(Guid.NewGuid(), Tenant, Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), null, Today, Today, Guid.NewGuid(),
            [new StageProgress(malformed, 100m, 10m), new StageProgress(Guid.NewGuid(), 0m, 10m)], "PE-0020"));
        var entry = ProgressEntry.CreateStage(Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            null, Today, Today, Guid.NewGuid(), [new StageProgress(malformed, 100m, 30m)], "PE-0021");
        Assert.Equal("planning.backward_reason_required", Assert.Throws<DomainRuleViolation>(() =>
            entry.AnnotateBackwardReason(" ")).Code);
        entry.AnnotateBackwardReason("Rework after inspection");
        Assert.Equal("Rework after inspection", entry.Reason);
        entry.Verify(Guid.NewGuid(), null, 30m);
        Assert.False(entry.AutoVerified);
    }

    [Fact]
    public void Progress_snapshot_validates_percentages_and_updates()
    {
        var snapshot = ProgressSnapshot.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), Today, 25m, 20m, 15m);
        snapshot.Update(30m, 22.5m, 18.25m);
        Assert.Equal(30m, snapshot.PlannedPct);
        Assert.Equal(22.5m, snapshot.ReportedPct);
        Assert.Equal(18.25m, snapshot.VerifiedPct);
        Assert.Throws<DomainRuleViolation>(() => ProgressSnapshot.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(),
            Today, null, 101m, 0m));
        Assert.Throws<DomainRuleViolation>(() => snapshot.Update(-1m, 0m, 0m));
    }

    [Fact]
    public void Planning_settings_default_verification_and_photo_policy_and_validate_threshold()
    {
        var settings = PlanningSettings.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), "Africa/Cairo", 10);
        Assert.True(settings.VerificationRequired);
        Assert.True(settings.PhotoRequiredForProgress);
        Assert.Equal(5m, settings.PhotoRequiredMinDeltaPct);
        settings.Update("Africa/Cairo", 11, progressAllowOver100: true, verificationRequired: false,
            photoRequiredForProgress: false, photoRequiredMinDeltaPct: 2.5m);
        Assert.False(settings.VerificationRequired);
        Assert.False(settings.PhotoRequiredForProgress);
        Assert.Equal(2.5m, settings.PhotoRequiredMinDeltaPct);
        Assert.Equal("planning.settings_photo_threshold_invalid", Assert.Throws<DomainRuleViolation>(() =>
            settings.Update("Africa/Cairo", 11, photoRequiredMinDeltaPct: 120m)).Code);
    }

    [Fact]
    public void Cpm_calculation_marks_critical_path_and_float()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        var result = ScheduleCalculator.Calculate(Guid.NewGuid(), new DateOnly(2026, 12, 6),
            [
                new ScheduleActivityInput(first, ActivityType.Task, 2),
                new ScheduleActivityInput(second, ActivityType.Task, 3),
                new ScheduleActivityInput(third, ActivityType.Task, 1)
            ],
            [
                new ScheduleDependencyInput(first, second, DependencyType.FinishToStart),
                new ScheduleDependencyInput(first, third, DependencyType.FinishToStart)
            ], Calendar);

        var secondDates = result.Activities.Single(x => x.ActivityId == second);
        var thirdDates = result.Activities.Single(x => x.ActivityId == third);
        Assert.True(secondDates.IsCritical);
        Assert.Equal(0, secondDates.TotalFloatDays);
        Assert.False(thirdDates.IsCritical);
        Assert.Equal(2, thirdDates.TotalFloatDays);
        Assert.Equal(2, result.CriticalActivityCount);
        Assert.Equal(secondDates.EarlyFinish, result.ProjectFinish);
    }

    [Fact]
    public void Schedule_rejects_duplicate_codes_and_cycles()
    {
        var schedule = Schedule.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), "Main", Today, Today);
        var wp = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var tenantId = Tenant;
        schedule.AddActivity(Activity.Create(a, tenantId, schedule.Id, schedule.ProjectId, "1", "A1", null, "A",
            ActivityType.Task, 2, wp));
        schedule.AddActivity(Activity.Create(b, tenantId, schedule.Id, schedule.ProjectId, "2", "A2", null, "B",
            ActivityType.Task, 2, wp));
        Assert.Throws<DomainRuleViolation>(() => schedule.AddActivity(Activity.Create(Guid.NewGuid(), tenantId,
            schedule.Id, schedule.ProjectId, "1", "A3", null, "C", ActivityType.Task, 1, wp)));
        schedule.AddDependency(ActivityDependency.Create(Guid.NewGuid(), tenantId, schedule.Id, schedule.ProjectId,
            a, b, DependencyType.FinishToStart, 0));
        Assert.Throws<DomainRuleViolation>(() => schedule.AddDependency(ActivityDependency.Create(Guid.NewGuid(),
            tenantId, schedule.Id, schedule.ProjectId, b, a, DependencyType.FinishToStart, 0)));
    }
}
