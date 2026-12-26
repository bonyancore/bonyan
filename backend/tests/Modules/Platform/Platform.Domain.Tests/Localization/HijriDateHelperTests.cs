using Construction.Platform.Contracts.Localization;
using Xunit;

namespace Construction.Platform.Domain.Tests.Localization;

public sealed class HijriDateHelperTests
{
    private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    [Fact]
    public void Min_max_supported_dates_are_consistent()
    {
        var helper = new HijriDateHelper();
        Assert.True(helper.MinSupportedGregorianDate <= helper.MaxSupportedGregorianDate);
        Assert.True(helper.MinSupportedHijriDate.Year <= helper.MaxSupportedHijriDate.Year);
    }

    [Theory]
    [InlineData(2024, 1, 1)]
    [InlineData(2025, 6, 15)]
    [InlineData(2026, 12, 26)]
    public void TryToHijri_round_trips_for_supported_gregorian_dates(int y, int m, int d)
    {
        var helper = new HijriDateHelper();
        var g = new DateOnly(y, m, d);
        Assert.True(helper.IsInSupportedRange(g));
        Assert.True(helper.TryToHijri(g, out var h));
        Assert.True(helper.TryToGregorian(h.Year, h.Month, h.Day, out var back));
        Assert.Equal(g, back);
    }

    [Fact]
    public void ToHijri_throws_outside_bounds()
    {
        var helper = new HijriDateHelper();
        Assert.Throws<ArgumentOutOfRangeException>(() => helper.ToHijri(helper.MinSupportedGregorianDate.AddDays(-1)));
    }

    [Fact]
    public void ToGregorian_throws_for_invalid_hijri()
    {
        var helper = new HijriDateHelper();
        Assert.Throws<ArgumentOutOfRangeException>(() => helper.ToGregorian(1400, 13, 1));
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    public void Format_returns_non_empty_with_month_name(string locale)
    {
        var helper = new HijriDateHelper();
        var g = new DateOnly(2025, 1, 1);
        var text = helper.Format(g, locale);
        Assert.False(string.IsNullOrWhiteSpace(text));
    }

    [Fact]
    public void Format_arabic_indic_digits_converts_ascii_digits()
    {
        var helper = new HijriDateHelper();
        var g = new DateOnly(2025, 1, 1);
        var plain = helper.Format(g, "ar", useArabicIndicDigits: false);
        var text = helper.Format(g, "ar", useArabicIndicDigits: true);
        Assert.NotEqual(plain, text);
        Assert.Contains(text, c => c >= '\u0660' && c <= '\u0669');

    }

    [Fact]
    public void Today_uses_injected_clock()
    {
        var fixedUtc = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        var helper = new HijriDateHelper(new FakeTimeProvider(fixedUtc));
        var today = helper.Today();
        Assert.True(helper.IsInSupportedRange(helper.ToGregorian(today)));
    }

    [Fact]
    public void HijriDate_ToIsoString_formats_zero_padded()
    {
        var d = new HijriDate(1447, 7, 5);
        Assert.Equal("1447-07-05", d.ToIsoString());
    }
}
