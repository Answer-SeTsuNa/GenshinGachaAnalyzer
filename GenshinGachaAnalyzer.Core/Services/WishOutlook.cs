namespace GenshinGachaAnalyzer.Core.Services;

public sealed record ForecastStep(string Label, double Weight, double Success, int Left, int Required,
    int Pity, IReadOnlyDictionary<RadianceState, double> States);

/// <summary>预算从现在起算。达到目标即停。分支是在指定位置出现第一金的条件下重新计算。</summary>
public sealed record WishOutlook(double[] Final, double[] Cost, double[] ByLosses, double NextUp,
    double NextCapture, double NextGuarantee, int PrePulls, double EarlyGold, double AfterPrePulls,
    IReadOnlyList<ForecastStep> Steps)
{
    public double Success => Final[^1];
    public double Mean => Cost.Select((p, n) => p * n).Sum();
    public int Quantile(double probability)
    {
        double sum = 0;
        for (int i = 0; i < Cost.Length; i++)
            if ((sum += Cost[i]) >= probability) return i;
        return Cost.Length - 1;
    }

    public static double AnyGold(int pity, int n)
    {
        double remaining = 1;
        for (int i = 0; i < n && remaining > 0; i++) remaining *= 1 - RadianceModel.GoldChance(pity + i);
        return 1 - remaining;
    }

    public static WishOutlook Evaluate(IReadOnlyDictionary<RadianceState,double> states, int pity,
        int target, int budget, int step, int prePulls)
    {
        if (budget < 0 || target is < 1 or > 7 || step < 1 || prePulls < 0) throw new ArgumentOutOfRangeException();
        double[] cost = [];
        var final = new double[target + 1];
        double previous = 1;
        for (int n = 1; n <= target; n++)
        {
            cost = RadianceModel.Distribution(states, pity, n);
            double reach = budget >= cost.Length - 1 ? 1 : Math.Min(previous, cost.Take(budget + 1).Sum());
            final[n-1] = previous - reach;
            previous = reach;
        }
        final[target] = previous;
        var byLosses = RadianceModel.SuccessByLosses(states, pity, target, budget);
        var groups = states.Where(s => s.Value > 0)
            .SelectMany(s => RadianceModel.Next(s.Key).Select(b => (b.Kind, b.State, P: s.Value * b.Probability)))
            .GroupBy(b => b.Kind).ToArray();
        double Probability(RadianceKind kind) => groups.FirstOrDefault(g => g.Key == kind)?.Sum(b => b.P) ?? 0;
        var steps = new List<ForecastStep>();
        if (step <= Math.Min(budget, 90 - pity))
        {
            foreach (var group in groups.OrderBy(g => g.Key))
            {
                double weight = group.Sum(b => b.P);
                if (weight <= 0) continue;
                var after = group.GroupBy(b => b.State).ToDictionary(g => g.Key, g => g.Sum(b => b.P) / weight);
                int need = group.Key == RadianceKind.Loss ? target : target - 1;
                double success = need == 0 ? 1 : RadianceModel.SuccessByLosses(after, 0, need, budget - step).Sum();
                string label = group.Key switch
                {
                    RadianceKind.Win => "普通小保底中 UP", RadianceKind.Loss => "小保底歪了",
                    RadianceKind.Guarantee => "大保底中 UP", _ => "捕获明光中 UP"
                };
                steps.Add(new(label, weight, success, budget-step, need, 0, after));
            }
        }
        int outside = Math.Min(Math.Min(90, budget), prePulls);
        return new(final, cost, byLosses, 1 - Probability(RadianceKind.Loss), Probability(RadianceKind.Capture),
            Probability(RadianceKind.Guarantee), outside, AnyGold(pity, outside),
            outside == 0 ? previous : RadianceModel.PrePullSuccess(states, pity, target, budget, outside), steps);
    }
}
