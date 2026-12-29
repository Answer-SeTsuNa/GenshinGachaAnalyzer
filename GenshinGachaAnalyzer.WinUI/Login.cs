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
    ModalHandle ShowLoginCode(Action cancel, out Action<BitmapImage> display, out Action scanned)
    {
        var status = Centered("正在获取二维码…", 14, Ink);
        var frame = Box(new ProgressRing { IsActive = true, Foreground = Paint(Accent) }, Raised, 12);
        frame.Width = frame.Height = 212;
        frame.HorizontalAlignment = H.Center;
        display = image =>
        {
            frame.Background = Paint("FFFFFF");
            frame.Child = new Image { Source = image };
            status.Text = "请用米游社 App 扫码并确认登录";
        };
        scanned = () => status.Text = "扫码成功，请在手机上确认登录";
        return ShowModal("登录米游社", Stack(14, frame, status), hint: "请勿将二维码分享给他人",
            glyph: "\uE721", width: 400, onCancel: cancel);
    }
    async Task<MiyousheSession?> Scan()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var token = cancel.Token;
        var dialog = ShowLoginCode(cancel.Cancel, out var display, out var scanned);
        try
        {
            var code = await login.CreateQrAsync(token);
            var image = await ImageFor(code.Url);
            token.ThrowIfCancellationRequested();
            display(image);
            while (true)
            {
                await Task.Delay(2000, token);
                var next = await login.PollQrAsync(code, token);
                token.ThrowIfCancellationRequested();
                if (next.Session != null) return next.Session;
                if (next.Status == "Expired") break;
                if (next.Status == "Scanned") scanned();
            }
        }
        catch (OperationCanceledException) when (dialog.Result.IsCompleted) { return null; }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
        finally { dialog.Close(); }
        throw new UserFacingException("二维码已过期，请重新扫码。");
    }
    async Task<(MiyousheGameRole Role, bool Remember)?> ChooseLoginRole(IReadOnlyList<MiyousheGameRole> roles)
    {
        int index = 0;
        var picker = Choose(roles.Select(r => $"UID {r.Uid}").ToArray(), 0, n => index = n);
        var remember = new CheckBox { Content = "在这台电脑上记住登录", IsChecked = true };
        var dlg = ShowModal("选择要同步的 UID", Stack(10, picker, remember,
            Text("登录凭据仅在本机加密保存，只用于访问米哈游官方接口。取消勾选后，登录仅本次有效，并会移除这个 UID 之前保存的凭据。", 13, Sub, wrap: true)),
            "确认并同步", glyph: "\uE77B", initialFocus: picker);
        if (await dlg.Result != ModalResult.Primary) return null;
        return (roles[index], remember.IsChecked == true);
    }
    void Login() => Run(async () =>
    {
        var session = await Scan();
        if (session == null) return;
        var roles = await login.GetRolesAsync(session, default);
        if (roles.Count == 0) throw new UserFacingException("未找到绑定的原神国服角色。");
        if (await ChooseLoginRole(roles) is not { } selection) return;
        var (role, remember) = selection;
        await Task.Run(archive.Db.CreateBackup);
        archive.Db.Insert([], [new AccountSeed(role.Uid, "zh-cn")]);
        TryNoteSync(role.Uid, "米游社", "已确认角色", false, role);
        grants.Accept(new(session, role, remember));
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
    Border SyncCounters(params (string Label, TextBlock Value)[] items)
    {
        var grid = Equal(0, items.Select(item => Stack(3, item.Value, Centered(item.Label, 12, Sub))).ToArray());
        return Box(grid, Raised, 12, 14);
    }

    ModalHandle ShowSyncProgress(string mode, Action stop, out Action<FetchProgress> update)
    {
        var poolName = Text("正在连接祈愿记录服务…", 14, Ink, true, true);
        var pageNumber = Note("");
        var fetched = Centered("0", 23, Ink, true);
        var saved = Centered("0", 23, Accent, true);
        update = x =>
        {
            poolName.Text = x.Pool;
            pageNumber.Text = $"第 {x.Page:N0} 页";
            fetched.Text = x.Fetched.ToString("N0");
            saved.Text = x.Saved.ToString("N0");
        };
        var bar = new ProgressBar { IsIndeterminate = true, Foreground = Paint(Accent), Background = Paint(Tint) };
        var content = Stack(12, Columns("* a", poolName, pageNumber), bar,
            SyncCounters(("已读取", fetched), ("新增并保存", saved)));
        return ShowModal("正在同步祈愿记录", content, closeText: "停止同步",
            hint: $"{mode} · 停止后保留已保存的记录", glyph: "\uE895", onCancel: stop);
    }

    ModalHandle ShowSyncResult(string mode, FetchResult result)
    {
        bool conflict = result.ConflictIds.Count > 0;
        bool warning = conflict || !string.IsNullOrEmpty(result.LogWarning);
        string title = conflict ? "部分记录有冲突" : result.Fetched == 0 ? "暂无可查询记录" :
            result.Added == 0 ? "没有新记录" : $"新增 {result.Added:N0} 条祈愿记录";
        string summary = result.Fetched == 0 ? "官方接口没有返回记录，本地档案未改动。" :
            conflict ? "冲突记录已跳过，保留了本地数据。" :
            result.Added == 0 ? $"本次读取的 {result.Fetched:N0} 条记录都已在本地，无需重复保存。" :
            $"本次读取了 {result.Fetched:N0} 条记录，新增记录已保存到本地。";
        var content = Stack(14, Text(summary, 14, Ink, wrap: true));
        if (result.Fetched != 0)
            content.Children.Add(SyncCounters(("新增", Centered($"{result.Added:N0}", 23, Accent, true)),
                ("已有", Centered($"{result.Duplicates:N0}", 23, Ink, true)),
                ("冲突", Centered($"{result.ConflictIds.Count:N0}", 23, conflict ? Gold : Ink, true))));
        if (!string.IsNullOrEmpty(result.LogWarning)) content.Children.Add(Note(result.LogWarning));
        foreach (var item in result.Details.Take(3))
            content.Children.Add(Note($"{item.Id} · {item.Reason}\n{item.DetailText}"));
        return ShowModal(title, content, closeText: "完成", hint: mode, glyph: warning ? "\uE7BA" : "\uE73E");
    }

    async Task<FetchResult?> Fetch(GachaCredential credential, string source, string? noteUid = null,
        bool fullScan = false, bool batch = false, bool backedUp = false, MiyousheGameRole? role = null)
    {
        if (!backedUp) await Task.Run(archive.Db.CreateBackup);
        string mode = fullScan ? "全量核对" : "增量同步";
        string? fetchedUid = noteUid ?? credential.ExpectedUid;
        using var cancel = new CancellationTokenSource();
        var dialog = ShowSyncProgress(mode, cancel.Cancel, out var update);
        var progress = new Progress<FetchProgress>(update);
        FetchResult? result = null;
        try
        {
            result = await new GachaLogService(client).FetchAsync(credential, archive.Db, progress, cancel.Token,
                uid => { fetchedUid = uid; return Task.CompletedTask; }, fullScan);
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
            dialog.Close();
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
            if (!batch) await ShowSyncResult(mode, result).Result;
        }
        return result;
    }
}
