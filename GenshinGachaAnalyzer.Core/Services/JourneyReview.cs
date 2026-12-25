namespace GenshinGachaAnalyzer.Core.Services;

public sealed record JourneyPoint(CharacterCycle Cycle, int Copy, int Cumulative,
    double? Expected, double? AtMost, double? AtLeast, bool AssumedStart);

public sealed record JourneyReview(IReadOnlyList<JourneyPoint> Points)
{
    public int Pulls => Points[^1].Cumulative;
    public int Golds => Points.Sum(p => p.Cycle.GoldCount);
    public int Lost => Points.Sum(p => p.Cycle.Lost);
    public int LossPulls => Points.Sum(p => p.Cycle.LossPulls);
    public int Carry => Points.Sum(p => p.Cycle.Carry);
    public int Glitter => Points.Sum(p => p.Cycle.Glitter);
    public bool Reliable => Points.All(p => p.Cycle.Reliable);
    public double Net => Pulls - Glitter / 5d;
    public double Discount => 10d * Net / Pulls;

    // 只取选定角色各自的周期成本。穿插的其他角色不增加成本，仍延续其明光状态。
    public static JourneyReview Build(IReadOnlyList<CharacterCycle> history, RadianceReport report,
        string itemId, int from = 0, int count = 7)
    {
        var selected = history.Where(c => c.ItemId == itemId).Take(7).Skip(from).Take(count).ToArray();
        if (from < 0 || count < 1 || selected.Length == 0) throw new ArgumentOutOfRangeException();
        var positions = report.Golds.Select((g, i) => (g.Record.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var intervening = new List<IReadOnlyList<bool>>();
        var points = new List<JourneyPoint>();
        IReadOnlyDictionary<RadianceState,double>? before = null;
        bool eligible = true, assumed = false;
        int total = 0, last = -1;
        foreach (var c in selected)
        {
            total += c.Pulls;
            double? mean = null, atMost = null, atLeast = null;
            int end = positions.GetValueOrDefault(c.Up.Id, -1);
            int first = end - c.Lost;
            eligible &= c.Reliable && first >= 0 && c.Start >= new DateTime(2024,8,28,6,0,0);
            if (eligible)
            {
                var gold = report.Golds[first];
                before ??= gold.Before;
                assumed |= !gold.Reliable;
                if (last >= 0)
                {
                    var between = report.Golds.Skip(last + 1).Take(first - last - 1).ToArray();
                    eligible &= between.All(g => g.IsUp.HasValue && g.PullsKnown);
                    intervening.Add(between.Select(g => g.IsUp == true).ToArray());
                }
                if (eligible)
                {
                    try
                    {
                        var pmf = RadianceModel.Distribution(before, 0, points.Count + 1, intervening);
                        mean = pmf.Select((p, n) => p*n).Sum();
                        atMost = Math.Clamp(pmf.Take(total+1).Sum(), 0, 1);
                        atLeast = Math.Clamp(pmf.Skip(total).Sum(), 0, 1);
                    }
                    catch (InvalidOperationException) { eligible = false; }
                }
            }
            last = end;
            points.Add(new(c, from + points.Count, total, mean, atMost, atLeast, assumed));
        }
        return new(points);
    }
}
