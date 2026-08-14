using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FtpImageViewer.Converters;

/// <summary>Visible when a bound collection Count is 0 (used for "empty state" hints).</summary>
public sealed class ZeroCountToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is int count && count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
