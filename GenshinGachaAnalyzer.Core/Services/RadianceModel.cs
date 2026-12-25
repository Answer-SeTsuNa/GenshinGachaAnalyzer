namespace GenshinGachaAnalyzer.Core.Services;

/// <summary>当前角色祈愿的模型状态。两个计数器是推断值，游戏记录没有这两个字段。</summary>
public readonly record struct RadianceState(int A, int B, bool Guaranteed)
{
    public static RadianceState Initial => new(1, 3, false);
    public static RadianceState Reset => Initial;
}

public enum RadianceKind { Win, Loss, Capture, Guarantee }
public readonly record struct RadianceBranch(RadianceState State, double Probability, RadianceKind Kind);

/// <summary>
/// 5.0 起的角色双池，共享五星保底。采用 GGanalysis 双计数器猜想和软保底拟合，不能据此确认动画。
/// 官方说明 https://www.hoyolab.com/article/32168979
/// 参考参数 https://github.com/OneBST/GGanalysis/blob/32b748ae25e13f6d5a5d11029d00f33305603607/GGanalysis/games/genshin_impact/gacha_model.py
/// </summary>
public static class RadianceModel
{
    private const int HardPity = 90;
    private const int MaxTargets = 7;

    /// <summary>已连续 pity 抽没有五星时，下一抽获得五星的模型概率。</summary>
    public static double GoldChance(int pity)
    {
        if (pity is < 0 or >= HardPity) throw new ArgumentOutOfRangeException(nameof(pity));
        return pity == HardPity - 1 ? 1 : .006 + .06 * Math.Max(0, pity - 72);
    }

    /// <summary>已确定本次出五星，枚举所有非零概率的结果和出金后的状态。</summary>
    public static IReadOnlyList<RadianceBranch> Next(RadianceState state)
    {
        if (state.A is < 0 or > 3 || state.B is < 0 or > 12)
            throw new ArgumentOutOfRangeException(nameof(state));
        if (state.Guaranteed)
            return [new(state with { Guaranteed = false }, 1, RadianceKind.Guarantee)];

        double capture = state.A == 3 ? 1 : state.B switch
        {
            <= 5 => 0, 6 => .01, 7 => .05, 8 => .25, 9 => .99, _ => 1
        };
        var reset = new RadianceBranch(RadianceState.Reset, capture, RadianceKind.Capture);
        if (capture == 1) return [reset];

        double half = (1 - capture) / 2;
        var win = new RadianceBranch(new(Math.Max(0, state.A - 1), Math.Max(0, state.B - 2), false), half, RadianceKind.Win);
        var loss = new RadianceBranch(new(state.A + 1, state.B + 3, true), half, RadianceKind.Loss);
        return capture == 0 ? [win, loss] : [win, loss, reset];
    }

    /// <summary>
    /// 第 target 个目标 UP 恰在第 i 抽到手的概率，索引 0 保留，末索引为模型内可能的最大抽数。
    /// intervening[i] 是第 i+1 个目标到手后、下一目标周期开始前穿插的其他五星是否 UP。
    /// 这些五星作为观测条件参与推算，但其抽数不计入目标成本。目标开局的垫抽由调用者决定是否纳入。
    /// </summary>
    public static double[] Distribution(IReadOnlyDictionary<RadianceState, double> states, int pity, int target,
        IReadOnlyList<IReadOnlyList<bool>>? intervening = null)
    {
        var first = WaitForGold(pity);
        var counts = GoldCounts(states, target, intervening);
        // 首金受已垫抽数影响。其余五星均从零起算，与歪、明光、保底结果独立，可先混合再卷积。
        var rest = new double[FreshGoldSums[counts.Length - 2].Length];
        for (int n = target; n < counts.Length; n++)
        {
            if (counts[n] == 0) continue;
            var cost = FreshGoldSums[n - 1];
            for (int i = 0; i < cost.Length; i++) rest[i] += counts[n] * cost[i];
        }
        return Convolve(rest, first);
    }

    /// <summary>预算内达成目标且期间恰好歪 i 次的联合概率。各路径之和为总达标概率。</summary>
    public static double[] SuccessByLosses(IReadOnlyDictionary<RadianceState, double> states, int pity, int target, int budget)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var first = WaitForGold(pity);
        var counts = GoldCounts(states, target, null);
        var success = new double[target + 1];
        for (int n = target; n < counts.Length; n++)
        {
            if (counts[n] == 0 || n > budget) continue;
            for (int i = Math.Min(first.Length - 1, budget); i > 0; i--)
                success[n - target] += counts[n] * first[i] * GoldCdf(n - 1, budget - i);
        }
        return success;
    }

    /// <summary>
    /// 总预算 budget 中先花 prePulls 抽在另一个共享保底的角色池。切池前获得的 UP 不计入目标。
    /// 垫池抽到任何五星都会重置五星保底，并按其结果改变大小保底和计数器。
    /// </summary>
    public static double PrePullSuccess(IReadOnlyDictionary<RadianceState, double> states, int pity, int target, int budget, int prePulls)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        if (prePulls is < 0 or > HardPity || prePulls > budget) throw new ArgumentOutOfRangeException(nameof(prePulls));
        if (prePulls == 0) return SuccessByLosses(states, pity, target, budget).Sum();
        var first = WaitForGold(pity);
        var needed = GoldCounts(states, target, null);
        if (budget - prePulls < target) return 0;

        // 按切池前恰好出 k 个五星分类。第 k+1 金必须落在切池后，且是目标池第一金。
        // 由第 k 金的时刻和下一金的等待分布联合求解，避免垫池后错误地从 0 重新计算水位。
        int last = Math.Min(budget, prePulls + HardPity);
        var fresh = FreshGoldSums[1];
        IReadOnlyDictionary<RadianceState, double> after = states;
        double success = 0;
        var arrival = first;
        for (int k = 0; k <= prePulls; k++)
        {
            for (int i = prePulls + 1; i <= last && i < arrival.Length; i++)
            {
                if (arrival[i] == 0) continue;
                for (int n = target; n < needed.Length; n++)
                    success += arrival[i] * needed[n] * GoldCdf(n - 1, budget - i);
            }
            if (k == prePulls) break;
            // 仅延伸最后一金仍在垫池内的路径。各金的时刻与其 UP 结果相互独立。
            var nextArrival = new double[last + 1];
            for (int i = k + 1; i <= prePulls && i < arrival.Length; i++)
            {
                if (arrival[i] == 0) continue;
                for (int j = 1; j <= HardPity && i + j <= last; j++)
                    nextArrival[i + j] += arrival[i] * fresh[j];
            }
            arrival = nextArrival;
            var next = new Dictionary<RadianceState, double>();
            foreach (var (state, weight) in after)
            {
                if (weight == 0) continue;
                foreach (var branch in Next(state))
                    next[branch.State] = next.GetValueOrDefault(branch.State) + weight * branch.Probability;
            }
            after = next;
            needed = GoldCounts(after, target, null);
        }
        return Math.Clamp(success, 0, 1);
    }

    // 状态与目标花费不可拆开。穿插的观测结果会反过来改变前一目标各条路径的权重。
    private readonly record struct Path(RadianceState State, int Golds);
    private static double[] GoldCounts(IReadOnlyDictionary<RadianceState, double> states, int target,
        IReadOnlyList<IReadOnlyList<bool>>? intervening)
    {
        if (target is < 1 or > MaxTargets) throw new ArgumentOutOfRangeException(nameof(target));
        double total = states.Values.Sum();
        if (states.Values.Any(x => x < 0) || !(total > 0) || !double.IsFinite(total))
            throw new ArgumentException("请提供有效的初始状态权重。", nameof(states));
        if (intervening is null || intervening.Count == 0)
        {
            var result = new double[2 * target + 1];
            foreach (var (state, weight) in states)
            {
                if (!GoldsPerTarget[target].TryGetValue(state, out var dist)) throw new ArgumentOutOfRangeException(nameof(states));
                for (int n = target; n < result.Length; n++) result[n] += weight / total * dist[n];
            }
            return result[..(Array.FindLastIndex(result, x => x > 0) + 1)];
        }
        var current = states.Where(p => p.Value > 0).ToDictionary(p => new Path(p.Key, 0), p => p.Value / total);
        for (int i = 0; i < target; i++)
        {
            var next = new Dictionary<Path, double>();
            foreach (var (path, weight) in current)
            foreach (var branch in Next(path.State))
            {
                // 歪后还需要一个大保底。该金只清除保证标记，计数器不变。
                var key = new Path(branch.State with { Guaranteed = false }, path.Golds + (branch.Kind == RadianceKind.Loss ? 2 : 1));
                next[key] = next.GetValueOrDefault(key) + weight * branch.Probability;
            }
            current = next;
            if (i + 1 == target || i >= intervening.Count) continue;
            foreach (bool up in intervening[i])
            {
                var filtered = new Dictionary<Path, double>();
                foreach (var (path, weight) in current)
                foreach (var branch in Next(path.State))
                {
                    if ((branch.Kind != RadianceKind.Loss) != up) continue;
                    var key = path with { State = branch.State };
                    filtered[key] = filtered.GetValueOrDefault(key) + weight * branch.Probability;
                }
                double evidence = filtered.Values.Sum();
                if (evidence <= 0) throw new InvalidOperationException("穿插的五星结果与模型状态矛盾，请核对记录。");
                foreach (var key in filtered.Keys) filtered[key] /= evidence;
                current = filtered;
            }
        }
        var counts = new double[current.Keys.Max(path => path.Golds) + 1];
        double mass = current.Values.Sum();
        foreach (var (path, weight) in current) counts[path.Golds] += weight / mass;
        return counts;
    }

    private static double[] WaitForGold(int pity)
    {
        if (pity is < 0 or >= HardPity) throw new ArgumentOutOfRangeException(nameof(pity));
        var result = new double[HardPity - pity + 1];
        double survival = 1;
        for (int i = 1; i < result.Length; i++)
        {
            result[i] = survival * GoldChance(pity + i - 1);
            survival -= result[i];
        }
        return result;
    }

    private static readonly double[][] FreshGoldSums = BuildGoldSums();
    private static readonly double[][] GoldCumulative = FreshGoldSums.Select(pmf =>
    {
        double sum = 0;
        return pmf.Select(p => sum += p).ToArray();
    }).ToArray();
    private static double GoldCdf(int count, int draws)
    {
        var cdf = GoldCumulative[count];
        return draws >= cdf.Length - 1 ? 1 : cdf[draws];
    }

    // 预算与垫池试算复用无穿插目标的状态转移表。按目标数递推，表只需构造一次。
    private static readonly Dictionary<RadianceState, double[]>[] GoldsPerTarget = BuildTargetTable();
    private static Dictionary<RadianceState, double[]>[] BuildTargetTable()
    {
        var table = new Dictionary<RadianceState, double[]>[MaxTargets + 1];
        for (int count = 0; count <= MaxTargets; count++)
        {
            table[count] = [];
            for (int a = 0; a <= 3; a++)
            for (int b = 0; b <= 12; b++)
            for (int guaranteed = 0; guaranteed <= 1; guaranteed++)
            {
                var state = new RadianceState(a, b, guaranteed == 1);
                var dist = new double[count * 2 + 1];
                table[count][state] = dist;
                if (count == 0)
                {
                    dist[0] = 1;
                    continue;
                }
                foreach (var branch in Next(state))
                {
                    var remaining = table[count - 1][branch.State with { Guaranteed = false }];
                    int cost = branch.Kind == RadianceKind.Loss ? 2 : 1;
                    for (int n = 0; n < remaining.Length; n++) dist[n + cost] += branch.Probability * remaining[n];
                }
            }
        }
        return table;
    }

    private static double[][] BuildGoldSums()
    {
        var costs = new double[MaxTargets * 2][];
        costs[0] = [1];
        costs[1] = WaitForGold(0);
        for (int i = 2; i < costs.Length; i++) costs[i] = Convolve(costs[i - 1], costs[1]);
        return costs;
    }

    private static double[] Convolve(double[] left, double[] right)
    {
        var result = new double[left.Length + right.Length - 1];
        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] == 0) continue;
            for (int j = 0; j < right.Length; j++) result[i + j] += left[i] * right[j];
        }
        return result;
    }
}
