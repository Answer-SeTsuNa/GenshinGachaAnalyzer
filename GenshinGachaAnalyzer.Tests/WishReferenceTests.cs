using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public class WishReferenceTests
{
    [Fact]
    public void EveryReferencePointStartsANewBand()
    {
        Assert.Equal(new[] { 10, 25, 50, 75, 90, 95, 99 }, WishReference.Levels);
        Assert.Equal(21, WishReference.Rows.Count);
        foreach (int refinement in new[] { 0, 1, 5 })
        foreach (int c in Enumerable.Range(0, 7))
        {
            var row = WishReference.Get(c, refinement);
            Assert.Equal(7, row.Pulls.Count);
            for (int i = 0; i < row.Pulls.Count; i++)
            {
                int n = row.Pulls[i];
                Assert.Equal(WishReference.Levels[i], row.Band(n).Lower);
                Assert.Equal(WishReference.Levels[i], row.Band(n - 1).Upper);
                Assert.Equal(n, row.Band(n - 1).NextPulls);
                if (c > 0) Assert.True(n > WishReference.Get(c-1, refinement).Pulls[i]);
            }
            Assert.Null(row.Band(row.Pulls[^1]).Upper);
            Assert.Null(row.Band(10000).NextPulls);
        }
    }

    [Theory]
    [InlineData(0,0,79,155,9061)]
    [InlineData(0,1,176,253,17715)]
    [InlineData(0,5,524,643,52327)]
    [InlineData(6,0,637,765,63430)]
    [InlineData(6,1,723,860,72083)]
    [InlineData(6,5,1069,1235,106696)]
    public void PosterValues(int c, int r, int median, int ninety, int meanHundredths)
    {
        var row = WishReference.Get(c, r);
        Assert.Equal(median, row.Pulls[2]);
        Assert.Equal(ninety, row.Pulls[4]);
        Assert.Equal(meanHundredths / 100m, row.Mean);
    }

    [Fact]
    public void RefundThresholdsRoundUpWithoutChangingPoster()
    {
        foreach (var row in WishReference.Rows)
        {
            var discounted = row.BudgetTable(true);
            Assert.Equal(row.Mean * 0.86m, discounted.Mean);
            for (int i = 0; i < row.Pulls.Count; i++)
            {
                int n = discounted.Pulls[i];
                Assert.Equal((int)Math.Ceiling(row.Pulls[i] * 0.86m), n);
                Assert.Equal(WishReference.Levels[i], discounted.Band(n).Lower);
                Assert.Equal(WishReference.Levels[i], discounted.Band(n - 1).Upper);
            }
            Assert.Same(row, row.BudgetTable(false));
        }
        Assert.Equal(458, WishReference.Get(2, 1).Pulls[4]);
        Assert.Equal(394, WishReference.Get(2, 1).BudgetTable(true).Pulls[4]);
    }
}
