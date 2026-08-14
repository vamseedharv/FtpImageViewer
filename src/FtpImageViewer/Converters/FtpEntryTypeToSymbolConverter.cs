using System.Globalization;
using System.Windows.Data;
using FtpImageViewer.Models;
using Wpf.Ui.Controls;

namespace FtpImageViewer.Converters;

public sealed class FtpEntryTypeToSymbolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is FtpEntryType.Directory ? SymbolRegular.Folder24 : SymbolRegular.Image24;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
