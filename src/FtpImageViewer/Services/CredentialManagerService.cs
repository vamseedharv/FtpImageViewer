using System.Runtime.InteropServices;
using System.Text;

namespace FtpImageViewer.Services;

/// <summary>
/// Stores FTP connection passwords in the Windows Credential Manager (via advapi32's
/// CredWrite/CredRead/CredDelete) instead of embedding them in connections.json, for
/// connections where the user opted into "save password securely".
/// </summary>
public sealed class CredentialManagerService
{
    private const int CredTypeGeneric = 1;
    private const int CredPersistLocalMachine = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public long LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CredWrite(ref Credential credential, int flags);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CredRead(string target, int type, int reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CredDelete(string target, int type, int flags);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CredFree(IntPtr credentialPtr);

    private static string TargetNameFor(string connectionId) => $"FtpImageViewer:{connectionId}";

    public void SavePassword(string connectionId, string password)
    {
        var targetNamePtr = Marshal.StringToCoTaskMemUni(TargetNameFor(connectionId));
        var userNamePtr = Marshal.StringToCoTaskMemUni("FtpImageViewer");
        var passwordBytes = Encoding.Unicode.GetBytes(password);
        var blobPtr = Marshal.AllocCoTaskMem(Math.Max(passwordBytes.Length, 1));

        try
        {
            Marshal.Copy(passwordBytes, 0, blobPtr, passwordBytes.Length);

            var credential = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = targetNamePtr,
                CredentialBlobSize = passwordBytes.Length,
                CredentialBlob = blobPtr,
                Persist = CredPersistLocalMachine,
                UserName = userNamePtr,
            };

            if (!CredWrite(ref credential, 0))
            {
                throw new InvalidOperationException(
                    $"Windows Credential Manager write failed (error {Marshal.GetLastWin32Error()}).");
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(targetNamePtr);
            Marshal.FreeCoTaskMem(userNamePtr);
            Marshal.FreeCoTaskMem(blobPtr);
        }
    }

    /// <summary>Returns null if no credential is stored for this connection.</summary>
    public string? ReadPassword(string connectionId)
    {
        if (!CredRead(TargetNameFor(connectionId), CredTypeGeneric, 0, out var credentialPtr))
        {
            return null;
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(credentialPtr);
            if (credential.CredentialBlobSize == 0 || credential.CredentialBlob == IntPtr.Zero)
            {
                return string.Empty;
            }

            var bytes = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, bytes, 0, credential.CredentialBlobSize);
            return Encoding.Unicode.GetString(bytes);
        }
        finally
        {
            CredFree(credentialPtr);
        }
    }

    public void DeletePassword(string connectionId)
    {
        CredDelete(TargetNameFor(connectionId), CredTypeGeneric, 0);
    }
}
