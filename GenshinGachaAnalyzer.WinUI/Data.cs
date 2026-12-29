using Windows.Storage.Pickers;
using GenshinGachaAnalyzer.Core.Helpers;

namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    nint Handle => WinRT.Interop.WindowNative.GetWindowHandle(this);
    async Task<bool> Dialog(string title, string message, string? ok = null)
    {
        string glyph = title switch
        {
            "操作未完成" or "无法打开档案" or "无法保存设置" or "无法选择目录" => "\uE7BA",
            "备份完成" or "导出完成" or "导入完成" or "已清空账号" or "卡池资料已更新" => "\uE73E",
            _ => "\uE946"
        };
        var body = Text(message, 14, Ink, wrap: true);
        body.IsTextSelectionEnabled = true;
        body.LineHeight = 23;
        var modal = ShowModal(title, body, ok, ok == null ? "知道了" : "取消", glyph: glyph);
        return await modal.Result == ModalResult.Primary || ok == null;
    }
    ProgressRing? busyIndicator;
    async void Run(Func<Task> task)
    {
        if (busy || activeModal != null || switchRequested) return;
        busy = true;
        var ring = new ProgressRing { Width = 26, Height = 26, IsActive = true, HorizontalAlignment = H.Center, VerticalAlignment = Top, Margin = new(0, 8, 0, 0) };
        busyIndicator = ring;
        root.Children.Add(ring);
        try { await task(); }
        catch (UserFacingException e) { await Dialog("操作未完成", e.Message); }
        catch (Exception e) { await Dialog("操作未完成", ErrorMessages.Readable(e)); }
        finally
        {
            busy = false;
            busyIndicator = null;
            if (ring.Parent == root) root.Children.Remove(ring);
            FinishVersionSwitch();
        }
    }
    void Import() => Run(async () =>
    {
        var picker = new FileOpenPicker(); picker.FileTypeFilter.Add(".json");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, Handle);
        var file = await picker.PickSingleFileAsync(); if (file == null) return;
        var parsed = await Task.Run(() => new UigfService().PreflightAsync(file.Path));
        if (parsed.Records.Count == 0) { await Dialog("没有记录", "所选文件没有原神祈愿记录。"); return; }
        if (!await Dialog("导入 UIGF", $"发现 {parsed.Accounts.Count} 个账号，共 {parsed.Records.Count:N0} 条记录。重复记录会跳过，原有记录不会被覆盖。写入前会先创建数据库备份。" + string.Join(" ", parsed.Warnings.Take(2)), "导入")) return;
        await Task.Run(archive.Db.CreateBackup);
        var report = await Task.Run(() => archive.Db.Insert(parsed.Records, parsed.Accounts));
        foreach (var account in parsed.Accounts) TryNoteSync(account.Uid, "UIGF 导入", "已导入", false);
        archive.Select(parsed.Records[0].Uid); pool = 0; Navigate(0);
        await Dialog("导入完成", $"新增 {report.Added} 条，重复 {report.Duplicates} 条，冲突 {report.Conflicts} 条。" +
            (report.LogPath is { } log ? $"\n冲突与写入记录：{log}" : "") + (report.LogWarning ?? ""));
    });
    void Sync() => Run(async () =>
    {
        string? path = settings.GamePath is { } saved && GachaLogService.IsGameDirectory(saved) ? saved : GachaLogService.DetectGamePath();
        if (path == null)
        {
            var picker = new FolderPicker(); picker.FileTypeFilter.Add("*"); WinRT.Interop.InitializeWithWindow.Initialize(picker, Handle);
            var folder = await picker.PickSingleFolderAsync(); if (folder == null) return;
            path = folder.Path;
        }
        if (!GachaLogService.IsGameDirectory(path)) throw new UserFacingException("请选择包含 YuanShen.exe 的国服游戏目录。云原神和国际服不支持。");
        SetSettings(settings with { GamePath = path });
        var credential = await new GachaLogService(client).ExtractCredentialAsync(path);
        await Fetch(credential, "游戏缓存");
    });
    void Export() => Run(async () =>
    {
        if (archive.Uid is not string uid) return;
        var picker = new FileSavePicker { SuggestedFileName = "UIGF-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") };
        WinRT.Interop.InitializeWithWindow.Initialize(picker, Handle);
        picker.FileTypeChoices.Add("UIGF 4.1 (.json)", new List<string> { ".json" });
        var file = await picker.PickSaveFileAsync(); if (file == null) return;
        await Task.Run(() => new UigfService().ExportAsync(file.Path, archive.Db.Snapshot([uid])));
        await Dialog("导出完成", $"UID {uid} 的记录已导出为 UIGF v4.1：{file.Path}");
    });
}
