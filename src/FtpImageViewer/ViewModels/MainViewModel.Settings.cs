using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FtpImageViewer.Models;

namespace FtpImageViewer.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty]
    private AppThemeMode _theme = AppThemeMode.Dark;

    [ObservableProperty]
    private BrowseViewMode _defaultViewMode = BrowseViewMode.List;

    [ObservableProperty]
    private double _defaultSlideshowIntervalSeconds = 5;

    [ObservableProperty]
    private bool _rememberPasswordsByDefault = true;

    [ObservableProperty]
    private bool _confirmBeforeDelete = true;

    private bool _isLoadingSettings;

    public IReadOnlyList<BrowseViewMode> ViewModeOptions { get; } = Enum.GetValues<BrowseViewMode>();

    [RelayCommand]
    private void SetTheme(AppThemeMode mode) => Theme = mode;

    /// <summary>The view applies the Fluent theme (ApplicationThemeManager) in response to this.</summary>
    public event Action<AppThemeMode>? ThemeChanged;

    partial void OnThemeChanged(AppThemeMode value)
    {
        ThemeChanged?.Invoke(value);
        SaveSettingsIfReady();
    }

    partial void OnDefaultViewModeChanged(BrowseViewMode value) => SaveSettingsIfReady();

    partial void OnDefaultSlideshowIntervalSecondsChanged(double value)
    {
        SlideshowIntervalSeconds = value;
        SaveSettingsIfReady();
    }

    partial void OnRememberPasswordsByDefaultChanged(bool value) => SaveSettingsIfReady();

    partial void OnConfirmBeforeDeleteChanged(bool value) => SaveSettingsIfReady();

    private void SaveSettingsIfReady()
    {
        if (!_isLoadingSettings)
        {
            _ = SaveSettingsAsync();
        }
    }

    private async Task LoadSettingsAsync()
    {
        _isLoadingSettings = true;
        try
        {
            var settings = await _appSettingsStore.LoadAsync();
            Theme = settings.Theme;
            DefaultViewMode = settings.DefaultViewMode;
            ViewMode = settings.DefaultViewMode;
            DefaultSlideshowIntervalSeconds = settings.DefaultSlideshowIntervalSeconds;
            SlideshowIntervalSeconds = settings.DefaultSlideshowIntervalSeconds;
            RememberPasswordsByDefault = settings.RememberPasswordsByDefault;
            ConfirmBeforeDelete = settings.ConfirmBeforeDelete;
            SavePasswordSecurely = settings.RememberPasswordsByDefault;
        }
        finally
        {
            _isLoadingSettings = false;
        }

        // Apply the loaded theme once loading is done (skipped above to avoid a redundant save).
        ThemeChanged?.Invoke(Theme);
    }

    private Task SaveSettingsAsync() => _appSettingsStore.SaveAsync(new AppSettings
    {
        Theme = Theme,
        DefaultViewMode = DefaultViewMode,
        DefaultSlideshowIntervalSeconds = DefaultSlideshowIntervalSeconds,
        RememberPasswordsByDefault = RememberPasswordsByDefault,
        ConfirmBeforeDelete = ConfirmBeforeDelete,
    });

    [RelayCommand]
    private async Task ClearAllConnectionsAsync()
    {
        foreach (var profile in Connections)
        {
            if (profile.SavePasswordSecurely)
            {
                _credentialManagerService.DeletePassword(profile.Id);
            }
        }

        Connections.Clear();
        await _connectionStore.SaveAsync(Connections);
        Notify("Cleared", "All saved connections removed.");
    }
}
