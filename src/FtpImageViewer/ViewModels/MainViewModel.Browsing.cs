using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FtpImageViewer.Models;
using FtpImageViewer.Services;

namespace FtpImageViewer.ViewModels;

public partial class MainViewModel
{
    private List<FtpEntry> _allEntries = new();
    private CancellationTokenSource? _thumbnailLoadCts;

    [ObservableProperty]
    private string _currentPath = "/";

    public ObservableCollection<PathSegment> PathSegments { get; } = new();

    partial void OnCurrentPathChanged(string value)
    {
        PathSegments.Clear();
        PathSegments.Add(new PathSegment("Root", "/"));

        var trimmed = value.Trim('/');
        if (trimmed.Length == 0)
        {
            return;
        }

        var accumulated = string.Empty;
        foreach (var part in trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            accumulated += "/" + part;
            PathSegments.Add(new PathSegment(part, accumulated));
        }
    }

    [RelayCommand]
    private async Task NavigateToSegmentAsync(PathSegment? segment)
    {
        if (segment is not null)
        {
            await BrowseAsync(segment.FullPath);
        }
    }

    [ObservableProperty]
    private BrowseViewMode _viewMode = BrowseViewMode.List;

    [ObservableProperty]
    private EntrySortMode _sortMode = EntrySortMode.NameAsc;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private bool _isMultiSelectMode;

    public ObservableCollection<FtpEntry> Entries { get; } = new();

    public IReadOnlyList<EntrySortMode> SortModeOptions { get; } = Enum.GetValues<EntrySortMode>();

    public ObservableCollection<FtpEntry> SelectedEntries { get; } = new();

    public bool HasSelection => SelectedEntries.Count > 0;

    partial void OnFilterTextChanged(string value) => RefreshEntriesView();

    partial void OnSortModeChanged(EntrySortMode value) => RefreshEntriesView();

    partial void OnIsMultiSelectModeChanged(bool value)
    {
        if (!value)
        {
            foreach (var entry in Entries)
            {
                entry.IsSelected = false;
            }

            SelectedEntries.Clear();
            OnPropertyChanged(nameof(HasSelection));
        }
    }

    [RelayCommand]
    private void ToggleMultiSelectMode() => IsMultiSelectMode = !IsMultiSelectMode;

    [RelayCommand]
    private void SetViewMode(BrowseViewMode mode)
    {
        ViewMode = mode;
        if (mode == BrowseViewMode.ThumbnailGrid)
        {
            _ = LoadThumbnailsAsync();
        }
    }

    [RelayCommand]
    private void ToggleEntrySelection(FtpEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        entry.IsSelected = !entry.IsSelected;
        if (entry.IsSelected)
        {
            if (!SelectedEntries.Contains(entry))
            {
                SelectedEntries.Add(entry);
            }
        }
        else
        {
            SelectedEntries.Remove(entry);
        }

        OnPropertyChanged(nameof(HasSelection));
    }

    [RelayCommand]
    private async Task NavigateUpAsync()
    {
        if (CurrentPath is "/" or "")
        {
            return;
        }

        var trimmed = CurrentPath.TrimEnd('/');
        var lastSlash = trimmed.LastIndexOf('/');
        var parent = lastSlash <= 0 ? "/" : trimmed[..lastSlash];
        await BrowseAsync(parent);
    }

    [RelayCommand]
    private async Task RefreshAsync() => await BrowseAsync(CurrentPath);

    [RelayCommand]
    private async Task OpenEntryAsync(FtpEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        if (IsMultiSelectMode && entry.Type != FtpEntryType.Directory)
        {
            ToggleEntrySelectionCommand.Execute(entry);
            return;
        }

        if (entry.Type == FtpEntryType.Directory)
        {
            await BrowseAsync(entry.FullPath);
        }
        else if (entry.Type == FtpEntryType.Image)
        {
            var index = _currentFolderImages.FindIndex(e => e.FullPath == entry.FullPath);
            if (index >= 0)
            {
                await ShowImageAtAsync(index);
            }
        }
        else
        {
            await OpenWithDefaultAppAsync(entry);
        }
    }

    /// <summary>
    /// Mirrors what Windows Explorer does when you open a file it has no built-in viewer for:
    /// fetch it to a local temp location, then hand it off to whatever the OS has registered as
    /// the default app for that extension.
    /// </summary>
    private async Task OpenWithDefaultAppAsync(FtpEntry entry)
    {
        IsBusy = true;
        StatusMessage = $"Downloading {entry.Name}...";
        entry.IsOpening = true;
        try
        {
            var bytes = await WithFtpGateAsync(() => _ftpService.DownloadFileAsync(entry.FullPath));
            var tempFolder = Path.Combine(Path.GetTempPath(), "FtpImageViewer");
            Directory.CreateDirectory(tempFolder);
            var destination = GetAvailableFilePath(tempFolder, entry.Name);
            await File.WriteAllBytesAsync(destination, bytes);

            Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true });
            StatusMessage = $"Opened {entry.Name}.";
        }
        catch (Exception ex)
        {
            Notify("Couldn't open file", $"Failed to open {entry.Name}: {ex.Message}", isError: true);
        }
        finally
        {
            entry.IsOpening = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task BatchDownloadAsync()
    {
        if (SelectedEntries.Count == 0)
        {
            return;
        }

        var downloadable = SelectedEntries.Where(e => e.Type != FtpEntryType.Directory).ToList();
        var picturesFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        Directory.CreateDirectory(picturesFolder);

        IsBusy = true;
        var succeeded = 0;
        try
        {
            foreach (var entry in downloadable)
            {
                try
                {
                    StatusMessage = $"Downloading {entry.Name}...";
                    var bytes = await WithFtpGateAsync(() => _ftpService.DownloadFileAsync(entry.FullPath));
                    var destination = GetAvailableFilePath(picturesFolder, entry.Name);
                    await File.WriteAllBytesAsync(destination, bytes);
                    succeeded++;
                }
                catch
                {
                    // Keep going — report the overall tally below.
                }
            }
        }
        finally
        {
            IsBusy = false;
        }

        Notify("Download complete", $"Saved {succeeded} of {downloadable.Count} file(s) to {picturesFolder}",
            isError: succeeded < downloadable.Count);
    }

    [RelayCommand]
    private async Task BatchDeleteAsync()
    {
        if (SelectedEntries.Count == 0)
        {
            return;
        }

        var targets = SelectedEntries.ToList();
        IsBusy = true;
        var succeeded = 0;
        try
        {
            foreach (var entry in targets)
            {
                try
                {
                    if (entry.Type == FtpEntryType.Directory)
                    {
                        await WithFtpGateAsync(() => _ftpService.DeleteDirectoryAsync(entry.FullPath));
                    }
                    else
                    {
                        await WithFtpGateAsync(() => _ftpService.DeleteFileAsync(entry.FullPath));
                    }

                    succeeded++;
                }
                catch
                {
                    // Keep going — report the overall tally below.
                }
            }
        }
        finally
        {
            IsBusy = false;
        }

        Notify("Delete complete", $"Deleted {succeeded} of {targets.Count} item(s).", isError: succeeded < targets.Count);
        IsMultiSelectMode = false;
        await RefreshAsync();
    }

    private async Task BrowseAsync(string path)
    {
        IsBusy = true;
        StatusMessage = $"Loading {path}...";
        try
        {
            var entries = await WithFtpGateAsync(() => _ftpService.ListDirectoryAsync(path));
            CurrentPath = path;
            _allEntries = entries.ToList();
            SelectedEntries.Clear();
            IsMultiSelectMode = false;
            FilterText = string.Empty;
            RefreshEntriesView();
            StatusMessage = $"{entries.Count} item(s) in {path}.";
        }
        catch (Exception ex)
        {
            Notify("Couldn't load folder", $"Failed to list {path}: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RefreshEntriesView()
    {
        IEnumerable<FtpEntry> query = _allEntries;
        if (!string.IsNullOrWhiteSpace(FilterText))
        {
            query = query.Where(e => e.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase));
        }

        // Folders always sort first, matching conventional file-manager behavior, regardless of sort mode.
        query = SortMode switch
        {
            EntrySortMode.NameAsc => query.OrderBy(IsFile).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
            EntrySortMode.NameDesc => query.OrderBy(IsFile).ThenByDescending(e => e.Name, StringComparer.OrdinalIgnoreCase),
            EntrySortMode.DateAsc => query.OrderBy(IsFile).ThenBy(e => e.Modified ?? DateTime.MinValue),
            EntrySortMode.DateDesc => query.OrderBy(IsFile).ThenByDescending(e => e.Modified ?? DateTime.MinValue),
            EntrySortMode.SizeAsc => query.OrderBy(IsFile).ThenBy(e => e.Size),
            EntrySortMode.SizeDesc => query.OrderBy(IsFile).ThenByDescending(e => e.Size),
            EntrySortMode.TypeAsc => query.OrderBy(IsFile).ThenBy(e => e.TypeLabel, StringComparer.OrdinalIgnoreCase),
            EntrySortMode.TypeDesc => query.OrderBy(IsFile).ThenByDescending(e => e.TypeLabel, StringComparer.OrdinalIgnoreCase),
            _ => query,
        };

        Entries.Clear();
        foreach (var entry in query)
        {
            Entries.Add(entry);
        }

        _currentFolderImages = Entries.Where(e => e.Type == FtpEntryType.Image).ToList();
        CurrentImageCount = _currentFolderImages.Count;
        NextImageCommand.NotifyCanExecuteChanged();
        PreviousImageCommand.NotifyCanExecuteChanged();
        ApplyFavoriteFlags();

        FilmstripEntries.Clear();
        foreach (var image in _currentFolderImages)
        {
            FilmstripEntries.Add(image);
        }

        if (ViewMode == BrowseViewMode.ThumbnailGrid)
        {
            _ = LoadThumbnailsAsync();
        }

        return;

        static bool IsFile(FtpEntry e) => e.Type != FtpEntryType.Directory;
    }

    /// <summary>
    /// Downloads thumbnails one at a time (via the shared FTP gate — a single control connection
    /// can't serve concurrent commands, so there's no real parallelism to be had here anyway).
    /// Cancelled and restarted whenever the folder view changes, so navigating away stops it.
    /// </summary>
    private async Task LoadThumbnailsAsync()
    {
        _thumbnailLoadCts?.Cancel();
        var cts = new CancellationTokenSource();
        _thumbnailLoadCts = cts;
        var token = cts.Token;

        var pending = Entries.Where(e => e.Type == FtpEntryType.Image && e.Thumbnail is null && !e.IsLoadingThumbnail).ToList();

        foreach (var entry in pending)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            try
            {
                entry.IsLoadingThumbnail = true;
                // Deliberately not passing `token` to the download itself: it shares the single
                // FTP control connection with every other command, and yanking a transfer out
                // from under that connection mid-flight can leave it desynced for whatever runs
                // next (e.g. a folder listing failing with "not connected"). Once a download has
                // started, let it finish — only the next iteration honors cancellation.
                var bytes = await WithFtpGateAsync(() => _ftpService.DownloadFileAsync(entry.FullPath));
                if (!token.IsCancellationRequested)
                {
                    entry.Thumbnail = ImageDecodeService.DecodeThumbnail(bytes);
                }
            }
            catch
            {
                // Leave the thumbnail unset — the view falls back to a placeholder icon.
            }
            finally
            {
                entry.IsLoadingThumbnail = false;
            }
        }
    }

    private static string GetAvailableFilePath(string folder, string fileName)
    {
        var candidate = Path.Combine(folder, fileName);
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        var nameOnly = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var i = 1; ; i++)
        {
            candidate = Path.Combine(folder, $"{nameOnly} ({i}){extension}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }
    }
}
