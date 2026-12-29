using Microsoft.UI.Xaml.Automation;
using System.Diagnostics;

namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    static readonly Version CurrentVersion = typeof(Shell).Assembly.GetName().Version!;
    static bool IsDesktopInstallation()
    {
        var app = new DirectoryInfo(AppContext.BaseDirectory);
        if (AppPaths.HasPackageIdentity || app.Parent?.Name != "versions" || app.Parent.Parent is not { } home)
            return false;
        return File.Exists(Path.Combine(home.FullName, "Launcher.exe")) && File.Exists(Path.Combine(home.FullName, "current.json"));
    }

    UIElement UpdateControls()
    {
        var version = Text($"WinUI 3 版 · v{CurrentVersion.ToString(3)}", 16, Accent, true);
        if (AppPaths.HasPackageIdentity) return Stack(6, version, Note("此版本由 Microsoft Store 管理更新。"));
        var check = ButtonOf("检查更新", () => Run(CheckUpdatesManually));
        AutomationProperties.SetName(check, "检查更新");
        var onStartup = ThemedSwitch(settings.CheckForUpdatesAtStartup);
        AutomationProperties.SetName(onStartup, "启动时检查更新");
        onStartup.Toggled += (_, _) =>
        {
            SetSettings(settings with { CheckForUpdatesAtStartup = onStartup.IsOn });
            if (onStartup.IsOn == settings.CheckForUpdatesAtStartup) return;
            onStartup.IsOn = settings.CheckForUpdatesAtStartup;
            Run(() => Dialog("无法保存设置", "请检查档案目录的写入权限。自动检查更新的设置未改变。"));
        };
        return Stack(10, GridOf("* a", 12, version, check),
            GridOf("* a", 12, Stack(3, Text("启动时检查更新"),
                Note("每天最多查询一次 GitHub 正式版，不发送账号或祈愿记录。")), onStartup), Rule(Line));
    }

    static Task<ReleaseUpdate> LatestRelease(HttpClient http, CancellationToken token) =>
        new ReleaseUpdateService(http).CheckAsync(ReleaseUpdateService.OfficialRepository, token);

    bool manualUpdateChecked;
    async void CheckUpdatesOnStartup()
    {
        if (verify != null || guideStep >= 0 || profileError != null || AppPaths.HasPackageIdentity
            || !settings.CheckForUpdatesAtStartup) return;
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (settings.LastAutomaticUpdateCheck == today) return;
        SetSettings(settings with { LastAutomaticUpdateCheck = today });
        if (settings.LastAutomaticUpdateCheck != today) return;
        try
        {
            using var http = ReleaseInstaller.CreateClient();
            var release = await LatestRelease(http, CancellationToken.None);
            if (!root.IsLoaded || manualUpdateChecked || !settings.CheckForUpdatesAtStartup || guideStep >= 0
                || !release.IsNewerThan(CurrentVersion)) return;
            Run(() => OfferUpdate(release));
        }
        catch (Exception) { /* A background check must not interfere with startup. */ }
    }

    async Task CheckUpdatesManually()
    {
        if (verify != null) { await Dialog("检查更新", "隔离验收期间不连接 GitHub。"); return; }
        manualUpdateChecked = true;
        using var cancel = new CancellationTokenSource();
        var progress = ShowModal("正在检查更新", Stack(12, Note("正在从 GitHub 查询最新正式版…"),
            new ProgressBar { IsIndeterminate = true, Foreground = Paint(Accent) }), glyph: "\uE895", onCancel: cancel.Cancel);
        ReleaseUpdate release;
        try
        {
            using var http = ReleaseInstaller.CreateClient();
            release = await LatestRelease(http, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return; }
        catch (UserFacingException e)
        {
            progress.Close();
            await OfferReleasePage("未能检查更新", e.Message);
            return;
        }
        finally { progress.Close(); }
        if (release.IsNewerThan(CurrentVersion)) await OfferUpdate(release);
        else await Dialog("暂无更新", $"当前版本 v{CurrentVersion.ToString(3)}，GitHub 上没有更高的正式版。");
    }

    async Task OfferReleasePage(string title, string message)
    {
        if (await Dialog(title, message, "打开发布页"))
            Process.Start(new ProcessStartInfo(ReleaseUpdateService.ReleasesUrl(ReleaseUpdateService.OfficialRepository))
                { UseShellExecute = true })?.Dispose();
    }

    async Task OfferUpdate(ReleaseUpdate release)
    {
        var title = $"发现新版本 v{release.Version}";
        if (!IsDesktopInstallation())
        {
            await OfferReleasePage(title, "当前使用的是便携版。请前往发布页下载新版便携包，解压到新文件夹后打开。");
            return;
        }
        if (release.Installer is not { } installer)
        {
            await OfferReleasePage(title, "暂时无法核实安装包或校验值，已暂停应用内下载。请稍后重试。");
            return;
        }
        var prompt = ShowModal(title, Stack(8, Text($"当前版本 v{CurrentVersion.ToString(3)}  →  v{release.Version}", 15, Accent, true),
            Text("将从 GitHub 下载正式安装包，校验通过后打开安装向导。更新会保留祈愿档案和设置。", 14, Ink, wrap: true)),
            "下载并安装", "稍后", hint: $"{installer.Bytes / 1048576d:N1} MB", glyph: "\uE896");
        if (await prompt.Result != ModalResult.Primary) return;
        try { await DownloadAndLaunch(installer); }
        catch (UserFacingException e) { await OfferReleasePage("更新未完成", e.Message); }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { /* Windows prompt cancelled. */ }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            await OfferReleasePage("更新未完成", "无法保存或打开安装包。请检查磁盘空间和临时目录权限，再重新下载。");
        }
    }

    async Task DownloadAndLaunch(ReleaseInstaller installer)
    {
        var bar = new ProgressBar { Foreground = Paint(Accent), Background = Paint(Tint), Maximum = installer.Bytes };
        var label = Text("正在连接 GitHub…", 14, Ink, true);
        var progress = new Progress<long>(n =>
        {
            bar.Value = n;
            label.Text = n == installer.Bytes ? "正在校验安装包…" : $"已下载 {n / 1048576d:N1} / {installer.Bytes / 1048576d:N1} MB";
        });
        using var cancel = new CancellationTokenSource();
        using var http = ReleaseInstaller.CreateClient();
        var folder = Directory.CreateTempSubdirectory("Muou-Update-");
        var modal = ShowModal("正在下载更新", Stack(14, label, bar), closeText: "取消下载",
            hint: "取消后可以继续使用当前版本", glyph: "\uE896", onCancel: cancel.Cancel);
        string? path = null;
        try
        {
            using var file = await installer.DownloadAsync(http, folder.FullName, progress, cancel.Token);
            path = file.Name;
            cancel.Token.ThrowIfCancellationRequested();
            var wizard = Process.Start(new ProcessStartInfo(path) { WorkingDirectory = folder.FullName, UseShellExecute = true });
            if (wizard == null) throw new UserFacingException("未能打开安装向导，请稍后再试。");
            _ = CleanUpAfterInstall(wizard, path, folder);
            path = null;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally
        {
            modal.Close();
            RemoveDownload(path, folder);
        }
    }

    static async Task CleanUpAfterInstall(Process wizard, string path, DirectoryInfo folder)
    {
        using (wizard)
        {
            try { await wizard.WaitForExitAsync().ConfigureAwait(false); }
            catch (InvalidOperationException) { return; }
            RemoveDownload(path, folder);
        }
    }

    static void RemoveDownload(string? path, DirectoryInfo folder)
    {
        try { if (path != null) File.Delete(path); folder.Delete(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
