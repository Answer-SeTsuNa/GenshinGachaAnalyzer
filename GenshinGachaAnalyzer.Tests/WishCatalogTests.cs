using GenshinGachaAnalyzer.Core.Services;
using GenshinGachaAnalyzer.Core.Models;
using Xunit;
namespace GenshinGachaAnalyzer.Tests;

public sealed class WishCatalogTests
{
    private static readonly DateTimeOffset Start = new(2025, 1, 1, 0, 0, 0, TimeSpan.FromHours(8));
    private static WishEvent Period(string type, string[]? purple = null, DateTimeOffset? from = null, DateTimeOffset? to = null) =>
        new("测试排期", "5.0", 1, type, from ?? Start, to ?? Start.AddDays(20), ["10000022"], purple ?? ["10000032"]);
    private static readonly WishItem[] Items = [new("10000022", "温迪", "角色", "5", ""), new("10000032", "班尼特", "角色", "4", "")];
    [Fact]
    public void EmbeddedSnapshotLoadsAndContainsBothTypesAndChronicle()
    {
        var catalog = new WishCatalogService(); Assert.True(catalog.Events.Count > 200);
        Assert.Contains(catalog.Events, e => e.Type == "500");
        Assert.Equal("温迪", catalog.Resolve("10000022").Name);
        Assert.Equal("武器", catalog.Resolve("11501").Kind);
        Assert.True(catalog.CoveredThrough.Year >= 2025);
    }
    [Fact]
    public void MetadataResolvesKnownItemRankWithoutChangingOriginalRecord()
    {
        var catalog = new WishCatalogService(Items, [Period("301")]);
        var original = TestData.Record(rank: null) with { ItemId = "10000022", Name = null, ItemType = null };
        Assert.Equal("温迪", catalog.Resolve(original).Name); Assert.Equal("5", catalog.Resolve(original).Rank);
        Assert.Null(original.Name); Assert.Null(original.ItemType); Assert.Null(original.RankType);
    }
    [Fact]
    public void HistoryMatchesRawPoolInsteadOfSharedPityType()
    {
        var catalog = new WishCatalogService(Items, [Period("301"), Period("400") with { Name = "第二角色池" }]);
        var groups = catalog.BuildHistory([TestData.Record(), TestData.Record("2", "400")]);
        Assert.Equal(2, groups.Count); Assert.Contains(groups, g => g.Name == "第二角色池");
    }
    [Fact]
    public void DualBannersSeparate220PullsAndExcludePullsAfterUpFromCost()
    {
        var catalog = new WishCatalogService();
        var records = Enumerable.Range(1, 220).Select(n =>
            TestData.Record(n.ToString(), n <= 70 ? "301" : "400", n is 70 or 140 or 210 ? "5" : "3") with
            {
                Time = new(2026, 9, 25), ItemId = n switch
                {
                    70 => "10000143", 140 => "10000016", 210 => "10000140", _ => "11301"
                }
            }).Reverse().ToArray();
        var groups = catalog.BuildHistory(records).Where(g => g.Records.Count > 0).ToArray();
        var first = Assert.Single(groups, g => g.Name == "煦风欢舞时");
        var second = Assert.Single(groups, g => g.Name == "涌浪叙歌");
        Assert.Equal(70, first.Records.Count); Assert.Equal(150, second.Records.Count);
        Assert.All(second.Records, r => Assert.Equal("400", r.GachaType));
        Assert.Equal(new CharacterUpBreakdown(140, 140, 10), second.LastUp);
        Assert.Equal(220, groups.SelectMany(g => g.Records).Select(r => r.Id).Distinct().Count());
        var shared = new AnalysisService(new CatalogBannerProvider(catalog), catalog).Analyze(records, PoolCatalog.MainPools[0]);
        Assert.Equal(10, shared.Pity); Assert.Equal(new[] { 70, 140 }, shared.UpCycles);

        var samePool = records.Select(r => r with { GachaType = "400", ItemId = r.Id == "70" ? "10000016" :
            r.Id == "140" ? "10000140" : "11301", RankType = r.Id is "70" or "140" ? "5" : "3" });
        var single = Assert.Single(catalog.BuildHistory(samePool), g => g.Records.Count > 0);
        Assert.Equal(220, single.Records.Count);
        Assert.Equal(new CharacterUpBreakdown(140, 140, 80), single.LastUp);
    }

    [Fact]
    public void PityResetsOnAnyGoldInEitherBannerAndNotOnUpOnly()
    {
        var catalog = new WishCatalogService();
        var records = Enumerable.Range(1, 172).Select(n =>
            TestData.Record(n.ToString(), "301", n is 70 or 138 ? "5" : "3") with
            {
                Time = new(2026, 9, 25),
                ItemId = n switch { 70 => "10000016", 138 => "10000143", _ => "11301" }
            }).Reverse().ToList();
        var group = Assert.Single(catalog.BuildHistory(records), g => g.Records.Count > 0);
        Assert.Equal(new CharacterUpBreakdown(138, 138, 34), group.LastUp);
        Assert.Equal(70, group.PullsToOffBanner);
        Assert.Equal(34, group.SharedPity);
        Assert.False(group.PityIsLowerBound);
        records.Add(records[0] with { Id = "173", GachaType = "400", RankType = "5", ItemId = "10000016" });
        Assert.All(catalog.BuildHistory(records).Where(g => g.Records.Count > 0), g => Assert.Equal(0, g.SharedPity));
        records.Add(records[0] with { Id = "174", GachaType = "400" });
        var later = catalog.Events.Last(e => e.Type == "301") with { From = new(2026,10,14,0,0,0,TimeSpan.FromHours(8)),
            To = new(2026,10,30,0,0,0,TimeSpan.FromHours(8)) };
        records.Add(records[0] with { Id = "175", Time = new(2026,10,15) });
        var history = new WishCatalogService(catalog.Items, catalog.Events.Append(later)).BuildHistory(records);
        Assert.Equal(2, history.First().SharedPity);
        Assert.All(history.Skip(1).Where(g => g.Records.Count > 0), g => Assert.Equal(1, g.SharedPity));
    }

    [Fact]
    public void PityDoesNotInventMissingRecords()
    {
        var catalog = new WishCatalogService();
        var pulls = Enumerable.Range(1, 90).Select(n => TestData.Record(n.ToString()) with
            { Time = new(2026, 9, 25), ItemId = "11301" }).ToArray();
        var observed = catalog.BuildHistory(pulls.Take(34)).Single(g => g.Records.Count > 0);
        Assert.True(observed.PityIsLowerBound);
        Assert.Equal(34, observed.SharedPity);
        Assert.Null(catalog.BuildHistory(pulls).Single(g => g.Records.Count > 0).SharedPity);
        Assert.Null(catalog.BuildHistory([pulls[0] with { RankType = null, ItemId = "99999999" }]).Single(g => g.Records.Count > 0).SharedPity);
    }

    [Fact]
    public void SharedPityIncludesOtherBannerButLocalCostDoesNot()
    {
        var catalog = new WishCatalogService();
        var records = TestData.Sequence("400", 75).Select((r, i) => r with
        {
            Time = new(2026, 10, 1), GachaType = i < 55 ? "301" : "400",
            ItemId = i == 74 ? "10000140" : "11301"
        }).ToArray();
        var group = Assert.Single(catalog.BuildHistory(records), g => g.LastUp is not null);
        Assert.Equal(new CharacterUpBreakdown(20, 75, 0), group.LastUp);
        records[^1] = records[^1] with { GachaType = "301" };
        var inconsistent = Assert.Single(catalog.BuildHistory(records), g => g.HasTypeMismatch);
        Assert.Equal("301", inconsistent.Event!.Type);
        Assert.Null(inconsistent.LastUp);
        Assert.Null(catalog.IsCurrentUp(records[^1]));
        Assert.Contains(records[^1], inconsistent.Records);
        Assert.All(inconsistent.Records, r => Assert.Equal("301", r.GachaType));
    }

    [Fact]
    public void InvalidIntervalIsFlaggedRatherThanCappedAt180()
    {
        var catalog = new WishCatalogService();
        var records = TestData.Sequence("400", 220).Select(r => r with
        {
            Time = new(2026, 10, 1), ItemId = r.RankType == "5" ? "10000140" : "11301"
        });
        var group = Assert.Single(catalog.BuildHistory(records), g => g.Records.Count > 0);
        Assert.Equal(220, group.Records.Count); Assert.Null(group.LastUp!.InBanner);
    }

    [Fact]
    public void HistoryPreservesUnknownActivityRecordsAndExcludesStandardWish()
    {
        var catalog = new WishCatalogService(Items, [Period("301")]);
        var groups = catalog.BuildHistory([TestData.Record() with { Time = new(2026, 1, 1) }, TestData.Record("2", "200")]);
        Assert.Equal(1, groups.Sum(g => g.Records.Count));
        Assert.All(groups.Where(g => g.Records.Count > 0), g => Assert.Null(g.Event)); Assert.Contains(groups, g => g.Period.Contains("排期未覆盖"));
    }
    [Fact]
    public void EmptyHistoryStillContainsAllKnownBannersAndUpInformation()
    {
        var catalog = new WishCatalogService(Items, [Period("301"), Period("400"), Period("302"), Period("500")]);
        var history = catalog.BuildHistory([]);
        Assert.Equal(4, history.Count); Assert.All(history, g => { Assert.Empty(g.Records); Assert.NotNull(g.Event); Assert.NotEmpty(g.Event.UpGold); });
    }
    [Fact]
    public void DualCharacterPoolPurpleUpCountsOnlyOnce()
    {
        var catalog = new WishCatalogService(Items, [Period("301"), Period("400")]);
        var result = catalog.BuildCountdown(Start.AddDays(21));
        Assert.Single(result.Single(c => c.Item.Id == "10000032").Histories);
    }
    [Fact]
    public void CountdownSkipsFutureEventsAndCountsActiveRemainingDays()
    {
        var catalog = new WishCatalogService(Items, [Period("301"), Period("301", from: Start.AddDays(40), to: Start.AddDays(60))]);
        var result = catalog.BuildCountdown(Start.AddDays(5));
        Assert.All(result, c => { Assert.True(c.IsActive); Assert.Equal(15, c.Days); Assert.Single(c.Histories); });
    }
    [Fact]
    public void ExpiredSnapshotDoesNotClaimUnobservedDaysWithoutReruns()
    {
        var catalog = new WishCatalogService(Items, [Period("301"), Period("302", from: Start.AddDays(30), to: Start.AddDays(50)) with { UpGold = ["11501"], UpPurple = [] }]);
        var item = catalog.BuildCountdown(Start.AddDays(100)).Single(c => c.Item.Id == "10000022");
        Assert.Equal(30, item.Days); Assert.False(item.IsActive);
    }
    [Fact]
    public void ItemCountsIncludeAllPoolsWithoutAssumingPossessionOrConstellations()
    {
        var catalog = new WishCatalogService(Items, [Period("301")]);
        var a = TestData.Record() with { ItemId = "10000022", Name = "温迪" };
        var items = catalog.Summarize([a, a with { Id = "2", GachaType = "100" }], "角色");
        Assert.Equal(2, Assert.Single(items).Count); Assert.Equal(2, items[0].Records.Count);
    }
}

