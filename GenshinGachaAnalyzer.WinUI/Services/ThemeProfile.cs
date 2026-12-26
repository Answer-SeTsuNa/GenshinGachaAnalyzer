namespace GenshinGachaAnalyzer.WinUI.Services;

public sealed record ThemeColors(string Canvas, string Surface, string Raised, string Ink, string Accent);

// A contrasting fabric / porcelain pair can swap roles on a dark canvas.
public sealed record ThemeProfile(string Key, string Name, string? Element, string Portrait,
    string ButtonFill, string ButtonInk, string Trim, ThemeColors Light, ThemeColors Dark, bool ReverseButtonAtNight = false)
{
    public override string ToString() => Name;
    public ThemeColors Palette(bool night) => night ? Dark : Light;

    public static ThemeProfile FromKey(string key)
    {
        // The former standalone ice theme now shares Ayaka's palette.
        if (key == "Empress") key = "Ayaka";
        return All.FirstOrDefault(t => t.Key == key) ?? All[0];
    }

    public static IReadOnlyList<ThemeProfile> All { get; } = [
        // Source images, sample coordinates and color roles are in docs/THEME_SOURCES.md.
        new("Gear", "木偶", null, "10000133.png", "252530", "F5EBD8", "B99A64",
            new("ECE5D9", "FFFCF6", "F3EDE3", "252530", "695033"),
            new("181719", "282529", "373337", "FAF6EE", "E7CE9E"), ReverseButtonAtNight: true),
        new("Ayaka", "神里绫华", "cryo", "10000002.png", "8DCEEF", "22255F", "EA7C9C",
            new("E1EFFB", "F9FCFF", "E7F2FC", "22255F", "374990"),
            new("101D2D", "1A2C40", "293F57", "EFF3F7", "8DCEEF")),
        new("Klee", "可莉", "pyro", "10000029.png", "C0300D", "FFFFFF", "F1F0DE",
            new("F5EBDD", "FFFDF6", "F5EBDB", "3A211E", "A0301B"),
            new("231613", "36221D", "49302A", "FFF9EC", "FFC49E")),
        new("Zhongli", "钟离", "geo", "10000030.png", "FFBF22", "24201D", "7C624B",
            new("F0EBE1", "FFFCF5", "F3EDDF", "24201D", "754A0A"),
            new("191614", "24201D", "39312B", "FFF7EA", "FFBF22")),
        new("Furina", "芙芙", "hydro", "10000089.png", "4245B6", "FFFFFF", "8CBDF7",
            new("E4EDFF", "FCFDFF", "E8F0FF", "10154C", "153CB9"),
            new("080F2A", "101D42", "1C3060", "FCFDFF", "8CBDF7")),
        new("Varesa", "牛牛", "electro", "10000111.png", "FFB7BB", "363135", "2F797C",
            new("FBEDEE", "FFFCF9", "FBECEC", "363135", "206461"),
            new("211E21", "302B2E", "413D40", "FFF6F5", "7FE3D5"))
    ];
}
