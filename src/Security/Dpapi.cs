using System;
using System.Security.Cryptography;
using System.Text;

namespace IPTray.Security
{
    public static class Dpapi
    {
        public static string Protect(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            byte[] data = ProtectedData.Protect(
                Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(data);
        }

        public static string Unprotect(string encoded)
        {
            if (string.IsNullOrEmpty(encoded))
                return "";
            byte[] data = Convert.FromBase64String(encoded);
            byte[] plain = ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
    }
}
