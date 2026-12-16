using System.Security.Cryptography;
using System.Text;

namespace Download.Core;

public static class LocalSecrets
{
    public static string Seal(string value) => OperatingSystem.IsWindows()
        ? "dpapi:"+Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser))
        : value;
    public static string Open(string value)
    {
        if(!value.StartsWith("dpapi:"))return value;
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value[6..]),null,DataProtectionScope.CurrentUser));
    }
}
