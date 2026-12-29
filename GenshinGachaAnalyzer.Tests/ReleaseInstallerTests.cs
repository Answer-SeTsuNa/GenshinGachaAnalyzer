using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using GenshinGachaAnalyzer.Core.Helpers;
using GenshinGachaAnalyzer.Core.Services;
using Xunit;

namespace GenshinGachaAnalyzer.Tests;

public sealed class ReleaseInstallerTests
{
    static readonly byte[] Payload = "fixture data only"u8.ToArray();
    static string Digest => "sha256:" + Convert.ToHexString(SHA256.HashData(Payload)).ToLowerInvariant();

    static async Task<ReleaseUpdate> Release(string? digest, long? size = null, string? url = null,
        string tag = "v1.2.3", string state = "uploaded", string repository = ReleaseUpdateService.OfficialRepository)
    {
        var expected = ReleaseDownloads.ForTag(repository, tag)[0];
        string json = JsonSerializer.Serialize(new
        {
            tag_name = tag, draft = false, prerelease = false,
            assets = new[] { new
            {
                name = expected.FileName, browser_download_url = url ?? expected.Url,
                size = size ?? Payload.Length, state, digest
            } }
        });
        using var client = new HttpClient(new Handler(_ => new(HttpStatusCode.OK) { Content = new StringContent(json) }));
        return await new ReleaseUpdateService(client).CheckAsync(repository);
    }

    [Fact]
    public async Task OnlyCanonicalStableInstallerWithDigestCanBeLaunched()
    {
        Assert.NotNull((await Release(Digest)).Installer);
        Assert.Null((await Release(null)).Installer);
        Assert.Null((await Release(Digest[..^1] + "x")).Installer);
        Assert.Null((await Release(Digest, size: 0)).Installer);
        Assert.Null((await Release(Digest, size: long.MaxValue)).Installer);
        Assert.Null((await Release(Digest, state: "new")).Installer);
        Assert.Null((await Release(Digest, url: "https://other.example/update.exe")).Installer);
        Assert.Null((await Release(Digest, tag: "v1.02.3")).Installer);
        Assert.Null((await Release(Digest, repository: "https://github.com/other/repo")).Installer);
    }

    [Fact]
    public async Task DirectGitHubDownloadVerifiesFileThroughCdnRedirect()
    {
        var release = await Release(Digest);
        int count = 0;
        using var client = new HttpClient(new Handler(request =>
        {
            Assert.Null(request.Headers.Authorization);
            Assert.False(request.Headers.Contains("Cookie"));
            if (count++ == 0)
            {
                Assert.Equal(release.Downloads[0].Url, request.RequestUri!.AbsoluteUri);
                return new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://release-assets.githubusercontent.com/synthetic") } };
            }
            Assert.Equal("release-assets.githubusercontent.com", request.RequestUri!.Host);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Payload) };
        }));
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var file = await release.Installer!.DownloadAsync(client, folder.FullName, new Progress<long>(), default);
            Assert.Equal(2, count);
            Assert.Equal(release.Downloads[0].FileName, Path.GetFileName(file.Name));
            Assert.Equal(Payload, File.ReadAllBytes(file.Name));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("redirect")]
    [InlineData("size")]
    [InlineData("digest")]
    [InlineData("cancel")]
    public async Task FailedDownloadLeavesNoExecutableOrPartial(string scenario)
    {
        var release = await Release(Digest);
        using var cancel = new CancellationTokenSource();
        using var client = new HttpClient(new Handler(_ =>
        {
            if (scenario == "redirect") return new(HttpStatusCode.Redirect)
                { Headers = { Location = new Uri("https://release-assets.githubusercontent.com.other.example/synthetic") } };
            if (scenario == "cancel") cancel.Cancel();
            var bytes = scenario switch { "size" => Payload[..^1], "digest" => new byte[Payload.Length], _ => Payload };
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }));
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            Task Download() => release.Installer!.DownloadAsync(client, folder.FullName, new Progress<long>(), cancel.Token);
            if (scenario == "cancel") await Assert.ThrowsAnyAsync<OperationCanceledException>(Download);
            else await Assert.ThrowsAsync<UserFacingException>(Download);
            Assert.Empty(folder.GetFiles());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void ExistingSettingsDefaultToManualChecksAndRememberDailyChoice()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "settings.json");
            File.WriteAllText(path, """{"Theme":"Dark"}""");
            var settings = new SettingsService(path);
            var saved = settings.Load();
            Assert.False(saved.CheckForUpdatesAtStartup);
            Assert.Null(saved.LastAutomaticUpdateCheck);
            var next = saved with { CheckForUpdatesAtStartup = true, LastAutomaticUpdateCheck = new DateOnly(2026, 1, 1) };
            settings.Save(next);
            Assert.Equal(next, settings.Load());
        }
        finally { folder.Delete(true); }
    }

    sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(respond(request));
    }
}
