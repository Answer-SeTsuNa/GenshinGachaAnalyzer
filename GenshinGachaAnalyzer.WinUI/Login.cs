using QRCoder;
using GenshinGachaAnalyzer.Core.Helpers;

namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(20) };
    readonly MiyousheLoginService login;
    readonly MiyousheAuthorizations grants;
    WishCatalogUpdateService catalogUpdate = null!;
    bool Connected => archive.Uid is string id && RecordValidator.IsChineseUid(id) && grants.Available(id);
    string Masked(string uid) => hide ? "•••••••••" : uid;
    void TryNoteSync(string? uid, string source, string outcome, bool success, MiyousheGameRole? role = null)
    {
        if (uid is null || !RecordValidator.IsChineseUid(uid)) return;
        try { if (archive.Db.GetAccounts().Any(a => a.Uid == uid)) archive.Db.NoteSync(uid, source, outcome, success, role); }
        catch (Exception) { }
    }
    static async Task<BitmapImage> ImageFor(string url)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        using var qr = new PngByteQRCode(data);
        using var bytes = new MemoryStream(qr.GetGraphic(8));
        using var stream = bytes.AsRandomAccessStream();
        var bitmap = new BitmapImage();
        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }
    async Task<MiyousheSession?> Scan()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token = cancel.Token;
        var code = await login.CreateQrAsync(token);
        var status = Text("请用米游社 App 扫码并确认登录", 14, Sub);
        var dialog = new ContentDialog
        {
            Title = "登录米游社",
            Content = Stack(14, new Image { Width = 220, Height = 220, Source = await ImageFor(code.Url) }, status),
            CloseButtonText = "取消",
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.RequestedTheme
        };
        dialog.Closed += (_, _) => cancel.Cancel();
        var pending = dialog.ShowAsync().AsTask();
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(2000, token);
                var next = await login.PollQrAsync(code, token);
                token.ThrowIfCancellationRequested();
                if (next.Session != null) return next.Session;
                if (next.Status == "Expired") break;
                if (next.Status == "Scanned") status.Text = "扫码成功，请在手机上确认登录";
            }
        }
        catch (OperationCanceledException) when (pending.IsCompleted) { return null; }
        finally { if (!pending.IsCompleted) dialog.Hide(); await pending; }
        throw new UserFacingException("二维码已过期，请重新扫码。");
    }
    void Login() => Run(async () =>
    {
        var session = await Scan();
        if (session == null) return;
        var roles = await login.GetRolesAsync(session, default);
        if (roles.Count == 0) throw new UserFacingException("未找到绑定的原神国服角色。");
        int index = 0;
        var picker = Choose(roles.Select(r => r.Display).ToArray(), 0, n => index = n);
        var remember = new CheckBox { Content = "在这台电脑上记住登录", IsChecked = true };
        var dlg = new ContentDialog
        {
            Title = "选择要同步的 UID",
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.RequestedTheme,
            PrimaryButtonText = "确认并同步",
            CloseButtonText = "取消",
            Content = Stack(8, picker, remember, Text("登录凭据仅在本机加密保存，只用于请求米哈游官方接口，不会写入档案、设置或日志。取消勾选时只保留本次运行有效，并移除该 UID 以前保存的登录。", 13, Sub, wrap: true))
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;
        var role = roles[index];
        await Task.Run(archive.Db.CreateBackup);
        archive.Db.Insert([], [new AccountSeed(role.Uid, "zh-cn")]);
        TryNoteSync(role.Uid, "米游社", "已确认角色", false, role);
        grants.Accept(new(session, role, remember.IsChecked == true));
        archive.Select(role.Uid); Draw();
        await RefreshAccount(role.Uid, backedUp: true);
    });
    async Task<bool> RefreshAccount(string id, bool fullScan = false, bool batch = false, bool backedUp = false)
    {
        try
        {
            var (role, credential) = await grants.RenewAsync(id, default);
            return await Fetch(credential, "米游社", id, fullScan, batch, backedUp, role) is not null;
        }
        catch (LoginExpiredException)
        {
            TryNoteSync(id, "米游社", "授权已过期，请重新登录", false);
            if (!batch) Draw();
            throw;
        }
    }
    void RefreshSaved(bool fullScan = false)
    {
        if (Connected && archive.Uid is string id) Run(() => RefreshAccount(id, fullScan));
    }
    void RefreshAll() => Run(async () =>
    {
        var accounts = archive.Db.GetAccounts().Where(a => grants.Available(a.Uid)).Select(a => a.Uid).ToArray();
        if (accounts.Length == 0) { await Dialog("没有可刷新的账号", "请先登录米游社获取，并勾选在这台电脑上记住登录。"); return; }
        string? original = archive.Uid;
        await Task.Run(archive.Db.CreateBackup);
        var errors = new List<string>();
        int completed = 0;
        foreach (string id in accounts)
        {
            try
            {
                if (!await RefreshAccount(id, batch: true, backedUp: true))
                {
                    errors.Add("已停止同步，剩余账号未刷新。");
                    break;
                }
                completed++;
            }
            catch (Exception error) when (error is not OperationCanceledException) { errors.Add($"{Masked(id)} {ErrorMessages.Readable(error)}"); }
        }
        var remaining = archive.Db.GetAccounts();
        archive.Select(original is null || remaining.Any(a => a.Uid == original) ? original : remaining.FirstOrDefault()?.Uid);
        Navigate(0);
        await Dialog("刷新全部已授权账号", $"已完成 {completed}/{accounts.Length} 个账号" +
            (errors.Count > 0 ? "。\n" + string.Join("\n", errors) : "。"));
    });
    void Forget() => Run(async () =>
    {
        if (archive.Uid is string uid && await Dialog("退出本机登录", $"仅移除本机保存的 UID {Masked(uid)} 米游社登录凭据，保留所有祈愿记录。", "移除"))
        {
            grants.Forget(uid); Draw();
        }
    });
    Task<CatalogSnapshot>? catalogDownload;
    CatalogSnapshot? pendingCatalog;
    DateTimeOffset lastCheck;
    Task<CatalogSnapshot> DownloadCatalog()
    {
        if (catalogDownload is { IsCompleted: false }) return catalogDownload;
        lastCheck = DateTimeOffset.UtcNow;
        return catalogDownload = catalogUpdate.DownloadAsync(archive.Catalog, default);
    }
    async void CheckCatalog()
    {
        if (verify != null || busy || pendingCatalog != null) return;
        var now = DateTimeOffset.UtcNow;
        bool missing = archive.Catalog.CoveredThrough < now || archive.Catalog.Events.Any(e =>
            e.From <= now && now < e.To && e.BannerFile is null);
        var interval = missing ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(6);
        if (now - lastCheck < TimeSpan.FromMinutes(15) || now - archive.Catalog.UpdatedAt < interval) return;
        try
        {
            var fresh = await DownloadCatalog();
            // 在下次切页时使用新资料，避免打断正在填写的计划或重置滚动位置。
            if (fresh.CheckedAt != archive.Catalog.UpdatedAt) pendingCatalog = fresh;
        }
        catch (Exception error) { DiagnosticLog.Error("自动检查卡池资料失败，继续使用本地资料", error); }
    }
    void ApplyCatalog(CatalogSnapshot fresh)
    {
        pendingCatalog = null;
        archive.Catalog.Apply(fresh);
        archive.Select(archive.Uid);
    }
    void UpdateCatalog() => Run(async () =>
    {
        ApplyCatalog(pendingCatalog ?? await DownloadCatalog());
        Draw();
        await Dialog("卡池资料已更新", archive.Catalog.CoverageText);
    });
    async Task<FetchResult?> Fetch(GachaCredential credential, string source, string? noteUid = null,
        bool fullScan = false, bool batch = false, bool backedUp = false, MiyousheGameRole? role = null)
    {
        if (!backedUp) await Task.Run(archive.Db.CreateBackup);
        string mode = fullScan ? "全量核对" : "增量同步";
        string? fetchedUid = noteUid ?? credential.ExpectedUid;
        var label = Text("正在同步祈愿记录…", 14, Sub);
        var progress = new Progress<FetchProgress>(x => label.Text = $"{mode} · {x.Pool} · 第 {x.Page} 页 · 已读取 {x.Fetched:N0} 条 · 已保存新增 {x.Saved:N0} 条");
        var dialog = new ContentDialog { Title = fullScan ? "全量核对祈愿记录" : "获取祈愿记录", Content = label, CloseButtonText = "停止同步", XamlRoot = root.XamlRoot, RequestedTheme = root.RequestedTheme };
        using var cancel = new CancellationTokenSource();
        dialog.Closed += (_, _) => cancel.Cancel();
        var pending = dialog.ShowAsync().AsTask();
        FetchResult? result = null;
        try
        {
            result = await new GachaLogService(client).FetchAsync(credential, archive.Db, progress, cancel.Token,
                async uid => { fetchedUid = uid; }, fullScan);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            TryNoteSync(fetchedUid, source, "已取消", false, role);
            return null;
        }
        catch (Exception error)
        {
            string outcome = error is LoginExpiredException ? "授权已过期，请重新登录" : mode + "未完成：" + ErrorMessages.Readable(error);
            TryNoteSync(fetchedUid, source, outcome, false, role);
            DiagnosticLog.Error("获取祈愿记录失败", error);
            throw;
        }
        finally
        {
            if (!pending.IsCompleted) dialog.Hide();
            await pending;
            if (!batch)
            {
                string? target = result?.Uid ?? fetchedUid ?? archive.Uid;
                archive.Select(archive.Db.GetAccounts().Any(a => a.Uid == target) ? target : archive.Uid);
                pool = 0; Navigate(0);
            }
        }
        if (result is not null)
        {
            string outcome = result.Fetched == 0 ? $"{mode}完成 · 接口返回 0 条"
                : $"{mode}完成 · 新增 {result.Added:N0} · 跳过 {result.Duplicates:N0} · 冲突 {result.ConflictIds.Count:N0}";
            TryNoteSync(result.Uid ?? fetchedUid, source, outcome, true, role);
            if (!batch)
            {
                string details = result.ConflictIds.Count > 0
                    ? "\n\n" + string.Join("\n", result.Details.Take(3).Select(d => $"{d.Id}：{d.Reason}\n{string.Join("；", d.Differences.Select(f => $"{f.Field} 已有={f.Existing ?? "未提供"} 本次={f.Incoming ?? "未提供"}"))}"))
                    : "";
                await Dialog("获取完成", (result.Fetched == 0 ? "官方接口未返回可查询记录，本地记录未改动。" : outcome) +
                    (result.LogWarning ?? "") + details);
            }
        }
        return result;
    }
}
