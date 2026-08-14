using System.Globalization;
using System.Windows.Data;

namespace FtpImageViewer.Converters;

/// <summary>Converts a zero-based index to a one-based display value.</summary>
public sealed class IncrementConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is int i ? i + 1 : value ?? 0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
