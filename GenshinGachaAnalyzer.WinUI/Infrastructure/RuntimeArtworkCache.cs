using System.Collections.Concurrent;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using GenshinGachaAnalyzer.Core.Services;

namespace GenshinGachaAnalyzer.WinUI.Infrastructure;

/// <summary>新资料图片按需获取，保留官方出处与 SHA256；不占用安装目录，不接触账号凭据。</summary>
internal sealed class RuntimeArtworkCache(string dataDirectory, bool online)
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(15) };
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();
    public async Task<string?> ResolveAsync(string group, string file, params string?[] urls)
    {
        if (group is not ("Items" or "Banners") || string.IsNullOrWhiteSpace(file) ||
            file != Path.GetFileName(file) || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            Path.GetExtension(file).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg")) return null;
        string path = Path.Combine(dataDirectory, "catalog", "images", group, file);
        if (File.Exists(path)) return path;
        if (!online) return null;
        var gate = locks.GetOrAdd(path, _ => new(1));
        try
        {
            if (File.Exists(path)) return path;
            foreach (var url in urls.OfType<string>().Distinct())
            {
                if (!WishCatalogUpdateService.IsOfficialAsset(url)) continue;
                string temporary = path + "." + Guid.NewGuid().ToString("N") + ".partial";
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                    if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 10 * 1024 * 1024) continue;
                    await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
                    using var memory = new MemoryStream(); byte[] buffer = new byte[16384]; int count;
                    while ((count = await input.ReadAsync(buffer, timeout.Token)) > 0)
                    { if (memory.Length + count > 10 * 1024 * 1024) throw new InvalidDataException(); memory.Write(buffer, 0, count); }
                    byte[] bytes = memory.ToArray();
                    if (bytes.Length < 32 || !(bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) || bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255)) continue;
                    string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                    if (hash == "ae5d4d9be2e3ee89c0fc94a326aaefd8412c55d916bef6f7d28c88ebf771af7b") continue;
                    memory.Position = 0;
                    using var stream = memory.AsRandomAccessStream();
                    var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
                    if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0 || (long)decoder.PixelWidth * decoder.PixelHeight > 20000000) continue;
                    await decoder.GetPixelDataAsync();
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllBytesAsync(temporary, bytes);
                    await File.WriteAllTextAsync(path + ".source.json", JsonSerializer.Serialize(new { Url = url, Sha256 = hash }));
                    File.Move(temporary, path, true); return path;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException or InvalidDataException or System.Runtime.InteropServices.COMException or ArgumentException) { }
                finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
            }
            return null;
        }
        finally { gate.Release(); }
    }
}
