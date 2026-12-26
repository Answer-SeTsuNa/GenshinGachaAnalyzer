using GenshinGachaAnalyzer.Core.Models;
using GenshinGachaAnalyzer.Core.Services;

namespace GenshinGachaAnalyzer.WinUI;

// 演示记录仅在内存中使用，不写入所选目录的 gacha.db。
internal sealed class Archive
{
    public WishCatalogService Catalog { get; } = new();
    public DatabaseService Db { get; }
    public string Folder { get; }
    public string? Uid { get; private set; }
    public IReadOnlyList<GachaRecord> Rows { get; private set; } = [];
    public PoolAnalysis[] Pools { get; private set; } = [];
    public RadianceReport Radiance { get; private set; } = null!;
    public Archive(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
        Db = new(Path.Combine(folder, "gacha.db"));
        Db.Initialize();
        Select(Db.GetAccounts().FirstOrDefault()?.Uid);
    }
    public void Select(string? uid)
    {
        Uid = uid;
        Rows = uid is null ? Demo() : Db.GetRecords(uid);
        var analysis = new AnalysisService(new CatalogBannerProvider(Catalog), Catalog);
        Pools = PoolCatalog.MainPools.Select(p => analysis.Analyze(Rows, p)).ToArray();
        Radiance = RadianceHistory.Analyze(Rows, Catalog);
    }
    private List<GachaRecord> Demo()
    {
        var records = new List<GachaRecord>();
        string[] blues = ["11301", "12301", "13301", "14301", "15301"];
        foreach (var pool in PoolCatalog.MainPools)
        {
            var events = Catalog.Events.Where(e => e.Type == pool.Type && e.UpGold.Length > 0).OrderBy(e => e.From).ToList();
            int[] intervals = pool.Type switch
            {
                "301" => [76, 34, 79, 67, 82, 75, 10, 72, 38, 80, 61, 77, 24, 79, 74, 58, 76, 43, 78, 17, 73, 76],
                "302" => [66, 28, 53, 68, 62, 33],
                "500" => events.Take(3).Select((_, i) => 60 + i * 7).ToArray(),
                _ => [14, 80, 56, 82, 40, 71, 78, 67]
            };
            var chosen = events.TakeLast(intervals.Length).ToArray();
            int tail = pool.Type switch { "301" => 34, "302" => 27, "500" => 12, _ => 46 };
            for (int i = 0; i < intervals.Length; i++)
            {
                var e = chosen.ElementAtOrDefault(i);
                var start = e == null ? new DateTime(2025, 1, 1).AddMonths(i) : e.From.DateTime.Add((e.To - e.From) / 2);
                var gold = e?.UpGold[i % e.UpGold.Length] ?? new[] { "10000003", "11501", "10000041", "12501" }[i % 4];
                if (pool.Type == "301" && i % 4 == 0) gold = new[] { "10000003", "10000016", "10000041" }[(i / 4) % 3];
                for (int j = 1; j <= intervals[i] + (i == intervals.Length - 1 ? tail : 0); j++)
                {
                    string item = j == intervals[i] ? gold : j % 9 == 0 ?
                        (e?.UpPurple.Length > 0 ? e.UpPurple[(j / 9) % e.UpPurple.Length] : "10000014") : blues[j % 5];
                    var resolved = Catalog.Resolve(item);
                    records.Add(new()
                    {
                        Id = (10000000 + records.Count).ToString(),
                        Uid = "100000001",
                        GachaType = pool.Type,
                        ItemId = item,
                        RankType = resolved.Rank,
                        Name = resolved.Name,
                        ItemType = resolved.Kind,
                        Source = "演示",
                        Time = start.AddMinutes(j),
                        Count = "1"
                    });
                }
            }
        }
        return records;
    }
}
