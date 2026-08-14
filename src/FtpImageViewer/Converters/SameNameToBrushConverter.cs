using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace FtpImageViewer.Converters;

/// <summary>Highlights the filmstrip tile matching the currently viewed image: values[0] is the
/// tile's entry name, values[1] is the viewer's current image name.</summary>
public sealed class SameNameToBrushConverter : IMultiValueConverter
{
    private static readonly SolidColorBrush Highlighted = new(Color.FromArgb(0x55, 0x2D, 0x7D, 0xD2));
    private static readonly SolidColorBrush Normal = new(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));

    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is [string a, string b] && string.Equals(a, b, StringComparison.Ordinal))
        {
            return Highlighted;
        }

        return Normal;
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
