using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FtpImageViewer.Models;
using FtpImageViewer.Services;

namespace FtpImageViewer.ViewModels;

public partial class MainViewModel
{
    public ObservableCollection<ConnectionProfile> Connections { get; } = new();

    [ObservableProperty]
    private string _connectionName = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private string _host = string.Empty;

    [ObservableProperty]
    private string _port = "21";

    [ObservableProperty]
    private string _username = "anonymous";

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private bool _useFtps;

    [ObservableProperty]
    private bool _isAnonymous = true;

    [ObservableProperty]
    private bool _savePasswordSecurely = true;

    [ObservableProperty]
    private string? _editingConnectionId;

    /// <summary>Whether the add/edit connection form is visible. Connecting from a saved card
    /// never opens it — only "Add connection" or a card's Edit (pencil) button do.</summary>
    [ObservableProperty]
    private bool _isConnectionFormOpen;

    public bool IsEditingExistingConnection => EditingConnectionId is not null;

    partial void OnIsAnonymousChanged(bool value)
    {
        if (value)
        {
            Username = "anonymous";
            Password = string.Empty;
        }
    }

    partial void OnEditingConnectionIdChanged(string? value) => OnPropertyChanged(nameof(IsEditingExistingConnection));

    [RelayCommand]
    private void OpenConnectionForm()
    {
        NewConnectionFormCommand.Execute(null);
        IsConnectionFormOpen = true;
    }

    [RelayCommand]
    private void CloseConnectionForm() => IsConnectionFormOpen = false;

    [RelayCommand]
    private void NewConnectionForm()
    {
        EditingConnectionId = null;
        ConnectionName = string.Empty;
        Host = string.Empty;
        Port = "21";
        IsAnonymous = true;
        Username = "anonymous";
        Password = string.Empty;
        UseFtps = false;
        SavePasswordSecurely = RememberPasswordsByDefault;
    }

    [RelayCommand]
    private void EditConnection(ConnectionProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        LoadProfileIntoForm(profile);
        IsConnectionFormOpen = true;
    }

    private void LoadProfileIntoForm(ConnectionProfile profile)
    {
        EditingConnectionId = profile.Id;
        ConnectionName = profile.Name;
        Host = profile.Host;
        Port = profile.Port.ToString();
        IsAnonymous = profile.IsAnonymous;
        Username = profile.Username;
        SavePasswordSecurely = profile.SavePasswordSecurely;
        Password = ResolvePassword(profile);
        UseFtps = profile.UseFtps;
    }

    /// <summary>
    /// Prefers Windows Credential Manager (for connections saved with "save password securely"),
    /// falling back to the legacy DPAPI-in-JSON field for connections saved before that existed.
    /// </summary>
    private string ResolvePassword(ConnectionProfile profile)
    {
        if (profile.SavePasswordSecurely)
        {
            try
            {
                var stored = _credentialManagerService.ReadPassword(profile.Id);
                if (stored is not null)
                {
                    return stored;
                }
            }
            catch
            {
                // Fall through to the legacy lookup below.
            }
        }

        return !string.IsNullOrEmpty(profile.ProtectedPassword)
            ? SecretProtector.Unprotect(profile.ProtectedPassword)
            : string.Empty;
    }

    [RelayCommand]
    private async Task DeleteConnectionAsync(ConnectionProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        Connections.Remove(profile);
        await _connectionStore.SaveAsync(Connections);
        try
        {
            _credentialManagerService.DeletePassword(profile.Id);
        }
        catch
        {
            // Best-effort cleanup; nothing actionable if this fails.
        }

        var removedCount = FavoriteFolders.Concat(FavoriteImages).Count(f => f.ConnectionId == profile.Id);
        foreach (var favorite in FavoriteFolders.Where(f => f.ConnectionId == profile.Id).ToList())
        {
            FavoriteFolders.Remove(favorite);
        }
        foreach (var favorite in FavoriteImages.Where(f => f.ConnectionId == profile.Id).ToList())
        {
            FavoriteImages.Remove(favorite);
        }
        if (removedCount > 0)
        {
            await SaveFavoritesAsync();
            RebuildFavoriteKeys();
        }

        if (EditingConnectionId == profile.Id)
        {
            NewConnectionFormCommand.Execute(null);
        }

        Notify("Connection deleted", $"Removed '{profile.Name}'.");
    }

    [RelayCommand]
    private async Task ConnectToProfileAsync(ConnectionProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        // Deliberately doesn't open the form — clicking a saved connection connects
        // immediately; only the pencil (Edit) button reveals the form for editing.
        LoadProfileIntoForm(profile);
        await ConnectAsync();
    }

    private bool CanConnect() => !IsBusy && !string.IsNullOrWhiteSpace(Host);

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        if (!int.TryParse(Port, out var port) || port is <= 0 or > 65535)
        {
            Notify("Invalid port", "Port must be a number between 1 and 65535.", isError: true);
            return;
        }

        var (host, initialPath) = ParseHostInput(Host);
        var username = IsAnonymous ? "anonymous" : Username;
        var password = IsAnonymous ? string.Empty : Password;

        IsBusy = true;
        StatusMessage = $"Connecting to {host}...";
        try
        {
            await WithFtpGateAsync(() => _ftpService.ConnectAsync(new FtpConnectionOptions(host, port, username, password, UseFtps)));
            IsConnected = true;

            var profile = await UpsertConnectionProfileAsync(host, port, username, password);
            _activeConnection = profile;

            Notify("Connected", $"Connected to {profile.Name}.");
            await BrowseAsync(initialPath);
        }
        catch (Exception ex)
        {
            IsConnected = false;
            Notify("Connection failed", ex.Message, isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DisconnectAsync()
    {
        StopSlideshow();
        await WithFtpGateAsync(() => _ftpService.DisconnectAsync());
        IsConnected = false;
        IsViewerOpen = false;
        _activeConnection = null;
        Entries.Clear();
        _currentFolderImages.Clear();
        CurrentImageCount = 0;
        SelectedEntries.Clear();
        Notify("Disconnected", "Disconnected.");
    }

    private async Task<ConnectionProfile> UpsertConnectionProfileAsync(string host, int port, string username, string password)
    {
        ConnectionProfile? profile = null;

        if (EditingConnectionId is not null)
        {
            profile = Connections.FirstOrDefault(c => c.Id == EditingConnectionId);
        }

        profile ??= Connections.FirstOrDefault(c =>
            string.Equals(c.Host, host, StringComparison.OrdinalIgnoreCase) &&
            c.Port == port &&
            string.Equals(c.Username, username, StringComparison.OrdinalIgnoreCase));

        var name = string.IsNullOrWhiteSpace(ConnectionName) ? (profile?.Name ?? host) : ConnectionName.Trim();
        var isNew = profile is null;

        profile ??= new ConnectionProfile { Name = name, Host = host };
        profile.Name = name;
        profile.Host = host;
        profile.Port = port;
        profile.IsAnonymous = IsAnonymous;
        profile.Username = username;
        profile.UseFtps = UseFtps;
        profile.SavePasswordSecurely = SavePasswordSecurely;
        profile.LastUsedAt = DateTimeOffset.UtcNow;

        if (SavePasswordSecurely && !string.IsNullOrEmpty(password))
        {
            try
            {
                _credentialManagerService.SavePassword(profile.Id, password);
                profile.ProtectedPassword = string.Empty;
            }
            catch (Exception ex)
            {
                Notify("Couldn't save password securely", $"Saved locally instead: {ex.Message}", isError: true);
                profile.ProtectedPassword = SecretProtector.Protect(password);
            }
        }
        else
        {
            try
            {
                _credentialManagerService.DeletePassword(profile.Id);
            }
            catch
            {
                // Best-effort; nothing actionable if this fails.
            }

            profile.ProtectedPassword = string.Empty;
        }

        if (isNew)
        {
            Connections.Insert(0, profile);
        }

        ConnectionName = profile.Name;
        EditingConnectionId = profile.Id;

        await _connectionStore.SaveAsync(Connections);
        return profile;
    }

    /// <summary>
    /// Accepts either a bare hostname/IP or a full "ftp://host/path" URL pasted into the
    /// Host field (e.g. copied from a browser address bar), splitting it into the hostname
    /// to connect to and the folder to browse into immediately after connecting.
    /// </summary>
    internal static (string Host, string InitialPath) ParseHostInput(string input)
    {
        var trimmed = input.Trim();

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme is "ftp" or "ftps")
        {
            var path = uri.AbsolutePath;
            return (uri.Host, string.IsNullOrEmpty(path) ? "/" : path);
        }

        var withoutScheme = trimmed;
        foreach (var scheme in new[] { "ftp://", "ftps://" })
        {
            if (withoutScheme.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                withoutScheme = withoutScheme[scheme.Length..];
                break;
            }
        }

        var slashIndex = withoutScheme.IndexOf('/');
        if (slashIndex < 0)
        {
            return (withoutScheme, "/");
        }

        var host = withoutScheme[..slashIndex];
        var remotePath = withoutScheme[slashIndex..];
        return (host, string.IsNullOrEmpty(remotePath) ? "/" : remotePath);
    }
}
