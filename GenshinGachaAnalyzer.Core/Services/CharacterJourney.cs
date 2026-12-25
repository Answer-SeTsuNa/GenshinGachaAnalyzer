using GenshinGachaAnalyzer.Core.Models;

namespace GenshinGachaAnalyzer.Core.Services;

/// <summary>一轮以确认的角色 UP 结束。Carry 是 Pulls 的子集，包含其他期次或同期另一池的抽数。</summary>
public sealed record CharacterCycle(GachaRecord Up, string Name, string ItemId, string Period, DateTime Start,
    int Pulls, int Carry, int Lost, int LossPulls, string Sequence, string Warning,
    int GlitterGold, int GlitterPurple, int GlitterWeapon, int UnknownRewards, string? PreviousUpId)
{
    public int InBanner => Pulls - Carry;
    public int GoldCount => Lost + 1;
    public int Glitter => GlitterGold + GlitterPurple + GlitterWeapon;
    public bool Reliable => Warning.Length == 0;
}

public static class CharacterJourney
{
    private static readonly int HardPity = PoolCatalog.MainPools.Single(p => p.Type == "301").HardPity;

    public static IReadOnlyList<CharacterCycle> Build(IEnumerable<GachaRecord> records, WishCatalogService catalog)
    {
        var result = new List<CharacterCycle>();
        var accounts = new Dictionary<string, AccountHistory>();
        foreach (var record in records.OrderBy(r => r.Time).ThenBy(r => r.Id.Length).ThenBy(r => r.Id, StringComparer.Ordinal))
        {
            if (!accounts.TryGetValue(record.Uid, out var account))
                accounts[record.Uid] = account = new();

            // 常驻、新手、武器和集录也会改变下次抽到同一角色时的返还档位，但不计入角色池消耗。
            var item = catalog.Resolve(record);
            int? reward = account.Obtain(record, item);
            if (record.PoolType != "301") continue;

            if (item.Rank is not ("3" or "4" or "5"))
            {
                account.Reset("此前有未知星级，仅列其后记录");
                continue;
            }
            account.Current.Add(record, item, reward);
            if (item.Rank != "5") continue;
            bool? up = catalog.IsCurrentUp(record);
            if (up is null)
            {
                // 该五星可能本身就是 UP，不能把它和更早的消耗擅自算给下一位角色。
                account.Reset(catalog.HasTypeMismatch(record)
                    ? "此前五星与池号冲突，仅列其后记录"
                    : "此前五星的 UP 归属未知，仅列其后记录");
                continue;
            }
            if (!up.Value) continue;
            // IsCurrentUp 返回 true 时已经核对过原池号和排期。
            var banner = catalog.FindEvent(record)!;
            result.Add(account.Current.Finish(record, item, banner));
            account.Reset("", record.Id);
        }
        return result;
    }

    private sealed class AccountHistory
    {
        private readonly Dictionary<string, int> _copies = new();
        public Segment Current { get; private set; } = new("未见前一次 UP，首段仅为下限");
        public void Reset(string warning, string? previousUpId = null) => Current = new(warning, previousUpId);

        // 仅按档案中可见的获得次数估算。自选、赠送和缺失旧档案都可能使实际返还更高。
        // 规则见 https://wiki.biligame.com/ys/祈愿
        public int? Obtain(GachaRecord record, WishItem item)
        {
            if (item.Rank == "3") return 0;
            if (item.Rank is not ("4" or "5")) return null;
            int basic = item.Rank == "5" ? 10 : 2;
            if (item.Kind == "武器") return basic;
            if (item.Kind != "角色") return null;
            string key = item.Id;
            if (string.IsNullOrWhiteSpace(key))
            {
                if (string.IsNullOrWhiteSpace(record.Name)) return null;
                key = "name:" + record.Name;
            }
            int obtained = _copies[key] = _copies.GetValueOrDefault(key) + 1;
            return obtained switch { 1 => 0, <= 7 => basic, _ => item.Rank == "5" ? 25 : 5 };
        }
    }

    private sealed class Segment(string warning, string? previousUpId = null)
    {
        private readonly List<GachaRecord> _pulls = [];
        private readonly List<string> _sequence = [];
        private int _sinceGold, _lastGold, _gold, _purple, _weapon, _unknown;
        private bool _tooLong;

        public void Add(GachaRecord record, WishItem item, int? reward)
        {
            _pulls.Add(record);
            if (reward is null) _unknown++;
            else if (item.Kind == "武器") _weapon += reward.Value;
            else if (item.Rank == "5") _gold += reward.Value;
            else _purple += reward.Value;

            _sinceGold++;
            if (item.Rank != "5") return;
            _sequence.Add($"{item.Name} {_sinceGold}");
            _tooLong |= _sinceGold > HardPity;
            _lastGold = _sinceGold;
            _sinceGold = 0;
        }

        public CharacterCycle Finish(GachaRecord up, WishItem item, WishEvent banner)
        {
            int carry = _pulls.Count(r => r.GachaType != banner.Type || r.Time < banner.From.DateTime);
            string note = _tooLong ? "出金间隔超过硬保底，疑似缺少记录"
                : _sequence.Count > 2 ? "连续两次以上非 UP，疑似缺少记录" : warning;
            return new(up, item.Name, item.Id, banner.PeriodText, _pulls[0].Time,
                _pulls.Count, carry, _sequence.Count - 1, _pulls.Count - _lastGold,
                string.Join(" + ", _sequence), note, _gold, _purple, _weapon, _unknown, previousUpId);
        }
    }
}
