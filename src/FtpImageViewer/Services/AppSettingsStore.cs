using System.IO;
using System.Text.Json;
using FtpImageViewer.Models;

namespace FtpImageViewer.Services;

public sealed class AppSettingsStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "FtpImageViewer",
        "settings.json");

    public async Task<AppSettings> LoadAsync()
    {
        if (!File.Exists(FilePath))
        {
            return new AppSettings();
        }

        await using var stream = File.OpenRead(FilePath);
        var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream);
        return settings ?? new AppSettings();
    }

    public async Task SaveAsync(AppSettings settings)
    {
        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);

        await using var stream = File.Create(FilePath);
        await JsonSerializer.SerializeAsync(stream, settings, new JsonSerializerOptions { WriteIndented = true });
    }
}
