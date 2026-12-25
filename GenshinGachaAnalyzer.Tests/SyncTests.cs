using GenshinGachaAnalyzer.Core.Helpers;
using GenshinGachaAnalyzer.Core.Models;
using GenshinGachaAnalyzer.Core.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public sealed class SyncTests
{
    [Fact]
    public void UpgradesExistingArchiveAndKeepsSuccessSeparateFromLatestAttempt()
    {
        using var store = new TestDatabase();
        var db = store.Database;
        var row = TestData.Record();
        db.Insert([row]);
        using (var connection = new SqliteConnection($"Data Source={db.DatabasePath};Pooling=false"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DROP TABLE account_sync; DROP TABLE pool_checks; DROP TABLE fetch_checkpoints;";
            command.ExecuteNonQuery();
        }
        db.Initialize();
        db.Initialize();
        Assert.Equal(row, Assert.Single(db.GetRecords(row.Uid)));
        Assert.Null(db.SyncDetails()[row.Uid].SyncedAt);
        db.Rename(row.Uid, " 本地名 ");
        db.NoteSync(row.Uid, "米游社", "成功", true, new(row.Uid, "cn_gf01", "官方名", "天空岛"));
        db.NoteSync(row.Uid, "游戏缓存", "失败", false);
        var info = db.SyncDetails()[row.Uid];
        Assert.Equal("本地名", info.Alias);
        Assert.Equal("官方名", info.Nickname);
        Assert.Equal("天空岛", info.Server);
        Assert.Equal("游戏缓存", info.Source);
        Assert.Equal("米游社", info.SyncSource);
        Assert.NotNull(info.SyncedAt);
        Assert.Throws<UserFacingException>(() => db.NoteSync(row.Uid, "米游社", "失败", false, new("200000001","cn_gf01","合成","天空岛")));
        Assert.Throws<IOException>(() => db.ClearAccount(row.Uid, beforeCommit: () => throw new IOException()));
        Assert.Equal(row, Assert.Single(db.GetRecords(row.Uid)));
        db.ClearAccount(row.Uid);
        Assert.Empty(db.SyncDetails());
    }

    [Fact]
    public void DetectsOtherChannelWithoutOpeningOrCopyingIt()
    {
        using var store = new TestDatabase();
        var root = store.DirectoryPath;
        Assert.Null(AppPaths.OtherArchive(false, root, root));
        string path = Path.Combine(AppPaths.ResolveDataDirectory(true, root, root), "gacha.db");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "synthetic marker");
        Assert.Equal(path, AppPaths.OtherArchive(false, root, root));
        Assert.Equal("synthetic marker", File.ReadAllText(path));
        Assert.False(Directory.Exists(AppPaths.ResolveDataDirectory(false, root, root)));
    }

    [Fact]
    public void SparseIdsAreNormalButMissingGuaranteedGoldIsFlagged()
    {
        var pool = PoolCatalog.MainPools[0];
        var catalog = new WishCatalogService();
        var rows = Enumerable.Range(1, 90).Select(i => TestData.Record((1000*i).ToString(), i%2==0?"301":"400")).ToArray();
        Assert.Empty(ArchiveHealth.Inspect(rows.Take(89), pool, catalog, null).Warning);
        var state = ArchiveHealth.Inspect(rows, pool, catalog, new(true, true, null));
        Assert.Contains("疑似缺记录", state.Warning);
        Assert.Contains("同步中断", state.Warning);
        Assert.Contains("记录冲突", state.Warning);
        Assert.Null(new AnalysisService(new CatalogBannerProvider(catalog), catalog).Analyze(rows, pool).Pity);
    }
}
