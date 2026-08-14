using System.IO;
using System.Text.Json;
using FtpImageViewer.Models;

namespace FtpImageViewer.Services;

public sealed class FavoritesStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "FtpImageViewer",
        "favorites.json");

    public async Task<List<FavoriteItem>> LoadAsync()
    {
        if (!File.Exists(FilePath))
        {
            return new List<FavoriteItem>();
        }

        await using var stream = File.OpenRead(FilePath);
        var favorites = await JsonSerializer.DeserializeAsync<List<FavoriteItem>>(stream);
        return favorites ?? new List<FavoriteItem>();
    }

    public async Task SaveAsync(IEnumerable<FavoriteItem> favorites)
    {
        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);

        await using var stream = File.Create(FilePath);
        await JsonSerializer.SerializeAsync(stream, favorites.ToList(), new JsonSerializerOptions { WriteIndented = true });
    }
}
