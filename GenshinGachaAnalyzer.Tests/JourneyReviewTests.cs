using GenshinGachaAnalyzer.Core.Models;
using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public sealed class JourneyReviewTests
{
    private const string Target = "10000022", Other = "10000089", Loss = "10000042";
    private const string Blue = "11301", PurpleWeapon = "11401";
    private const double GoldMean = 62.29733204;
    private static readonly DateTime Cutover = new(2024, 8, 28, 6, 0, 0);
    private static readonly WishCatalogService Catalog = new(
        [new(Target, "温迪", "角色", "5", ""), new(Other, "芙宁娜", "角色", "5", ""),
         new(Loss, "刻晴", "角色", "5", ""), new(Blue, "冷刃", "武器", "3", ""),
         new(PurpleWeapon, "西风剑", "武器", "4", "")],
        [Banner("301", -1), Banner("400", -1), Banner("301", 0), Banner("400", 0),
         Banner("301", 1), Banner("400", 1)]);

    private static WishEvent Banner(string type, int period)
    {
        var from = new DateTimeOffset(Cutover.AddDays(period * 21), TimeSpan.FromHours(8));
        return new("复盘测试", period < 0 ? "4.8" : "5.0", period + 2, type, from, from.AddDays(21).AddSeconds(-1),
            [type == "301" ? Target : Other], []);
    }

    private static GachaRecord Draw(int id, string item = Blue, int period = 0, string? type = null) =>
        TestData.Record(id.ToString(), type ?? (item == Other ? "400" : "301"), null) with
        { Time = Cutover.AddDays(period * 21), ItemId = item, ItemType = null, Name = null };

    private static JourneyReview Review(GachaRecord[] rows, int from = 0, int count = 7) =>
        JourneyReview.Build(CharacterJourney.Build(rows, Catalog), RadianceHistory.Analyze(rows, Catalog), Target, from, count);

    [Fact]
    public void BothPercentileTailsIncludeTheObservedPullAndStartBeforeTheLoss()
    {
        // 以 4.8 最后一金 UP 为锚点，在 5.0 第一抽歪，第二抽大保底。
        var point = Assert.Single(Review([Draw(1, Other, -1), Draw(2, Loss), Draw(3, Target)]).Points);
        Assert.Equal(2, point.Cumulative);
        Assert.False(point.AssumedStart);
        Assert.Equal(1.5 * GoldMean, point.Expected!.Value, 7);
        // 一抽拿到 UP 为 0.003。恰在第二抽拿到有先不出金再中、先歪再保两条路径。
        double exact = .994 * .006 * .5 + .006 * .5 * .006;
        Assert.Equal(.003 + exact, point.AtMost!.Value, 12);
        Assert.Equal(1 - .003, point.AtLeast!.Value, 12);
        Assert.Equal(1 + exact, point.AtMost.Value + point.AtLeast.Value, 12);
    }

    [Fact]
    public void InterveningLossAndGuaranteeAffectRerunDistributionButDoNotAddToTargetCost()
    {
        var anchor = Draw(1, Other, -1);
        var first = Draw(2, Target);
        var second = Draw(6, Target, 1);
        var consecutive = Review([anchor, first, second]);
        var rerun = Review([anchor, first, Draw(3, PurpleWeapon, type: "400"), Draw(4, Loss, type: "400"),
            Draw(5, Other), second]);
        Assert.Equal(consecutive.Pulls, rerun.Pulls);
        Assert.Equal(2, rerun.Pulls);
        Assert.Equal(2, rerun.Golds);
        Assert.Equal(0, rerun.Lost);
        Assert.Equal(10, rerun.Glitter);
        Assert.Equal(consecutive.Points[0].Expected, rerun.Points[0].Expected);
        Assert.Equal(2.9975 * GoldMean, consecutive.Points[1].Expected!.Value, 6);

        // 首个目标直接中或先歪再中时，观察到中途另一池先歪再保的联合权重分别为 .25 和 .2475。
        // 两条路径之后，下一目标分别需要平均 1.5 金和 1 金。此处独立枚举，不调用待测分布函数。
        double direct = .25 / (.25 + .2475);
        Assert.Equal((direct * 2.5 + (1 - direct) * 3) * GoldMean, rerun.Points[1].Expected!.Value, 6);
        Assert.Equal(direct * .5 * .006 * .006, rerun.Points[1].AtMost!.Value, 12);
        Assert.Equal(1, rerun.Points[1].AtLeast!.Value, 12);
    }

    [Fact]
    public void SelectC0ToC3ExcludesFirstCopyAndTailButRetainsPreviousOwnershipForRefund()
    {
        GachaRecord[] rows = [Draw(1, Other, -1), Draw(2, Target),
            Draw(3, type: "400"), Draw(4, Loss), Draw(5), Draw(6, Target),
            Draw(7, Target), Draw(8, PurpleWeapon), Draw(9), Draw(10, Target),
            Draw(11, Target), Draw(12, PurpleWeapon)];
        var allFour = Review(rows, 0, 4);
        Assert.Equal(new[] { 0, 1, 2, 3 }, allFour.Points.Select(p => p.Copy));
        Assert.Equal(9, allFour.Pulls);

        var selected = Review(rows, 1, 3);
        Assert.True(selected.Reliable);
        Assert.Equal(new[] { 1, 2, 3 }, selected.Points.Select(p => p.Copy));
        Assert.Equal(new[] { 4, 5, 8 }, selected.Points.Select(p => p.Cumulative));
        Assert.Equal(8, selected.Pulls);
        Assert.Equal(1, selected.Carry);
        Assert.Equal(1, selected.Lost);
        Assert.Equal(2, selected.LossPulls);
        Assert.Equal(4, selected.Golds);
        Assert.Equal(3 * 10 + 2, selected.Glitter);
        Assert.Equal(1.6, selected.Net, 10);
        Assert.Equal(2, selected.Discount, 10);
        Assert.All(selected.Points, p => Assert.NotNull(p.Expected));
    }

    [Fact]
    public void ArchiveBeginningIsOnlyALowerBoundAndNewRangeGetsIndependentAssumption()
    {
        GachaRecord[] rows = [Draw(1), Draw(2, Target), Draw(3), Draw(4, Target)];
        var all = Review(rows);
        Assert.False(all.Reliable);
        Assert.Equal(4, all.Pulls);
        Assert.All(all.Points, NoModel);
        var second = Assert.Single(Review(rows, 1).Points);
        Assert.Equal(2, second.Cumulative);
        Assert.True(second.AssumedStart);
        Assert.NotNull(second.Expected);
    }

    [Fact]
    public void NewRangeStartsFromHistoricalCountersInsteadOfDefaultState()
    {
        var point = Assert.Single(Review([Draw(1, Other, -1), Draw(2, Loss), Draw(3, Target),
            Draw(4, Loss, type: "400"), Draw(5, Other), Draw(6, Target, 1)], 1, 1).Points);
        // 两轮先歪再保后，模型的 A 达到 3，下一金必得目标。此前 4 抽都在所选范围外。
        Assert.Equal(1, point.Cumulative);
        Assert.False(point.AssumedStart);
        Assert.Equal(GoldMean, point.Expected!.Value, 7);
        Assert.Equal(.006, point.AtMost!.Value, 12);
    }

    [Fact]
    public void UnknownInterveningGoldSuppressesCombinedPercentileOnly()
    {
        var review = Review([Draw(1, Other, -1), Draw(2, Target),
            Draw(3, "99999999") with { RankType = "5" }, Draw(4, Other), Draw(5, Target)]);
        Assert.Equal(2, review.Pulls);
        Assert.NotNull(review.Points[0].Expected);
        NoModel(review.Points[1]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void PureLegacyOrCrossVersionCycleKeepsCostButHasNoModernPercentile(int targetPeriod)
    {
        var review = Review([Draw(1, Other, -1), Draw(2, Loss, -1), Draw(3, Target, targetPeriod)]);
        Assert.Equal(2, review.Pulls);
        Assert.Equal(1, review.Lost);
        NoModel(Assert.Single(review.Points));
    }

    private static void NoModel(JourneyPoint point)
    {
        Assert.Null(point.Expected);
        Assert.Null(point.AtMost);
        Assert.Null(point.AtLeast);
    }
}
