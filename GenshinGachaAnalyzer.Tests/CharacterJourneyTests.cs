using GenshinGachaAnalyzer.Core.Services;
using GenshinGachaAnalyzer.Core.Models;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public sealed class CharacterJourneyTests
{
    private static readonly DateTime Start = new(2024, 8, 1);
    private const string Wind = "10000022", Water = "10000089", Loss = "10000042";
    private const string Purple = "10000032", Weapon = "11401", Blue = "11301";
    private static readonly WishCatalogService Catalog = new(
        [new(Wind, "温迪", "角色", "5", ""), new(Water, "芙宁娜", "角色", "5", ""),
         new(Loss, "刻晴", "角色", "5", ""), new(Purple, "班尼特", "角色", "4", ""),
         new(Weapon, "西风剑", "武器", "4", ""), new(Blue, "冷刃", "武器", "3", "")],
        [Banner("301", 0, Wind), Banner("400", 0, Water), Banner("301", 1, Water),
         Banner("400", 1, Wind), Banner("301", 2, Wind), Banner("400", 2, Water)]);

    private static WishEvent Banner(string type, int month, string gold)
    {
        var from = new DateTimeOffset(Start.AddMonths(month), TimeSpan.FromHours(8));
        return new("活动", month == 0 ? "4.8" : "5.0", month + 1, type,
            from, from.AddMonths(1).AddSeconds(-1), [gold], [Purple]);
    }

    // 同一时间的十连靠数字 ID 排序；故意省略星级、名称和类型以验证元数据回填。
    private static GachaRecord R(int id, string item = Blue, string type = "301", int month = 0) =>
        TestData.Record(id.ToString(), type, null) with
        { ItemId = item, Time = Start.AddMonths(month), Name = null, ItemType = null };

    [Fact]
    public void IncludesCarryAndLostGoldAcrossVersionAndBothBannersButNotOtherPoolsOrTail()
    {
        var target = R(15, Water, month: 1);
        var rows = new[] { R(8, Wind), R(9), R(10, Loss), R(11, Weapon, "302"), R(12, Blue, "400", 1),
            R(13, month: 1), R(14, month: 1), target, R(16, month: 1) };
        var result = CharacterJourney.Build(rows.Reverse(), Catalog);
        Assert.Equal(2, result.Count);
        Assert.Null(result[0].PreviousUpId);
        Assert.False(result[0].Reliable);
        Assert.Contains("下限", result[0].Warning);
        var cycle = result[1];
        Assert.True(cycle.Reliable);
        Assert.Equal("8", cycle.PreviousUpId);
        Assert.Equal(Start, cycle.Start);
        Assert.Same(target, cycle.Up);
        Assert.Null(target.Name);
        Assert.Equal(Water, cycle.ItemId);
        Assert.Equal("芙宁娜", cycle.Name);
        Assert.Equal("5.0 · 第 2 期", cycle.Period);
        Assert.Equal(6, cycle.Pulls);
        Assert.Equal(3, cycle.Carry);
        Assert.Equal(3, cycle.InBanner);
        Assert.Equal(2, cycle.GoldCount);
        Assert.Equal(1, cycle.Lost);
        Assert.Equal(2, cycle.LossPulls);
        Assert.Equal("刻晴 2 + 芙宁娜 4", cycle.Sequence);
        Assert.Equal(0, cycle.Glitter);
    }

    [Fact]
    public void SeparatesInterveningUpFromTargetAcrossReruns()
    {
        var rows = new[] { R(1, Water, "400"), R(2), R(3, Wind), R(4), R(5), R(6, Water, month: 1),
            R(7, month: 1), R(8, Wind, month: 2), R(9, month: 2), R(10, month: 2) };
        var cycles = CharacterJourney.Build(rows, Catalog);
        var wind = cycles.Where(c => c.ItemId == Wind).ToArray();
        Assert.Equal(2, wind.Length);
        Assert.Equal(4, wind.Sum(c => c.Pulls));
        Assert.Equal(1, wind.Sum(c => c.Carry));
        Assert.Equal("6", wind[1].PreviousUpId);
        Assert.Equal(3, cycles[2].Pulls);
        Assert.Equal(8, cycles.Sum(c => c.Pulls));
    }

    [Fact]
    public void RewardsCountPreviousCopiesAcrossAllPoolsAndOnlyAttributeCharacterCycleRefunds()
    {
        var rows = new List<GachaRecord> { R(1, Water, "400") };
        for (int i = 2; i <= 7; i++)
        {
            rows.Add(R(i, Wind, "500"));
            rows.Add(R(i + 10, Purple, i % 2 == 0 ? "100" : "200"));
        }
        rows.AddRange([R(18, Purple), R(19, Purple), R(20, Weapon), R(21, Wind), R(22, Wind)]);
        var cycles = CharacterJourney.Build(rows, Catalog);
        var seventh = cycles[1];
        Assert.Equal(4, seventh.Pulls);
        Assert.Equal(2 + 5, seventh.GlitterPurple);
        Assert.Equal(2, seventh.GlitterWeapon);
        Assert.Equal(10, seventh.GlitterGold);
        Assert.Equal(19, seventh.Glitter);
        Assert.Equal(0, seventh.UnknownRewards);
        Assert.Equal(25, cycles[2].Glitter);
    }

    [Fact]
    public void FirstCopyGetsNoRefundAndMissingIdentityIsNotTreatedAsDuplicate()
    {
        var unknown = R(4, "") with { ItemType = "角色", RankType = "4" };
        var rows = new[] { R(1, Wind), R(2, Purple), R(3, "") with { Name = "班尼特" }, unknown,
            unknown with { Id = "5" }, R(6, Water, "400") };
        var cycles = CharacterJourney.Build(rows, Catalog);
        Assert.Equal(0, cycles[0].Glitter);
        Assert.Equal(2, cycles[1].Glitter);
        Assert.Equal(2, cycles[1].UnknownRewards);
        Assert.True(cycles[1].Reliable);
    }

    [Theory]
    [InlineData(Water, "5", "池号冲突")]
    [InlineData("99999999", "5", "归属未知")]
    [InlineData("99999999", null, "未知星级")]
    public void AmbiguousRecordsBreakCycleAndFollowingUpRestoresAnchor(string item, string? rank, string reason)
    {
        var rows = new[] { R(1, Wind), R(2), R(3, item) with { RankType = rank }, R(4), R(5, Wind), R(6, Wind) };
        var cycles = CharacterJourney.Build(rows, Catalog);
        Assert.Equal(3, cycles.Count);
        Assert.Null(cycles[1].PreviousUpId);
        Assert.False(cycles[1].Reliable);
        Assert.Contains(reason, cycles[1].Warning);
        Assert.Equal(2, cycles[1].Pulls);
        Assert.Equal(0, cycles[1].Lost);
        Assert.True(cycles[2].Reliable);
        Assert.Equal("5", cycles[2].PreviousUpId);
    }

    [Fact]
    public void ImpossiblePityOrTwoLossesInvalidateTheirOwnCycleOnly()
    {
        var rows = new List<GachaRecord> { R(1, Wind) };
        rows.AddRange(Enumerable.Range(2, 90).Select(i => R(i)));
        rows.AddRange([R(92, Wind), R(93, Loss), R(94, Loss), R(95, Wind), R(96, Wind)]);
        var cycles = CharacterJourney.Build(rows, Catalog);
        Assert.Contains("硬保底", cycles[1].Warning);
        Assert.Contains("连续", cycles[2].Warning);
        Assert.True(cycles[3].Reliable);
    }

    [Fact]
    public void AccountsCannotSharePityOrRefunds()
    {
        var rows = new[] { R(1, Wind), R(2, Wind) with { Uid = "200000002" }, R(3, Wind) };
        var cycles = CharacterJourney.Build(rows, Catalog);
        Assert.Null(cycles[1].PreviousUpId);
        Assert.Equal(0, cycles[1].Glitter);
        Assert.Equal("1", cycles[2].PreviousUpId);
        Assert.Equal(1, cycles[2].Pulls);
        Assert.Equal(10, cycles[2].Glitter);
    }
}
