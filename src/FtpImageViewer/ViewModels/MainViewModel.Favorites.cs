using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using FtpImageViewer.Models;

namespace FtpImageViewer.ViewModels;

public partial class MainViewModel
{
    public ObservableCollection<FavoriteItem> FavoriteFolders { get; } = new();

    public ObservableCollection<FavoriteItem> FavoriteImages { get; } = new();

    [RelayCommand]
    private async Task ToggleEntryFavoriteAsync(FtpEntry? entry)
    {
        if (entry is null || entry.Type == FtpEntryType.Other || _activeConnection is null)
        {
            return;
        }

        var collection = entry.Type == FtpEntryType.Directory ? FavoriteFolders : FavoriteImages;
        var kind = entry.Type == FtpEntryType.Directory ? FavoriteKind.Folder : FavoriteKind.Image;
        var existing = collection.FirstOrDefault(f => f.ConnectionId == _activeConnection.Id && f.RemotePath == entry.FullPath);

        if (existing is not null)
        {
            collection.Remove(existing);
        }
        else
        {
            collection.Insert(0, new FavoriteItem
            {
                ConnectionId = _activeConnection.Id,
                ConnectionName = _activeConnection.Name,
                Kind = kind,
                RemotePath = entry.FullPath,
                DisplayName = entry.Name,
            });
        }

        entry.IsFavorite = existing is null;
        if (entry.Type == FtpEntryType.Image && IsViewerOpen && CurrentImageName == entry.Name)
        {
            IsCurrentImageFavorite = existing is null;
        }

        await SaveFavoritesAsync();
        RebuildFavoriteKeys();
    }

    [RelayCommand]
    private async Task ToggleCurrentImageFavoriteAsync()
    {
        if (CurrentImageIndex < 0 || CurrentImageIndex >= _currentFolderImages.Count)
        {
            return;
        }

        await ToggleEntryFavoriteAsync(_currentFolderImages[CurrentImageIndex]);
    }

    [RelayCommand]
    private async Task RemoveFavoriteAsync(FavoriteItem? favorite)
    {
        if (favorite is null)
        {
            return;
        }

        FavoriteFolders.Remove(favorite);
        FavoriteImages.Remove(favorite);
        await SaveFavoritesAsync();
        RebuildFavoriteKeys();
        ApplyFavoriteFlags();
    }

    [RelayCommand]
    private async Task OpenFavoriteAsync(FavoriteItem? favorite)
    {
        if (favorite is null)
        {
            return;
        }

        if (_activeConnection is null || _activeConnection.Id != favorite.ConnectionId)
        {
            var profile = Connections.FirstOrDefault(c => c.Id == favorite.ConnectionId);
            if (profile is null)
            {
                StatusMessage = $"'{favorite.ConnectionName}' is no longer a saved connection.";
                return;
            }

            EditConnectionCommand.Execute(profile);
            await ConnectAsync();
            if (!IsConnected)
            {
                return;
            }
        }

        SelectedTab = AppTab.Browse;

        if (favorite.Kind == FavoriteKind.Folder)
        {
            await BrowseAsync(favorite.RemotePath);
            return;
        }

        var parentPath = GetParentPath(favorite.RemotePath);
        await BrowseAsync(parentPath);
        var index = _currentFolderImages.FindIndex(e => e.FullPath == favorite.RemotePath);
        if (index >= 0)
        {
            await ShowImageAtAsync(index);
        }
        else
        {
            StatusMessage = $"'{favorite.DisplayName}' was not found in {parentPath}.";
        }
    }

    /// <summary>Called by the view's drag-and-drop handler to reorder favorite folders.</summary>
    public async Task MoveFavoriteFolderAsync(int oldIndex, int newIndex)
    {
        if (oldIndex == newIndex || oldIndex < 0 || newIndex < 0
            || oldIndex >= FavoriteFolders.Count || newIndex >= FavoriteFolders.Count)
        {
            return;
        }

        FavoriteFolders.Move(oldIndex, newIndex);
        await SaveFavoritesAsync();
    }

    private static string GetParentPath(string remotePath)
    {
        var trimmed = remotePath.TrimEnd('/');
        var lastSlash = trimmed.LastIndexOf('/');
        return lastSlash <= 0 ? "/" : trimmed[..lastSlash];
    }

    private Task SaveFavoritesAsync() => _favoritesStore.SaveAsync(FavoriteFolders.Concat(FavoriteImages));

    private void RebuildFavoriteKeys()
    {
        _favoriteFolderKeys = FavoriteFolders.Select(f => FavoriteKey(f.ConnectionId, f.RemotePath)).ToHashSet();
        _favoriteImageKeys = FavoriteImages.Select(f => FavoriteKey(f.ConnectionId, f.RemotePath)).ToHashSet();
        ApplyFavoriteFlags();
    }

    private void ApplyFavoriteFlags()
    {
        if (_activeConnection is null)
        {
            return;
        }

        foreach (var entry in Entries)
        {
            var key = FavoriteKey(_activeConnection.Id, entry.FullPath);
            entry.IsFavorite = entry.Type == FtpEntryType.Directory
                ? _favoriteFolderKeys.Contains(key)
                : _favoriteImageKeys.Contains(key);
        }
    }
}
