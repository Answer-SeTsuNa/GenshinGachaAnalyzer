using GenshinGachaAnalyzer.Core.Models;
using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public sealed class RadianceHistoryTests
{
    private static readonly DateTimeOffset From = new(2024, 8, 1, 0, 0, 0, TimeSpan.FromHours(8));
    private static readonly WishCatalogService Catalog = new([], new[] { "301", "400" }.Select(type =>
        new WishEvent("合成测试排期", "5.0", 1, type, From, From.AddYears(2), ["10000022"], [])));

    private static GachaRecord Gold(int id, bool up = true) =>
        TestData.Record(id.ToString(), id % 2 == 0 ? "301" : "400", "5") with
        {
            ItemId = up ? "10000022" : "10000003",
            Time = new DateTime(2024, 8, 28, 12, 0, 0)
        };
    private static GachaRecord Old(bool up = true) => Gold(1, up) with { Time = new(2024, 8, 27) };
    private static GachaRecord Pull(int id) => Gold(id) with { RankType = "3", ItemId = "11301" };

    [Fact]
    public void OldLossCarriesGuaranteeAndPityWithoutUpdatingCounters()
    {
        var records = new[] { Old(false), Pull(2) with { Time = new(2024, 8, 27, 1, 0, 0) },
            Gold(3) with { GachaType = "302" }, Pull(4), Gold(10), Pull(11), Pull(12) };
        var report = RadianceHistory.Analyze(records.Reverse(), Catalog);
        var gold = Assert.Single(report.Golds);
        Assert.True(report.Reliable);
        Assert.True(report.PityKnown);
        Assert.True(gold.PullsKnown);
        Assert.Equal(3, gold.Pulls);
        Assert.Equal(2, report.Pity);
        Assert.Equal(1d, gold.GuaranteeProbability);
        Assert.Equal(0d, gold.CaptureProbability);
        Assert.Equal(RadianceState.Initial, Assert.Single(report.States).Key);
        Assert.Equal(RadianceState.Initial with { Guaranteed = true }, Assert.Single(gold.Before).Key);
    }

    [Fact]
    public void BackwardEvidenceUpdatesPastAnimationButDoesNotLeakIntoForecastAtTheTime()
    {
        GachaRecord[] first = [Old(), Gold(2, false), Gold(3), Gold(4)];
        var before = RadianceHistory.Analyze(first, Catalog);
        var full = RadianceHistory.Analyze([.. first, Gold(5, false), Gold(6), Gold(7)], Catalog);
        var atFour = full.Golds[2];
        Assert.Equal(.01 / .505, before.Golds[2].CaptureProbability!.Value, 12);
        Assert.Equal(.01 * .505 / (.01 * .505 + .495 * .525), atFour.CaptureProbability!.Value, 12);
        Assert.Equal(before.Golds[2].Before.ToArray(), atFour.Before.ToArray());
        Assert.Equal(before.States.ToArray(), atFour.After.ToArray());
        Assert.Equal(2, atFour.After.Count);
        Assert.Equal(1, full.States.Values.Sum(), 12);
    }

    [Theory]
    [InlineData(true, 1, 3)]
    [InlineData(false, 1, 4)]
    public void MarkedAnimationSelectsOnlyTheMatchingBranch(bool seen, int a, int b)
    {
        var report = RadianceHistory.Analyze([Old(), Gold(2, false), Gold(3), Gold(4)], Catalog,
            new Dictionary<string, bool> { ["4"] = seen });
        Assert.False(report.HasConflict);
        Assert.Equal(seen ? 1d : 0d, report.Golds[^1].CaptureProbability);
        Assert.Equal(new RadianceState(a, b, false), Assert.Single(report.States).Key);
    }

    [Fact]
    public void ImpossibleAnimationLeavesRecordsAndBaselineIntact()
    {
        var row = Gold(2);
        var report = RadianceHistory.Analyze([Old(false), row], Catalog, new Dictionary<string, bool> { ["2"] = true });
        Assert.True(report.HasConflict);
        Assert.False(report.Reliable);
        Assert.Contains("冲突", report.Note);
        Assert.Same(row, Assert.Single(report.Golds).Record);
        Assert.Equal(1d, report.Golds[0].GuaranteeProbability);
        Assert.Equal(0d, report.Golds[0].CaptureProbability);
    }

    [Fact]
    public void ModelCertaintyAndOfficialThreeLossRuleAreDistinct()
    {
        GachaRecord[] twice = [Old(), Gold(2, false), Gold(3), Gold(4, false), Gold(5)];
        var model = RadianceHistory.Analyze(twice, Catalog);
        Assert.False(model.OfficialCapture);
        Assert.Equal(RadianceKind.Capture, Assert.Single(RadianceModel.Next(Assert.Single(model.States).Key)).Kind);
        GachaRecord[] three = [Old(), Gold(2), Gold(3, false), Gold(4), Gold(5, false), Gold(6), Gold(7, false), Gold(8)];
        var official = RadianceHistory.Analyze(three, Catalog);
        Assert.True(official.Reliable);
        Assert.True(official.OfficialCapture);
        var after = RadianceHistory.Analyze([.. three, Gold(9)], Catalog);
        Assert.False(after.OfficialCapture);
        Assert.Equal(1d, after.Golds[^1].CaptureProbability);
        Assert.Equal(RadianceState.Initial, Assert.Single(after.States).Key);
    }

    [Fact]
    public void TruncatedInitialHistoryKeepsOfficialConditionWithoutForcingAnImpossibleInitialState()
    {
        var report = RadianceHistory.Analyze([Gold(2, false), Gold(3), Gold(4, false), Gold(5), Gold(6, false), Gold(7)], Catalog);
        Assert.False(report.Reliable);
        Assert.True(report.OfficialCapture);
        Assert.Contains("长期状态", report.Note);
        Assert.All(report.States.Keys, s => Assert.Equal(RadianceKind.Capture, Assert.Single(RadianceModel.Next(s)).Kind));
    }

    [Fact]
    public void UnknownUpRemainsUnknownAndKeepsBothPaths()
    {
        var report = RadianceHistory.Analyze([Old(), Gold(2) with { ItemId = "99999" }, Gold(3)], Catalog);
        Assert.False(report.Reliable);
        Assert.Null(report.Golds[0].IsUp);
        Assert.Null(report.Golds[0].CaptureProbability);
        Assert.Null(report.Golds[0].GuaranteeProbability);
        Assert.Equal(2, report.Golds[1].Before.Count);
        Assert.Equal(2d / 3, report.Golds[1].GuaranteeProbability!.Value, 12);
    }

    [Fact]
    public void ImpossibleSecondLossStartsANewSegment()
    {
        var report = RadianceHistory.Analyze([Old(), Gold(2, false), Gold(3, false), Gold(4)], Catalog);
        Assert.False(report.Reliable);
        Assert.False(report.Golds[1].PullsKnown);
        Assert.Contains("分段", report.Note);
        Assert.Equal(1d, report.Golds[2].GuaranteeProbability);
        Assert.Equal(1d, report.States.Values.Sum(), 12);
    }

    [Fact]
    public void UnknownRankAndMissingPityResetOnlyWhatCanNoLongerBeKnown()
    {
        var gap = RadianceHistory.Analyze([Old(), Gold(2, false), Pull(3) with { RankType = null }, Pull(4)], Catalog);
        Assert.False(gap.PityKnown);
        Assert.Equal(1, gap.Pity);
        Assert.False(gap.Reliable);
        Assert.True(gap.States.Count > 1);
        var hard = RadianceHistory.Analyze([Old(), .. Enumerable.Range(2, 90).Select(Pull)], Catalog);
        Assert.False(hard.PityKnown);
        Assert.InRange(hard.Pity, 0, 89);
        var exact = RadianceHistory.Analyze([Old(), .. Enumerable.Range(2, 89).Select(Pull), Gold(91)], Catalog);
        Assert.True(exact.Reliable);
        Assert.Equal(90, Assert.Single(exact.Golds).Pulls);
    }

    [Fact]
    public void LongSequenceIsNormalizedAndUidMixingIsRejected()
    {
        var report = RadianceHistory.Analyze([Old(), .. Enumerable.Range(2, 1500).Select(i => Gold(i))], Catalog);
        Assert.All(report.Golds, gold => Assert.Equal(0d, gold.CaptureProbability));
        Assert.Equal(1d, report.States.Values.Sum(), 12);
        Assert.Throws<ArgumentException>(() => RadianceHistory.Analyze([Old(), Gold(2) with { Uid = "200000002" }], Catalog));
    }
}
