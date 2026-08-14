using System.Security.Cryptography;
using System.Text;

namespace FtpImageViewer.Services;

/// <summary>
/// Encrypts secrets (FTP passwords) at rest using Windows DPAPI, scoped to the current
/// Windows user account, so the JSON connection store never holds plaintext passwords.
/// </summary>
public static class SecretProtector
{
    private static readonly byte[] Entropy = "FtpImageViewer.ConnectionSecret"u8.ToArray();

    public static string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return string.Empty;
        }

        var bytes = Encoding.UTF8.GetBytes(plainText);
        var protectedBytes = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
    }

    public static string Unprotect(string protectedText)
    {
        if (string.IsNullOrEmpty(protectedText))
        {
            return string.Empty;
        }

        try
        {
            var protectedBytes = Convert.FromBase64String(protectedText);
            var bytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            // Stored under a different Windows account/profile, or corrupted — treat as no password.
            return string.Empty;
        }
    }
}
