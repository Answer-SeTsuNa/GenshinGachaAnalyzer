using GenshinGachaAnalyzer.Core.Helpers;

namespace GenshinGachaAnalyzer.Core.Services;

// A new profile can choose its home once. An unavailable drive must never
// silently switch the user to a different or empty database.
public sealed class ProfileLocation(string defaultFolder)
{
    string Pointer => Path.Combine(defaultFolder, "profile.path");
    public string DefaultFolder => defaultFolder;
    public bool IsNew => !File.Exists(Pointer) && !File.Exists(Path.Combine(defaultFolder, "gacha.db"))
        && !File.Exists(Path.Combine(defaultFolder, "settings.json"));

    static void CheckLocal(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)
            || (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed))
            throw new UserFacingException("请选择本机固定硬盘上的文件夹。");
    }

    public string Resolve()
    {
        if (!File.Exists(Pointer)) return defaultFolder;
        var path = File.ReadAllText(Pointer);
        CheckLocal(path);
        if (!File.Exists(Path.Combine(path, "gacha.db")))
            throw new UserFacingException("无法找到原来的祈愿档案。请确认存储位置可用后重试。\n" + path);
        return path;
    }

    public void ValidateNew(string path)
    {
        CheckLocal(path);
        if (!IsNew || (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any()))
            throw new UserFacingException("该位置已有文件。请选择空文件夹，以免混入其他档案。");
    }

    public void Remember(string path)
    {
        if (path == defaultFolder) return;
        CheckLocal(path);
        if (!File.Exists(Path.Combine(path, "gacha.db")) || !IsNew)
            throw new UserFacingException("无法保存档案位置，请重新确认目录。");
        Directory.CreateDirectory(defaultFolder);
        string temp = Pointer + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            File.WriteAllText(temp, path);
            File.Move(temp, Pointer);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
