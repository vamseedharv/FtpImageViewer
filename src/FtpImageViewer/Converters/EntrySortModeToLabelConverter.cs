using System.Globalization;
using System.Windows.Data;
using FtpImageViewer.Models;

namespace FtpImageViewer.Converters;

public sealed class EntrySortModeToLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value switch
        {
            EntrySortMode.NameAsc => "Name (A to Z)",
            EntrySortMode.NameDesc => "Name (Z to A)",
            EntrySortMode.DateAsc => "Date modified (oldest first)",
            EntrySortMode.DateDesc => "Date modified (newest first)",
            EntrySortMode.SizeAsc => "Size (smallest first)",
            EntrySortMode.SizeDesc => "Size (largest first)",
            EntrySortMode.TypeAsc => "Type (A to Z)",
            EntrySortMode.TypeDesc => "Type (Z to A)",
            _ => value?.ToString() ?? string.Empty,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
