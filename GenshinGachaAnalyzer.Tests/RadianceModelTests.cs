using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public sealed class RadianceModelTests
{
    private static Dictionary<RadianceState, double> Start(RadianceState state) => new() { [state] = 1 };
    private static readonly RadianceState Forced = new(3, 9, false);

    [Theory]
    [InlineData(0, .006)]
    [InlineData(72, .006)]
    [InlineData(73, .066)]
    [InlineData(88, .966)]
    [InlineData(89, 1)]
    public void GoldChanceUsesPullsAlreadySpent(int pity, double probability) =>
        Assert.Equal(probability, RadianceModel.GoldChance(pity), 12);

    [Fact]
    public void CaptureAndGuaranteeAreDifferentEvenWhenBothEnsureAnUp()
    {
        var afterLoss = new RadianceState(3, 12, true);
        var guaranteed = Assert.Single(RadianceModel.Next(afterLoss));
        Assert.Equal(RadianceKind.Guarantee, guaranteed.Kind);
        Assert.Equal(afterLoss with { Guaranteed = false }, guaranteed.State);
        var capture = Assert.Single(RadianceModel.Next(guaranteed.State));
        Assert.Equal(RadianceKind.Capture, capture.Kind);
        Assert.Equal(new RadianceState(1, 3, false), capture.State);
        Assert.Equal(.5, RadianceModel.Next(capture.State).Single(x => x.Kind == RadianceKind.Win).Probability);
    }

    [Theory]
    [InlineData(5, 0)]
    [InlineData(6, .01)]
    [InlineData(7, .05)]
    [InlineData(8, .25)]
    [InlineData(9, .99)]
    [InlineData(10, 1)]
    public void CaptureRateAndUpRateAreDistinct(int b, double capture)
    {
        var branches = RadianceModel.Next(new(2, b, false));
        Assert.All(branches, x => Assert.True(x.Probability > 0));
        Assert.Equal(1, branches.Sum(x => x.Probability), 12);
        Assert.Equal(capture, branches.Where(x => x.Kind == RadianceKind.Capture).Sum(x => x.Probability), 12);
        Assert.Equal(.5 + capture / 2, branches.Where(x => x.Kind != RadianceKind.Loss).Sum(x => x.Probability), 12);
        if (capture == 1) return;
        Assert.Equal(new RadianceState(3, b + 3, true), branches.Single(x => x.Kind == RadianceKind.Loss).State);
        Assert.Equal(new RadianceState(1, b - 2, false), branches.Single(x => x.Kind == RadianceKind.Win).State);
    }

    [Fact]
    public void FullConstellationCarriesCountersBetweenCopies()
    {
        var states = Start(RadianceState.Initial);
        Assert.Equal(62.29733204, Mean(RadianceModel.Distribution(Start(Forced), 0, 1)), 7);
        Assert.Equal(93.44599806, Mean(RadianceModel.Distribution(states, 0, 1)), 7);
        Assert.Equal(636.03846787, Mean(RadianceModel.Distribution(states, 0, 7)), 7);
    }

    [Fact]
    public void CurrentPityAndNextCaptureArePartOfBudget()
    {
        var states = Start(Forced);
        var pmf = RadianceModel.Distribution(states, 3, 3);
        Assert.Equal(447, pmf.Length - 1);
        Assert.Equal(.4006037591, pmf.Take(231).Sum(), 9);
        Assert.True(pmf.Take(244).Sum() < .5 && pmf.Take(245).Sum() >= .5);
        var paths = RadianceModel.SuccessByLosses(states, 3, 3, 230);
        Assert.Equal(.2192277701, paths[0], 9);
        Assert.Equal(.1606159531, paths[1], 9);
        Assert.Equal(.0207600359, paths[2], 9);
        Assert.Equal(0, paths[3]);
        Assert.Equal(pmf.Take(231).Sum(), paths.Sum(), 12);
    }

    [Fact]
    public void InterveningLossAndGuaranteeReweightPriorPathsButDoNotSpendTargetPulls()
    {
        var states = Start(RadianceState.Initial);
        var pmf = RadianceModel.Distribution(states, 0, 2, [[false, true]]);
        // 第一个目标直出与歪后大保底原本各一半。插入的歪分别有 50% 和 49.5% 概率，
        // 因而观测后两条路径之比为 100:99。后一路下一金明光，前一路仍有一半会歪。
        double meanGold = Mean(RadianceModel.Distribution(Start(Forced), 0, 1));
        Assert.Equal(270, pmf.Length - 1);
        Assert.Equal(meanGold * (3 - 50d / 199), Mean(pmf), 9);
        Assert.Equal(1, pmf.Sum(), 12);
        Assert.Throws<InvalidOperationException>(() => RadianceModel.Distribution(states, 0, 2, [[false, false]]));
    }

    [Fact]
    public void CachedDistributionsAgreeWithExplicitPathsForAllTargetCounts()
    {
        var states = new Dictionary<RadianceState, double> { [Forced] = 3, [new(1, 4, true)] = 2, [new(0, 2, false)] = 4 };
        for (int target = 1; target <= 7; target++)
        {
            var pmf = RadianceModel.Distribution(states, 47, target);
            var explicitPaths = RadianceModel.Distribution(states, 47, target, [[]]);
            Assert.Equal(1, pmf.Sum(), 12);
            Assert.Equal(explicitPaths.Length, pmf.Length);
            Assert.True(pmf[^1] > 0);
            for (int i = 0; i < pmf.Length; i++) Assert.Equal(explicitPaths[i], pmf[i], 12);
            foreach (var budget in new[] { 0, 73, 230, 480, 1260 })
                Assert.Equal(pmf.Take(budget + 1).Sum(), RadianceModel.SuccessByLosses(states, 47, target, budget).Sum(), 12);
        }
    }

    [Theory]
    [InlineData(3, 3, 230, 10)]
    [InlineData(72, 2, 98, 23)]
    [InlineData(89, 1, 2, 1)]
    [InlineData(88, 1, 100, 90)]
    [InlineData(0, 1, 10, 10)]
    [InlineData(17, 2, 180, 0)]
    public void OtherBannerPrePullsAgreeWithIndependentPullByPullCalculation(int pity, int target, int budget, int prePulls)
    {
        var states = new Dictionary<RadianceState, double> { [Forced] = .7, [new(1, 3, false)] = .3 };
        var actual = RadianceModel.PrePullSuccess(states, pity, target, budget, prePulls);
        var current = states.ToDictionary(s => (s.Key, pity, target), s => s.Value);
        double expected = 0;
        for (int i = 1; i <= budget; i++)
        {
            var next = new Dictionary<(RadianceState, int, int), double>();
            foreach (var ((state, spent, remaining), weight) in current)
            {
                double chance = RadianceModel.GoldChance(spent);
                if (chance < 1) Add((state, spent + 1, remaining), weight * (1 - chance));
                foreach (var branch in RadianceModel.Next(state))
                {
                    double p = weight * chance * branch.Probability;
                    int left = remaining - (i > prePulls && branch.Kind != RadianceKind.Loss ? 1 : 0);
                    if (left == 0) expected += p;
                    else Add((branch.State, 0, left), p);
                }
            }
            current = next;
            void Add((RadianceState, int, int) key, double value) => next[key] = next.GetValueOrDefault(key) + value;
        }
        Assert.Equal(expected, actual, 10);
    }

    [Fact]
    public void RejectsUnknownOrContradictoryInputs()
    {
        var states = Start(Forced);
        Assert.Throws<ArgumentOutOfRangeException>(() => RadianceModel.Distribution(states, 90, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => RadianceModel.Distribution(states, 3, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => RadianceModel.Distribution(states, 3, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => RadianceModel.PrePullSuccess(states, 3, 1, 5, 6));
        Assert.Throws<ArgumentException>(() => RadianceModel.Distribution(new Dictionary<RadianceState, double>(), 0, 1));
        states[Forced] = double.NaN;
        Assert.Throws<ArgumentException>(() => RadianceModel.Distribution(states, 0, 1));
    }

    private static double Mean(double[] pmf) => pmf.Select((p, i) => p * i).Sum();
}
