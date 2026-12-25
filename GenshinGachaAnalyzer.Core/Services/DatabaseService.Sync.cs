using GenshinGachaAnalyzer.Core.Helpers;
using GenshinGachaAnalyzer.Core.Models;

namespace GenshinGachaAnalyzer.Core.Services;

public sealed record SyncInfo(string? Alias, string? Nickname, string? Server, string? Source, string? SyncedAt, string? SyncSource, string? Outcome);
public sealed record PoolCheck(bool Pending, bool Conflicts, string? CheckedAt);

public sealed partial class DatabaseService
{
    public Dictionary<string, SyncInfo> SyncDetails()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT a.uid,a.nickname,s.official_name,s.server,s.source,s.synced_at,s.sync_source,s.outcome
            FROM accounts a LEFT JOIN account_sync s ON a.uid=s.uid
            """;
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<string, SyncInfo>();
        while (reader.Read()) result.Add(reader.GetString(0), new(NullableString(reader,1), NullableString(reader,2),
            NullableString(reader,3), NullableString(reader,4), NullableString(reader,5), NullableString(reader,6), NullableString(reader,7)));
        return result;
    }

    public Dictionary<string, PoolCheck> PoolChecks(string uid)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT pool,pending,conflicts,checked_at FROM pool_checks WHERE uid=$uid";
        cmd.Parameters.AddWithValue("$uid",uid);
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<string, PoolCheck>();
        while (reader.Read()) result.Add(reader.GetString(0), new(reader.GetBoolean(1),reader.GetBoolean(2),NullableString(reader,3)));
        return result;
    }

    // 只有确定本次所属 UID 后才记空池回执。空页无法证明旧的中断或冲突已经解决。
    internal void NoteEmptyPools(string uid, IEnumerable<string> pools)
    {
        using var db = Open();
        using var transaction = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            INSERT INTO pool_checks(uid,pool,pending,checked_at)
            SELECT $uid,$pool,0,datetime('now','+8 hours') WHERE EXISTS (SELECT 1 FROM accounts WHERE uid=$uid)
            ON CONFLICT(uid,pool) DO UPDATE SET checked_at=excluded.checked_at WHERE pending=0;
            """;
        cmd.Parameters.AddWithValue("$uid",uid);
        var pool = cmd.Parameters.AddWithValue("$pool","");
        foreach (var type in pools)
        {
            pool.Value = type;
            cmd.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void Rename(string uid, string name)
    {
        name = name.Trim();
        if (name.Length > 24 || name.Any(char.IsControl)) throw new UserFacingException("本地昵称最多 24 个字符。");
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "UPDATE accounts SET nickname=nullif($name,'') WHERE uid=$uid";
        cmd.Parameters.AddWithValue("$uid", uid);
        cmd.Parameters.AddWithValue("$name", name);
        if (cmd.ExecuteNonQuery() != 1) throw new UserFacingException("账号已不存在。");
    }

    // 回执独立于不可变抽卡记录，写入时间和成功同步时间分开保存。
    public void NoteSync(string uid, string source, string outcome, bool success, MiyousheGameRole? role = null)
    {
        if (!RecordValidator.IsChineseUid(uid) || role != null && role.Uid != uid)
            throw new UserFacingException("授权和档案账号不一致。");
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO account_sync(uid,official_name,server,source,synced_at,sync_source,outcome)
            SELECT $uid,$name,$server,$source,CASE WHEN $ok THEN datetime('now','+8 hours') END,
                CASE WHEN $ok THEN $source END,$outcome WHERE EXISTS (SELECT 1 FROM accounts WHERE uid=$uid)
            ON CONFLICT(uid) DO UPDATE SET
                official_name=coalesce(excluded.official_name,official_name),server=coalesce(excluded.server,server),
                source=excluded.source,synced_at=coalesce(excluded.synced_at,synced_at),
                sync_source=coalesce(excluded.sync_source,sync_source),outcome=excluded.outcome;
            """;
        cmd.Parameters.AddWithValue("$uid",uid);
        cmd.Parameters.AddWithValue("$name",(object?)role?.Nickname ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$server",(object?)role?.RegionName ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$source",source);
        cmd.Parameters.AddWithValue("$ok",success);
        cmd.Parameters.AddWithValue("$outcome",outcome);
        cmd.ExecuteNonQuery();
    }
}
