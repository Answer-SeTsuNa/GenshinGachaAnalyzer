using GenshinGachaAnalyzer.Core.Models;

namespace GenshinGachaAnalyzer.Core.Services;

// Before / After 只使用截至当时的结果。两项动画、保底概率额外考虑之后的观测。
public sealed record RadianceGold(GachaRecord Record, bool? IsUp, double? CaptureProbability,
    double? GuaranteeProbability, IReadOnlyDictionary<RadianceState, double> Before,
    IReadOnlyDictionary<RadianceState, double> After, int Pulls, bool PullsKnown, bool Reliable);

public sealed record RadianceReport(IReadOnlyDictionary<RadianceState, double> States, int Pity,
    bool Reliable, string Note, IReadOnlyList<RadianceGold> Golds, bool PityKnown, bool HasConflict, bool OfficialCapture);

/// <summary>按角色池合并的时间线反推明光。官方仅公开部分保证条件，隐藏计数使用 GGanalysis 拟合模型。</summary>
public static class RadianceHistory
{
    // 内置国服排期 5.0 首期。原始记录的时间均为 UTC+8 当地时间。
    private static readonly DateTime Start = new(2024, 8, 28, 6, 0, 0);
    private static readonly Lazy<Dictionary<RadianceState, double>> Uncertain = new(LongRunPrior);
    private sealed record Observation(GachaRecord Record, bool? Up, int Pulls, bool Known, bool Gap, bool? Animation);
    private sealed record Frame(Observation Seen, Dictionary<RadianceState, double> Before,
        Dictionary<RadianceState, double> After, List<(RadianceState From, RadianceBranch Step)> Edges);

    public static RadianceReport Analyze(IEnumerable<GachaRecord> records, WishCatalogService catalog,
        IReadOnlyDictionary<string, bool>? animations = null)
    {
        var rows = records.Where(r => r.PoolType == "301").OrderBy(r => r.Time)
            .ThenBy(r => r.Id.Length).ThenBy(r => r.Id, StringComparer.Ordinal).ToArray();
        if (rows.Length > 0 && rows.Any(r => r.Uid != rows[0].Uid))
            throw new ArgumentException("明光推算一次只能使用一个 UID 的记录。", nameof(records));
        var observations = new List<Observation>();
        var golds = new List<RadianceGold>();
        bool? previousUp = null;
        int pity = 0;
        bool pityKnown = false, gap = false, unclassified = false, conflict = false;
        foreach (var row in rows)
        {
            string rank = catalog.Resolve(row).Rank;
            if (rank != "5")
            {
                if (rank is not ("3" or "4") || ++pity >= 90)
                {
                    // 未知星级可能是五星。连续 90 条非五星也无法保持原先的计数。
                    pity = 0;
                    pityKnown = false;
                    gap = true;
                    if (row.Time < Start) previousUp = null;
                }
                continue;
            }
            bool? up = catalog.IsCurrentUp(row);
            if (row.Time < Start)
            {
                // 5.0 以前的最后一个角色五星只影响大小保底，不推进明光计数。
                previousUp = up;
            }
            else
            {
                bool? animation = animations?.TryGetValue(row.Id, out bool seen) == true ? seen : null;
                observations.Add(new(row, up, pity + 1, pityKnown, gap, animation));
            }
            pityKnown = true;
            pity = 0;
            gap = false;
        }

        var initial = RadianceState.Initial with { Guaranteed = previousUp == false };
        var states = new Dictionary<RadianceState, double> { [initial] = 1 };
        bool initialAssumed = !previousUp.HasValue, usedPrior = false, inconsistent = false;
        bool reliable = !initialAssumed;
        int start = 0, lastSegment = 0;
        while (start < observations.Count)
        {
            int stop = start + 1;
            while (stop < observations.Count && !observations[stop].Gap) stop++;
            if (start > 0 || observations[start].Gap)
            {
                if (start == 0) initialAssumed = false;
                usedPrior = true;
                reliable = false;
                states = Uncertain.Value;
            }

            // 先只用游戏结果找出连续可解释的区间。若缺少开头，初态不符时允许更早已有抽卡。
            var frames = Forward(observations, start, stop, states, false);
            if (initialAssumed && start == 0 && frames.Count < stop)
            {
                initialAssumed = false;
                usedPrior = true;
                states = Uncertain.Value;
                frames = Forward(observations, start, stop, states, false);
            }
            if (frames.Count < stop - start) inconsistent = true;
            bool brokenFirstInterval = frames.Count == 0 || start > 0;
            if (frames.Count == 0)
            {
                // 例如 5.0 以前最后一金已歪，下一金仍歪。不可把矛盾当成真实的计数重置。
                usedPrior = true;
                reliable = false;
                frames = Forward(observations, start, stop, Uncertain.Value, false);
            }
            if (frames.Any(f => f.Seen.Animation.HasValue))
            {
                var marked = Forward(observations, start, start + frames.Count, frames[0].Before, true);
                if (marked.Count == frames.Count) frames = marked;
                else
                {
                    // 同一段的标记无法同时成立，避免随意选择相信哪一条。
                    conflict = true;
                    reliable = false;
                }
            }
            lastSegment = start;
            var probabilities = Smooth(frames);
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                var item = f.Seen;
                if (item.Up is null) { unclassified = true; reliable = false; }
                golds.Add(new(item.Record, item.Up, item.Up is null ? null : probabilities[i].Capture,
                    item.Up is null ? null : probabilities[i].Guarantee, f.Before, f.After,
                    item.Pulls, item.Known && !(brokenFirstInterval && i == 0), reliable));
            }
            states = frames[^1].After;
            start += frames.Count;
        }
        if (gap)
        {
            if (observations.Count == 0) initialAssumed = false;
            usedPrior = true;
            reliable = false;
            states = Uncertain.Value;
        }
        // 只认连续的三轮「非 UP → 大保底」，不能用模型预测的 100% 替代官方条件。
        bool official = !gap && golds.Count - lastSegment >= 6 &&
            golds.TakeLast(6).Select(g => g.IsUp).SequenceEqual(new bool?[] { false, true, false, true, false, true });
        var notes = new List<string>();
        if (conflict) notes.Add("动画标记与记录或模型冲突，此段按未标注计算，请核对。");
        if (inconsistent) notes.Add("出现无法连续解释的五星结果，已分段。");
        if (usedPrior) notes.Add("起点或记录存在缺口，缺口后按模型长期状态分布估计。");
        if (initialAssumed) notes.Add("缺少 5.0 前的保底依据，首段假设从初始小保底开始。");
        if (unclassified) notes.Add("部分五星 UP 身份未知，已保留所有相容分支。");
        if (!pityKnown) notes.Add($"垫抽不明，暂按可见的 {pity} 抽估计。");
        if (notes.Count == 0) notes.Add("按已保存的角色祈愿记录推算，无法从记录直接读取明光动画。");
        return new(states, pity, reliable, string.Join("", notes), golds, pityKnown, conflict, official);
    }

    private static List<Frame> Forward(List<Observation> observations, int start, int stop,
        Dictionary<RadianceState, double> states, bool applyMarks)
    {
        var frames = new List<Frame>();
        for (int i = start; i < stop; i++)
        {
            var item = observations[i];
            var next = new Dictionary<RadianceState, double>();
            var edges = new List<(RadianceState, RadianceBranch)>();
            foreach (var (state, weight) in states)
            foreach (var step in RadianceModel.Next(state))
            {
                if (item.Up is bool up && up != (step.Kind != RadianceKind.Loss)) continue;
                if (applyMarks && item.Animation is bool mark && mark != (step.Kind == RadianceKind.Capture)) continue;
                next[step.State] = next.GetValueOrDefault(step.State) + weight * step.Probability;
                edges.Add((state, step));
            }
            if (next.Count == 0) break;
            Normalize(next);
            frames.Add(new(item, states, next, edges));
            states = next;
        }
        return frames;
    }

    // 每一步缩放，避免数百个五星的联合概率下溢。同一状态可由不同事件抵达，边不能提前合并。
    private static (double Capture, double Guarantee)[] Smooth(List<Frame> frames)
    {
        var result = new (double, double)[frames.Count];
        var future = frames[^1].After.Keys.ToDictionary(s => s, _ => 1d);
        for (int i = frames.Count - 1; i >= 0; i--)
        {
            var frame = frames[i];
            var backward = new Dictionary<RadianceState, double>();
            double capture = 0, guarantee = 0, total = 0;
            foreach (var (from, step) in frame.Edges)
            {
                double likelihood = step.Probability * future.GetValueOrDefault(step.State);
                backward[from] = backward.GetValueOrDefault(from) + likelihood;
                double mass = frame.Before[from] * likelihood;
                total += mass;
                if (step.Kind == RadianceKind.Capture) capture += mass;
                if (step.Kind == RadianceKind.Guarantee) guarantee += mass;
            }
            result[i] = (capture / total, guarantee / total);
            Normalize(backward);
            future = backward;
        }
        return result;
    }

    // 当开局已不可还原，按观察任意一次角色五星前的长期状态混合，避免假定刚触发过明光。
    private static Dictionary<RadianceState, double> LongRunPrior()
    {
        var prior = new Dictionary<RadianceState, double> { [RadianceState.Initial] = 1 };
        for (int i = 0; i < 512; i++)
        {
            var next = new Dictionary<RadianceState, double>();
            foreach (var (state, weight) in prior)
            foreach (var step in RadianceModel.Next(state))
                next[step.State] = next.GetValueOrDefault(step.State) + weight * step.Probability;
            Normalize(next);
            if (next.Count == prior.Count && next.All(p => Math.Abs(p.Value - prior.GetValueOrDefault(p.Key)) < 1e-14))
                return next;
            prior = next;
        }
        return prior;
    }

    private static void Normalize(Dictionary<RadianceState, double> weights)
    {
        var total = weights.Values.Sum();
        foreach (var key in weights.Keys) weights[key] /= total;
    }
}
