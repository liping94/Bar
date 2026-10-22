using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.View.Uc;

/// <summary>Filter presentation only, preserving the selected station and its drafts.</summary>
public sealed class ParameterSearchVisibilityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var name = values.ElementAtOrDefault(0) as string ?? "";
        var query = (values.ElementAtOrDefault(1) as string ?? "").Trim();
        return name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
    }
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
