using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GenshinGachaAnalyzer.Core.Helpers;

namespace GenshinGachaAnalyzer.Core.Services;

// 只由用户确认的角色授权。口令、浏览器 Cookie、祈愿链接和 authkey 均不进入密文。
[SupportedOSPlatform("windows")]
public sealed class MiyousheAuthorizations(string directory, MiyousheLoginService service)
{
    private readonly Dictionary<string, MiyousheGrant> _temporary = [];
    private sealed class Payload
    {
        public required string Aid { get; init; }
        public required string Token { get; init; }
        public required string Mid { get; init; }
        public required MiyousheGameRole Role { get; init; }
    }

    private string FileFor(string uid)
    {
        if (!RecordValidator.IsChineseUid(uid)) throw new UserFacingException("账号 UID 无效。");
        return Path.Combine(directory, uid + ".bin");
    }
    private static byte[] Scope(string uid) => Encoding.UTF8.GetBytes("GenshinGachaAnalyzer/mys/1/" + uid);
    public bool Saved(string uid) => File.Exists(FileFor(uid));
    public bool Available(string uid) => _temporary.ContainsKey(uid) || Saved(uid);

    public void Accept(MiyousheGrant grant)
    {
        string uid = grant.Role.Uid, file = FileFor(uid);
        if (!grant.Remember)
        {
            Forget(uid);
            _temporary[uid] = grant;
            return;
        }
        var payload = new Payload { Aid = grant.Session.Aid, Token = grant.Session.Token, Mid = grant.Session.Mid, Role = grant.Role };
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(payload);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] encrypted = ProtectedData.Protect(plain, Scope(uid), DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(temp, encrypted);
            File.Move(temp, file, true);
            _temporary.Remove(uid);
        }
        catch (CryptographicException) { throw new UserFacingException("Windows 无法加密本机登录，请检查 Windows 用户配置或取消勾选记住登录。"); }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public void Forget(string uid)
    {
        _temporary.Remove(uid);
        string file = FileFor(uid);
        try { File.Delete(file); }
        catch (DirectoryNotFoundException) { }
    }

    private MiyousheGrant Load(string uid)
    {
        if (_temporary.TryGetValue(uid, out var grant)) return grant;
        string path = FileFor(uid);
        if (!File.Exists(path)) throw new UserFacingException("请先登录米游社并选择当前 UID。");
        try
        {
            if (new FileInfo(path).Length > 65536) throw new InvalidDataException();
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(path), Scope(uid), DataProtectionScope.CurrentUser);
            try
            {
                var data = JsonSerializer.Deserialize<Payload>(plain);
                if (data?.Role?.Uid != uid || data.Mid is null || data.Role.Region is not ("cn_gf01" or "cn_qd01"))
                    throw new InvalidDataException();
                return new(new(data.Aid, data.Token, data.Mid), data.Role, true);
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or InvalidDataException or UserFacingException)
        {
            throw new UserFacingException("本机登录无法解密或与 UID 不符，请重新登录米游社。");
        }
    }

    public async Task<(MiyousheGameRole Role, GachaCredential Credential)> RenewAsync(string uid, CancellationToken token)
    {
        var grant = Load(uid);
        try
        {
            var roles = await service.GetRolesAsync(grant.Session, token);
            var role = roles.SingleOrDefault(r => r.Uid == uid && r.Region == grant.Role.Region)
                ?? throw new UserFacingException("米游社绑定角色或服务器已变化，本次未获取。请核对 UID 后重新登录。");
            return (role, await service.GetWishCredentialAsync(grant.Session, role, token));
        }
        catch (LoginExpiredException)
        {
            Forget(uid);
            throw;
        }
    }
}
