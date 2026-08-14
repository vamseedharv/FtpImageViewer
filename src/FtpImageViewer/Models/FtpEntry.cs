using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace FtpImageViewer.Models;

public enum FtpEntryType
{
    Directory,
    Image,
    Other
}

public sealed partial class FtpEntry : ObservableObject
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required FtpEntryType Type { get; init; }
    public long Size { get; init; }
    public DateTime? Modified { get; init; }

    [ObservableProperty]
    private bool _isFavorite;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private BitmapImage? _thumbnail;

    [ObservableProperty]
    private bool _isLoadingThumbnail;

    /// <summary>True while this entry's full content is being downloaded after the user clicked
    /// it — an image being opened in the viewer, or an "other" file being fetched to hand off to
    /// the OS default app. Distinct from <see cref="IsLoadingThumbnail"/>, which is the background
    /// thumbnail pass.</summary>
    [ObservableProperty]
    private bool _isOpening;

    public string TypeLabel => Type switch
    {
        FtpEntryType.Directory => "Folder",
        _ when Path.GetExtension(Name) is { Length: > 1 } ext => ext[1..].ToUpperInvariant() + " file",
        _ => "File"
    };

    public string SizeLabel => Type == FtpEntryType.Directory ? string.Empty : FormatSize(Size);

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double size = bytes;
        var unitIndex = 0;
        while (size >= 1024 && unitIndex < units.Length - 1)
        {
            size /= 1024;
            unitIndex++;
        }

        return $"{size:0.#} {units[unitIndex]}";
    }

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".ico", ".tiff", ".tif", ".heic", ".heif"
    };

    public static bool IsImageFile(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        return ext.Length > 0 && ImageExtensions.Contains(ext);
    }
}
