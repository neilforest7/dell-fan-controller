using System.Security.Cryptography;
using System.Text;

namespace DellFanControl;

internal static class Dpapi
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DellFanControl.v1");

    public static string Protect(string plain) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser));

    public static string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            Log.Warn("无法解密已保存的密码，请重新输入。");
            return "";
        }
    }
}
