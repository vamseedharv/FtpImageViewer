using FluentFTP;
using FtpImageViewer.Models;

namespace FtpImageViewer.Services;

public sealed class FtpImageService : IFtpImageService
{
    private AsyncFtpClient? _client;
    private FtpConnectionOptions? _lastOptions;

    public bool IsConnected => _client?.IsConnected == true;

    public async Task ConnectAsync(FtpConnectionOptions options, CancellationToken token = default)
    {
        await DisconnectAsync(token);

        _client = await CreateAndConnectAsync(options, token);
        _lastOptions = options;
    }

    public async Task DisconnectAsync(CancellationToken token = default)
    {
        _lastOptions = null;
        if (_client is null)
        {
            return;
        }

        try
        {
            await _client.Disconnect(token);
        }
        finally
        {
            _client.Dispose();
            _client = null;
        }
    }

    public async Task<IReadOnlyList<FtpEntry>> ListDirectoryAsync(string remotePath, CancellationToken token = default)
    {
        var client = await RequireClientAsync(token);
        var items = await client.GetListing(remotePath, token);

        var entries = new List<FtpEntry>();
        foreach (var item in items)
        {
            if (item.Type == FtpObjectType.Directory)
            {
                entries.Add(new FtpEntry
                {
                    Name = item.Name,
                    FullPath = item.FullName,
                    Type = FtpEntryType.Directory,
                    Modified = item.Modified == DateTime.MinValue ? null : item.Modified
                });
            }
            else if (item.Type == FtpObjectType.File)
            {
                entries.Add(new FtpEntry
                {
                    Name = item.Name,
                    FullPath = item.FullName,
                    Type = FtpEntry.IsImageFile(item.Name) ? FtpEntryType.Image : FtpEntryType.Other,
                    Size = item.Size,
                    Modified = item.Modified == DateTime.MinValue ? null : item.Modified
                });
            }
        }

        return entries
            .OrderBy(e => e.Type == FtpEntryType.Directory ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<byte[]> DownloadFileAsync(string remotePath, CancellationToken token = default)
    {
        var client = await RequireClientAsync(token);
        return await client.DownloadBytes(remotePath, token);
    }

    public async Task DeleteFileAsync(string remotePath, CancellationToken token = default)
    {
        var client = await RequireClientAsync(token);
        await client.DeleteFile(remotePath, token);
    }

    public async Task DeleteDirectoryAsync(string remotePath, CancellationToken token = default)
    {
        var client = await RequireClientAsync(token);
        await client.DeleteDirectory(remotePath, token);
    }

    public async Task RenameAsync(string currentFullPath, string newFullPath, CancellationToken token = default)
    {
        var client = await RequireClientAsync(token);
        await client.Rename(currentFullPath, newFullPath, token);
    }

    /// <summary>
    /// The control connection can silently drop between commands (idle timeout, router NAT
    /// dropping the socket, a transfer that ended abruptly) with nothing in this app catching
    /// it until the next command fails. Rather than leaving every subsequent action broken until
    /// the user manually reconnects, transparently reconnect with the last-used credentials.
    /// </summary>
    private async Task<AsyncFtpClient> RequireClientAsync(CancellationToken token)
    {
        if (_client is { IsConnected: true })
        {
            return _client;
        }

        if (_lastOptions is null)
        {
            throw new InvalidOperationException("Not connected to an FTP server.");
        }

        var client = await CreateAndConnectAsync(_lastOptions, token);
        _client?.Dispose();
        _client = client;
        return client;
    }

    private static async Task<AsyncFtpClient> CreateAndConnectAsync(FtpConnectionOptions options, CancellationToken token)
    {
        var client = new AsyncFtpClient(options.Host, options.Username, options.Password, options.Port);
        client.Config.EncryptionMode = options.UseFtps ? FtpEncryptionMode.Explicit : FtpEncryptionMode.None;
        // Home/router FTPS servers typically use self-signed certs; trust on the local network.
        client.Config.ValidateAnyCertificate = true;

        await client.AutoConnect(token);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
    }
}
