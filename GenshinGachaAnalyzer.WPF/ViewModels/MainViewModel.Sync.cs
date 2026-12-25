using System.Windows.Input;
using GenshinGachaAnalyzer.Core.Helpers;
using GenshinGachaAnalyzer.Core.Models;
using GenshinGachaAnalyzer.Core.Services;
using GenshinGachaAnalyzer.WPF.Infrastructure;

namespace GenshinGachaAnalyzer.WPF.ViewModels;

public sealed partial class MainViewModel
{
    private readonly MiyousheAuthorizations _auths;
    private Dictionary<string, SyncInfo> _sync = [];
    private Dictionary<string, string> _warnings = [];
    private string[] _retryUids = [];
    private string _aliasEditor = "";
    private bool Authorized => SelectedAccount?.Uid is { } uid && _auths.Available(uid);
    public string CurrentRefreshLabel => Authorized ? "↻ 刷新祈愿记录" : "登录米游社获取";
    public string? OtherArchive { get; }
    public bool HasOtherArchive => OtherArchive is not null;
    public string MigrationHint => $"检测到另一版本的本地档案。请在原版本导出 UIGF，再在此导入。登录授权需重新确认。\n{OtherArchive}";
    public string AliasEditor { get => _aliasEditor; set => Set(ref _aliasEditor, value); }
    public IReadOnlyList<string> PoolSummaries { get; private set; } = [];
    public string SyncSummary
    {
        get
        {
            if (SelectedAccount?.Uid is not { } uid) return "尚未添加账号，可通过米游社登录获取。";
            var info = _sync.GetValueOrDefault(uid);
            string state = _auths.Saved(uid) ? "本机已加密保存" : Authorized ? "仅本次运行有效" : "未登录";
            string identity = HideUid ? UidText : string.Join(" · ", new[] { uid, info?.Nickname, info?.Server }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return $"{identity} · {state}\n最近来源  {info?.Source ?? "暂无"}  {info?.Outcome}\n上次成功同步  {info?.SyncedAt ?? "暂无"}  {info?.SyncSource}";
        }
    }

    public ICommand CurrentRefreshCommand { get; private set; } = null!;
    public ICommand RefreshAllCommand { get; private set; } = null!;
    public ICommand FullMiyousheCommand { get; private set; } = null!;
    public ICommand ForgetLoginCommand { get; private set; } = null!;
    public ICommand RenameCommand { get; private set; } = null!;

    private void InitializeSyncCommands()
    {
        bool Ready() => _databaseReady && !IsBusy;
        CurrentRefreshCommand = new AsyncCommand(() => CurrentAsync(false), ReportError, Ready);
        FullMiyousheCommand = new AsyncCommand(() => CurrentAsync(true), ReportError, Ready);
        RefreshAllCommand = new AsyncCommand(() => RunAsync(() => BatchAsync(
            _accounts.Select(a => a.Uid).Where(_auths.Available).ToArray())), ReportError,
            () => Ready() && _accounts.Any(a => _auths.Available(a.Uid)));
        ForgetLoginCommand = new AsyncCommand(() => RunAsync(async () =>
        {
            string uid = SelectedAccount!.Uid!;
            _auths.Forget(uid);
            CanRetry = false;
            await LoadSyncAsync(uid);
            Status = "已退出该账号的本机登录，祈愿记录已保留。";
        }), ReportError, () => Ready() && Authorized);
        RenameCommand = new AsyncCommand(() => RunAsync(async () =>
        {
            var uid = SelectedAccount!.Uid!;
            _database.Rename(uid, AliasEditor);
            await RefreshAsync(uid);
            Status = "已更新本地昵称。";
        }), ReportError, () => Ready() && SelectedAccount?.Uid is not null);
    }

    private async Task LoadSyncAsync(string? uid)
    {
        AliasEditor = uid is null ? "" : _sync.GetValueOrDefault(uid)?.Alias ?? "";
        Raise(nameof(SyncSummary));
        Raise(nameof(CurrentRefreshLabel));
        var records = _records;
        var checks = uid is null ? [] : await Task.Run(() => _database.PoolChecks(uid));
        var health = await Task.Run(() => PoolCatalog.MainPools.ToDictionary(p => p.Type,
            p => ArchiveHealth.Inspect(records, p, Catalog, checks.GetValueOrDefault(p.Type))));
        _warnings = health.ToDictionary(pair => pair.Key, pair => pair.Value.Warning);
        PoolSummaries = health.Values.Select(s => s.Description).ToArray();
        Raise(nameof(PoolSummaries));
    }

    private Task CurrentAsync(bool fullScan) => Authorized
        ? RunAsync(() => FetchAsync(false, mysUid: SelectedAccount!.Uid, fullScan: fullScan))
        : FetchMiyousheAsync(false, fullScan, SelectedAccount?.Uid);

    private async Task FetchMiyousheAsync(bool addingAccount, bool fullScan = false, string? requiredUid = null)
    {
        var grant = await Dialogs.ChooseMiyousheGrantAsync();
        if (grant is null) return;
        if (requiredUid is not null && requiredUid != grant.Role.Uid)
            throw new UserFacingException("登录角色与当前 UID 不同，未保存授权。请通过「添加新账号」或「重新登录 / 换号」切换。");
        await RunAsync(async () =>
        {
            string uid = grant.Role.Uid;
            CanRetry = false;
            await Task.Run(_database.CreateBackup);
            if (!_sync.ContainsKey(uid)) _database.Insert([], [new AccountSeed(uid, "zh-cn")]);
            _database.NoteSync(uid, "米游社", "已确认角色", false, grant.Role);
            try { _auths.Accept(grant); }
            catch { await RefreshAsync(uid); throw; }
            await FetchAsync(addingAccount, mysUid: uid, fullScan: fullScan, backedUp: true);
        });
    }

    private Task RetrySyncAsync() => _retryUids.Length > 1 ? BatchAsync(_retryUids)
        : FetchAsync(_retryAddingAccount, mysUid: _retryUids.FirstOrDefault(), fullScan: _retryFullScan);

    private async Task BatchAsync(string[] uids)
    {
        string? original = SelectedAccount?.Uid;
        var failed = new List<string>();
        var errors = new List<string>();
        int completed = 0;
        CanRetry = false;
        try
        {
            await Task.Run(_database.CreateBackup);
            foreach (string uid in uids)
            {
                _cancellation!.Token.ThrowIfCancellationRequested();
                try { await FetchAsync(false, mysUid: uid, batch: true, backedUp: true); completed++; }
                catch (Exception ex) when (!_cancellation.IsCancellationRequested)
                {
                    if (_auths.Available(uid)) failed.Add(uid);
                    errors.Add($"{Masked(uid)} {ErrorMessages.Readable(ex)}");
                }
            }
        }
        finally
        {
            _retryUids = failed.ToArray();
            CanRetry = failed.Count > 0;
            await RefreshAsync(original);
        }
        HasError = errors.Count > 0;
        Status = $"已刷新 {completed}/{uids.Length} 个授权账号" + (HasError ? " · " + string.Join(" · ", errors) : "。");
    }

    private string Masked(string uid) => HideUid ? uid[..^4] + "****" : uid;
    private async Task FetchAsync(bool addingAccount, GachaCredential? pastedCredential = null,
        string? mysUid = null, bool fullScan = false, bool batch = false, bool backedUp = false)
    {
        _retryAddingAccount = addingAccount;
        _retryFullScan = fullScan;
        _retryUids = mysUid is null ? [] : [mysUid];
        CanRetry = false;
        var token = _cancellation!.Token;
        string source = mysUid != null ? "米游社" : pastedCredential != null ? "国服链接" : "游戏缓存";
        string mode = fullScan ? "全量核对" : "增量同步";
        string? fetchedUid = mysUid;
        MiyousheGameRole? role = null;
        try
        {
            Status = $"正在通过{source}获取…";
            var credential = pastedCredential;
            if (mysUid is not null) (role, credential) = await _auths.RenewAsync(mysUid, token);
            else if (credential is null)
            {
                var path = _settings.GamePath ?? await Task.Run(GachaLogService.DetectGamePath);
                if (path is null)
                {
                    Dialogs.Explain("未检测到国服游戏", "请手动选择含 YuanShen.exe 的安装目录。也可通过米游社获取或导入 UIGF。");
                    path = ChooseGamePath();
                    if (path is null) { Status = "尚未选择游戏路径。"; CanRetry = true; return; }
                }
                credential = await _gacha.ExtractCredentialAsync(path, token);
            }
            if (!backedUp) await Task.Run(_database.CreateBackup);
            var progress = new Progress<FetchProgress>(p => Status = (fetchedUid is null ? "" : $"UID {Masked(fetchedUid)} · ") +
                $"{mode} · {p.Pool} · 第 {p.Page} 页 · 已核对 {p.Fetched:N0} 条 · 已保存新增 {p.Saved:N0} 条");
            Task<FetchResult> Fetch(GachaCredential key) => _gacha.FetchAsync(key, _database, progress, token, async uid =>
            {
                fetchedUid = uid;
                if (!batch && SelectedAccount?.Uid != uid) await RefreshAsync(uid);
            }, fullScan);
            FetchResult result;
            try { result = await Fetch(credential); }
            catch (AuthKeyExpiredException) when (mysUid is not null)
            {
                (role, credential) = await _auths.RenewAsync(mysUid, token);
                try { result = await Fetch(credential); }
                catch (AuthKeyExpiredException)
                {
                    throw new UserFacingException("米游社重新申请的祈愿查询授权仍无效。请稍后重试，或在设置中重新登录米游社。本机登录和已有记录均已保留。");
                }
            }
            catch (AuthKeyExpiredException) when (pastedCredential != null)
            {
                throw new UserFacingException("粘贴的祈愿链接已失效。请点击 URL 粘贴新的国服祈愿链接，或通过米游社刷新。");
            }
            fetchedUid = result.Uid ?? fetchedUid;
            string outcome = result.Fetched == 0 ? $"{mode}完成 · 接口返回 0 条" : $"{mode}完成 · 新增 {result.Added:N0} · 跳过 {result.Duplicates:N0} · 冲突 {result.ConflictIds.Count:N0}";
            if (fetchedUid != null) _database.NoteSync(fetchedUid, source, outcome, true, role);
            DiagnosticLog.Info($"{source} · {outcome}");
            if (!batch) await RefreshAsync(fetchedUid);
            Status = result.Fetched == 0 ? "官方接口未返回可查询记录，本地记录未改动。" : $"UID {Masked(fetchedUid!)} · {outcome}";
            if (!batch && (result.ConflictIds.Count > 0 || result.LogWarning is not null))
                Dialogs.ShowWriteResult(new(result.Added, result.Duplicates, result.ConflictIds)
                { Details = result.Details, LogPath = result.LogPath, LogWarning = result.LogWarning });
        }
        catch (Exception ex)
        {
            string outcome = ex is LoginExpiredException ? "授权已过期，请重新登录" : token.IsCancellationRequested ? "已取消" : mode + "未完成";
            if (fetchedUid != null) _database.NoteSync(fetchedUid, source, outcome, false, role);
            DiagnosticLog.Info($"{source} · {outcome} · {ex.GetType().Name}");
            if (!batch)
            {
                CanRetry = pastedCredential is null && (mysUid is null || _auths.Available(mysUid));
                await RefreshAsync(fetchedUid);
            }
            throw;
        }
    }
}
