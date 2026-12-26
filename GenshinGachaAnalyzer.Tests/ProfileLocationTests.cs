using GenshinGachaAnalyzer.Core.Helpers;
using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public sealed class ProfileLocationTests : IDisposable
{
    readonly DirectoryInfo sandbox = Directory.CreateTempSubdirectory("MarionetteGuide-");
    string Home => Path.Combine(sandbox.FullName, "default");
    string Other => Path.Combine(sandbox.FullName, "another");
    public void Dispose() => sandbox.Delete(true);

    [Theory]
    [InlineData("gacha.db")]
    [InlineData("settings.json")]
    public void ExistingProfileSkipsWelcomeAndCannotBeReplaced(string file)
    {
        var location = new ProfileLocation(Home);
        Assert.True(location.IsNew);
        Directory.CreateDirectory(Home);
        File.WriteAllText(Path.Combine(Home, file), "");
        Assert.False(location.IsNew);
        Assert.Equal(Home, location.Resolve());
        Assert.Throws<UserFacingException>(() => location.ValidateNew(Other));
    }

    [Fact]
    public void CustomProfilePersistsAndMissingDatabaseDoesNotFallBack()
    {
        var location = new ProfileLocation(Home);
        location.ValidateNew(Other);
        Directory.CreateDirectory(Other);
        var db = Path.Combine(Other, "gacha.db");
        File.WriteAllText(db, "");
        Assert.Throws<UserFacingException>(() => location.ValidateNew(Other));
        location.Remember(Other);
        var reopened = new ProfileLocation(Home);
        Assert.False(reopened.IsNew);
        Assert.Equal(Other, reopened.Resolve());
        File.Delete(db);
        Assert.Throws<UserFacingException>(() => reopened.Resolve());
        Assert.False(reopened.IsNew);
    }

    [Fact]
    public void ExistingSettingsGetDefaultIconsAndPreserveOtherPreferences()
    {
        Directory.CreateDirectory(Home);
        var path = Path.Combine(Home, "settings.json");
        File.WriteAllText(path, """{"HideUid":true,"StyleKey":"Furina"}""");
        var service = new SettingsService(path);
        var old = service.Load();
        Assert.False(old.CompatibleIcons);
        var updated = old with { CompatibleIcons = true };
        service.Save(updated);
        Assert.Equal(updated, service.Load());
        Assert.True(updated.HideUid);
        Assert.Equal("Furina", updated.StyleKey);
    }
}
