using System.IO;
using System.Text.Json;
using FtpImageViewer.Models;

namespace FtpImageViewer.Services;

public sealed class ConnectionStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "FtpImageViewer",
        "connections.json");

    public async Task<List<ConnectionProfile>> LoadAsync()
    {
        if (!File.Exists(FilePath))
        {
            return new List<ConnectionProfile>();
        }

        await using var stream = File.OpenRead(FilePath);
        var profiles = await JsonSerializer.DeserializeAsync<List<ConnectionProfile>>(stream);
        return profiles ?? new List<ConnectionProfile>();
    }

    public async Task SaveAsync(IEnumerable<ConnectionProfile> profiles)
    {
        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);

        await using var stream = File.Create(FilePath);
        await JsonSerializer.SerializeAsync(stream, profiles.ToList(), new JsonSerializerOptions { WriteIndented = true });
    }
}
