using System.Globalization;
using System.Windows.Data;
using FtpImageViewer.Models;

namespace FtpImageViewer.Converters;

public sealed class BrowseViewModeToLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value switch
        {
            BrowseViewMode.List => "List",
            BrowseViewMode.SmallIcons => "Small icons",
            BrowseViewMode.LargeIcons => "Large icons",
            BrowseViewMode.ThumbnailGrid => "Thumbnail grid",
            _ => value?.ToString() ?? string.Empty,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
