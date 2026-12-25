using GenshinGachaAnalyzer.Core.Helpers;

namespace GenshinGachaAnalyzer.Core.Services;

public sealed record SavedWishPlan(string ItemId, int Goal, int Budget, string LastRecord);

public sealed partial class DatabaseService
{
    public Dictionary<string, bool> AnimationNotes(string uid)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT record_id,observed FROM radiance_notes WHERE uid=$uid";
        cmd.Parameters.AddWithValue("$uid", uid);
        using var reader = cmd.ExecuteReader();
        var result = new Dictionary<string, bool>();
        while (reader.Read()) result.Add(reader.GetString(0), reader.GetBoolean(1));
        return result;
    }

    public void NoteAnimation(string uid, string id, bool? observed)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.Parameters.AddWithValue("$uid", uid);
        cmd.Parameters.AddWithValue("$id", id);
        if (observed is null)
            cmd.CommandText = "DELETE FROM radiance_notes WHERE uid=$uid AND record_id=$id";
        else
        {
            cmd.CommandText = """
                INSERT INTO radiance_notes(uid,record_id,observed)
                SELECT uid,id,$seen FROM records WHERE uid=$uid AND id=$id AND gacha_type IN ('301','400')
                  AND (rank_type IS NULL OR rank_type='5')
                ON CONFLICT(uid,record_id) DO UPDATE SET observed=excluded.observed
                """;
            cmd.Parameters.AddWithValue("$seen", observed.Value);
        }
        if (cmd.ExecuteNonQuery() == 0 && observed.HasValue)
            throw new UserFacingException("无法在此账号找到对应的角色祈愿五星。");
    }

    public SavedWishPlan? LoadPlan(string uid)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT item_id,goal,budget,last_record FROM wish_plans WHERE uid=$uid";
        cmd.Parameters.AddWithValue("$uid", uid);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read() || reader.GetInt32(1) is < 0 or > 6 || reader.GetInt32(2) is < 0 or > 9999) return null;
        return new(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3));
    }

    public void SavePlan(string uid, SavedWishPlan? plan)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.Parameters.AddWithValue("$uid", uid);
        if (plan is null) cmd.CommandText = "DELETE FROM wish_plans WHERE uid=$uid";
        else
        {
            if (plan.Goal is < 0 or > 6 || plan.Budget is < 0 or > 9999)
                throw new UserFacingException("请核对目标命座与预算。");
            cmd.CommandText = """
                INSERT INTO wish_plans(uid,item_id,goal,budget,last_record) VALUES($uid,$item,$goal,$budget,$last)
                ON CONFLICT(uid) DO UPDATE SET item_id=$item,goal=$goal,budget=$budget,last_record=$last
                """;
            cmd.Parameters.AddWithValue("$item", plan.ItemId);
            cmd.Parameters.AddWithValue("$goal", plan.Goal);
            cmd.Parameters.AddWithValue("$budget", plan.Budget);
            cmd.Parameters.AddWithValue("$last", plan.LastRecord);
        }
        cmd.ExecuteNonQuery();
    }
}
