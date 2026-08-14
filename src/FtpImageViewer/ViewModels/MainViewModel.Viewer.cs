using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FtpImageViewer.Models;
using FtpImageViewer.Services;

namespace FtpImageViewer.ViewModels;

public partial class MainViewModel
{
    private byte[]? _currentImageBytes;

    [ObservableProperty]
    private bool _isViewerOpen;

    [ObservableProperty]
    private BitmapImage? _currentImage;

    [ObservableProperty]
    private string? _currentImageName;

    [ObservableProperty]
    private FtpEntry? _currentEntry;

    [ObservableProperty]
    private string? _currentImageDimensions;

    [ObservableProperty]
    private string? _currentImageCameraInfo;

    [ObservableProperty]
    private int _currentImageIndex = -1;

    [ObservableProperty]
    private int _currentImageCount;

    [ObservableProperty]
    private bool _isSlideshowRunning;

    [ObservableProperty]
    private double _slideshowIntervalSeconds = 5;

    [ObservableProperty]
    private bool _isCurrentImageFavorite;

    /// <summary>Zoom relative to true native pixel size — 1.0 = "actual size" (100%). Only
    /// meaningful when <see cref="IsFitToWindow"/> is false.</summary>
    [ObservableProperty]
    private double _zoomLevel = 1.0;

    [ObservableProperty]
    private bool _isFitToWindow = true;

    /// <summary>The scale (native-pixels-to-screen) that currently makes the image fit the
    /// viewport — recomputed by the view whenever the image, its rotation, or the viewport size
    /// changes. Lets Zoom In/Out start from wherever "fit" currently looks, instead of jumping
    /// straight to a native-pixel-relative scale.</summary>
    [ObservableProperty]
    private double _currentFitScale = 1.0;

    /// <summary>What the view should actually render the image's scale as.</summary>
    public double EffectiveZoomScale => IsFitToWindow ? CurrentFitScale : ZoomLevel;

    partial void OnIsFitToWindowChanged(bool value) => OnPropertyChanged(nameof(EffectiveZoomScale));

    partial void OnZoomLevelChanged(double value) => OnPropertyChanged(nameof(EffectiveZoomScale));

    partial void OnCurrentFitScaleChanged(double value) => OnPropertyChanged(nameof(EffectiveZoomScale));

    [ObservableProperty]
    private double _rotationDegrees;

    [ObservableProperty]
    private bool _isInfoPanelOpen;

    [ObservableProperty]
    private bool _isRenamingCurrentImage;

    [ObservableProperty]
    private string _renameText = string.Empty;

    [ObservableProperty]
    private bool _isCompareMode;

    [ObservableProperty]
    private BitmapImage? _compareImage;

    [ObservableProperty]
    private string? _compareImageName;

    public ObservableCollection<FtpEntry> FilmstripEntries { get; } = new();

    [RelayCommand]
    private void CloseViewer()
    {
        StopSlideshow();
        IsViewerOpen = false;
        CurrentImage = null;
        _currentImageBytes = null;
        IsCompareMode = false;
        CompareImage = null;
        CompareImageName = null;
        IsInfoPanelOpen = false;
        IsRenamingCurrentImage = false;
    }

    /// <summary>
    /// The Windows clipboard is a shared, single-owner resource — another process (a clipboard
    /// manager, antivirus scan, etc.) can transiently hold it, which makes Clipboard.SetImage
    /// throw intermittently for reasons that have nothing to do with this app. A few short
    /// retries clears up the vast majority of those failures.
    /// </summary>
    [RelayCommand]
    private async Task CopyCurrentImageAsync()
    {
        if (CurrentImage is null)
        {
            return;
        }

        Exception? lastError = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetImage(CurrentImage);
                Notify("Copied", $"{CurrentImageName} copied to clipboard.");
                return;
            }
            catch (Exception ex)
            {
                lastError = ex;
                await Task.Delay(80);
            }
        }

        Notify("Copy failed", lastError?.Message ?? "The clipboard is busy — try again.", isError: true);
    }

    [RelayCommand]
    private async Task SaveCurrentImageToPicturesAsync()
    {
        if (_currentImageBytes is null || CurrentImageName is null)
        {
            return;
        }

        try
        {
            var picturesFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            Directory.CreateDirectory(picturesFolder);

            var destination = GetAvailableFilePath(picturesFolder, CurrentImageName);
            await File.WriteAllBytesAsync(destination, _currentImageBytes);
            Notify("Saved", $"Saved to {destination}");
        }
        catch (Exception ex)
        {
            Notify("Save failed", ex.Message, isError: true);
        }
    }

    private bool CanNavigateImages() => _currentFolderImages.Count > 0;

    [RelayCommand(CanExecute = nameof(CanNavigateImages))]
    private async Task NextImageAsync()
    {
        await ShowImageAtAsync(CurrentImageIndex + 1);
        RestartSlideshowIfRunning();
    }

    [RelayCommand(CanExecute = nameof(CanNavigateImages))]
    private async Task PreviousImageAsync()
    {
        await ShowImageAtAsync(CurrentImageIndex - 1);
        RestartSlideshowIfRunning();
    }

    [RelayCommand]
    private async Task JumpToImageAsync(FtpEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        if (IsCompareMode)
        {
            entry.IsOpening = true;
            try
            {
                var bytes = await WithFtpGateAsync(() => _ftpService.DownloadFileAsync(entry.FullPath));
                CompareImage = ImageDecodeService.Decode(bytes);
                CompareImageName = entry.Name;
            }
            catch (Exception ex)
            {
                Notify("Couldn't load image", ex.Message, isError: true);
            }
            finally
            {
                entry.IsOpening = false;
            }

            return;
        }

        var index = _currentFolderImages.FindIndex(e => e.FullPath == entry.FullPath);
        if (index >= 0)
        {
            await ShowImageAtAsync(index);
        }
    }

    [RelayCommand]
    private void ToggleCompareMode()
    {
        IsCompareMode = !IsCompareMode;
        if (!IsCompareMode)
        {
            CompareImage = null;
            CompareImageName = null;
        }
    }

    [RelayCommand]
    private void ToggleInfoPanel() => IsInfoPanelOpen = !IsInfoPanelOpen;

    /// <summary>Leaving fit mode starts the zoom level from whatever scale "fit" was already
    /// showing, so the very first Zoom In/Out click adjusts smoothly from there instead of
    /// jumping straight to a native-pixel-relative scale (which could be a huge jump either way).</summary>
    private void LeaveFitModeIfNeeded()
    {
        if (IsFitToWindow)
        {
            ZoomLevel = CurrentFitScale;
            IsFitToWindow = false;
        }
    }

    [RelayCommand]
    private void ZoomIn()
    {
        LeaveFitModeIfNeeded();
        ZoomLevel = Math.Min(8.0, ZoomLevel * 1.25);
    }

    [RelayCommand]
    private void ZoomOut()
    {
        LeaveFitModeIfNeeded();
        ZoomLevel = Math.Max(0.05, ZoomLevel / 1.25);
    }

    [RelayCommand]
    private void SetFitToWindow() => IsFitToWindow = true;

    /// <summary>True native pixel size — 1 image pixel = 1 screen pixel.</summary>
    [RelayCommand]
    private void SetActualSize()
    {
        IsFitToWindow = false;
        ZoomLevel = 1.0;
    }

    [RelayCommand]
    private void RotateImage() => RotationDegrees = (RotationDegrees + 90) % 360;

    [RelayCommand]
    private void StartRenameCurrentImage()
    {
        if (CurrentImageName is null)
        {
            return;
        }

        RenameText = CurrentImageName;
        IsRenamingCurrentImage = true;
    }

    [RelayCommand]
    private void CancelRenameCurrentImage() => IsRenamingCurrentImage = false;

    [RelayCommand]
    private async Task ConfirmRenameCurrentImageAsync()
    {
        if (CurrentImageIndex < 0 || CurrentImageIndex >= _currentFolderImages.Count || string.IsNullOrWhiteSpace(RenameText))
        {
            IsRenamingCurrentImage = false;
            return;
        }

        var entry = _currentFolderImages[CurrentImageIndex];
        var newName = RenameText.Trim();
        IsRenamingCurrentImage = false;

        if (newName == entry.Name)
        {
            return;
        }

        var parentPath = GetParentPath(entry.FullPath);
        var newFullPath = parentPath.TrimEnd('/') + "/" + newName;

        try
        {
            await WithFtpGateAsync(() => _ftpService.RenameAsync(entry.FullPath, newFullPath));
            Notify("Renamed", $"Renamed to {newName}.");

            await BrowseAsync(CurrentPath);
            var newIndex = _currentFolderImages.FindIndex(e => e.FullPath == newFullPath);
            if (newIndex >= 0)
            {
                await ShowImageAtAsync(newIndex);
            }
        }
        catch (Exception ex)
        {
            Notify("Rename failed", ex.Message, isError: true);
        }
    }

    /// <summary>Deletes the currently viewed image. Confirmation (per Settings' "confirm before
    /// delete") is the view's responsibility — see MainWindow's delete button handler.</summary>
    [RelayCommand]
    private async Task DeleteCurrentImageAsync()
    {
        if (CurrentImageIndex < 0 || CurrentImageIndex >= _currentFolderImages.Count)
        {
            return;
        }

        var entry = _currentFolderImages[CurrentImageIndex];
        try
        {
            await WithFtpGateAsync(() => _ftpService.DeleteFileAsync(entry.FullPath));
            Notify("Deleted", $"Deleted {entry.Name}.");
            CloseViewerCommand.Execute(null);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            Notify("Delete failed", ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private void ToggleSlideshow()
    {
        if (IsSlideshowRunning)
        {
            StopSlideshow();
        }
        else
        {
            StartSlideshow();
        }
    }

    [RelayCommand]
    private void DecreaseSlideshowInterval() => SetSlideshowInterval(SlideshowIntervalSeconds - 1);

    [RelayCommand]
    private void IncreaseSlideshowInterval() => SetSlideshowInterval(SlideshowIntervalSeconds + 1);

    /// <summary>Applies immediately to a running slideshow's timer, not just the next start.</summary>
    private void SetSlideshowInterval(double seconds)
    {
        SlideshowIntervalSeconds = Math.Clamp(seconds, 1, 60);
        if (IsSlideshowRunning)
        {
            _slideshowTimer.Interval = TimeSpan.FromSeconds(SlideshowIntervalSeconds);
        }
    }

    /// <summary>
    /// A manual Next/Previous during an active slideshow doesn't stop it — it just pushes the
    /// next auto-advance out by a full interval, so the slideshow stays "in line with" what the
    /// user just looked at instead of immediately yanking them to another image.
    /// </summary>
    private void RestartSlideshowIfRunning()
    {
        if (IsSlideshowRunning)
        {
            _slideshowTimer.Stop();
            _slideshowTimer.Start();
        }
    }

    private void StartSlideshow()
    {
        if (_currentFolderImages.Count == 0)
        {
            return;
        }

        _slideshowTimer.Interval = TimeSpan.FromSeconds(Math.Max(1, SlideshowIntervalSeconds));
        _slideshowTimer.Start();
        IsSlideshowRunning = true;
    }

    private void StopSlideshow()
    {
        _slideshowTimer.Stop();
        IsSlideshowRunning = false;
    }

    private async Task AdvanceSlideshowAsync()
    {
        if (_currentFolderImages.Count == 0)
        {
            StopSlideshow();
            return;
        }

        var next = (CurrentImageIndex + 1) % _currentFolderImages.Count;
        await ShowImageAtAsync(next);
    }

    private async Task ShowImageAtAsync(int index)
    {
        if (_currentFolderImages.Count == 0)
        {
            return;
        }

        var wrapped = ((index % _currentFolderImages.Count) + _currentFolderImages.Count) % _currentFolderImages.Count;
        var entry = _currentFolderImages[wrapped];
        var isFirstOpen = !IsViewerOpen;

        IsBusy = true;
        StatusMessage = $"Loading {entry.Name}...";
        entry.IsOpening = true;
        try
        {
            var bytes = await WithFtpGateAsync(() => _ftpService.DownloadFileAsync(entry.FullPath));
            _currentImageBytes = bytes;
            CurrentImage = ImageDecodeService.Decode(bytes);
            CurrentImageIndex = wrapped;
            CurrentImageName = entry.Name;
            CurrentEntry = entry;
            IsViewerOpen = true;
            ZoomLevel = 1.0;
            IsFitToWindow = true;
            RotationDegrees = 0;
            IsRenamingCurrentImage = false;
            IsCurrentImageFavorite = _activeConnection is not null
                && _favoriteImageKeys.Contains(FavoriteKey(_activeConnection.Id, entry.FullPath));
            StatusMessage = $"{entry.Name} ({wrapped + 1}/{_currentFolderImages.Count})";

            CurrentImageDimensions = $"{CurrentImage.PixelWidth} × {CurrentImage.PixelHeight}";
            CurrentImageCameraInfo = TryReadCameraInfo(bytes);

            // Only kick off a filmstrip thumbnail pass when the viewer is first opened — restarting
            // it on every Next/Previous just cancels and re-queues the same pending downloads,
            // competing with this method's own next download for the single FTP connection and
            // making arrow-key navigation feel unresponsive.
            if (isFirstOpen)
            {
                _ = LoadThumbnailsAsync();
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load {entry.Name}: {ex.Message}";
        }
        finally
        {
            entry.IsOpening = false;
            IsBusy = false;
        }
    }

    /// <summary>Best-effort EXIF camera make/model — only natively-decodable formats (JPEG/TIFF/PNG)
    /// carry this via WPF's BitmapMetadata; anything else just won't show a camera line.</summary>
    private static string? TryReadCameraInfo(byte[] originalBytes)
    {
        try
        {
            using var stream = new MemoryStream(originalBytes);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (frame.Metadata is not BitmapMetadata metadata)
            {
                return null;
            }

            var parts = new[] { metadata.CameraManufacturer, metadata.CameraModel }
                .Where(s => !string.IsNullOrWhiteSpace(s));
            var joined = string.Join(" ", parts);
            return string.IsNullOrWhiteSpace(joined) ? null : joined;
        }
        catch
        {
            return null;
        }
    }
}
