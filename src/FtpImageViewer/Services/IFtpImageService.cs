using FtpImageViewer.Models;

namespace FtpImageViewer.Services;

public sealed record FtpConnectionOptions(
    string Host,
    int Port,
    string Username,
    string Password,
    bool UseFtps);

public interface IFtpImageService : IAsyncDisposable
{
    bool IsConnected { get; }

    Task ConnectAsync(FtpConnectionOptions options, CancellationToken token = default);

    Task DisconnectAsync(CancellationToken token = default);

    Task<IReadOnlyList<FtpEntry>> ListDirectoryAsync(string remotePath, CancellationToken token = default);

    Task<byte[]> DownloadFileAsync(string remotePath, CancellationToken token = default);

    Task DeleteFileAsync(string remotePath, CancellationToken token = default);

    Task DeleteDirectoryAsync(string remotePath, CancellationToken token = default);

    /// <summary>Renames/moves an entry. <paramref name="newFullPath"/> is the full destination path.</summary>
    Task RenameAsync(string currentFullPath, string newFullPath, CancellationToken token = default);
}
