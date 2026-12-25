using GenshinGachaAnalyzer.Core.Models;

namespace GenshinGachaAnalyzer.Core.Services;

public sealed record ArchiveHealth(string Description, string Warning)
{
    // 记录 ID 不连续属正常情况。仅使用已知保底规则、返回结果与排期作提示。
    public static ArchiveHealth Inspect(IEnumerable<GachaRecord> source, PoolDefinition pool, WishCatalogService catalog, PoolCheck? check)
    {
        var rows = source.Where(r => r.PoolType == pool.Type).OrderBy(r => r.Time)
            .ThenBy(r => r.Id.Length).ThenBy(r => r.Id, StringComparer.Ordinal).Select(catalog.ForAnalysis).ToArray();
        var warnings = new List<string>();
        if (check?.Pending == true) warnings.Add("同步中断");
        if (check?.Conflicts == true) warnings.Add("记录冲突");
        bool gap = false, unknown = false, mismatch = false, lost = false;
        int pulls = 0;
        foreach (var row in rows)
        {
            if (row.RankType is not ("3" or "4" or "5"))
            {
                unknown = true;
                lost = false;
                pulls = 0;
                continue;
            }
            if (row.RankType != "5")
            {
                if (++pulls >= pool.HardPity) gap = true;
                continue;
            }
            pulls = 0;
            if (pool.Type != "301") continue;
            mismatch |= catalog.HasTypeMismatch(row);
            bool? up = catalog.IsCurrentUp(row);
            if (lost && up == false) gap = true;
            lost = up == false;
        }
        if (gap) warnings.Add("保底异常，疑似缺记录");
        if (mismatch) warnings.Add("池号与排期不符");
        if (unknown) warnings.Add("有未知星级");
        string warning = string.Join(" · ", warnings);
        string range = rows.Length == 0 ? "暂无记录" : $"最早 ID {rows[0].Id}  →  最新 ID {rows[^1].Id}";
        string state = check?.CheckedAt is { } time ? $"上次核对 {time}" : "暂无核对时间";
        return new($"{pool.Name}  ·  {rows.Length:N0} 抽  ·  {state}\n{range}" +
            (warning.Length > 0 ? "\n⚠ " + warning : ""), warning);
    }
}
