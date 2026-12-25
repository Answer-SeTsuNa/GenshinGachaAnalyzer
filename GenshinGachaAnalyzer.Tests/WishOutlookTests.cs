using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public class WishOutlookTests
{
    private static readonly Dictionary<RadianceState,double> Reset = new() { [RadianceState.Initial] = 1 };
    [Fact]
    public void ThreeMoreUpsIncludeFirstCaptureAndAllEndingConstellations()
    {
        var result = WishOutlook.Evaluate(new Dictionary<RadianceState,double> { [new(3,10,false)] = 1 }, 3, 3, 230, 75, 10);
        Assert.Equal(1, result.Final.Sum(), 10);
        Assert.Equal(1, result.NextCapture, 10);
        Assert.Equal(.4006, result.Success, 4);
        Assert.Equal(result.ByLosses.Sum(), result.Success, 10);
        Assert.Equal(244, result.Quantile(.5));
        Assert.Equal(2, result.Steps.Single().Required);
        Assert.True(result.AfterPrePulls < result.Success);
    }

    [Fact]
    public void BranchesSpendBudgetAndKeepGuarantee()
    {
        var result = WishOutlook.Evaluate(Reset, 0, 2, 180, 75, 10);
        var loss = Assert.Single(result.Steps, s => s.Label.Contains("歪"));
        Assert.Equal(105, loss.Left);
        Assert.Equal(2, loss.Required);
        Assert.True(loss.States.Keys.Single().Guaranteed);
        Assert.Equal(.1777, loss.Success, 4);
        var next = WishOutlook.Evaluate(loss.States, loss.Pity, loss.Required, loss.Left, 75, 0);
        Assert.Equal(1, next.NextGuarantee);
        Assert.Equal(loss.Success, next.Success, 10);
        Assert.Equal(.0904, next.Steps.Single().Success, 4);
    }

    [Fact]
    public void ZeroBudgetAndLastGuaranteedPull()
    {
        var zero = WishOutlook.Evaluate(Reset, 0, 1, 0, 1, 10);
        Assert.Equal(1, zero.Final[0]);
        Assert.Empty(zero.Steps);
        var last = WishOutlook.Evaluate(new Dictionary<RadianceState,double> { [new(1,3,true)] = 1 },89,1,1,1,1);
        Assert.Equal(1,last.Success);
        Assert.Equal(0,last.AfterPrePulls);
        Assert.Equal(1,last.EarlyGold);
        Assert.Equal(0,last.NextCapture);
        Assert.Equal(0,last.Steps.Single().Required);
    }
}
