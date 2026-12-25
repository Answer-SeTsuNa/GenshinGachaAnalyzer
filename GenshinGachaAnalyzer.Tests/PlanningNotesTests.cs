using GenshinGachaAnalyzer.Core.Helpers;
using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public class PlanningNotesTests
{
    [Fact]
    public void NotesAndPlanBelongToOneUidAndDoNotChangeRecords()
    {
        using var test = new TestDatabase();
        var db = test.Database;
        var first = TestData.Record("10", "400", "5");
        var other = TestData.Record("11", "301", "5", "200000002");
        db.Insert([first, other]);
        var plan = new SavedWishPlan("10000140", 6, 230, "10");
        db.SavePlan(first.Uid, plan);
        db.NoteAnimation(first.Uid, "10", false);
        Assert.Throws<UserFacingException>(() => db.NoteAnimation(other.Uid, "10", true));
        Assert.Equal(plan, new DatabaseService(db.DatabasePath).LoadPlan(first.Uid));
        Assert.Null(db.LoadPlan(other.Uid));
        Assert.False(db.AnimationNotes(first.Uid)["10"]);
        db.NoteAnimation(first.Uid, "10", true);
        Assert.True(db.AnimationNotes(first.Uid)["10"]);
        Assert.Equal(first, db.GetRecords(first.Uid).Single());
        db.NoteAnimation(first.Uid, "10", null);
        Assert.Empty(db.AnimationNotes(first.Uid));
        db.NoteAnimation(first.Uid, "10", true);
        db.NoteAnimation(other.Uid, "11", true);
        db.ClearAccount(first.Uid);
        Assert.Null(db.LoadPlan(first.Uid));
        Assert.Empty(db.AnimationNotes(first.Uid));
        Assert.True(db.AnimationNotes(other.Uid)["11"]);
    }
}
