using System.Net;
using System.Net.Http;
using System.Windows.Input;
using GenshinGachaAnalyzer.Core.Services;
using GenshinGachaAnalyzer.WPF.ViewModels;
using GenshinGachaAnalyzer.WPF.Views;

namespace GenshinGachaAnalyzer.WPF.Infrastructure;

internal static partial class UiVerifier
{
    private static async Task VerifyAuthorizedSyncAsync(MainWindow window, MainViewModel original, string output)
    {
        var root = Path.Combine(output, "sync-test");
        Directory.CreateDirectory(root);
        var db = new DatabaseService(Path.Combine(root, "gacha.db"));
        const string first = "100000001", second = "200000002";
        var roles = new[] { new MiyousheGameRole(first,"cn_gf01","测试旅行者","天空岛"), new(second,"cn_gf01","合成账号二","天空岛") };
        int keyCount = 0, pulls = 0;
        bool failNext = false;
        int expiredKeys = 0;
        string uid = first;
        using var login = new HttpClient(new SyntheticFetchHandler(() =>
        {
            if (failNext) { failNext = false; return new(HttpStatusCode.Forbidden); }
            return new(HttpStatusCode.OK) { Content = new StringContent(
                """{"retcode":0,"data":{"list":[{"game_uid":"100000001","region":"cn_gf01","nickname":"测试旅行者","region_name":"天空岛"},{"game_uid":"200000002","region":"cn_gf01","nickname":"合成账号二","region_name":"天空岛"}],"authkey":"SYNTHETIC_KEY_ONLY"}}""") };
        }));
        using var client = new HttpClient(new SyncHandler(request =>
        {
            if (request.Headers.Contains("Cookie")) throw new InvalidOperationException("祈愿查询携带登录 Cookie");
            string query = request.RequestUri!.Query;
            pulls++;
            if (expiredKeys > 0) { expiredKeys--; return """{"retcode":-100}"""; }
            if (!query.Contains("gacha_type=301&") || !query.Contains("end_id=0")) return """{"retcode":0,"data":{"list":[]}}""";
            keyCount++;
            return System.Text.Json.JsonSerializer.Serialize(new { retcode=0, data=new { region="cn_gf01", list=new[]{
                new { uid, id=uid, gacha_type="400", item_id="10000140", rank_type="5", time="2026-09-25 12:00:00" } } } });
        }));
        var dialogs = new SyntheticFetchDialogs();
        MainViewModel Create() => new(db, new(), new(new CatalogBannerProvider()), new(client),
            new(Path.Combine(root, "settings.json")), dialogs, null, authorizations: new(Path.Combine(root, "sessions"), new(login)));
        var target = Create();
        async Task Run(ICommand command, bool error = false)
        {
            if (!command.CanExecute(null)) throw new InvalidOperationException("同步命令未启用。");
            command.Execute(null);
            for (int i=0; target.IsBusy && i<500; i++) await Task.Delay(20);
            if (target.IsBusy || target.HasError != error) throw new InvalidOperationException("同步命令结果不符：" + target.Status);
        }
        try
        {
            window.DataContext = target;
            await target.InitializeAsync();
            dialogs.NextGrant = new(new("123","SYNTHETIC_SYNC_ONLY"),roles[0],true);
            await Run(target.CurrentRefreshCommand);
            if (db.GetRecords(first).Count != 1) throw new InvalidOperationException("初次获取未写入。");
            dialogs.NextGrant = null;
            target = Create();
            window.DataContext = target;
            await target.InitializeAsync();
            if (target.CurrentRefreshLabel != "↻ 刷新祈愿记录") throw new InvalidOperationException("重启未恢复登录。");
            pulls = 0;
            await Run(target.CurrentRefreshCommand);
            if (pulls != 4) throw new InvalidOperationException("增量同步未在首个已知页停止。");
            pulls = 0;
            expiredKeys = 1;
            await Run(target.FullMiyousheCommand);
            if (pulls != 6 || keyCount != 3) throw new InvalidOperationException("授权重试或全量核对未完成。");
            expiredKeys = 3;
            await Run(target.CurrentRefreshCommand, true);
            if (expiredKeys != 1 || !target.Status.Contains("重新登录米游社") || !target.CanRetry || !target.ForgetLoginCommand.CanExecute(null))
                throw new InvalidOperationException("连续失效时没有停止自动重试或错误地移除了账号登录。");
            expiredKeys = 0;
            failNext = true;
            await Run(target.CurrentRefreshCommand, true);
            await Run(target.RetryCommand);
            target.AliasEditor = "主账号";
            await Run(target.RenameCommand);
            if (db.SyncDetails()[first].Alias != "主账号") throw new InvalidOperationException("本地昵称未持久化。");
            target.SettingsCommand.Execute(null);
            await target.NavigationReady;
            await RenderAsync(window, Path.Combine(output, "17-account-sync.png"));
            uid = second;
            dialogs.NextGrant = new(new("123","SYNTHETIC_SYNC_ONLY"),roles[1],false);
            await Run(target.FetchMiyousheCommand);
            failNext = true;
            await Run(target.RefreshAllCommand,true);
            if (!target.CanRetry || !target.Status.Contains("1/2") || target.SelectedAccount?.Uid != second)
                throw new InvalidOperationException("批量失败影响其他账号或改变选择。");
            uid = first;
            await Run(target.RetryCommand);
            if (db.GetRecords(first).Count != 1 || db.GetRecords(second).Count != 1) throw new InvalidOperationException("重试写入错误。");
            await Run(target.ForgetLoginCommand);
            if (target.ForgetLoginCommand.CanExecute(null) || !target.RefreshAllCommand.CanExecute(null))
                throw new InvalidOperationException("退出本机登录影响其他账号。");
            await File.WriteAllTextAsync(Path.Combine(output,"sync-verification.txt"),
                "合成账号验证通过。首次获取、重启、增量、授权过期重取、连续失效停止重试、全量、网络错误重试、别名、批量部分失败、按 UID 退出。");
        }
        finally { window.DataContext = original; }
    }

    private sealed class SyncHandler(Func<HttpRequestMessage, string> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(respond(request)) });
    }
}
