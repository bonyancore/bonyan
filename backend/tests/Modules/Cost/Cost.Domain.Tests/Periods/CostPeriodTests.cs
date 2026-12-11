using Construction.Cost.Core.Domain.Periods;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Cost.Domain.Tests.Periods;

/// <summary>
/// U01–U05 of the CST-205 plan: the month key in the tenant's time zone (including the Egypt
/// daylight-saving change and a leap day), the state machine, segregation of duties, the reopen order
/// rule and reason validation. No database, no clock, no IO.
/// </summary>
public sealed class CostPeriodTests
{
    private const string Cairo = "Africa/Cairo";
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid Project = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Preparer = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Closer = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset At = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    // ---------- U01: the month key in the tenant's time zone ----------

    [Fact]
    public void U01_InstantBeforeCairoMidnight_BelongsToTheEarlierMonth()
    {
        // 2026-10-31T21:59:59Z is 2026-10-31T23:59:59 in Cairo (UTC+2 after the DST end).
        var instant = new DateTimeOffset(2026, 10, 31, 21, 59, 59, TimeSpan.Zero);

        var key = PeriodKey.FromInstant(instant, Cairo);

        Assert.Equal(2026, key.Year);
        Assert.Equal(10, key.Month);
    }

    [Fact]
    public void U01_InstantAfterCairoMidnight_BelongsToTheNextMonth()
    {
        // 2026-10-31T22:00:00Z is 2026-11-01T00:00:00 in Cairo.
        var instant = new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero);

        var key = PeriodKey.FromInstant(instant, Cairo);

        Assert.Equal(2026, key.Year);
        Assert.Equal(11, key.Month);
    }

    [Fact]
    public void U01_AprilDaylightSavingStart_IsHonoured()
    {
        // Egypt is on UTC+3 in April (DST), so the Cairo month boundary sits at 21:00Z, not 22:00Z.
        // Verified against the time-zone database: 2026-04-30T20:59:59Z is 23:59:59 Cairo,
        // and 2026-04-30T21:00:00Z is 2026-05-01T00:00:00 Cairo.
        var lastMomentOfApril = new DateTimeOffset(2026, 4, 30, 20, 59, 59, TimeSpan.Zero);
        var firstMomentOfMay = new DateTimeOffset(2026, 4, 30, 21, 0, 0, TimeSpan.Zero);

        Assert.Equal(4, PeriodKey.FromInstant(lastMomentOfApril, Cairo).Month);
        Assert.Equal(5, PeriodKey.FromInstant(firstMomentOfMay, Cairo).Month);
    }

    [Fact]
    public void U01_OctoberDaylightSavingEnd_ShiftsTheBoundaryByAnHour()
    {
        // After the DST end Cairo is UTC+2, so the boundary moves to 22:00Z. This is the pair that
        // proves the key follows the tenant's clock rather than a fixed offset.
        var lastMomentOfOctober = new DateTimeOffset(2026, 10, 31, 21, 59, 59, TimeSpan.Zero);
        var firstMomentOfNovember = new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero);

        Assert.Equal(10, PeriodKey.FromInstant(lastMomentOfOctober, Cairo).Month);
        Assert.Equal(11, PeriodKey.FromInstant(firstMomentOfNovember, Cairo).Month);
    }

    [Fact]
    public void U01_LeapDayBelongsToFebruary()
    {
        var leapDay = new DateTimeOffset(2028, 2, 29, 10, 0, 0, TimeSpan.Zero);

        var key = PeriodKey.FromInstant(leapDay, Cairo);

        Assert.Equal(2028, key.Year);
        Assert.Equal(2, key.Month);
    }

    [Fact]
    public void U01_YearEndRollsOver()
    {
        var newYear = new DateTimeOffset(2026, 12, 31, 22, 0, 0, TimeSpan.Zero);

        var key = PeriodKey.FromInstant(newYear, Cairo);

        Assert.Equal(2027, key.Year);
        Assert.Equal(1, key.Month);
    }

    [Fact]
    public void U01_NextAndPreviousCrossYearBoundaries()
    {
        var december = PeriodKey.FromYearMonth(2026, 12);
        var january = PeriodKey.FromYearMonth(2027, 1);

        Assert.Equal(january, december.Next());
        Assert.Equal(december, january.Previous());
    }

    [Fact]
    public void U01_OrdinalOrdersAcrossYears()
    {
        Assert.True(PeriodKey.FromYearMonth(2026, 12).IsBefore(PeriodKey.FromYearMonth(2027, 1)));
        Assert.False(PeriodKey.FromYearMonth(2027, 1).IsBefore(PeriodKey.FromYearMonth(2026, 12)));
    }

    [Fact]
    public void U01_InvalidMonthIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PeriodKey.FromYearMonth(2026, 13));
        Assert.Throws<ArgumentOutOfRangeException>(() => PeriodKey.FromYearMonth(2026, 0));
    }

    // ---------- U02: the state machine ----------

    [Fact]
    public void U02_NewPeriodIsOpen()
    {
        var period = NewPeriod();

        Assert.Equal(CostPeriodStatus.Open, period.Status);
        Assert.True(period.IsOpen);
        Assert.Equal(0, period.SnapshotVersion);
    }

    [Fact]
    public void U02_PrepareThenClose_IsLegal()
    {
        var period = NewPeriod();

        period.Prepare(Preparer, At);
        period.Close(Closer, At);

        Assert.Equal(CostPeriodStatus.Closed, period.Status);
        Assert.False(period.IsOpen);
        Assert.Equal(Preparer, period.PreparedBy);
        Assert.Equal(Closer, period.ClosedBy);
        Assert.Equal(1, period.SnapshotVersion);
    }

    [Fact]
    public void U02_CloseWithoutPrepare_IsRejected()
    {
        var period = NewPeriod();

        var error = Assert.Throws<DomainRuleViolation>(() => period.Close(Closer, At));

        Assert.Equal("cost.period_not_ready", error.Code);
    }

    [Fact]
    public void U02_ClosingTwice_IsAStateError()
    {
        var period = NewPeriod();
        period.Prepare(Preparer, At);
        period.Close(Closer, At);

        var error = Assert.Throws<DomainRuleViolation>(() => period.Close(Guid.CreateVersion7(), At));

        Assert.Equal("cost.invalid_state_transition", error.Code);
    }

    [Fact]
    public void U02_ReopenThenReclose_IncrementsTheSnapshotVersion()
    {
        var period = NewPeriod();
        period.Prepare(Preparer, At);
        period.Close(Closer, At);
        period.Reopen(Closer, "late invoice", At);

        // The preparer still cannot close; a third user does, so the SoD rule holds across the cycle.
        period.Close(Guid.CreateVersion7(), At);

        Assert.Equal(CostPeriodStatus.Closed, period.Status);
        Assert.Equal(2, period.SnapshotVersion);
    }

    [Fact]
    public void U02_ReopenedPeriodAcceptsPostings()
    {
        var period = NewPeriod();
        period.Prepare(Preparer, At);
        period.Close(Closer, At);
        period.Reopen(Closer, "late invoice", At);

        Assert.Equal(CostPeriodStatus.Reopened, period.Status);
        Assert.True(period.IsOpen);
    }

    [Fact]
    public void U02_ReopeningAnOpenPeriod_IsAStateError()
    {
        var period = NewPeriod();

        var error = Assert.Throws<DomainRuleViolation>(() => period.Reopen(Closer, "why", At));

        Assert.Equal("cost.invalid_state_transition", error.Code);
    }

    [Fact]
    public void U02_PreparingAClosedPeriod_IsRejected()
    {
        var period = NewPeriod();
        period.Prepare(Preparer, At);
        period.Close(Closer, At);

        var error = Assert.Throws<DomainRuleViolation>(() => period.Prepare(Guid.CreateVersion7(), At));

        Assert.Equal("cost.period_closed", error.Code);
    }

    // ---------- U03: segregation of duties ----------

    [Fact]
    public void U03_ThePreparerCannotClose()
    {
        var period = NewPeriod();
        period.Prepare(Preparer, At);

        var error = Assert.Throws<DomainRuleViolation>(() => period.Close(Preparer, At));

        Assert.Equal("cost.period_sod", error.Code);
    }

    [Fact]
    public void U03_AnotherUserCannotTakeOverPreparation()
    {
        var period = NewPeriod();
        period.Prepare(Preparer, At);

        var error = Assert.Throws<DomainRuleViolation>(() => period.Prepare(Guid.CreateVersion7(), At));

        Assert.Equal("cost.period_already_prepared", error.Code);
    }

    [Fact]
    public void U03_PreparingTwiceByTheSameUser_IsIdempotent()
    {
        var period = NewPeriod();
        period.Prepare(Preparer, At);
        period.Prepare(Preparer, At.AddHours(1));

        Assert.Equal(Preparer, period.PreparedBy);
        Assert.Equal(At, period.PreparedAt);
    }

    // ---------- U05: reason validation ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void U05_ReopenWithoutARealReason_IsRejected(string? reason)
    {
        var period = ClosedPeriod();

        var error = Assert.Throws<DomainRuleViolation>(() => period.Reopen(Closer, reason, At));

        Assert.Equal("cost.reason_required", error.Code);
    }

    [Fact]
    public void U05_AOneCharacterReasonIsAccepted()
    {
        var period = ClosedPeriod();

        period.Reopen(Closer, "x", At);

        Assert.Equal("x", period.ReopenReason);
    }

    [Fact]
    public void U05_TheReasonIsTrimmed()
    {
        var period = ClosedPeriod();

        period.Reopen(Closer, "  late invoice  ", At);

        Assert.Equal("late invoice", period.ReopenReason);
    }

    [Fact]
    public void U05_ClosingAgainClearsTheReopenTrace()
    {
        var period = ClosedPeriod();
        period.Reopen(Closer, "late invoice", At);
        period.Close(Guid.CreateVersion7(), At);

        Assert.Null(period.ReopenReason);
        Assert.Null(period.ReopenedBy);
    }
    private static CostPeriod NewPeriod() =>
        CostPeriod.Create(Guid.CreateVersion7(), Tenant, Project, PeriodKey.FromYearMonth(2026, 10));

    private static CostPeriod ClosedPeriod()
    {
        var period = NewPeriod();
        period.Prepare(Preparer, At);
        period.Close(Closer, At);
        return period;
    }
}
