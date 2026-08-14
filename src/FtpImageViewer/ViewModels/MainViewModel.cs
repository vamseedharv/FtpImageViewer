using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FtpImageViewer.Models;
using FtpImageViewer.Services;

namespace FtpImageViewer.ViewModels;

public enum AppTab
{
    Browse,
    Favorites,
    Settings
}

public partial class MainViewModel : ObservableObject
{
    private readonly IFtpImageService _ftpService;
    private readonly ConnectionStore _connectionStore;
    private readonly FavoritesStore _favoritesStore;
    private readonly AppSettingsStore _appSettingsStore;
    private readonly CredentialManagerService _credentialManagerService;
    private readonly DispatcherTimer _slideshowTimer;

    /// <summary>
    /// FTP uses a single sequential control connection — it can't handle two commands in flight
    /// at once (e.g. background thumbnail downloads racing a folder navigation). Every
    /// <see cref="_ftpService"/> call goes through this gate so they're always serialized,
    /// regardless of which feature triggered them.
    /// </summary>
    private readonly SemaphoreSlim _ftpGate = new(1, 1);

    private ConnectionProfile? _activeConnection;
    private List<FtpEntry> _currentFolderImages = new();
    private HashSet<string> _favoriteFolderKeys = new();
    private HashSet<string> _favoriteImageKeys = new();

    [ObservableProperty]
    private AppTab _selectedTab = AppTab.Browse;

    public bool IsBrowseTabSelected => SelectedTab == AppTab.Browse;

    public bool IsFavoritesTabSelected => SelectedTab == AppTab.Favorites;

    public bool IsSettingsTabSelected => SelectedTab == AppTab.Settings;

    partial void OnSelectedTabChanged(AppTab value)
    {
        OnPropertyChanged(nameof(IsBrowseTabSelected));
        OnPropertyChanged(nameof(IsFavoritesTabSelected));
        OnPropertyChanged(nameof(IsSettingsTabSelected));
    }

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = "Not connected.";

    /// <summary>
    /// Raised for user-initiated actions that need an unmissable confirmation (title, message,
    /// isError) — the view surfaces these as toast notifications, since the passive status bar
    /// text is hidden behind the full-screen image viewer when it's open.
    /// </summary>
    public event Action<string, string, bool>? NotificationRequested;

    private void Notify(string title, string message, bool isError = false)
    {
        StatusMessage = message;
        NotificationRequested?.Invoke(title, message, isError);
    }

    public MainViewModel() : this(new FtpImageService(), new ConnectionStore(), new FavoritesStore(),
        new AppSettingsStore(), new CredentialManagerService())
    {
    }

    public MainViewModel(
        IFtpImageService ftpService,
        ConnectionStore connectionStore,
        FavoritesStore favoritesStore,
        AppSettingsStore appSettingsStore,
        CredentialManagerService credentialManagerService)
    {
        _ftpService = ftpService;
        _connectionStore = connectionStore;
        _favoritesStore = favoritesStore;
        _appSettingsStore = appSettingsStore;
        _credentialManagerService = credentialManagerService;
        _slideshowTimer = new DispatcherTimer();
        _slideshowTimer.Tick += (_, _) => _ = AdvanceSlideshowAsync();
    }

    public async Task InitializeAsync()
    {
        await LoadSettingsAsync();

        var profiles = await _connectionStore.LoadAsync();
        Connections.Clear();
        foreach (var profile in profiles.OrderByDescending(p => p.LastUsedAt))
        {
            Connections.Add(profile);
        }

        // Nothing else useful to show on a first run with no saved connections yet.
        IsConnectionFormOpen = Connections.Count == 0;

        // Preserve the persisted order (which reflects any drag-reorder from a previous
        // session) rather than re-sorting — sorting here would silently undo it on every launch.
        var favorites = await _favoritesStore.LoadAsync();
        FavoriteFolders.Clear();
        FavoriteImages.Clear();
        foreach (var favorite in favorites)
        {
            (favorite.Kind == FavoriteKind.Folder ? FavoriteFolders : FavoriteImages).Add(favorite);
        }

        RebuildFavoriteKeys();
    }

    [RelayCommand]
    private void SwitchTab(AppTab tab) => SelectedTab = tab;

    private static string FavoriteKey(string connectionId, string remotePath) => $"{connectionId}::{remotePath}";

    private async Task<T> WithFtpGateAsync<T>(Func<Task<T>> operation)
    {
        await _ftpGate.WaitAsync();
        try
        {
            return await operation();
        }
        finally
        {
            _ftpGate.Release();
        }
    }

    private async Task WithFtpGateAsync(Func<Task> operation)
    {
        await _ftpGate.WaitAsync();
        try
        {
            await operation();
        }
        finally
        {
            _ftpGate.Release();
        }
    }
}
