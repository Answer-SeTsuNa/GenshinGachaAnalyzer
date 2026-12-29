using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using GenshinGachaAnalyzer.Core.Helpers;

namespace GenshinGachaAnalyzer.Core.Services;

/// <summary>Only the official release's exact, completed installer is eligible for execution.</summary>
public sealed class ReleaseInstaller
{
    readonly ReleaseDownload asset;
    readonly byte[] sha256;
    public long Bytes { get; }

    ReleaseInstaller(ReleaseDownload asset, long bytes, byte[] sha256)
    {
        this.asset = asset;
        this.sha256 = sha256;
        Bytes = bytes;
    }

    internal static ReleaseInstaller? FromAssets(JsonElement assets, Version version, ReleaseDownload expected)
    {
        if (assets.ValueKind != JsonValueKind.Array || version.Build < 0 || version.Revision >= 0) return null;
        var matches = assets.EnumerateArray().Where(a => a.TryGetProperty("name", out var n)
            && n.GetString() == expected.FileName).Take(2).ToArray();
        if (matches.Length != 1) return null;
        var file = matches[0];
        if (!file.TryGetProperty("browser_download_url", out var url) || url.GetString() != expected.Url
            || !file.TryGetProperty("state", out var state) || state.GetString() != "uploaded"
            || !file.TryGetProperty("size", out var size) || !size.TryGetInt64(out long bytes)
            || bytes is <= 0 or > 1024L * 1024 * 1024
            || !file.TryGetProperty("digest", out var digest) || digest.GetString() is not { Length: 71 } hash
            || !hash.StartsWith("sha256:", StringComparison.Ordinal) || !hash[7..].All(char.IsAsciiHexDigit))
            return null;
        return new(expected, bytes, Convert.FromHexString(hash[7..]));
    }

    public static HttpClient CreateClient() => new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false, UseProxy = false
    }) { Timeout = TimeSpan.FromSeconds(30) };

    // Keep the verified file read-locked through Process.Start. A cancelled or failed
    // transfer leaves no runnable file in the caller's fresh download directory.
    public async Task<FileStream> DownloadAsync(HttpClient client, string directory, IProgress<long> progress, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(20));
        string path = Path.Combine(directory, asset.FileName);
        string partial = path + ".partial";
        bool created = false, moved = false, verified = false;
        try
        {
            using var response = await OpenAsync(client, timeout.Token).ConfigureAwait(false);
            if (response.Content.Headers.ContentLength is long length && length != Bytes)
                throw new UserFacingException("安装包大小与发布信息不符，已停止下载。请稍后重新检查更新。");
            await using var source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                created = true;
                var buffer = new byte[81920];
                long written = 0, lastReport = 0;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                int read;
                while ((read = await source.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
                {
                    written += read;
                    if (written > Bytes) throw new UserFacingException("安装包超过预计大小，已取消本次更新。");
                    await file.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    if (written - lastReport >= 1024 * 1024 || written == Bytes)
                    {
                        progress.Report(written);
                        lastReport = written;
                    }
                }
                if (written != Bytes) throw new UserFacingException("安装包下载不完整，请重试。当前版本可以继续使用。");
                if (!hash.GetHashAndReset().SequenceEqual(sha256))
                    throw new UserFacingException("安装包校验失败，未启动安装。请稍后重新检查更新。");
            }
            timeout.Token.ThrowIfCancellationRequested();
            if (OperatingSystem.IsWindows())
                await File.WriteAllTextAsync(partial + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n", timeout.Token)
                    .ConfigureAwait(false);
            File.Move(partial, path);
            moved = true;
            // Recheck the final path under the read lock before handing it to the shell.
            var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
            try
            {
                var actual = await SHA256.HashDataAsync(locked, timeout.Token).ConfigureAwait(false);
                if (locked.Length != Bytes || !actual.SequenceEqual(sha256))
                    throw new UserFacingException("安装包校验失败，未启动安装。请稍后重新检查更新。");
                verified = true;
                return locked;
            }
            finally { if (!verified) locked.Dispose(); }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { throw new UserFacingException("下载安装包超时。当前版本可以继续使用，请检查网络后重试。"); }
        catch (HttpRequestException)
        { throw new UserFacingException("无法下载 GitHub 上的安装包。请检查网络后重试，或在发布页手动下载。"); }
        finally
        {
            if (created && !verified) File.Delete(moved ? path : partial);
        }
    }

    async Task<HttpResponseMessage> OpenAsync(HttpClient client, CancellationToken token)
    {
        Uri target = new(asset.Url);
        for (int hop = 0; hop <= 3; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, target);
            request.Headers.UserAgent.ParseAdd("GenshinGachaAnalyzer");
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if (response.StatusCode is not (HttpStatusCode.Redirect or HttpStatusCode.TemporaryRedirect
                    or HttpStatusCode.MovedPermanently or HttpStatusCode.PermanentRedirect or HttpStatusCode.SeeOther)
                    || response.Headers.Location is not { IsAbsoluteUri: true } next
                    || next.Scheme != "https" || next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com")
                    || !next.IsDefaultPort || next.UserInfo.Length != 0 || next.Fragment.Length != 0)
                    throw new UserFacingException("无法确认 GitHub 的安装包下载地址，已停止更新。请从发布页查看。");
                target = next;
            }
        }
        throw new UserFacingException("下载地址跳转次数过多，请稍后重试。");
    }
}
