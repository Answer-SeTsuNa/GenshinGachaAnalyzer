using Windows.Storage.Pickers;
namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    void OpenDataFolder()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(archive.Folder) { UseShellExecute = true }); }
        catch (Exception) { Run(async () => await Dialog("无法打开目录", archive.Folder)); }
    }

    UIElement Settings()
    {
        var night = new ToggleSwitch { Header = "深色外观", IsOn = dark, OnContent = "开", OffContent = "关" };
        night.Toggled += (_, _) => { dark = night.IsOn; Appearance(theme, dark); };
        var compactMode = new ToggleSwitch { Header = "始终使用紧凑侧栏", IsOn = settings.CompactSidebar, OnContent = "开", OffContent = "关" };
        compactMode.Toggled += (_, _) =>
        {
            SetSettings(settings with { CompactSidebar = compactMode.IsOn });
            compact = compactMode.IsOn || root.ActualWidth < 1260;
            Draw();
        };

        var uid = archive.Uid;
        var syncInfo = uid is null ? null : archive.Db.SyncDetails().GetValueOrDefault(uid);
        string state = uid is null ? "" : grants.Saved(uid) ? "本机已加密保存" : Connected ? "仅本次运行有效" : "未登录";
        string SyncText() => uid is null ? "当前为演示档案。通过顶部「登录米游社获取」「从游戏获取」或「导入 UIGF」建立本地档案。" :
            $"{Masked(uid)}{(string.IsNullOrWhiteSpace(syncInfo?.Server) ? "" : " · " + syncInfo!.Server)} · {state}\n" +
            $"最近来源  {syncInfo?.Source ?? "暂无"}  {syncInfo?.Outcome}\n上次成功同步  {syncInfo?.SyncedAt ?? "暂无"}  {syncInfo?.SyncSource}";
        var aliasText = Field(syncInfo?.Alias ?? "", "本地昵称，最多 24 个字符", _ => { });
        aliasText.IsEnabled = uid != null;
        var rename = ButtonOf("保存昵称", () =>
        {
            if (uid is null) return;
            Run(async () =>
            {
                string name = aliasText.Text.Trim();
                archive.Db.Rename(uid, name);
                archive.Select(uid); Draw();
                await Dialog("已保存", string.IsNullOrEmpty(name) ? "已清除本地昵称。" : "已更新本地昵称。");
            });
        });
        var checks = uid is null ? null : archive.Db.PoolChecks(uid);
        var poolSummary = uid is null ? "" : string.Join("\n\n", PoolCatalog.MainPools.Select(pool =>
            ArchiveHealth.Inspect(archive.Rows, pool, archive.Catalog, checks!.GetValueOrDefault(pool.Type)).Description));
        var accountStatus = Text(SyncText(), 14, Ink, wrap: true);
        var aliasRow = GridOf("* a", 8, aliasText, rename);
        updatePagePrivacy = () =>
        {
            accountStatus.Text = SyncText();
            aliasRow.Visibility = hide || uid is null ? Visibility.Collapsed : Visibility.Visible;
        };
        updatePagePrivacy();
        var signOut = ButtonOf("退出本机登录", Forget);
        signOut.IsEnabled = Connected;
        var account = Card(Stack(10, H2("账号与同步"), accountStatus, aliasRow,
            GridOf("* *", 6,
                ButtonOf(Connected ? "刷新当前账号" : "登录米游社获取", Connected ? () => RefreshSaved() : Login, true),
                ButtonOf("刷新全部已授权账号", RefreshAll)),
            GridOf("* *", 6,
                ButtonOf("重新登录 / 换号", Login),
                signOut),
                ButtonOf("从游戏全量核对", () => Run(async () =>
                {
                    string? path = settings.GamePath is { } saved && GachaLogService.IsGameDirectory(saved) ? saved : GachaLogService.DetectGamePath();
                    if (path == null || !GachaLogService.IsGameDirectory(path)) throw new UserFacingException("尚未找到国服游戏目录，请先在顶部「从游戏获取」选择一次。");
                    var credential = await new GachaLogService(client).ExtractCredentialAsync(path);
                    await Fetch(credential, "游戏缓存", fullScan: true);
                })),
            Note("令牌仅按选择在本机加密保存，只发给米哈游官方认证，不上传至开发者或第三方服务器，不写入档案、设置或日志。平时增量同步，全量核对会重查官方可见历史，只补缺失记录。"),
            Note(uid is null ? "尚未添加账号。" : poolSummary)), 18);

        var appearance = Card(Stack(10, H2("外观与主题"),
            GridOf("1* 1*", 12, night, compactMode),
            Row(10, Text("主题", 14, Ink, true), ThemePicker()),
            Note("主题、明暗和 UID 显示偏好保存在本机。"),
            ButtonOf("重新体验首次引导", () => { if (!busy) GoGuide(0); })), 18);

        var data = Card(Stack(10, H2("本地数据与备份"),
            Text("祈愿记录和缓存保存在下方目录。登录令牌另存于本机加密目录。", 14, Ink, true, true),
            Note(archive.Folder),
            Note("数据库为 gacha.db。修改前请先关闭已打开的木偶祈愿分析窗口。"),
            Row(6, ButtonOf("立即创建备份", Backup), ButtonOf("打开数据目录", OpenDataFolder)),
            Note("导入、游戏获取、米游社获取和清空账号前自动备份至 backups，使用 SQLite 一致性快照。")), 18);

        var game = Card(Stack(10, H2("国服游戏路径"),
            Text(settings.GamePath ?? "尚未设置，将尝试自动检测国服安装目录", 14, Ink, wrap: true),
            ButtonOf("手动指定游戏路径", () => Run(async () =>
            {
                var picker = new FolderPicker(); picker.FileTypeFilter.Add("*"); WinRT.Interop.InitializeWithWindow.Initialize(picker, Handle);
                var folder = await picker.PickSingleFolderAsync(); if (folder == null) return;
                if (!GachaLogService.IsGameDirectory(folder.Path)) throw new UserFacingException("请选择包含 YuanShen.exe 的国服游戏目录。云原神和国际服不支持。");
                SetSettings(settings with { GamePath = folder.Path }); Draw();
                await Dialog("已保存", "国服游戏路径已保存。");
            })),
            Note("选择含 YuanShen.exe 的目录。只读取日志与缓存，不修改游戏文件。")), 18);

        var catalog = Card(Stack(10, H2("卡池与物品资料"),
            Text(archive.Catalog.CoverageText, 14, Ink, true, true),
            ButtonOf("更新卡池资料", UpdateCatalog),
            Note("从官方接口与公开排期更新卡池、UP 物品与卡池图，缓存在本机。不携带账号信息。")), 18);

        var logs = Card(Stack(10, H2("诊断日志"),
            Note("记录启动、错误类型与调用位置，祈愿凭据自动隐藏；只保存在本机 logs 目录。"),
            ButtonOf("查看运行日志", () => Run(async () => await Popup("运行日志", Text(DiagnosticLog.ReadLatest(), 12, Ink, wrap: true)))),
            Note(DiagnosticLog.CurrentPath ?? Path.Combine(archive.Folder, "logs"))), 18);

        var about = Card(Stack(8, H2("关于木偶祈愿分析"),
            Text("WinUI 3 版 · 当前版本 " + typeof(Shell).Assembly.GetName().Version!.ToString(3), 16, Accent, true),
            Note("Windows / .NET 10 LTS。数据、设置与本机登录均保存在本机。"),
            Note("数据永久留存，使用 UIGF 自由迁移。不埋点，不建立在线账号体系，不支持国际服或云原神。")), 18);

        return Scroll(Stack(14, H1("设置与关于"), Note("主题、UID 隐藏与游戏路径写入本机 settings.json；本页其余内容只读取本机数据。"),
            GridOf("1* 1*", 14, Stack(14, account, data, game), Stack(14, appearance, catalog, logs, about))));
    }
}
