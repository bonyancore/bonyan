using Construction.Core.Core.Domain.Seeding;
using Construction.Core.Core.Domain.Trades;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Trades;

/// <summary>COR-102: the default activities Planning gets with each seeded trade (Spec 02 §4.3.2).</summary>
public sealed class TradeDefaultActivityTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());

    // The worked example in Spec 02 §4.3.2.
    private static readonly string[] PlumbingActivities =
        ["First-fix drainage", "First-fix supply", "Pressure test", "Fixtures", "Final test"];

    private static TradeDefaultActivity Activity(string nameAr = "اختبار", int sortOrder = 1) =>
        TradeDefaultActivity.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), sortOrder, nameAr, "Test");

    [Fact]
    public void Catalog_HasActivitiesForEverySeededTrade() =>
        Assert.All(SeedCatalog.Trades, trade => Assert.True(
            SeedCatalog.TradeActivities.ContainsKey(trade.Code),
            $"Trade {trade.Code} has no default activities."));

    [Fact]
    public void Catalog_HasThreeToSixActivitiesPerTrade() =>
        Assert.All(SeedCatalog.TradeActivities, pair =>
        {
            Assert.InRange(pair.Value.Count, 3, 6);
            Assert.All(pair.Value, activity =>
            {
                Assert.False(string.IsNullOrWhiteSpace(activity.NameAr));
                Assert.False(string.IsNullOrWhiteSpace(activity.NameEn));
            });
        });

    [Fact]
    public void Catalog_PlumbingMatchesTheSpecExample()
    {
        var names = SeedCatalog.TradeActivities["07"].Select(a => a.NameEn).ToArray();

        Assert.Equal(PlumbingActivities, names);
    }

    [Fact]
    public void Create_TrimsNamesAndLowercasesUnit() =>
        Assert.Equal("m", TradeDefaultActivity.Create(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), 1, " اختبار ", "Test", " M ").DefaultUnitCode);

    [Fact]
    public void Create_EmptyName_Throws() =>
        Assert.Equal("core.trade_activity_name_required",
            Assert.Throws<DomainRuleViolation>(() => Activity(nameAr: " ")).Code);

    [Fact]
    public void Create_NonPositiveSortOrder_Throws() =>
        Assert.Throws<ArgumentException>(() => Activity(sortOrder: 0));

    [Fact]
    public void ApplySeed_Unchanged_ReturnsFalse() =>
        Assert.False(Activity(nameAr: "اختبار").ApplySeed("اختبار", "Test", null, null));

    [Fact]
    public void ApplySeed_Changed_UpdatesTheActivity()
    {
        var activity = Activity();

        Assert.True(activity.ApplySeed("اختبار 2", "Test 2", "m", 3));
        Assert.Equal(("اختبار 2", "Test 2", "m", (int?)3),
            (activity.NameAr, activity.NameEn, activity.DefaultUnitCode, activity.TypicalDurationDays));
    }
}
