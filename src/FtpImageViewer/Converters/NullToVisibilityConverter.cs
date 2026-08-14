using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FtpImageViewer.Converters;

/// <summary>Visible when the bound value is non-null; pass ConverterParameter="Invert" for the opposite.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var invert = parameter is string s && s.Equals("Invert", StringComparison.OrdinalIgnoreCase);
        var isNonNull = value is not null;
        var show = invert ? !isNonNull : isNonNull;
        return show ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
