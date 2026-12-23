using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Core.Contracts.Queries;
using Construction.Planning.Core.Domain.DailyReports;
using Construction.Planning.Core.Domain.Progress;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Core.Domain.SiteRequests;
using Construction.Planning.Core.Application.SiteRequests;
using Xunit;

namespace Construction.Planning.Domain.Tests;

public sealed class PlanningLifecycleTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly DateOnly Today = new(2026, 12, 5);

    [Fact]
    public void Quantity_progress_requires_separate_verifier_and_keeps_reported_value()
    {
        var author = Guid.NewGuid();
        var entry = ProgressEntry.CreateQuantity(Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), null, Today, Today, author, 15m, "m2", "m2", 100m, 25m, entryNo: "PE-00001");

        Assert.Equal(40m, entry.ReportedPct);
        Assert.Throws<DomainRuleViolation>(() => entry.Verify(author, 15m, 40m));
        Assert.Null(entry.VerifiedPct);
        entry.Verify(Guid.NewGuid(), 10m, 35m);
        Assert.Equal(40m, entry.ReportedPct);
        Assert.Equal(35m, entry.VerifiedPct);
        Assert.Equal("verified", entry.Status);
        Assert.Throws<DomainRuleViolation>(() => entry.Verify(Guid.NewGuid(), 10m, 35m));
    }

    [Fact]
    public void Quantity_progress_rejects_wrong_unit_and_excess()
    {
        ProgressEntry Create(decimal quantity, string unit) => ProgressEntry.CreateQuantity(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, Today, Today,
            Guid.NewGuid(), quantity, unit, "m2", 100m, 90m, entryNo: "PE-00001");
        Assert.Throws<DomainRuleViolation>(() => Create(1m, "m"));
        Assert.Throws<DomainRuleViolation>(() => Create(11m, "m2"));
    }

    [Fact]
    public void Stage_progress_uses_weights_and_rejects_invalid_total()
    {
        ProgressEntry Create(StageProgress[] stages) => ProgressEntry.CreateStage(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
            Today, Today, Guid.NewGuid(), stages, "PE-00001");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var entry = Create([new(first, 40m, 100m), new(second, 60m, 50m)]);
        Assert.Equal(70m, entry.ReportedPct);
        Assert.Throws<DomainRuleViolation>(() => Create([new(first, 40m, 100m)]));
    }

    [Fact]
    public void Site_request_requires_valid_line_and_another_confirmer()
    {
        var author = Guid.NewGuid();
        var line = SiteRequestLine.Create(Guid.NewGuid(), Guid.NewGuid(), null, "cement", 2m, "bag", Today, 10m);
        var request = SiteRequest.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(), null,
            null, Guid.NewGuid(), author, Today, Today, "material", "normal", "EGP", "SR-0001", [line]);
        request.Submit(author);
        Assert.Throws<DomainRuleViolation>(() => request.Confirm(author));
        request.Confirm(Guid.NewGuid());
        Assert.Equal("confirmed", request.Status);
        Assert.Throws<DomainRuleViolation>(() => request.Submit(author));
    }

    [Fact]
    public void Site_request_records_confirmed_changes_and_rejects_all_zero_atomically()
    {
        var author = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        var line = SiteRequestLine.Create(Guid.NewGuid(), Guid.NewGuid(), null, "cement", 2m, "bag", Today, 10m);
        var request = SiteRequest.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(), null,
            null, Guid.NewGuid(), author, Today, Today, "material", "normal", "EGP", "SR-0001", [line]);
        request.Submit(author);
        Assert.Throws<DomainRuleViolation>(() => request.Confirm(reviewer, [new(line.Id, 0m, Today)]));
        Assert.Equal(2m, line.Quantity);
        request.Confirm(reviewer, [new(line.Id, 1m, Today)]);
        Assert.Equal(1m, line.Quantity);
        Assert.Single(request.Changes);
        Assert.Equal(2m, request.Changes.Single().OldQuantity);
        var evt = SiteRequestEventMapper.ToConfirmedEvent(request, "unknown", false);
        Assert.Equal("EGP", evt.Currency);
        Assert.Equal(line.CostCodeId, Assert.Single(evt.Lines).CostCodeId);
        Assert.Equal(10m, evt.Lines[0].EstimatedUnitPrice);
        Assert.Throws<InvalidOperationException>(() => SiteRequestEventMapper.ToConfirmedEvent(request, "over", false));
    }

    [Fact]
    public void Daily_report_requires_weather_and_manpower_or_stop_reason()
    {
        var author = Guid.NewGuid();
        var report = DailyReport.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), Today, author, "DR-0001");
        report.Edit(author, "clear", 0, false, null);
        var now = new DateTimeOffset(2026, 12, 5, 17, 0, 0, TimeSpan.Zero);
        Assert.Throws<DomainRuleViolation>(() => report.Submit(author, now, TimeZoneInfo.Utc, new TimeOnly(18, 0)));
        report.Edit(author, "rain", 0, true, "Rain stopped the work");
        report.Submit(author, now, TimeZoneInfo.Utc, new TimeOnly(18, 0));
        Assert.False(report.IsLate);
        report.Review(Guid.NewGuid(), returned: true, "Please add detail");
        Assert.Equal("returned", report.Status);
        report.Edit(author, "rain", 0, true, "Site was flooded");
    }

    [Fact]
    public void Progress_correction_supersedes_old_entry_and_requires_reason()
    {
        var author = Guid.NewGuid();
        var old = ProgressEntry.CreateQuantity(Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), null, Today, Today, author, 20m, "m2", "m2", 100m, 0m, "PE-0001");
        old.Verify(Guid.NewGuid(), 20m, 20m);
        var replacement = ProgressEntry.CreateQuantity(Guid.NewGuid(), Tenant, old.ProjectId,
            old.WorkPackageId, old.ActivityId, null, Today, Today, author, 18m, "m2", "m2", 100m, 0m,
            "PE-0002", false, old.Id, "Wrong quantity");
        old.Supersede(replacement.Id);
        Assert.Equal("superseded", old.Status);
        Assert.Equal(old.Id, replacement.SupersedesProgressRecordId);
        Assert.Equal("Wrong quantity", replacement.Reason);
        Assert.Throws<DomainRuleViolation>(() => old.Supersede(Guid.NewGuid()));
        Assert.Throws<DomainRuleViolation>(() => ProgressEntry.CreateQuantity(Guid.NewGuid(), Tenant,
            old.ProjectId, old.WorkPackageId, old.ActivityId, null, Today, Today, author, 18m, "m2", "m2",
            100m, 0m, "PE-0003", false, old.Id, " "));
    }

    [Fact]
    public void Daily_report_stores_structured_details_and_reopens_from_locked()
    {
        var author = Guid.NewGuid();
        var report = DailyReport.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), Today, author, "DR-0002");
        var activity = Guid.NewGuid();
        report.Edit(author, "clear", 5, false, "Poured slab",
            [new DailyReportEquipment("Concrete pump", 1, 6)],
            [new DailyReportDelivery(null, "Ready-mix concrete", 30, "m3")],
            [new DailyReportVisitor("Inspector", "Consultant", "Slab inspection", 1)],
            [new DailyReportBlocker("Crane delayed", "medium")],
            [new DailyReportQuantityLine(activity, 25, "m3")]);
        Assert.Single(report.Equipment);
        Assert.Equal(30m, Assert.Single(report.Deliveries).Quantity);
        Assert.Single(report.Visitors);
        Assert.Equal("medium", Assert.Single(report.Blockers).Severity);
        Assert.Equal(25m, Assert.Single(report.QuantityLines).QuantityDone);
        report.Submit(author, new DateTimeOffset(2026, 12, 5, 17, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc,
            new TimeOnly(18, 0));
        report.Review(Guid.NewGuid(), false, "Looks good");
        report.Lock(new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero));
        Assert.Equal("locked", report.Status);
        report.Reopen(Guid.NewGuid(), "Correct the delivery quantity");
        Assert.Equal("returned", report.Status);
        Assert.Null(report.LockedAt);
        Assert.Throws<DomainRuleViolation>(() => report.Edit(Guid.NewGuid(), "clear", 1, false, null));
    }

    [Fact]
    public void Daily_report_rejects_invalid_structured_details()
    {
        var author = Guid.NewGuid();
        var report = DailyReport.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), Today, author, "DR-0003");
        Assert.Throws<DomainRuleViolation>(() => report.Edit(author, "clear", 1, false, null,
            deliveries: [new DailyReportDelivery(null, "Cement", 0, "bag")]));
        Assert.Throws<DomainRuleViolation>(() => report.Edit(author, "clear", 1, false, null,
            quantityLines: [new DailyReportQuantityLine(Guid.Empty, 5, "m3")]));
        Assert.Throws<DomainRuleViolation>(() => report.Edit(author, "clear", 1, false, null,
            blockers: [new DailyReportBlocker("Blocked", "critical")]));
    }

    [Fact]
    public void Schedule_csv_parser_reads_quoted_fields_and_rejects_bad_rows()
    {
        var csv = "wbsCode,activityCode,name,type,durationDays,parentWbs,plannedQuantity,unitCode,plannedStart,plannedFinish\n" +
                  "1,A1,General works,summary,0,,,,\n" +
                  "1.1,A1.1,\"Excavation, phase 1\",task,5,1,100,m3,2026-12-05,2026-12-10\n";
        var rows = Construction.Planning.Core.Application.Schedules.ScheduleCsvParser.Parse(csv);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Excavation, phase 1", rows[1].Name);
        Assert.Equal(100m, rows[1].PlannedQuantity);
        Assert.Equal(new DateOnly(2026, 12, 5), rows[1].PlannedStart);
        var bad = "wbsCode,activityCode,name,type,durationDays\n1,A1,Task,unknown,1\n";
        Assert.Throws<DomainRuleViolation>(() =>
            Construction.Planning.Core.Application.Schedules.ScheduleCsvParser.Parse(bad));
    }

    [Fact]
    public void Schedule_freeze_and_unfreeze_gate_edits()
    {
        var schedule = Schedule.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), "Main schedule", Today, Today);
        schedule.Freeze();
        Assert.Throws<DomainRuleViolation>(() => schedule.Rename("Renamed"));
        schedule.Unfreeze();
        schedule.Rename("Renamed");
        Assert.Equal("Renamed", schedule.Name);
    }

    [Fact]
    public async Task Work_package_directory_rejects_another_project_and_excludes_archived_from_existence()
    {
        var directory = new InMemoryWorkPackageDirectory();
        var projectId = Guid.NewGuid();
        var id = Guid.NewGuid();
        directory.Add(new WorkPackageReference(id, projectId, "archived", "stage"));
        Assert.False(await directory.ExistsInProjectAsync(projectId, id));
        Assert.Null(await directory.FindAsync(Guid.NewGuid(), id));
        Assert.Equal("stage", (await directory.FindAsync(projectId, id))?.ProgressMethod);
    }

    [Fact]
    public void Rollup_weights_activities_by_quantity_and_project_by_approved_budget()
    {
        var wp1 = Guid.NewGuid();
        var wp2 = Guid.NewGuid();
        ProgressRollupActivity[] activities =
        [
            new(Guid.NewGuid(), wp1, "quantity", "m2", 100m, 5, 50m),
            new(Guid.NewGuid(), wp1, "quantity", "m2", 300m, 5, 100m),
            new(Guid.NewGuid(), wp2, "quantity", "m2", 100m, 5, 20m)
        ];
        var result = ProgressRollupCalculator.Calculate(activities, new Dictionary<Guid, decimal> { [wp1] = 3m, [wp2] = 1m });
        Assert.Equal(87.5m, result.WorkPackagePercentages[wp1]);
        Assert.Equal(70.625m, result.ProjectPercentage);
        Assert.Equal("budget", result.WeightBasis);
        var incomplete = ProgressRollupCalculator.Calculate(activities,
            new Dictionary<Guid, decimal> { [wp1] = 3m });
        Assert.Equal("equal", incomplete.WeightBasis);
        Assert.Equal(53.75m, incomplete.ProjectPercentage);
        Assert.Throws<DomainRuleViolation>(() => ProgressRollupCalculator.Calculate(
            [activities[0], activities[1] with { UnitCode = "m3" }], null));
    }
}
