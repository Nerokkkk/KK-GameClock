using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GameClock.Services;

/// <summary>개인 API 토큰을 Windows DPAPI(현재 사용자)로 암호화해 config와 다른 파일에 둔다.</summary>
public sealed class TickTickTokenStore(string path)
{
    public const string FileName = "ticktick.dat";

    /// <summary>토큰은 공백 없는 ASCII 글자다. 그 밖의 값은 헤더에 넣지 않는다.</summary>
    public static bool IsValid(string token) => token.Length > 0 && token.All(c => c is > ' ' and < (char)127);

    /// <summary>화면에는 끝 4자리만 보여준다. 저장된 토큰이 없으면 null.</summary>
    public string? MaskedToken => Load() is { } token ? "····" + (token.Length > 8 ? token[^4..] : "") : null;

    /// <returns>토큰 모양이 아니거나 쓰지 못하면 false.</returns>
    public bool Save(string input)
    {
        var token = input.Trim();
        if (!IsValid(token)) return false;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, ProtectedData.Protect(
                Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            ErrorLog.Write($"TickTick 토큰을 저장하지 못했습니다: {ex.GetType().Name}");
            return false;
        }
    }

    public string? Load()
    {
        if (!File.Exists(path)) return null;

        try
        {
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            var token = Encoding.UTF8.GetString(plain);
            return IsValid(token) ? token : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            ErrorLog.Write($"TickTick 토큰 파일을 읽지 못했습니다: {ex.GetType().Name}");
            return null;
        }
    }

    public bool Delete()
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true; // 저장한 적이 없다.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write($"TickTick 토큰 파일을 지우지 못했습니다: {ex.GetType().Name}");
            return false;
        }
    }
}
