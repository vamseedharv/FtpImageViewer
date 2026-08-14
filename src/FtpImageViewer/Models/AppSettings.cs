namespace FtpImageViewer.Models;

public enum AppThemeMode
{
    Dark,
    Light
}

public enum BrowseViewMode
{
    List,
    SmallIcons,
    LargeIcons,
    ThumbnailGrid
}

public enum EntrySortMode
{
    NameAsc,
    NameDesc,
    DateAsc,
    DateDesc,
    SizeAsc,
    SizeDesc,
    TypeAsc,
    TypeDesc
}

public sealed class AppSettings
{
    public AppThemeMode Theme { get; set; } = AppThemeMode.Dark;
    public BrowseViewMode DefaultViewMode { get; set; } = BrowseViewMode.List;
    public double DefaultSlideshowIntervalSeconds { get; set; } = 5;
    public bool RememberPasswordsByDefault { get; set; } = true;
    public bool ConfirmBeforeDelete { get; set; } = true;
}
