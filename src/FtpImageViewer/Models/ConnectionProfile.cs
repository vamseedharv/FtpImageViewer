using CommunityToolkit.Mvvm.ComponentModel;

namespace FtpImageViewer.Models;

public sealed partial class ConnectionProfile : ObservableObject
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _host = string.Empty;

    [ObservableProperty]
    private int _port = 21;

    [ObservableProperty]
    private bool _isAnonymous = true;

    [ObservableProperty]
    private string _username = "anonymous";

    /// <summary>
    /// Legacy DPAPI-protected password (see <see cref="Services.SecretProtector"/>), kept only so
    /// connections saved before Credential Manager support still resolve. New saves go through
    /// <see cref="Services.CredentialManagerService"/> instead and leave this empty.
    /// </summary>
    [ObservableProperty]
    private string _protectedPassword = string.Empty;

    /// <summary>When true, the password is stored in Windows Credential Manager (keyed by <see cref="Id"/>)
    /// instead of being embedded in connections.json. When false, the password isn't persisted at all.</summary>
    [ObservableProperty]
    private bool _savePasswordSecurely = true;

    [ObservableProperty]
    private bool _useFtps;

    [ObservableProperty]
    private string _startPath = "/";

    [ObservableProperty]
    private DateTimeOffset _lastUsedAt = DateTimeOffset.UtcNow;
}
