using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public class ForecastScenarioTests
{
    [Theory]
    [InlineData(160, 37.66)]
    [InlineData(180, 48.75)]
    [InlineData(205, 60.10)]
    [InlineData(230, 72.83)]
    public void TwoUpsAfterCapture(int budget, double expected)
    {
        var forecast = WishOutlook.Evaluate(new Dictionary<RadianceState,double> { [RadianceState.Reset] = 1 },
            0, 2, budget, 80, 0);
        Assert.Equal(expected, 100 * forecast.Success, 2);
        if (budget == 180) Assert.Equal(63.42, forecast.Steps.Single(step => !step.Label.Contains("歪")).Success * 100, 2);
    }

    [Fact]
    public void ThirdLossDependsOnStartingState()
    {
        static RadianceState LossThenGuarantee(RadianceState from)
        {
            var loss = RadianceModel.Next(from).Single(b => b.Kind == RadianceKind.Loss);
            return Assert.Single(RadianceModel.Next(loss.State)).State;
        }
        static RadianceState Twice(RadianceState from) => LossThenGuarantee(LossThenGuarantee(from));
        Assert.Equal(RadianceKind.Capture, Assert.Single(RadianceModel.Next(Twice(RadianceState.Reset))).Kind);
        var third = RadianceModel.Next(Twice(new(0, 3, false)));
        Assert.Equal(.005, third.Single(b => b.Kind == RadianceKind.Loss).Probability, 10);
    }
}
